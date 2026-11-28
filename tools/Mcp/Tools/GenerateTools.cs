// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Generated drawing: templates of operations with expressions and loops, drawn once or as the frames of an animation.
/// </summary>
public sealed partial class DrawTools
{
	private const string TemplateHelp = """
		Template syntax (also see the draw tool for the ops):
		- A value written "=expr" is computed: {"op":"ellipse","rect":["=cx-r","=cy-r","=2*r","=2*r"],...}. Inside other strings,
		  {{expr}} is replaced by its value: "text":"Frame {{frame+1}}", "fill":"hsl({{360*t}}, 80%, 55%)".
		- Control ops: {"op":"let","vars":{"cx":160,"r":"=40+10*sin(tau*t)","vals":[3,5,2]}} defines variables (numbers or arrays)
		  for the following ops; {"op":"repeat","count":12,"var":"i","ops":[...]} draws ops count times with i = 0..count-1 (and
		  'in' = count); {"op":"if","cond":"=i%2==0","ops":[...],"else":[...]}.
		- Variables: t (0 at the first frame, approaching 1 at the last, so t=1 would equal the first frame: loops are seamless),
		  frame, frames, w, h (document size), pi, tau, e, plus 'vars' and 'data' (number arrays: data.sales -> sales[i], len(sales)).
		- Operators: + - * / % ^, < <= > >= == != (1 or 0), && || !, c ? a : b.
		""";

	/// <summary>Draws a template once, or as the frames of an animation.</summary>
	[McpServerTool(Name = "generate")]
	[Description($$$"""
		Draws a template of draw ops with expressions, loops and variables: many shapes from one description (patterns,
		particles, charts from data, generative art), or, with frames > 1, the frames of an animation (save as gif) or of a
		multi-page TIFF. Each frame starts from a copy of the document's active frame (draw a static background first) or
		from a blank frame, and gets its own t. Raster documents take frames; metafile documents record the expanded ops
		(one frame) as vectors. Returns a preview (a contact sheet of the frames).
		{{{TemplateHelp}}}
		Functions: {{{Expr.Functions}}}.
		Example, a 24-frame loading spinner on a 120x120 bitmap (frames=24, base='blank', background='white'):
		[{"op":"repeat","count":12,"ops":[{"op":"let","vars":{"a":"=tau*i/12"}},
		 {"op":"line","points":["=60+22*cos(a)","=60+22*sin(a)","=60+44*cos(a)","=60+44*sin(a)"],
		  "pen":{"color":"hsl(210, 80%, {{30+60*mod(i/12-t,1)}}%)","width":8,"startCap":"round","endCap":"round"}}]}]
		""")]
	public CallToolResult Generate(
		[Description("The document id (raster, or metafile for one frame).")] string doc,
		[Description("The template ops (draw ops plus let/repeat/if, with \"=expr\" values and {{expr}} in strings).")] JsonElement ops,
		[Description("The number of frames (default 1: draw once on the active frame). More than 1 replaces the document's frames with the generated ones.")] int frames = 1,
		[Description("Each frame starts from 'current' (a copy of the active frame, default) or 'blank'.")] string @base = "current",
		[Description("The color of a 'blank' base (default 'transparent').")] string? background = null,
		[Description("The delay of each generated frame in milliseconds (default 100).")] int delayMs = 100,
		[Description("Variables: {\"name\": number or \"=expression\"}, evaluated in order.")] JsonElement? vars = null,
		[Description("Number arrays: {\"sales\": [3, 5, 2]} -> sales[i], len(sales), maxof(sales).")] JsonElement? data = null,
		[Description("Attach a preview (default true).")] bool preview = true) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		if (frames < 1 || frames > 1000)
		{
			throw new ToolException("'frames' must be 1 to 1000.");
		}

		Scope root = this.RootScope(d.Width, d.Height, frames, vars, data);
		if (frames == 1)
		{
			root.Set("t", 0);
			root.Set("frame", 0);
			List<DrawOp> expanded = new();
			Template.Expand(ops, root, expanded, this.Options.MaxOperations);
			if (expanded.Count == 0)
			{
				throw new ToolException("The template draws nothing.");
			}

			return this.Draw(doc, expanded.ToArray(), preview);
		}

		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "generate with frames > 1");
		bool blank = string.Equals(@base, "blank", StringComparison.OrdinalIgnoreCase);
		if (!blank && !string.Equals(@base, "current", StringComparison.OrdinalIgnoreCase))
		{
			throw new ToolException("'base' must be 'current' or 'blank'.");
		}

		Color fill = background is null ? Color.Transparent : Parse.Color(background);
		Bitmap source = raster.Current;
		using Bitmap baseFrame = blank ? new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb) : Raster.ToArgb(source);
		baseFrame.SetResolution(source.HorizontalResolution, source.VerticalResolution);
		if (blank)
		{
			using Graphics g = Graphics.FromImage(baseFrame);
			g.Clear(fill);
		}

		int total = 0;
		int budget = this.Options.MaxOperations * 20;
		List<RasterFrame> result = new();
		Dictionary<string, Image> images = new();
		try
		{
			for (int f = 0; f < frames; f++)
			{
				Scope scope = new(root);
				scope.Set("t", (double)f / frames);
				scope.Set("frame", f);
				List<DrawOp> expanded = new();
				try
				{
					Template.Expand(ops, scope, expanded, Math.Max(1, budget - total));
				}
				catch (ToolException e)
				{
					throw new ToolException($"frame {f}: {e.Message}");
				}

				total += expanded.Count;
				foreach (DrawOp op in expanded)
				{
					foreach ((string id, int? frame, bool rasterOnly) in Painter.Requirements(op))
					{
						string key = Painter.ImageKey(id, frame, rasterOnly);
						if (!images.ContainsKey(key))
						{
							images[key] = this.Store.Get(id).Snapshot(frame, rasterOnly);
						}
					}
				}

				Bitmap bitmap = (Bitmap)baseFrame.Clone();
				result.Add(new RasterFrame(bitmap, delayMs));
				using Graphics graphics = Graphics.FromImage(bitmap);
				raster.State.Apply(graphics);
				Painter painter = new(graphics, null) { Images = images };
				try
				{
					for (int i = 0; i < expanded.Count; i++)
					{
						painter.Run(expanded[i], i);
					}
				}
				catch (ToolException e)
				{
					throw new ToolException($"frame {f}: {e.Message}");
				}
			}
		}
		catch
		{
			foreach (RasterFrame r in result)
			{
				r.Bitmap.Dispose();
			}

			throw;
		}
		finally
		{
			foreach (Image image in images.Values)
			{
				image.Dispose();
			}
		}

		// the metadata of the first frame stays with the document.
		RasterDocument.CopyProperties(raster.Frames[0].Bitmap, result[0].Bitmap);
		foreach (RasterFrame old in raster.Frames)
		{
			old.Bitmap.Dispose();
		}

		raster.Frames.Clear();
		raster.Frames.AddRange(result);
		raster.Active = 0;
		Dictionary<string, object?> info = raster.Describe();
		info["generatedFrames"] = frames;
		info["drawnOperations"] = total;
		return Ok(info, preview ? Raster.Sheet(raster.Frames.Select(r => r.Bitmap).ToList(), 12, 160) : null);
	});

	private Scope RootScope(int width, int height, int frames, JsonElement? vars, JsonElement? data)
	{
		Scope root = new();
		root.Set("w", width);
		root.Set("h", height);
		root.Set("frames", frames);
		root.Set("t", 0);
		root.Set("frame", 0);
		if (data is { ValueKind: JsonValueKind.Object } d)
		{
			foreach (JsonProperty p in d.EnumerateObject())
			{
				if (p.Value.ValueKind != JsonValueKind.Array)
				{
					throw new ToolException($"data.{p.Name} must be an array of numbers.");
				}

				root.SetArray(p.Name, p.Value.EnumerateArray().Select(x => Template.Number(x, root, $"data.{p.Name}")).ToArray());
			}
		}

		if (vars is { ValueKind: JsonValueKind.Object } v)
		{
			foreach (JsonProperty p in v.EnumerateObject())
			{
				if (p.Value.ValueKind == JsonValueKind.Array)
				{
					root.SetArray(p.Name, p.Value.EnumerateArray().Select(x => Template.Number(x, root, p.Name)).ToArray());
				}
				else
				{
					root.Set(p.Name, Template.Number(p.Value, root, p.Name));
				}
			}
		}

		return root;
	}

	/// <summary>Renders frames from an SVG template.</summary>
	[McpServerTool(Name = "generate_svg_frames")]
	[Description($$$"""
		Renders an SVG template once per frame into a raster document (new, or replacing the frames of 'doc'): {{expr}} in
		the markup is replaced by its value for each frame, e.g. transform="rotate({{360*t}} 100 100)" or
		fill="hsl({{360*t}}, 80%, 50%)". Write the whole animation as one SVG, with the SVG engine's gradients, filters and
		text. Save the result as gif (or tiff), or use contact_sheet for a sprite sheet.
		Variables: t (0, approaching 1 at the last frame: loops are seamless), frame, frames, w, h (the render size), pi,
		tau, e, 'vars' and 'data'. Functions: {{{Expr.Functions}}}.
		""")]
	public CallToolResult GenerateSvgFrames(
		[Description("The SVG template.")] string source,
		[Description("The number of frames (1-1000).")] int frames,
		[Description("Width in pixels (default: the SVG's own).")] int? width = null,
		[Description("Height in pixels (default: the SVG's own, or the aspect ratio of width).")] int? height = null,
		[Description("The delay of each frame in milliseconds (default 100).")] int delayMs = 100,
		[Description("Replace the frames of this raster document instead of creating a new one.")] string? doc = null,
		[Description("Variables: {\"name\": number or \"=expression\"}.")] JsonElement? vars = null,
		[Description("Number arrays: {\"name\": [..]}.")] JsonElement? data = null,
		[Description("Attach a preview (contact sheet, default true).")] bool preview = true) => this.Run(() =>
	{
		if (frames < 1 || frames > 1000)
		{
			throw new ToolException("'frames' must be 1 to 1000.");
		}

		RasterDocument? target = doc is null ? null : this.Store.Get<RasterDocument>(doc, "generate_svg_frames");
		Scope root = this.RootScope(width ?? 0, height ?? 0, frames, vars, data);
		if (width is null || height is null)
		{
			// the render size from the first frame's own size, before w and h are used.
			Scope first = new(root);
			using SvgDocumentDoc probe = new(Template.Interpolate(source, first));
			DocumentTools.SetRenderSize(probe, width, height, this.Options);
			width = probe.Width;
			height = probe.Height;
			root.Set("w", width.Value);
			root.Set("h", height.Value);
		}

		List<RasterFrame> result = new();
		string[] warnings = Array.Empty<string>();
		try
		{
			for (int f = 0; f < frames; f++)
			{
				Scope scope = new(root);
				scope.Set("t", (double)f / frames);
				scope.Set("frame", f);
				string svg;
				try
				{
					svg = Template.Interpolate(source, scope);
				}
				catch (ToolException e)
				{
					throw new ToolException($"frame {f}: {e.Message}");
				}

				using SvgDocumentDoc frameDoc = new(svg);
				if (f == 0)
				{
					warnings = frameDoc.Image.Document.Warnings.Select(w => $"{w.Kind}: {w.Message}").Distinct().Take(20).ToArray();
				}

				result.Add(new RasterFrame(frameDoc.Render(width.Value, height.Value), delayMs));
			}
		}
		catch
		{
			foreach (RasterFrame r in result)
			{
				r.Bitmap.Dispose();
			}

			throw;
		}

		RasterDocument raster;
		if (target is null)
		{
			raster = this.Store.Add(new RasterDocument(result, "gif"));
		}
		else
		{
			foreach (RasterFrame old in target.Frames)
			{
				old.Bitmap.Dispose();
			}

			target.Frames.Clear();
			target.Frames.AddRange(result);
			target.Active = 0;
			target.ResetState();
			raster = target;
		}

		Dictionary<string, object?> info = raster.Describe();
		info["generatedFrames"] = frames;
		info["warnings"] = warnings;
		return Ok(info, preview ? Raster.Sheet(raster.Frames.Select(r => r.Bitmap).ToList(), 12, 160) : null);
	});

	/// <summary>Tiles the frames of a document into one image.</summary>
	[McpServerTool(Name = "contact_sheet")]
	[Description("Tiles the frames of a raster document into a new single-frame document: a sprite sheet, or an overview of an animation. Frames keep their size unless cellSize is given.")]
	public CallToolResult ContactSheet(
		[Description("The document id (raster, with frames).")] string doc,
		[Description("Columns (default: a square-ish grid).")] int? columns = null,
		[Description("Scale every frame to fit this size (default: the frames' own size).")] int? cellSize = null,
		[Description("Space between cells in pixels (default 0, a sprite sheet).")] int gap = 0,
		[Description("Background (default 'transparent').")] string? background = null,
		[Description("Use only every n-th frame (default 1: all).")] int step = 1) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "contact_sheet");
		List<Bitmap> frames = raster.Frames.Where((_, i) => i % Math.Max(1, step) == 0).Select(f => f.Bitmap).ToList();
		int cols = Math.Max(1, columns ?? (int)Math.Ceiling(Math.Sqrt(frames.Count)));
		int rows = (frames.Count + cols - 1) / cols;
		int cw = cellSize ?? frames.Max(b => b.Width);
		int ch = cellSize ?? frames.Max(b => b.Height);
		int width = (cols * cw) + ((cols - 1) * Math.Max(0, gap));
		int height = (rows * ch) + ((rows - 1) * Math.Max(0, gap));
		this.Options.CheckSize(width, height);
		Bitmap sheet = new(width, height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(sheet))
		{
			g.Clear(background is null ? Color.Transparent : Parse.Color(background));
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			for (int i = 0; i < frames.Count; i++)
			{
				Bitmap b = frames[i];
				Size s = cellSize is null ? b.Size : Raster.Fit(b.Width, b.Height, cellSize.Value);
				int x = (i % cols * (cw + gap)) + ((cw - s.Width) / 2);
				int y = (i / cols * (ch + gap)) + ((ch - s.Height) / 2);
				g.DrawImage(b, new Rectangle(x, y, s.Width, s.Height));
			}
		}

		RasterDocument result = this.Store.Add(new RasterDocument(new List<RasterFrame> { new(sheet) }, "png"));
		return Described(result, preview: true, new() { ["columns"] = cols, ["rows"] = rows, ["cell"] = new[] { cw, ch }, ["from"] = raster.Id });
	});
}
