// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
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

	/// <summary>Compares two documents.</summary>
	[McpServerTool(Name = "compare", ReadOnly = true)]
	[Description("Compares two documents pixel by pixel (rendered at the size of the first): the largest and mean channel difference, the pixels that differ by more than 'threshold', and optionally a difference image as a new document.")]
	public CallToolResult Compare(
		[Description("The first document id (the reference).")] string a,
		[Description("The second document id.")] string b,
		[Description("A pixel differs when a channel differs by more than this (0-255, default 0).")] int threshold = 0,
		[Description("Create a document with the difference image (differing pixels in red over a faded copy of the first) (default false).")] bool diff = false) => this.Run(() =>
	{
		Document da = this.Store.Get(a);
		Document db = this.Store.Get(b);
		int w = da.Width, h = da.Height;
		using Bitmap ba = da.Render(w, h);
		using Bitmap bb = db.Render(w, h);
		int[] pa = Raster.ReadArgb(ba);
		int[] pb = Raster.ReadArgb(bb);
		long sum = 0;
		int maxDiff = 0, differing = 0;
		int[]? heat = diff ? new int[pa.Length] : null;
		for (int i = 0; i < pa.Length; i++)
		{
			int x = pa[i], y = pb[i];
			int d = 0;
			for (int s = 0; s < 32; s += 8)
			{
				int cd = Math.Abs(((x >> s) & 0xFF) - ((y >> s) & 0xFF));
				sum += cd;
				d = Math.Max(d, cd);
			}

			maxDiff = Math.Max(maxDiff, d);
			if (d > threshold)
			{
				differing++;
			}

			if (heat is not null)
			{
				int gray = (((x >> 16) & 0xFF) + ((x >> 8) & 0xFF) + (x & 0xFF)) / 3;
				int faded = 192 + (gray / 4);
				heat[i] = d > threshold
					? unchecked((int)0xFF000000) | (255 << 16) | ((255 - Math.Min(255, d * 4)) << 8) | (255 - Math.Min(255, d * 4))
					: unchecked((int)0xFF000000) | (faded << 16) | (faded << 8) | faded;
			}
		}

		Dictionary<string, object?> result = new()
		{
			["a"] = da.Id,
			["b"] = db.Id,
			["size"] = new[] { w, h },
			["sameSize"] = da.Width == db.Width && da.Height == db.Height,
			["identical"] = maxDiff == 0,
			["maxChannelDifference"] = maxDiff,
			["meanChannelDifference"] = pa.Length == 0 ? 0 : Math.Round((double)sum / (4.0 * pa.Length), 4),
			["differingPixels"] = differing,
			["differingPercent"] = pa.Length == 0 ? 0 : Math.Round(100.0 * differing / pa.Length, 4),
		};
		if (heat is not null)
		{
			Bitmap image = new(w, h, PixelFormat.Format32bppArgb);
			BitmapData data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			for (int y = 0; y < h; y++)
			{
				System.Runtime.InteropServices.Marshal.Copy(heat, y * w, data.Scan0 + (y * data.Stride), w);
			}

			image.UnlockBits(data);
			RasterDocument diffDoc = this.Store.Add(new RasterDocument(new List<RasterFrame> { new(image) }, "png"));
			result["diff"] = diffDoc.Id;
			return Ok(result, Preview(diffDoc));
		}

		return Ok(result);
	});
}
