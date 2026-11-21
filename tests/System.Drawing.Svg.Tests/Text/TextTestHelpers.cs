// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;
using System.Numerics;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>Builds text element trees with hand-made computed styles, and measures the results.</summary>
internal sealed class TextFixture
{
	public const string Font = "DejaVu Sans";

	public TextFixture(SvgLoadOptions? options = null)
	{
		this.Model = new SvgDocumentModel(options ?? new SvgLoadOptions());
		this.Root = new SvgElement("svg", SvgNames.SvgNamespace, this.Model);
		this.Model.Root = this.Root;
	}

	public SvgDocumentModel Model { get; }

	public SvgElement Root { get; }

	public Dictionary<string, SvgPath> Paths { get; } = new(StringComparer.Ordinal);

	public List<(SvgWarningKind Kind, string Message)> Warnings { get; } = new();

	public static ComputedStyle BaseStyle(float fontSize = 100f) => ComputedStyle.Initial with
	{
		FontFamily = new[] { Font },
		FontSize = fontSize,
	};

	/// <summary>Creates a &lt;text&gt; element under the root.</summary>
	public SvgElement Text(ComputedStyle? style = null, params (string Name, string Value)[] attributes)
		=> this.Element("text", this.Root, style ?? BaseStyle(), attributes);

	/// <summary>Creates an element under a parent; the style defaults to the parent's (inherited) style.</summary>
	public SvgElement Element(string name, SvgElement parent, ComputedStyle? style = null, params (string Name, string Value)[] attributes)
	{
		var element = new SvgElement(name, SvgNames.SvgNamespace, this.Model);
		foreach ((string n, string v) in attributes)
		{
			element.SetAttribute(n, v);
			if (n == "id")
			{
				this.Model.RegisterId(v, element);
			}
		}

		element.Style = style ?? parent.Style;
		parent.AppendChild(element);
		return element;
	}

	public static void Append(SvgElement parent, string text) => parent.AppendChild(new SvgTextNode(text));

	public IReadOnlyList<SvgTextRun> Layout(SvgElement text)
	{
		var context = new SvgTextLayoutContext(
			new SvgLengthContext(800, 600, text.Style.FontSize, 16),
			href => href.StartsWith("#", StringComparison.Ordinal) && this.Paths.TryGetValue(href.Substring(1), out SvgPath? p) ? p : null,
			Font,
			(kind, message, element) => this.Warnings.Add((kind, message)));
		return SvgTextLayout.Layout(text, context);
	}

	/// <summary>Lays out a text element containing just <paramref name="content"/>.</summary>
	public IReadOnlyList<SvgTextRun> Layout(string content, ComputedStyle? style = null, params (string Name, string Value)[] attributes)
	{
		SvgElement text = this.Text(style, attributes);
		Append(text, content);
		return this.Layout(text);
	}

	public static SvgPath Line(float x0, float y0, float x1, float y1)
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(x0, y0));
		path.LineTo(new Vector2(x1, y1));
		return path;
	}

	/// <summary>A clockwise (in y-down space) circle starting at the leftmost point, made of four cubics.</summary>
	public static SvgPath Circle(float cx, float cy, float r)
	{
		const float k = 0.5522847f;
		var path = new SvgPath();
		path.MoveTo(new Vector2(cx - r, cy));
		path.CubicTo(new Vector2(cx - r, cy - (k * r)), new Vector2(cx - (k * r), cy - r), new Vector2(cx, cy - r));
		path.CubicTo(new Vector2(cx + (k * r), cy - r), new Vector2(cx + r, cy - (k * r)), new Vector2(cx + r, cy));
		path.CubicTo(new Vector2(cx + r, cy + (k * r)), new Vector2(cx + (k * r), cy + r), new Vector2(cx, cy + r));
		path.CubicTo(new Vector2(cx - (k * r), cy + r), new Vector2(cx - r, cy + (k * r)), new Vector2(cx - r, cy));
		path.Close();
		return path;
	}
}

/// <summary>Geometry measurements on result paths (control-point bounds are good enough for the tolerances used).</summary>
internal static class Geo
{
	public static RectangleF Bounds(SvgPath path) => Bounds(path.Points);

	public static RectangleF Bounds(IEnumerable<Vector2> points)
	{
		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		bool any = false;
		foreach (Vector2 p in points)
		{
			any = true;
			minX = Math.Min(minX, p.X);
			minY = Math.Min(minY, p.Y);
			maxX = Math.Max(maxX, p.X);
			maxY = Math.Max(maxY, p.Y);
		}

		return any ? RectangleF.FromLTRB(minX, minY, maxX, maxY) : RectangleF.Empty;
	}

	public static RectangleF Bounds(IEnumerable<SvgTextRun> runs)
	{
		var points = new List<Vector2>();
		foreach (SvgTextRun run in runs)
		{
			points.AddRange(run.Glyphs.Points);
		}

		return Bounds(points);
	}

	/// <summary>The bounds of each contour (subpath), in order.</summary>
	public static List<RectangleF> Contours(SvgPath path)
	{
		var result = new List<RectangleF>();
		var current = new List<Vector2>();
		int p = 0;
		foreach (SvgPathCommand command in path.Commands)
		{
			switch (command)
			{
				case SvgPathCommand.MoveTo:
					if (current.Count > 0)
					{
						result.Add(Bounds(current));
					}

					current = new List<Vector2> { path.Points[p++] };
					break;
				case SvgPathCommand.LineTo:
					current.Add(path.Points[p++]);
					break;
				case SvgPathCommand.CubicTo:
					current.Add(path.Points[p++]);
					current.Add(path.Points[p++]);
					current.Add(path.Points[p++]);
					break;
			}
		}

		if (current.Count > 0)
		{
			result.Add(Bounds(current));
		}

		return result;
	}

	public static List<RectangleF> Contours(IEnumerable<SvgTextRun> runs)
	{
		var result = new List<RectangleF>();
		foreach (SvgTextRun run in runs)
		{
			result.AddRange(Contours(run.Glyphs));
		}

		return result;
	}

	public static PointF Center(RectangleF r) => new(r.Left + (r.Width / 2f), r.Top + (r.Height / 2f));
}
