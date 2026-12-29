// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Comparison;
using System.Drawing.Imaging;
using System.Drawing.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Fonts, text measuring, metafile records and image comparison.
/// </summary>
[McpServerToolType]
public sealed class InspectTools : ToolBase
{
	/// <summary>Initializes a new instance of the <see cref="InspectTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public InspectTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Lists the fonts.</summary>
	[McpServerTool(Name = "list_fonts", ReadOnly = true, Idempotent = true)]
	[Description("Lists the font families available to text ops (installed and added with add_font), and the families the generic names resolve to.")]
	public CallToolResult ListFonts([Description("Only families whose name contains this text (case-insensitive).")] string? filter = null) => this.Run(() =>
	{
		using InstalledFontCollection installed = new();
		string[] names = installed.Families.Select(f => f.Name)
			.Where(n => filter is null || n.Contains(filter, StringComparison.OrdinalIgnoreCase))
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
			.ToArray();
		return Ok(new
		{
			count = names.Length,
			families = names,
			generic = new
			{
				sansSerif = FontFamily.GenericSansSerif.Name,
				serif = FontFamily.GenericSerif.Name,
				monospace = FontFamily.GenericMonospace.Name,
				arial = new FontFamily("Arial").Name,
			},
		});
	});

	/// <summary>Adds a font file.</summary>
	[McpServerTool(Name = "add_font")]
	[Description("Adds a font file (TTF, OTF, TTC, WOFF, WOFF2) or every font in a folder, for text ops and SVG text (SVG documents read fonts at their first text: add fonts before loading SVGs that use them).")]
	public CallToolResult AddFont([Description("The font file or folder path.")] string path) => this.Run(() =>
	{
		string full = this.Options.ResolvePath(path, write: false);
		FontFamily[] families = Directory.Exists(full) ? FontRegistry.AddFontDirectory(full)
			: File.Exists(full) ? FontRegistry.AddFontFile(full)
			: throw new ToolException($"'{full}' does not exist.");
		return Ok(new { added = families.Select(f => f.Name).Distinct().ToArray() });
	});

	/// <summary>Measures text.</summary>
	[McpServerTool(Name = "measure_text", ReadOnly = true, Idempotent = true)]
	[Description("Measures text as a 'text' op would draw it: the size of the laid-out text, the lines and the characters that fit. Use it to size boxes and to fit text before drawing.")]
	public CallToolResult MeasureText(
		[Description("The text.")] string text,
		[Description("The font family (default 'Arial').")] string? font = null,
		[Description("The font size (default 16).")] float? fontSize = null,
		[Description("'pixel' (default) or 'point'.")] string? fontUnit = null,
		[Description("Bold.")] bool? bold = null,
		[Description("Italic.")] bool? italic = null,
		[Description("The width of the layout box (default: unlimited, one line per '\\n').")] float? width = null,
		[Description("The height of the layout box (default: unlimited).")] float? height = null,
		[Description("Wrap lines at the width (default true).")] bool? wrap = null,
		[Description("Typographic layout (default false).")] bool? typographic = null) => this.Run(() =>
	{
		DrawOp op = new() { Op = "text", Text = text, Font = font, FontSize = fontSize, FontUnit = fontUnit, Bold = bold, Italic = italic, Wrap = wrap, Typographic = typographic };
		using Font f = Painter.CreateFont(op);
		using StringFormat format = Painter.CreateFormat(op);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		SizeF area = new(width ?? 1e6f, height ?? 1e6f);
		SizeF size = g.MeasureString(text, f, area, format, out int chars, out int lines);
		return Ok(new
		{
			width = size.Width,
			height = size.Height,
			lines,
			charactersFitted = chars,
			allFit = chars >= text.Length,
			font = f.Name,
			lineHeight = f.GetHeight(g),
			ascent = f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style),
			descent = f.Size * f.FontFamily.GetCellDescent(f.Style) / f.FontFamily.GetEmHeight(f.Style),
		});
	});

	/// <summary>Lists metafile records.</summary>
	[McpServerTool(Name = "metafile_records", ReadOnly = true, Idempotent = true)]
	[Description("Lists the records of a metafile document as saved (EMF, EMF+ and WMF record types with their sizes), with a count per type.")]
	public CallToolResult MetafileRecords(
		[Description("The document id.")] string doc,
		[Description("The most records to list in order (default 200; the counts cover all).")] int max = 200) => this.Run(() =>
	{
		MetafileDocument m = this.Store.Get<MetafileDocument>(doc, "metafile_records");
		byte[] bytes = m.Unchanged ? m.BaseBytes! : m.RecordEmf(m.Type);
		using Metafile metafile = new(new MemoryStream(bytes));
		MetafileHeader header = metafile.GetMetafileHeader();
		List<object> records = new();
		Dictionary<string, int> counts = new();
		int total = 0;
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.EnumerateMetafile(metafile, PointF.Empty, (type, flags, size, data, callback) =>
		{
			string name = type.ToString();
			counts[name] = counts.TryGetValue(name, out int c) ? c + 1 : 1;
			if (total++ < max)
			{
				records.Add(new { type = name, flags, size });
			}

			return true;
		});
		return Ok(new
		{
			doc = m.Id,
			metafileType = header.Type.ToString(),
			bytes = bytes.Length,
			bounds = new[] { header.Bounds.X, header.Bounds.Y, header.Bounds.Width, header.Bounds.Height },
			dpi = new[] { header.DpiX, header.DpiY },
			total,
			counts,
			records,
		});
	});

	/// <summary>Finds a picture in a document.</summary>
	[McpServerTool(Name = "find_image", ReadOnly = true)]
	[Description("Finds where a document shows a small picture, for example an icon or a button in a screenshot: the places, the most similar first. The picture must have the size that it has in the document; its transparent pixels match any background.")]
	public CallToolResult FindImage(
		[Description("The document id to search.")] string doc,
		[Description("The document id of the picture to find (e.g. a duplicate of a screenshot, cropped).")] string picture,
		[Description("How similar a place must be: over 0, up to 1 for exact copies (default 0.9; about 0.8 for text at another part of a pixel).")] double minSimilarity = 0.9,
		[Description("The most places to return (default 25).")] int max = 25) => this.Run(() =>
	{
		Document image = this.Store.Get(doc);
		Document small = this.Store.Get(picture);
		ImageSearchOptions options = new()
		{
			MinSimilarity = minSimilarity is > 0 and <= 1 ? minSimilarity : throw new ToolException("'minSimilarity' is a number over 0 and up to 1."),
			MaxMatches = max >= 1 ? max : throw new ToolException("'max' is at least 1."),
		};
		using Bitmap a = image.Render(image.Width, image.Height);
		using Bitmap b = small.Render(small.Width, small.Height);
		IReadOnlyList<ImageMatch> matches = ImageComparer.Find(a, b, options);
		return Ok(new
		{
			doc = image.Id,
			picture = small.Id,
			count = matches.Count,
			matches = matches.Select(m => new
			{
				x = m.Bounds.X,
				y = m.Bounds.Y,
				width = m.Bounds.Width,
				height = m.Bounds.Height,
				similarity = Math.Round(m.Similarity, 4),
			}).ToArray(),
		});
	});

	/// <summary>Compares two documents.</summary>
	[McpServerTool(Name = "compare", ReadOnly = true)]
	[Description("Tells what changed between two documents, for example two screenshots (rendered at the size of the first): the number of pixels that differ, the changed regions with their positions (largest first), the largest and mean channel difference, the structural similarity (1: they look the same), and optionally a difference image as a new document.")]
	public CallToolResult Compare(
		[Description("The first document id (the reference).")] string a,
		[Description("The second document id.")] string b,
		[Description("A pixel differs when a channel differs by more than this (0-255, default 0).")] int threshold = 0,
		[Description("Create a document with the difference image (differing pixels in red over a faded copy of the first, a blue frame around each region) (default false).")] bool diff = false,
		[Description("Text and shapes that moved by up to this many pixels (0-4, default 0) are harmless and not counted. For screenshots of different machines use 1 with threshold 24.")] int edgeTolerance = 0,
		[Description("Areas not to compare, each [x, y, width, height], e.g. a clock.")] int[][]? ignore = null) => this.Run(() =>
	{
		const int ListedRegions = 25;
		Document da = this.Store.Get(a);
		Document db = this.Store.Get(b);
		int w = da.Width, h = da.Height;
		ImageComparerOptions options = new()
		{
			Tolerance = threshold is >= 0 and <= 255 ? threshold : throw new ToolException("'threshold' is a number from 0 to 255."),
			EdgeTolerance = edgeTolerance is >= 0 and <= 4 ? edgeTolerance : throw new ToolException("'edgeTolerance' is a number from 0 to 4."),
		};
		foreach (int[] area in ignore ?? Array.Empty<int[]>())
		{
			options.IgnoredAreas.Add(area is { Length: 4 } ? new Rectangle(area[0], area[1], area[2], area[3]) : throw new ToolException("Each area of 'ignore' is [x, y, width, height]."));
		}

		using Bitmap ba = da.Render(w, h);
		using Bitmap bb = db.Render(w, h);
		ImageComparisonResult comparison = ImageComparer.Compare(ba, bb, options);
		Dictionary<string, object?> result = new()
		{
			["a"] = da.Id,
			["b"] = db.Id,
			["size"] = new[] { w, h },
			["sameSize"] = da.Width == db.Width && da.Height == db.Height,
			["identical"] = comparison.MaxDifference == 0,
			["maxChannelDifference"] = comparison.MaxDifference,
			["meanChannelDifference"] = Math.Round(comparison.MeanDifference, 4),
			["differingPixels"] = comparison.DifferentPixels,
			["differingPercent"] = Math.Round(100 * comparison.DifferentFraction, 4),
			["harmlessPixels"] = comparison.HarmlessPixels,
			["structuralSimilarity"] = Math.Round(ImageComparer.GetStructuralSimilarity(ba, bb), 6),
			["regionCount"] = comparison.Regions.Count,
			["regions"] = comparison.Regions.Take(ListedRegions).Select(r => new
			{
				x = r.Bounds.X,
				y = r.Bounds.Y,
				width = r.Bounds.Width,
				height = r.Bounds.Height,
				pixels = r.DifferentPixels,
				maxDifference = r.MaxDifference,
			}).ToArray(),
		};
		if (diff)
		{
			RasterDocument diffDoc = this.Store.Add(new RasterDocument(new List<RasterFrame> { new(comparison.CreateDifferenceImage(ba)) }, "png"));
			result["diff"] = diffDoc.Id;
			return Ok(result, Preview(diffDoc));
		}

		return Ok(result);
	});
}
