// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public sealed class DiscoveryTests : IDisposable
{
	private readonly string root = Path.Combine(Path.GetTempPath(), "sdm-f1-" + Guid.NewGuid().ToString("N"));

	public DiscoveryTests()
	{
		Directory.CreateDirectory(this.root);
	}

	public void Dispose()
	{
		try
		{
			Directory.Delete(this.root, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	[Fact]
	public void FontConfigDirsAndIncludes()
	{
		string conf = Path.Combine(this.root, "fonts.conf");
		string confd = Path.Combine(this.root, "conf.d");
		Directory.CreateDirectory(confd);
		File.WriteAllText(conf, """
			<?xml version="1.0"?>
			<!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
			<fontconfig>
				<dir>/opt/fonts-a</dir>
				<dir prefix="xdg">fonts</dir>
				<dir>~/.my-fonts</dir>
				<dir prefix="relative">rel-fonts</dir>
				<include ignore_missing="yes">conf.d</include>
				<include ignore_missing="yes">missing.conf</include>
				<include>fonts.conf</include>
			</fontconfig>
			""");
		File.WriteAllText(Path.Combine(confd, "20-b.conf"), "<fontconfig><dir>/opt/fonts-b2</dir></fontconfig>");
		File.WriteAllText(Path.Combine(confd, "10-a.conf"), "<fontconfig><dir>/opt/fonts-b1</dir><include>../fonts.conf</include></fontconfig>");
		File.WriteAllText(Path.Combine(confd, "30-broken.conf"), "<fontconfig><dir>/opt/fonts-c</dir><unclosed>");
		File.WriteAllText(Path.Combine(confd, "README"), "<fontconfig><dir>/not/a/conf</dir></fontconfig>");

		IReadOnlyList<string> dirs = FontDirectories.ParseFontConfig(conf);
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		Assert.Equal("/opt/fonts-a", dirs[0]);
		Assert.EndsWith(Path.Combine("share", "fonts"), dirs[1], StringComparison.Ordinal);
		Assert.Equal(Path.Combine(home, ".my-fonts"), dirs[2]);
		Assert.Equal(Path.Combine(this.root, "rel-fonts"), dirs[3]);
		Assert.Equal(["/opt/fonts-b1", "/opt/fonts-b2", "/opt/fonts-c"], dirs.Skip(4));
	}

	[Fact]
	public void SystemDirectoriesIncludeTheStandardLinuxLocations()
	{
		if (!OperatingSystem.IsLinux())
		{
			return;
		}

		IReadOnlyList<string> dirs = FontDirectories.GetSystemDirectories();
		Assert.Contains("/usr/share/fonts", dirs);
		Assert.Contains("/usr/local/share/fonts", dirs);
		Assert.Contains(dirs, d => d.EndsWith(".fonts", StringComparison.Ordinal));
		Assert.Contains(dirs, d => d.EndsWith(Path.Combine(".local", "share", "fonts"), StringComparison.Ordinal));
	}

	[Fact]
	public void EnumerationIsRecursiveAndSurvivesSymlinkLoops()
	{
		string sub = Path.Combine(this.root, "a", "b");
		Directory.CreateDirectory(sub);
		File.WriteAllBytes(Path.Combine(sub, "x.TTF"), [0]);
		File.WriteAllBytes(Path.Combine(this.root, "y.woff2"), [0]);
		File.WriteAllBytes(Path.Combine(this.root, "z.txt"), [0]);
		try
		{
			Directory.CreateSymbolicLink(Path.Combine(sub, "loop"), this.root);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}

		string[] files = FontDirectories.EnumerateFontFiles([this.root, this.root]).ToArray();
		Assert.Equal(2, files.Length);
		Assert.Contains(files, f => f.EndsWith("x.TTF", StringComparison.Ordinal));
		Assert.Contains(files, f => f.EndsWith("y.woff2", StringComparison.Ordinal));
	}

	[SkippableFact]
	public void IndexReadsNamesWithoutLoadingFaces()
	{
		string? path = TestFonts.Find("LiberationSans-Bold.ttf");
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		FontFaceInfo info = FontInfoReader.ReadFile(path).Single();
		Assert.Equal("Liberation Sans", info.FamilyName);
		Assert.Equal("Bold", info.SubfamilyName);
		Assert.Contains("Liberation Sans Bold", info.FullNames);
		Assert.True(info.IsBold);
		Assert.False(info.IsItalic);
		Assert.Equal(700, info.Weight);
		Assert.Equal(OutlineFormat.TrueType, info.OutlineFormat);
		Assert.Equal("Liberation Sans", info.LoadFace().FamilyName);
	}

	[Fact]
	public void IndexReadsCollectionsAndSkipsBitmapFonts()
	{
		string? ttc = TestFonts.Find("wqy-zenhei.ttc");
		if (ttc is not null)
		{
			IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadFile(ttc);
			Assert.True(faces.Count >= 2);
			Assert.Contains(faces[0].FamilyNames, n => n.Contains("文泉", StringComparison.Ordinal));
		}

		string? emoji = TestFonts.Find("NotoColorEmoji.ttf");
		if (emoji is not null)
		{
			FontFaceInfo info = FontInfoReader.ReadFile(emoji).Single();
			Assert.Equal(OutlineFormat.None, info.OutlineFormat);
			var index = new FontCollectionIndex();
			index.Add([info]);
			Assert.Empty(index.FamilyNames);
			Assert.Null(index.Match("Noto Color Emoji", FontStyleFlags.Regular));
		}
	}

	private static FontCollectionIndex? Installed()
		=> TestFonts.Find("LiberationSans-Regular.ttf") is null ? null : SystemFonts.Build(["/usr/share/fonts"]);

	[SkippableFact]
	public void MatchesFamilyAndStyleLikeGdi()
	{
		FontCollectionIndex? index = Installed();
		if (index is null)
		{
			throw new SkipException("No test font is installed.");
		}

		Assert.Contains("Liberation Sans", index.FamilyNames);
		Assert.Equal(index.FamilyNames.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), index.FamilyNames);

		FontMatch regular = index.Match("liberation sans", FontStyleFlags.Regular)!;
		Assert.EndsWith("LiberationSans-Regular.ttf", regular.Face.Path, StringComparison.Ordinal);
		Assert.False(regular.SimulateBold || regular.SimulateItalic);

		Assert.EndsWith("LiberationSans-Bold.ttf", index.Match("Liberation Sans", FontStyleFlags.Bold)!.Face.Path, StringComparison.Ordinal);
		Assert.EndsWith("LiberationSans-Italic.ttf", index.Match("Liberation Sans", FontStyleFlags.Italic)!.Face.Path, StringComparison.Ordinal);
		Assert.EndsWith("LiberationSans-BoldItalic.ttf", index.Match("Liberation Sans", FontStyleFlags.Bold | FontStyleFlags.Italic | FontStyleFlags.Underline)!.Face.Path, StringComparison.Ordinal);

		// DejaVu Sans is installed without an oblique face here: italic is simulated on the regular face.
		if (TestFonts.Find("DejaVuSans-Oblique.ttf") is null && TestFonts.Find("DejaVuSans.ttf") is not null)
		{
			FontMatch italic = index.Match("DejaVu Sans", FontStyleFlags.Italic)!;
			Assert.EndsWith("DejaVuSans.ttf", italic.Face.Path, StringComparison.Ordinal);
			Assert.True(italic.SimulateItalic);
			FontMatch boldItalic = index.Match("DejaVu Sans", FontStyleFlags.Bold | FontStyleFlags.Italic)!;
			Assert.EndsWith("DejaVuSans-Bold.ttf", boldItalic.Face.Path, StringComparison.Ordinal);
			Assert.False(boldItalic.SimulateBold);
			Assert.True(boldItalic.SimulateItalic);
		}

		Assert.Null(index.Match("No Such Family", FontStyleFlags.Regular));
	}

	[SkippableFact]
	public void MatchesFullAndTypographicNames()
	{
		FontCollectionIndex? index = Installed();
		if (index is null)
		{
			throw new SkipException("No test font is installed.");
		}

		FontMatch full = index.Match("Liberation Sans Bold Italic", FontStyleFlags.Regular)!;
		Assert.EndsWith("LiberationSans-BoldItalic.ttf", full.Face.Path, StringComparison.Ordinal);

		if (TestFonts.Find("Inter-Black.otf") is not null)
		{
			// Legacy family "Inter Black" holds the black faces; typographic family "Inter" spans all weights.
			Assert.EndsWith("Inter-Black.otf", index.Match("Inter Black", FontStyleFlags.Regular)!.Face.Path, StringComparison.Ordinal);
			Assert.EndsWith("Inter-Bold.otf", index.Match("Inter", FontStyleFlags.Bold)!.Face.Path, StringComparison.Ordinal);
			Assert.EndsWith("Inter-Regular.otf", index.Match("Inter", FontStyleFlags.Regular)!.Face.Path, StringComparison.Ordinal);
		}
	}

	[SkippableFact]
	public void GenericFamiliesAndFallbacks()
	{
		FontCollectionIndex? index = Installed();
		if (index is null)
		{
			throw new SkipException("No test font is installed.");
		}

		Assert.Equal("Liberation Sans", index.ResolveGenericFamily(GenericFamily.SansSerif));
		Assert.Equal("Liberation Serif", index.ResolveGenericFamily(GenericFamily.Serif));
		Assert.Equal("Liberation Mono", index.ResolveGenericFamily(GenericFamily.Monospace));
		Assert.Equal("Liberation Sans", index.MatchWithFallback("Arial", FontStyleFlags.Regular)!.Face.FamilyName);
		Assert.Equal("Carlito", index.MatchWithFallback("Calibri", FontStyleFlags.Bold)!.Face.FamilyName);
		Assert.Equal("Liberation Sans", index.MatchWithFallback("Unknown Family 123", FontStyleFlags.Regular)!.Face.FamilyName);
		Assert.Equal("Microsoft Sans Serif", FontCollectionIndex.GetGenericFamilyCandidates(GenericFamily.SansSerif)[0]);
		Assert.Equal("Times New Roman", FontCollectionIndex.GetGenericFamilyCandidates(GenericFamily.Serif)[0]);
		Assert.Equal("Courier New", FontCollectionIndex.GetGenericFamilyCandidates(GenericFamily.Monospace)[0]);
	}

	[Fact]
	public void PrivateCollectionFromFilesAndMemory()
	{
		var store = new PrivateFontStore();
		TestFontBuilder b = TrueTypeTests.Basic();
		b.FamilyName = "Private Test";
		b.LocalizedFamilyNames[0x407] = "Privat Test";
		string file = Path.Combine(this.root, "private.ttf");
		File.WriteAllBytes(file, b.Build());
		store.AddFontFile(file);
		Assert.Equal(["Private Test"], store.FamilyNames);

		b.FamilyName = "Private Memory";
		b.LocalizedFamilyNames.Clear();
		b.SubfamilyName = "Bold";
		b.Weight = 700;
		b.FsSelection = 0x20;
		store.AddMemoryFont(TestWoffEncoder.EncodeWoff2(b.Build()));
		Assert.Equal(["Private Memory", "Private Test"], store.FamilyNames);

		FontMatch match = store.Match("Privat Test", FontStyleFlags.Bold)!;
		Assert.True(match.SimulateBold);
		Assert.Equal(1, match.Face.LoadFace().GetGlyphIndex('A'));
		FontMatch memory = store.Match("Private Memory", FontStyleFlags.Bold)!;
		Assert.False(memory.SimulateBold);
		Assert.Null(memory.Face.Path);
		Assert.Equal(FontContainer.Woff2, FontFile.Load(TestWoffEncoder.EncodeWoff2(b.Build())).Container);

		Assert.Throws<FileNotFoundException>(() => store.AddFontFile(Path.Combine(this.root, "missing.ttf")));
		string bogus = Path.Combine(this.root, "bogus.ttf");
		File.WriteAllBytes(bogus, new byte[100]);
		Assert.Throws<InvalidDataException>(() => store.AddFontFile(bogus));
		Assert.Throws<InvalidDataException>(() => store.AddMemoryFont(new byte[3]));
	}

	[SkippableFact]
	public void SystemFontsIndexIsLazyAndShared()
	{
		if (!OperatingSystem.IsLinux() || TestFonts.Installed.Length == 0)
		{
			throw new SkipException("Not Linux, or no test font is installed.");
		}

		FontCollectionIndex a = SystemFonts.Index;
		Assert.Same(a, SystemFonts.Index);
		Assert.NotEmpty(a.FamilyNames);
	}
}
