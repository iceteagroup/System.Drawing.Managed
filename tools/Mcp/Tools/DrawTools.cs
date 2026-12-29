// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Drawing on documents.
/// </summary>
[McpServerToolType]
public sealed partial class DrawTools : ToolBase
{
	/// <summary>Initializes a new instance of the <see cref="DrawTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public DrawTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Draws operations on a document.</summary>
	[McpServerTool(Name = "draw")]
	[Description("""
		Draws a list of operations, in order, on a raster document (its active frame) or a metafile document (recorded as vectors).
		The call is atomic: if an operation fails, nothing is drawn and the error names it.
		Each op has 'op' and its fields; examples:
		{"op":"rectangle","rect":[10,10,200,100],"radius":12,"fill":"#3366cc","stroke":"black","strokeWidth":2}
		{"op":"ellipse","rect":[50,50,80,80],"brush":{"type":"radial","rect":[50,50,80,80],"colors":["white","navy"]}}
		{"op":"line","points":[0,0,100,50,200,0],"pen":{"color":"red","width":3,"dash":"dash","endCap":"arrow"}}
		{"op":"path","d":"M10 80 C40 10 65 10 95 80 S150 150 180 80","stroke":"green","strokeWidth":4}
		{"op":"text","text":"Hello","rect":[0,0,300,60],"font":"Arial","fontSize":32,"bold":true,"align":"center","vAlign":"middle","fill":"white"}
		{"op":"image","source":"d2","rect":[0,0,64,64],"opacity":0.8}
		{"op":"barcode","text":"https://example.com","rect":[10,10,200,200]}  {"op":"barcode","format":"Ean13","text":"9501101530003","rect":[0,0,240,140]}
		{"op":"transform","rotate":30,"origin":[100,100]}  {"op":"clip","d":"M0 0 H100 V100 Z"}  {"op":"settings","antialias":false}
		SVG documents cannot be drawn on: change their source (set_svg_source), or draw them into a bitmap or metafile with an 'image' op.
		""")]
	public CallToolResult Draw(
		[Description("The document id (raster or metafile).")] string doc,
		[Description("The operations, drawn in order.")] DrawOp[] ops,
		[Description("Attach a preview image of the result (default true).")] bool preview = true,
		[Description("The largest width/height of the preview (default 512).")] int previewSize = 512) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		if (ops is null || ops.Length == 0)
		{
			throw new ToolException("'ops' is empty.");
		}

		if (ops.Length > this.Options.MaxOperations)
		{
			throw new ToolException($"{ops.Length} operations is more than the limit of {this.Options.MaxOperations} per call: split them.");
		}

		Dictionary<string, object?> extra = new() { ["drawn"] = ops.Length };
		switch (d)
		{
			case RasterDocument raster:
				this.DrawRaster(raster, ops, extra);
				break;
			case MetafileDocument metafile:
				this.DrawMetafile(metafile, ops);
				break;
			case SvgDocumentDoc:
				throw new ToolException($"'{doc}' is an SVG document: change its markup with get_svg_source/set_svg_source, or draw it into a raster or metafile document with {{\"op\":\"image\",\"source\":\"{doc}\"}}, or rasterize it first.");
		}

		Dictionary<string, object?> info = d.Describe();
		foreach (KeyValuePair<string, object?> kv in extra)
		{
			info[kv.Key] = kv.Value;
		}

		return Ok(info, preview ? Preview(d, previewSize) : null);
	});

	private Dictionary<string, Image> Snapshots(IEnumerable<DrawOp> ops)
	{
		Dictionary<string, Image> images = new();
		try
		{
			foreach (DrawOp op in ops)
			{
				foreach ((string id, int? frame, bool raster) in Painter.Requirements(op))
				{
					string key = Painter.ImageKey(id, frame, raster);
					if (!images.ContainsKey(key))
					{
						images[key] = this.Store.Get(id).Snapshot(frame, raster);
					}
				}
			}
		}
		catch
		{
			foreach (Image image in images.Values)
			{
				image.Dispose();
			}

			throw;
		}

		return images;
	}

	private void DrawRaster(RasterDocument raster, DrawOp[] ops, Dictionary<string, object?> extra)
	{
		Dictionary<string, Image> images = this.Snapshots(ops);
		Bitmap? backup = null;
		try
		{
			// atomic: keep a copy of the frame and the state to restore when an operation fails.
			backup = (Bitmap)raster.Current.Clone();
			using Graphics g = raster.OpenGraphics(out PixelFormat? converted);
			if (converted is PixelFormat from)
			{
				extra["convertedFrom"] = from.ToString();
			}

			Painter painter = new(g, null) { Images = images };
			try
			{
				for (int i = 0; i < ops.Length; i++)
				{
					painter.Run(ops[i], i);
				}
			}
			catch
			{
				g.Dispose();
				raster.Replace(raster.Active, backup);
				backup = null;
				throw;
			}

			raster.State.Capture(g);
		}
		finally
		{
			backup?.Dispose();
			foreach (Image image in images.Values)
			{
				image.Dispose();
			}
		}
	}

	private void DrawMetafile(MetafileDocument metafile, DrawOp[] ops)
	{
		if (metafile.Ops.Count + ops.Length > this.Options.MaxRecordedOperations)
		{
			throw new ToolException($"A metafile document keeps at most {this.Options.MaxRecordedOperations} operations.");
		}

		Dictionary<string, Image> images = this.Snapshots(ops);
		List<RecordedOp> recorded = ops.Select(op => new RecordedOp(op, Painter.Requirements(op)
			.Select(r => Painter.ImageKey(r.Id, r.Frame, r.Raster))
			.Distinct()
			.ToDictionary(k => k, k => images[k]))).ToList();
		int first = metafile.Ops.Count;
		metafile.Ops.AddRange(recorded);
		try
		{
			// replay everything once on a small surface: operations fail now, not when the file is saved.
			Size size = Raster.Fit(metafile.Width, metafile.Height, 64);
			using Bitmap check = metafile.Render(size.Width, size.Height);
		}
		catch (ToolException e)
		{
			metafile.Ops.RemoveRange(first, recorded.Count);
			foreach (Image image in images.Values)
			{
				image.Dispose();
			}

			// replay indexes count every recorded operation: report the index in this call.
			throw new ToolException(RebaseIndex(e.Message, first));
		}
		catch
		{
			metafile.Ops.RemoveRange(first, recorded.Count);
			foreach (Image image in images.Values)
			{
				image.Dispose();
			}

			throw;
		}

		// the recorded operations share the snapshots; each RecordedOp disposes its own, so give every op its own copy
		// of a shared image.
		HashSet<Image> seen = new(ReferenceEqualityComparer.Instance);
		foreach (RecordedOp op in recorded)
		{
			foreach (string key in op.Images.Keys.ToList())
			{
				if (!seen.Add(op.Images[key]))
				{
					op.Images[key] = (Image)op.Images[key].Clone();
				}
			}
		}
	}

	private static string RebaseIndex(string message, int first)
	{
		if (message.StartsWith("ops[", StringComparison.Ordinal))
		{
			int close = message.IndexOf(']');
			if (close > 4 && int.TryParse(message.AsSpan(4, close - 4), out int index))
			{
				return index >= first
					? $"ops[{index - first}]{message.Substring(close + 1)}"
					: $"a previously recorded operation ({index}){message.Substring(close + 1)}";
			}
		}

		return message;
	}
}
