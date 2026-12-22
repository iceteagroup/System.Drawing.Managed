// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Runtime.InteropServices;

namespace System.Drawing.Markup;

/// <summary>The fonts Chromium shows the generic families of CSS with.</summary>
internal static class BrowserFonts
{
	private static readonly Lazy<IReadOnlyList<string>> LazyMonospace = new(FindMonospace);

	/// <summary>Gets the families of <c>monospace</c>, the first one that is installed being the one used.</summary>
	public static IReadOnlyList<string> Monospace => LazyMonospace.Value;

	private static IReadOnlyList<string> FindMonospace()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return ["Consolas"];
		}

		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			return ["Menlo"];
		}

		return RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
			? FontDirectories.GetPreferredFamilies(Environment.GetEnvironmentVariable("FONTCONFIG_FILE") ?? "/etc/fonts/fonts.conf", "monospace")
			: [];
	}
}
