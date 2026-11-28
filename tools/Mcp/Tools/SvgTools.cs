// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// SVG documents: their source and render options.
/// </summary>
[McpServerToolType]
public sealed class SvgTools : ToolBase
{
	/// <summary>Initializes a new instance of the <see cref="SvgTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public SvgTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Gets the source.</summary>
	[McpServerTool(Name = "get_svg_source", ReadOnly = true, Idempotent = true)]
	[Description("Returns the SVG markup of an SVG document, to edit it and pass it back to set_svg_source.")]
	public CallToolResult GetSource([Description("The document id.")] string doc) => this.Run(() =>
	{
		SvgDocumentDoc svg = this.Store.Get<SvgDocumentDoc>(doc, "get_svg_source");
		return new CallToolResult { Content = new List<ContentBlock> { new TextContentBlock { Text = svg.Source } } };
	});

	/// <summary>Sets the source.</summary>
	[McpServerTool(Name = "set_svg_source")]
	[Description("Replaces the SVG markup of an SVG document (parsed again; on a parse error the document keeps its old markup). Returns the warnings (unsupported features, missing references) and a preview.")]
	public CallToolResult SetSource(
		[Description("The document id.")] string doc,
		[Description("The new SVG markup.")] string source,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		SvgDocumentDoc svg = this.Store.Get<SvgDocumentDoc>(doc, "set_svg_source");
		svg.SetSource(source);
		return Described(svg, preview);
	});

	/// <summary>Sets the render options.</summary>
	[McpServerTool(Name = "set_svg_options")]
	[Description("Sets how an SVG document renders (preview, raster formats, drawing it into other documents): size, tint, currentColor, background, DPI, default font.")]
	public CallToolResult SetOptions(
		[Description("The document id.")] string doc,
		[Description("Render width in pixels (keeps the aspect ratio when height is not given).")] int? width = null,
		[Description("Render height in pixels.")] int? height = null,
		[Description("Paint every color with this color (keeping alpha), e.g. for monochrome icons; 'none' removes the tint.")] string? tint = null,
		[Description("The value of 'currentColor' (default black).")] string? currentColor = null,
		[Description("The background behind the drawing (default transparent).")] string? background = null,
		[Description("The DPI for absolute units (default 96).")] float? dpi = null,
		[Description("The font family for text without one (default Arial).")] string? defaultFont = null,
		[Description("The font size for text without one (default 16).")] float? defaultFontSize = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		SvgDocumentDoc svg = this.Store.Get<SvgDocumentDoc>(doc, "set_svg_options");
		if (width is not null || height is not null)
		{
			DocumentTools.SetRenderSize(svg, width, height, this.Options);
		}

		if (tint is not null)
		{
			svg.Options.TintColor = string.Equals(tint, "none", StringComparison.OrdinalIgnoreCase) ? Color.Empty : Parse.Color(tint);
		}

		if (currentColor is not null)
		{
			svg.Options.CurrentColor = Parse.Color(currentColor);
		}

		if (background is not null)
		{
			svg.Options.Background = Parse.Color(background);
		}

		if (dpi is float d)
		{
			svg.Options.Dpi = d;
		}

		if (defaultFont is not null)
		{
			svg.Options.DefaultFontFamily = defaultFont;
		}

		if (defaultFontSize is float size)
		{
			svg.Options.DefaultFontSize = size;
		}

		return Described(svg, preview);
	});
}
