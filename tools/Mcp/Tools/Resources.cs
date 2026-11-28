// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Text;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Read-only resources: the formats and the fonts.
/// </summary>
[McpServerResourceType]
public sealed class Resources
{
	/// <summary>The formats.</summary>
	/// <returns>JSON.</returns>
	[McpServerResource(UriTemplate = "sdm://formats", Name = "formats", MimeType = "application/json")]
	[Description("The image formats systemdrawing-nt loads and saves, with their options.")]
	public static string Formats() => JsonSerializer.Serialize(Codecs.Describe(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });

	/// <summary>The fonts.</summary>
	/// <returns>One family per line.</returns>
	[McpServerResource(UriTemplate = "sdm://fonts", Name = "fonts", MimeType = "text/plain")]
	[Description("The font families available to text.")]
	public static string Fonts()
	{
		using InstalledFontCollection installed = new();
		return string.Join("\n", installed.Families.Select(f => f.Name).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
	}
}

/// <summary>
/// Prompts for common jobs.
/// </summary>
[McpServerPromptType]
public sealed class Prompts
{
	/// <summary>An icon set from SVG.</summary>
	/// <returns>The prompt.</returns>
	[McpServerPrompt(Name = "icon_set")]
	[Description("Design an icon as SVG and export it as a multi-size .ico and PNGs.")]
	public static string IconSet(
		[Description("What the icon shows.")] string subject,
		[Description("The output file name without extension.")] string name = "icon")
		=> $"""
		Design an app icon showing: {subject}.
		1. Write the SVG markup yourself (viewBox="0 0 256 256", simple bold shapes that stay readable at 16 px) and call create_svg; look at the preview and fix it with set_svg_source until it looks right.
		2. Check a small size: duplicate it, resize the copy to 16x16 and preview it with maxSize 16; simplify the SVG if details vanish.
		3. save the SVG as {name}.ico with sizes [16, 24, 32, 48, 64, 128, 256], and as {name}.png (256x256, via resize) and {name}.svg.
		""";

	/// <summary>Annotating an image.</summary>
	/// <returns>The prompt.</returns>
	[McpServerPrompt(Name = "annotate")]
	[Description("Load an image and annotate it with arrows, boxes and labels.")]
	public static string Annotate(
		[Description("The image path.")] string path,
		[Description("What to point out.")] string what)
		=> $"""
		Load {path} with load and look at the preview. Point out: {what}.
		Use one draw call: rounded 'rectangle' outlines (stroke, strokeWidth 3) around each area, 'line' ops with a pen endCap 'arrow',
		and 'text' labels on a semi-transparent rounded background (measure_text first to size the background).
		Use get_pixels or a large preview to place things precisely. Save next to the original with an '-annotated' suffix.
		""";
}
