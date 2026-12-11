// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Concurrency;

/// <summary>
/// The font families the tests use for one purpose on each operating system: the same role is played by a font that is
/// installed there (the Linux test machines have the DejaVu, Liberation and FreeFont families; Windows has Arial, Segoe UI,
/// Nirmala UI and the other families of its fonts folder, and none of those). <c>new FontFamily(name)</c> throws for a
/// family that is not installed (only <c>new Font(name, size)</c> falls back to the default family, as GDI+ does), so a
/// test that needs a family of its own asks for one of these. Shared by the test projects and the stress runner.
/// </summary>
public static class TestFamilies
{
	/// <summary>Gets the sans-serif family with the metrics of Arial: Liberation Sans on Linux, Arial on Windows.</summary>
	public static string Sans => OperatingSystem.IsWindows() ? "Arial" : "Liberation Sans";

	/// <summary>
	/// Gets a sans-serif family that covers Latin, Greek, Cyrillic, Hebrew and Arabic with a bold face and an italic face:
	/// DejaVu Sans on Linux, Segoe UI on Windows.
	/// </summary>
	public static string WideSans => OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans";

	/// <summary>Gets a serif family with the metrics of Times New Roman: Liberation Serif on Linux, Times New Roman on Windows.</summary>
	public static string Serif => OperatingSystem.IsWindows() ? "Times New Roman" : "Liberation Serif";

	/// <summary>Gets a monospaced family: DejaVu Sans Mono on Linux, Consolas on Windows.</summary>
	public static string Mono => OperatingSystem.IsWindows() ? "Consolas" : "DejaVu Sans Mono";

	/// <summary>Gets a family that covers the Indic scripts (Devanagari, Bengali, Tamil, Malayalam, Kannada...): FreeSerif on Linux, Nirmala UI on Windows.</summary>
	public static string Indic => OperatingSystem.IsWindows() ? "Nirmala UI" : "FreeSerif";

	/// <summary>Gets the path of a TrueType font file with the glyf outlines of a wide sans family (DejaVuSans.ttf on Linux, arial.ttf on Windows); it may not exist.</summary>
	public static string WideSansFile => OperatingSystem.IsWindows()
		? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf")
		: "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
}
