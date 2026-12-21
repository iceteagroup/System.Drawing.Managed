// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Text;
using System.Runtime.CompilerServices;

namespace System.Drawing.Markup.Tests;

/// <summary>Registers the font of the tests, which is not installed everywhere.</summary>
internal static class TestFonts
{
	[ModuleInitializer]
	internal static void Register()
	{
		foreach (string path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fonts"), "LiberationSans-*.ttf"))
		{
			FontRegistry.AddFontFile(path);
		}
	}
}
