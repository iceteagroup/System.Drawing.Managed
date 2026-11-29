// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class FontRegistryTests : IDisposable
{
	private readonly string directory = Path.Combine(Path.GetTempPath(), "sdm-fontregistry-" + Guid.NewGuid().ToString("N"));

	public FontRegistryTests() => Directory.CreateDirectory(this.directory);

	public void Dispose()
	{
		try
		{
			Directory.Delete(this.directory, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	[Fact]
	public void FileFontIsVisibleEverywhere()
	{
		string family = Unique("File");
		using InstalledFontCollection before = new();
		Assert.Throws<ArgumentException>(() => new FontFamily(family));

		string path = this.Write(family);
		FontFamily[] added = FontRegistry.AddFontFile(path);
		Assert.Equal(family, Assert.Single(added).Name);

		Assert.Equal(family, new FontFamily(family).Name);
		Assert.Equal(family, new FontFamily(family.ToUpperInvariant()).Name);
		using (Font font = new(family, 12))
		{
			Assert.Equal(family, font.Name);
			Assert.Equal(family, font.FontFamily.Name);
		}

		Assert.Contains(FontFamily.Families, f => f.Name == family);
		Assert.Contains(before.Families, f => f.Name == family);
		using (InstalledFontCollection after = new())
		{
			Assert.Contains(after.Families, f => f.Name == family);
		}

		Assert.Contains(FontRegistry.RegisteredFamilies, f => f.Name == family);

		// Registering the same file again adds no faces.
		int count = InstalledFonts.Index.Faces.Count;
		Assert.Equal(family, Assert.Single(FontRegistry.AddFontFile(path)).Name);
		Assert.Equal(count, InstalledFonts.Index.Faces.Count);
	}

	[Fact]
	public void MemoryFontIsVisibleAndDrawsLikeTheFileFont()
	{
		string family = Unique("Memory");
		byte[] data = TestFontFiles.LiberationSansAs(family);
		Assert.Equal(family, Assert.Single(FontRegistry.AddMemoryFont(data)).Name);
		data.AsSpan().Clear();
		using Font font = new(family, 16, GraphicsUnit.Pixel);
		Assert.Equal(family, font.Name);

		// The same glyphs as the same font registered from a file.
		string other = Unique("MemoryFile");
		FontRegistry.AddFontFile(this.Write(other));
		using Font fromFile = new(other, 16, GraphicsUnit.Pixel);
		using Bitmap a = Draw(font);
		using Bitmap b = Draw(fromFile);
		Assert.Equal(RoundedRectangleTests.Pixels(b), RoundedRectangleTests.Pixels(a));
	}

	[Fact]
	public void DirectoryFontsAreRegisteredAndBadFilesSkipped()
	{
		string sub = Path.Combine(this.directory, "sub");
		Directory.CreateDirectory(sub);
		string a = Unique("DirA"), b = Unique("DirB");
		this.Write(a);
		File.WriteAllBytes(Path.Combine(sub, "b.ttf"), TestFontFiles.LiberationSansAs(b));
		File.WriteAllBytes(Path.Combine(this.directory, "broken.ttf"), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]);
		File.WriteAllText(Path.Combine(this.directory, "readme.txt"), "not a font");

		FontFamily[] added = FontRegistry.AddFontDirectory(this.directory);
		Assert.Equal(new[] { a, b }.OrderBy(x => x), added.Select(f => f.Name).OrderBy(x => x));
		Assert.Equal(b, new FontFamily(b).Name);
	}

	[Fact]
	public void InvalidInputsThrow()
	{
		Assert.Throws<ArgumentNullException>(() => FontRegistry.AddFontFile(null!));
		Assert.Throws<FileNotFoundException>(() => FontRegistry.AddFontFile(Path.Combine(this.directory, "missing.ttf")));
		string junk = Path.Combine(this.directory, "junk.ttf");
		File.WriteAllBytes(junk, new byte[100]);
		Assert.Throws<ArgumentException>(() => FontRegistry.AddFontFile(junk));
		Assert.Throws<ArgumentException>(() => FontRegistry.AddMemoryFont(ReadOnlySpan<byte>.Empty));
		Assert.Throws<ArgumentException>(() => FontRegistry.AddMemoryFont(new byte[64]));
		Assert.Throws<DirectoryNotFoundException>(() => FontRegistry.AddFontDirectory(Path.Combine(this.directory, "none")));
		Assert.Throws<ArgumentException>(() => FontRegistry.AddAlias(" ", "Arial"));
		Assert.Throws<ArgumentException>(() => FontRegistry.AddAlias("A", "B", (FontAliasMode)7));
	}

	[Fact]
	public void RegisteredFamiliesJoinTheFallbackChain()
	{
		string family = Unique("Fallback");
		using Font arial = new("Arial", 12);
		LayoutFaceProbe probe = new(arial);
		Assert.DoesNotContain(probe.Chain(), name => name == family);
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		Assert.Equal(family, probe.Chain()[^1]);
	}

	[Fact]
	public void AliasWhenMissing()
	{
		string target = Unique("AliasTarget");
		string missing = Unique("Missing");
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(target));
		FontRegistry.AddAlias(missing, target);
		Assert.Equal(target, new FontFamily(missing).Name);
		using (Font font = new(missing, 10))
		{
			Assert.Equal(target, font.Name);
		}

		// An installed family keeps its own faces.
		string installed = Unique("Installed");
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(installed));
		FontRegistry.AddAlias(installed, target);
		Assert.Equal(installed, new FontFamily(installed).Name);

		// Applies in the fallback lists too.
		Assert.Equal(target, FontRegistry.ApplyAlias(missing));
		Assert.Equal(installed, FontRegistry.ApplyAlias(installed));

		Assert.True(FontRegistry.RemoveAlias(missing));
		Assert.False(FontRegistry.RemoveAlias(missing));
		Assert.Throws<ArgumentException>(() => new FontFamily(missing));
		FontRegistry.RemoveAlias(installed);
	}

	[Fact]
	public void ArialIsTheEmbeddedLiberationSansWhereItIsMissing()
	{
		// Where the system has Arial nothing changes; elsewhere the embedded Liberation Sans faces stand in for it, by
		// their own name, with real bold and italic faces.
		bool hasArial = InstalledFonts.Index.ContainsFamily("Arial");
		string expected = hasArial ? "Arial" : "Liberation Sans";
		Assert.Equal(expected, new FontFamily("Arial").Name);
		Assert.Equal(expected, FontRegistry.ApplyAlias("Arial"));
		foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
		{
			using Font font = new("Arial", 12, style);
			Assert.Equal(expected, font.Name);
			Assert.Equal(style, font.Style);
		}

		using Font unknown = new(Unique("NoSuchFamily"), 12);
		Assert.Equal(InstalledFonts.Index.ContainsFamily("Microsoft Sans Serif") ? new FontFamily("Microsoft Sans Serif").Name : expected, unknown.Name);
		if (!InstalledFonts.Index.ContainsFamily("Microsoft Sans Serif"))
		{
			Assert.Equal(expected, FontFamily.GenericSansSerif.Name);
		}

		if (!hasArial)
		{
			Assert.Contains(FontFamily.Families, f => f.Name == "Liberation Sans");
			Assert.Equal(2048, new FontFamily("Arial").GetEmHeight(FontStyle.Bold | FontStyle.Italic));
			Assert.Equal(1854, new FontFamily("Arial").GetCellAscent(FontStyle.Regular));
		}
	}

	[Fact]
	public void AliasAlways()
	{
		string original = Unique("Original");
		string substitute = Unique("Substitute");
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(original));
		FontRegistry.AddAlias(original, substitute, FontAliasMode.Always);

		// The substitute is not installed yet: the alias is ignored.
		Assert.Equal(original, new FontFamily(original).Name);
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(substitute));
		Assert.Equal(substitute, new FontFamily(original).Name);
		using (Font font = new(original, 10))
		{
			Assert.Equal(substitute, font.Name);
		}

		// Private collections are not aliased.
		using (PrivateFontCollection collection = new())
		{
			string path = this.Write(original);
			collection.AddFontFile(path);
			Assert.Equal(original, new FontFamily(original, collection).Name);
		}

		FontRegistry.RemoveAlias(original);
		Assert.Equal(original, new FontFamily(original).Name);
	}

	[Fact]
	public void RegistrationWhileSixteenThreadsDrawText()
	{
		using CancellationTokenSource stop = new();
		var errors = new List<Exception>();
		Thread[] threads = new Thread[16];
		for (int t = 0; t < threads.Length; t++)
		{
			int seed = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					using Bitmap bitmap = new(200, 40, PixelFormat.Format32bppArgb);
					using Graphics g = Graphics.FromImage(bitmap);
					using Font font = new(seed % 2 == 0 ? "Arial" : "DejaVu Sans", 12);
					while (!stop.IsCancellationRequested)
					{
						g.Clear(Color.White);
						g.DrawString("Hello Ελληνικά 日本語 ✓ " + seed, font, Brushes.Black, 2, 2);
						_ = g.MeasureString("Registration", font);
						_ = FontFamily.Families.Length;
					}
				}
				catch (Exception ex)
				{
					lock (errors)
					{
						errors.Add(ex);
					}
				}
			});
			threads[t].Start();
		}

		var names = new List<string>();
		for (int i = 0; i < 12; i++)
		{
			string family = Unique("Concurrent" + i);
			names.Add(family);
			if (i % 2 == 0)
			{
				FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
			}
			else
			{
				FontRegistry.AddFontFile(this.Write(family));
			}

			FontRegistry.AddAlias(family + " Alias", family);
			Thread.Sleep(10);
		}

		stop.Cancel();
		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Empty(errors);
		foreach (string family in names)
		{
			Assert.Equal(family, new FontFamily(family).Name);
			Assert.Equal(family, new FontFamily(family + " Alias").Name);
			Assert.Contains(FontFamily.Families, f => f.Name == family);
		}
	}

	[Fact]
	public void FallbackLoadsOnlyTheRegisteredFontsThatHaveTheCharacters()
	{
		// WinForms-NT on a machine with 566 fonts: every registered family is in every fallback chain, and building a
		// chain loaded every face of it (each font file read whole and kept), over 600 MB at the first text with a
		// character outside ASCII. A face is now loaded only when its cmap maps a character the text needs.
		string[] paths = Enumerable.Range(0, 20).Select(i => this.Write(Unique("Lazy" + i))).ToArray();
		foreach (string path in paths)
		{
			FontRegistry.AddFontFile(path);
		}

		using (Font font = new("Arial", 14))
		using (Bitmap bitmap = new(400, 40))
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			// Han, Hebrew and a private-use character: none of them is in the registered (Latin) faces.
			g.DrawString("abc \u4E16\u754C \u05E9\u05DC\u05D5\u05DD \uE000", font, Brushes.Black, 0, 0);
			g.MeasureString("\u4E16\u754C \uE000", font);
		}

		FontFaceInfo[] registered = InstalledFonts.Index.Faces.Where(f => f.Path is not null && paths.Contains(f.Path)).ToArray();
		Assert.Equal(paths.Length, registered.Length);
		Assert.All(registered, f => Assert.False(f.Handle.IsLoaded, $"{f.Path} was loaded"));

		// The coverage test reads the cmap alone and is exact for these faces.
		Assert.All(registered, f => Assert.True(f.MayHaveGlyph('A')));
		Assert.All(registered, f => Assert.False(f.MayHaveGlyph(0x4E16)));
		Assert.All(registered, f => Assert.False(f.Handle.IsLoaded));
	}

	[Fact]
	public void FamilyNamesDoNotLoadTheFontFiles()
	{
		// WinForms-NT with 566 fonts: FontFamily.Name (the name in the current UI language) loaded every font file whole
		// to read its name table, 560 MB for a font list. The names come from the index now.
		string[] paths = Enumerable.Range(0, 10).Select(i => this.Write(Unique("Names" + i))).ToArray();
		FontFamily[] families = paths.SelectMany(FontRegistry.AddFontFile).ToArray();
		CultureInfo saved = CultureInfo.CurrentUICulture;
		try
		{
			foreach (string culture in new[] { "en-US", "ja-JP", "de-DE" })
			{
				CultureInfo.CurrentUICulture = new CultureInfo(culture);
				foreach (FontFamily family in families)
				{
					Assert.StartsWith("SDM Test Names", family.Name);
					Assert.Equal(family.Name, family.GetName(0x0411));
					using Font font = new(family, 9);
					Assert.Contains(family.Name, font.ToString());
					Assert.Equal(family.Name, font.Name);
				}
			}

			using InstalledFontCollection installed = new();
			Assert.All(installed.Families, f => Assert.False(string.IsNullOrEmpty(f.Name)));
		}
		finally
		{
			CultureInfo.CurrentUICulture = saved;
		}

		FontFaceInfo[] registered = InstalledFonts.Index.Faces.Where(f => f.Path is not null && paths.Contains(f.Path)).ToArray();
		Assert.Equal(paths.Length, registered.Length);
		Assert.All(registered, f => Assert.False(f.Handle.IsLoaded, $"{f.Path} was loaded"));
	}

	[Fact]
	public void LazyFallbackChainStillFindsTheFirstFaceWithTheCharacter()
	{
		using Font font = new("Arial", 14);
		Engine.Text.Layout.LayoutFace primary = font.FontFamily.GetLayoutFace(FontStyle.Regular);
		var chain = Assert.IsType<Engine.Text.Layout.FallbackChain>(FontFallbackSource.Get(FontStyle.Regular).GetFallbackChain("\u4E16", primary));

		// The first candidate that may have U+4E16, loaded, has it; every candidate before it certainly does not.
		int first = Enumerable.Range(0, chain.CandidateCount).FirstOrDefault(k => chain.MayHave(k, 0x4E16) && chain.Load(k)?.GetGlyph(0x4E16) > 0, -1);
		if (first < 0)
		{
			return; // no installed font has Han characters
		}

		for (int k = 0; k < first; k++)
		{
			Assert.True(!chain.MayHave(k, 0x4E16) || chain.Load(k) is not { } face || face.GetGlyph(0x4E16) == 0);
		}

		// The list view is the distinct loadable faces, as before.
		Assert.Equal(chain.Count, chain.Distinct().Count());
		Assert.DoesNotContain(chain, f => f.Face == primary.Face);
	}

	private static string Unique(string kind) => "SDM Test " + kind + " " + Guid.NewGuid().ToString("N").Substring(0, 8);

	private static Bitmap Draw(Font font)
	{
		Bitmap bitmap = new(160, 30, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.DrawString("Registered 123", font, Brushes.Black, 2, 2);
		return bitmap;
	}

	private string Write(string family)
	{
		string path = Path.Combine(this.directory, family.Replace(' ', '_') + ".ttf");
		File.WriteAllBytes(path, TestFontFiles.LiberationSansAs(family));
		return path;
	}

	/// <summary>The fallback chain the layout uses for text in a font.</summary>
	private sealed class LayoutFaceProbe(Font font)
	{
		public string[] Chain()
		{
			Engine.Text.Layout.LayoutFace primary = font.FontFamily.GetLayoutFace(FontStyle.Regular);
			return FontFallbackSource.Get(FontStyle.Regular).GetFallbackChain("abc", primary).Select(f => f.Face.FamilyName).ToArray();
		}
	}

	[Fact]
	public void LongFamilyNamesAreCutToThirtyOneCharactersAndBothNamesResolve()
	{
		// GDI lists "Open Sans SemiCondensed SemiCon" (a LOGFONT face name has 31 characters); Wisej QA #3108.
		const string Full = "Registry Test SemiCondensed SemiCondensed ExtraBold";
		string cut = Full.Substring(0, 31);
		FontRegistry.AddFontFile(this.Write(Full));
		using var byFull = new FontFamily(Full);
		using var byCut = new FontFamily(cut);
		Assert.Equal(cut, byFull.Name);
		Assert.Equal(cut, byCut.Name);
		Assert.Contains(FontRegistry.RegisteredFamilies, f => f.Name == cut);
	}

	[Fact]
	public void FamilyNameFollowsTheUserInterfaceCultureAsInGdiPlus()
	{
		// Wisej QA #3106, point 1: System.Drawing.Common names a family in the language of CultureInfo.CurrentUICulture
		// when the font has a name in that language (Malgun Gothic is "맑은 고딕" under ko-KR). Lookups take either name.
		string suffix = Guid.NewGuid().ToString("N")[..8];
		string english = "SDM Localized " + suffix;
		string korean = "에스디엠 " + suffix;
		FontRegistry.AddMemoryFont(TestFontFiles.WithFamilyName(TestFontFiles.LiberationSansAs("x"), english, new Dictionary<int, string> { [0x0412] = korean }));

		CultureInfo savedUi = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
			using var family = new FontFamily(korean);
			using var font = new Font(english, 12F);
			Assert.Equal(english, family.Name);
			Assert.Equal(english, font.Name);

			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ko-KR");
			Assert.Equal(korean, family.Name);
			Assert.Equal(korean, font.Name);
			Assert.Equal(english, family.GetName(0x0409));
			Assert.Contains(new InstalledFontCollection().Families, f => f.Name == korean);
			Assert.Equal(family, new FontFamily(english));

			// Measuring does not depend on the name the culture gives the family.
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			using var byKorean = new Font(korean, 12F);
			SizeF ko = g.MeasureString("Hello World", byKorean);
			CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
			Assert.Equal(english, family.Name);
			Assert.Equal(ko, g.MeasureString("Hello World", font));
		}
		finally
		{
			CultureInfo.CurrentUICulture = savedUi;
		}
	}

	[Fact]
	public void AnUnknownFamilyFallsBackToMicrosoftSansSerifLikeGdiPlus()
	{
		// Wisej QA #3106, point 19: GDI+ creates Font("Unknown", ...) in Microsoft Sans Serif where it is installed; then
		// Arial, then the embedded Liberation Sans.
		static FontFaceInfo Face(string family) => FontInfoReader.ReadMemory(TestFontFiles.LiberationSansAs(family)).Single();

		var windows = new FontCollectionIndex();
		windows.Add([Face("Arial"), Face("Microsoft Sans Serif"), Face("Tahoma")]);
		Assert.Equal("Microsoft Sans Serif", FontFamily.ResolveDefault(windows));

		var arialOnly = new FontCollectionIndex();
		arialOnly.Add([Face("Arial"), Face("Tahoma")]);
		Assert.Equal("Arial", FontFamily.ResolveDefault(arialOnly));

		var none = new FontCollectionIndex();
		none.Add([Face("Tahoma")]);
		Assert.Null(FontFamily.ResolveDefault(none));
	}

	[Fact]
	public void VariableFontNamedInstancesAreFamiliesWithTheirOwnOutlines()
	{
		// Wisej QA #3106, point 2: GDI+ lists each named instance of a variable font as a family (Cascadia Mono Light,
		// Bahnschrift Condensed, Segoe UI Variable Display); a font created with such a name was Arial.
		string family = Unique("Var");
		FontRegistry.AddMemoryFont(System.Drawing.Engine.Tests.Text.OpenType.TestVariableFont.Build(family));
		string[] names = new InstalledFontCollection().Families.Select(f => f.Name).Where(n => n.StartsWith(family, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
		Assert.Equal([family, family + " Condensed", family + " Light", family + " SemiBold"], names);

		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		float Width(string name, FontStyle style)
		{
			using Font font = new(name, 1000F, style, GraphicsUnit.Pixel);
			Assert.Equal(name, font.Name);
			return g.MeasureString("A", font, PointF.Empty, StringFormat.GenericTypographic).Width;
		}

		// "A" advances 500 by default, 560 at wght 700 (the Bold instance: no simulated emboldening), 483 at 300.
		Assert.Equal(500F, Width(family, FontStyle.Regular), 0.5F);
		Assert.Equal(560F, Width(family, FontStyle.Bold), 0.5F);
		Assert.Equal(483F, Width(family + " Light", FontStyle.Regular), 0.5F);
		Assert.True(new FontFamily(family).IsStyleAvailable(FontStyle.Bold));
	}

	[Fact]
	public void GdiPlusMeasuresOnlySimpleTextWithTheAscentAndDescent()
	{
		// Wisej QA #3106, point 16: GDI+ (typographic MeasureString) gives one line of simple text the ascent + descent
		// (Arial 12 pt: 17.88), and the line spacing (18.40) to text with a fallback font, shaping, right-to-left text, a
		// line break, a tab or an invisible character; SDM gave every single line the ascent + descent.
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new("Liberation Sans", 16F, GraphicsUnit.Pixel);
		float Height(string text) => g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Height;
		float simple = 16F * (1854 + 434) / 2048F;
		float spacing = 16F * (1854 + 434 + 67) / 2048F;
		foreach (string text in new[] { "Hello World", "\u0395\u03BB\u03BB\u03B7\u03BD\u03B9\u03BA\u03AC", "Ti\u1EBFng Vi\u1EC7t" })
		{
			Assert.Equal(simple, Height(text), 2);
		}

		foreach (string text in new[] { "abc\n", "a\tb", "\u05E9\u05DC\u05D5\u05DD", "e\u0301", "a\u200Bb", "a\u3000b" })
		{
			Assert.Equal(spacing, Height(text), 2);
		}
	}

	[Fact]
	public void GdiPlusDoesNotBreakTheLineAtALoneCarriageReturn()
	{
		// Wisej QA #3106, point 17: GDI+ measures "line one\rline two" as one line as wide as its two halves; a carriage
		// return with a line feed breaks the line.
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new("Liberation Sans", 12F, GraphicsUnit.Pixel);
		SizeF Measure(string text) => g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
		SizeF lone = Measure("line one\rline two");
		Assert.Equal(Measure("line oneline two").Width, lone.Width, 2);
		Assert.Equal(Measure("x\ny").Height / 2F, lone.Height, 2);
		Assert.Equal(Measure("x\ny").Height, Measure("line one\r\nline two").Height, 2);
	}
}
