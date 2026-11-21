// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// The fonts Windows loads from outside its Fonts folders (Wisej QA #3108: Cascadia Mono from the Windows Terminal
/// package, whose manifest shares its fonts with the system).
/// </summary>
public class WindowsFontSourcesTests
{
	// The shape of the Windows Terminal manifest (Microsoft.WindowsTerminal 1.23).
	private const string Manifest = """
		<?xml version="1.0" encoding="utf-8"?>
		<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
		         xmlns:uap4="http://schemas.microsoft.com/appx/manifest/uap/windows10/4" IgnorableNamespaces="uap4">
		  <Identity Name="Microsoft.WindowsTerminal" Publisher="CN=Test" Version="1.23.20211.0" />
		  <Applications>
		    <Application Id="App" Executable="WindowsTerminal.exe">
		      <Extensions>
		        <uap4:Extension Category="windows.sharedFonts">
		          <uap4:SharedFonts>
		            <uap4:Font File="CascadiaCode.ttf" />
		            <uap4:Font File="CascadiaCodeItalic.ttf" />
		            <uap4:Font File="CascadiaMono.ttf" />
		            <uap4:Font File="fonts\CascadiaMonoItalic.ttf" />
		          </uap4:SharedFonts>
		        </uap4:Extension>
		      </Extensions>
		    </Application>
		  </Applications>
		  <!-- A Font element outside SharedFonts is not a shared font. -->
		  <Font File="Other.ttf" />
		</Package>
		""";

	[Fact]
	public void SharedFontsOfAPackageManifest()
	{
		Assert.Equal(
			["CascadiaCode.ttf", "CascadiaCodeItalic.ttf", "CascadiaMono.ttf", @"fonts\CascadiaMonoItalic.ttf"],
			WindowsFontSources.ParseSharedFonts(Manifest));
		Assert.Empty(WindowsFontSources.ParseSharedFonts("<Package><Applications /></Package>"));
		Assert.Empty(WindowsFontSources.ParseSharedFonts("<Package><SharedFonts><Font File='a.ttf'"));
	}

	[Fact]
	public void TheSourcesNeverThrow()
	{
		// On Windows: the registry and the packages of the machine; elsewhere: nothing.
		IReadOnlyList<string> files = WindowsFontSources.GetFontFiles();
		Assert.All(files, f => Assert.True(Path.IsPathRooted(f) && File.Exists(f)));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Empty(files);
		}
	}

	[Fact]
	public void ExtraFilesAreIndexedOnceByFileName()
	{
		string root = Path.Combine(Path.GetTempPath(), "sdm-fontsources-" + Guid.NewGuid().ToString("N"));
		string fonts = Path.Combine(root, "Fonts"), package = Path.Combine(root, "Package");
		Directory.CreateDirectory(fonts);
		Directory.CreateDirectory(package);
		try
		{
			File.WriteAllBytes(Path.Combine(fonts, "Code.ttf"), new TestFontBuilder { FamilyName = "Fonts Code" }.Build());

			// The same file name in the package (the font installed twice) and one only the package has.
			File.WriteAllBytes(Path.Combine(package, "Code.ttf"), new TestFontBuilder { FamilyName = "Package Code" }.Build());
			File.WriteAllBytes(Path.Combine(package, "Mono.ttf"), new TestFontBuilder { FamilyName = "Package Mono" }.Build());
			FontCollectionIndex index = SystemFonts.Build([fonts], [Path.Combine(package, "Code.ttf"), Path.Combine(package, "Mono.ttf")]);
			Assert.Equal(["Fonts Code", "Package Mono"], index.FamilyNames);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}
}
