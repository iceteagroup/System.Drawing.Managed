// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Geometry;

/// <summary>
/// Builds geometry for basic shapes and paths.
/// </summary>
/// <remarks>
/// Shapes are built as their SVG 2 "equivalent path" (§10.2–10.6): rectangles and ellipses start at the
/// right-most point of the top edge / of the ellipse and run clockwise (positive angle direction in the
/// y-down user space), with every quarter ellipse as one cubic.
/// </remarks>
internal static class SvgShapeBuilder
{
	/// <summary>4/3 · tan(π/8): the cubic handle length of a quarter circle of radius 1.</summary>
	private const float Kappa = 0.552284749831f;

	/// <summary>
	/// Returns the geometry of a shape element (path, rect incl. rounded corners and rx/ry auto rules,
	/// circle, ellipse incl. SVG 2 "auto", line, polyline, polygon) in its own user space, resolving lengths
	/// with <paramref name="context"/>. Returns null when the element is not a shape or the shape is disabled
	/// (e.g. zero width rect, r ≤ 0), which the spec says must not render. Negative sizes are errors and also give null.
	/// </summary>
	public static SvgPath? Build(SvgElement element, in SvgLengthContext context)
	{
		var path = new SvgPath(0, 0);
		return Build(element, context, path) ? path : null;
	}

	/// <summary>
	/// Builds the geometry of a shape element (see <see cref="Build(SvgElement, in SvgLengthContext)"/>) into
	/// <paramref name="path"/>, an empty path that the caller reuses (the renderer's scratch paths). Returns false when
	/// <see cref="Build(SvgElement, in SvgLengthContext)"/> returns null; <paramref name="path"/> must then be ignored.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="context">The length context.</param>
	/// <param name="path">The empty path to build into.</param>
	/// <returns>Whether the element has geometry.</returns>
	public static bool Build(SvgElement element, in SvgLengthContext context, SvgPath path)
	{
		if (!element.IsSvg)
		{
			return false;
		}

		switch (element.LocalName)
		{
			case "path":
				return BuildPath(element, path);
			case "rect":
				return BuildRect(element, context, path);
			case "circle":
				return BuildCircle(element, context, path);
			case "ellipse":
				return BuildEllipse(element, context, path);
			case "line":
				BuildLine(element, context, path);
				return true;
			case "polyline":
				return SvgGeometryParser.ParsePolyPath(element.GetAttribute("points"), false, path);
			case "polygon":
				return SvgGeometryParser.ParsePolyPath(element.GetAttribute("points"), true, path);
			default:
				return false;
		}
	}

	/// <summary>
	/// Returns the factor that converts distances given in the author's <c>pathLength</c> units into user
	/// units along <paramref name="path"/> (actual length ÷ pathLength), for stroke dashing, textPath offsets
	/// and similar. Returns 1 when pathLength is absent, invalid or negative (an error, so ignored), and
	/// +∞ for pathLength="0" (SVG 2 §9.3.4: every non-zero distance becomes infinite; 0 · scale must be treated as 0).
	/// </summary>
	public static float GetPathLengthScale(SvgElement element, SvgPath path)
	{
		string? text = element.GetAttribute("pathLength");
		if (text == null)
		{
			return 1f;
		}

		var reader = new SvgNumberReader(text.AsSpan());
		reader.SkipWhitespace();
		if (!reader.TryReadNumber(out float pathLength))
		{
			return 1f;
		}

		reader.SkipWhitespace();
		if (!reader.AtEnd || pathLength < 0)
		{
			return 1f;
		}

		if (pathLength == 0)
		{
			return float.PositiveInfinity;
		}

		return path.GetLength() / pathLength;
	}

	private static bool BuildPath(SvgElement element, SvgPath path)
	{
		string? d = GetValue(element, "d");
		if (d != null && d.TrimStart().StartsWith("path(", StringComparison.Ordinal))
		{
			// The SVG 2 'd' property: path("...").
			d = UnwrapCssPath(d);
		}

		SvgGeometryParser.ParsePathData(d, path, out _);
		return !path.IsEmpty;
	}

	private static bool BuildRect(SvgElement element, in SvgLengthContext context, SvgPath path)
	{
		float x = GetLength(element, "x", context, SvgLengthAxis.Horizontal) ?? 0f;
		float y = GetLength(element, "y", context, SvgLengthAxis.Vertical) ?? 0f;
		float? width = GetLength(element, "width", context, SvgLengthAxis.Horizontal);
		float? height = GetLength(element, "height", context, SvgLengthAxis.Vertical);
		if (width is not > 0f || height is not > 0f)
		{
			// Missing, auto, zero (disabled) or negative (an error).
			return false;
		}

		float w = width.Value, h = height.Value;

		// SVG 1.1 §9.2 / SVG 2 §10.2: a missing, "auto" or invalid (e.g. negative) radius takes the other one.
		float? rxValue = NonNegative(GetLength(element, "rx", context, SvgLengthAxis.Horizontal));
		float? ryValue = NonNegative(GetLength(element, "ry", context, SvgLengthAxis.Vertical));
		float rx = rxValue ?? ryValue ?? 0f;
		float ry = ryValue ?? rxValue ?? 0f;
		rx = Math.Min(rx, w / 2f);
		ry = Math.Min(ry, h / 2f);

		if (rx <= 0f || ry <= 0f)
		{
			path.EnsureCapacity(5, 4);
			path.MoveTo(new Vector2(x, y));
			path.LineTo(new Vector2(x + w, y));
			path.LineTo(new Vector2(x + w, y + h));
			path.LineTo(new Vector2(x, y + h));
			path.Close();
			return true;
		}

		path.EnsureCapacity(10, 17);
		float r = x + w, b = y + h;
		float kx = rx * Kappa, ky = ry * Kappa;
		path.MoveTo(new Vector2(x + rx, y));
		path.LineTo(new Vector2(r - rx, y));
		path.CubicTo(new Vector2(r - rx + kx, y), new Vector2(r, y + ry - ky), new Vector2(r, y + ry));
		path.LineTo(new Vector2(r, b - ry));
		path.CubicTo(new Vector2(r, b - ry + ky), new Vector2(r - rx + kx, b), new Vector2(r - rx, b));
		path.LineTo(new Vector2(x + rx, b));
		path.CubicTo(new Vector2(x + rx - kx, b), new Vector2(x, b - ry + ky), new Vector2(x, b - ry));
		path.LineTo(new Vector2(x, y + ry));
		path.CubicTo(new Vector2(x, y + ry - ky), new Vector2(x + rx - kx, y), new Vector2(x + rx, y));
		path.Close();
		return true;
	}

	private static bool BuildCircle(SvgElement element, in SvgLengthContext context, SvgPath path)
	{
		float? r = GetLength(element, "r", context, SvgLengthAxis.Other);
		if (r is not > 0f)
		{
			return false;
		}

		float cx = GetLength(element, "cx", context, SvgLengthAxis.Horizontal) ?? 0f;
		float cy = GetLength(element, "cy", context, SvgLengthAxis.Vertical) ?? 0f;
		Ellipse(cx, cy, r.Value, r.Value, path);
		return true;
	}

	private static bool BuildEllipse(SvgElement element, in SvgLengthContext context, SvgPath path)
	{
		// SVG 2 §10.4: rx/ry "auto" (also the initial value) uses the other radius.
		float? rx = GetLength(element, "rx", context, SvgLengthAxis.Horizontal);
		float? ry = GetLength(element, "ry", context, SvgLengthAxis.Vertical);
		bool rxAuto = rx == null && IsAutoOrMissing(element, "rx");
		bool ryAuto = ry == null && IsAutoOrMissing(element, "ry");
		if (rxAuto)
		{
			rx = ry;
		}

		if (ryAuto)
		{
			ry = rx;
		}

		if (rx is not > 0f || ry is not > 0f)
		{
			return false;
		}

		float cx = GetLength(element, "cx", context, SvgLengthAxis.Horizontal) ?? 0f;
		float cy = GetLength(element, "cy", context, SvgLengthAxis.Vertical) ?? 0f;
		Ellipse(cx, cy, rx.Value, ry.Value, path);
		return true;
	}

	private static void BuildLine(SvgElement element, in SvgLengthContext context, SvgPath path)
	{
		float x1 = GetLength(element, "x1", context, SvgLengthAxis.Horizontal) ?? 0f;
		float y1 = GetLength(element, "y1", context, SvgLengthAxis.Vertical) ?? 0f;
		float x2 = GetLength(element, "x2", context, SvgLengthAxis.Horizontal) ?? 0f;
		float y2 = GetLength(element, "y2", context, SvgLengthAxis.Vertical) ?? 0f;
		path.EnsureCapacity(2, 2);
		path.MoveTo(new Vector2(x1, y1));
		path.LineTo(new Vector2(x2, y2));
	}

	/// <summary>The equivalent path of an ellipse: four clockwise quarter arcs from (cx + rx, cy).</summary>
	private static void Ellipse(float cx, float cy, float rx, float ry, SvgPath path)
	{
		float kx = rx * Kappa, ky = ry * Kappa;
		path.EnsureCapacity(6, 13);
		path.MoveTo(new Vector2(cx + rx, cy));
		path.CubicTo(new Vector2(cx + rx, cy + ky), new Vector2(cx + kx, cy + ry), new Vector2(cx, cy + ry));
		path.CubicTo(new Vector2(cx - kx, cy + ry), new Vector2(cx - rx, cy + ky), new Vector2(cx - rx, cy));
		path.CubicTo(new Vector2(cx - rx, cy - ky), new Vector2(cx - kx, cy - ry), new Vector2(cx, cy - ry));
		path.CubicTo(new Vector2(cx + kx, cy - ry), new Vector2(cx + rx, cy - ky), new Vector2(cx + rx, cy));
		path.Close();
	}

	/// <summary>
	/// The value of a geometry property: the cascaded value when the CSS cascade specified one (SVG 2 makes
	/// geometry attributes properties), else the attribute.
	/// </summary>
	private static string? GetValue(SvgElement element, string name)
		=> element.Specified.TryGetValue(name, out string? value) ? value : element.GetAttribute(name);

	/// <summary>Returns the length in user units, or null when missing, "auto" or invalid.</summary>
	private static float? GetLength(SvgElement element, string name, in SvgLengthContext context, SvgLengthAxis axis)
	{
		string? text = GetValue(element, name);
		if (text == null || !SvgLength.TryParse(text, out SvgLength length))
		{
			return null;
		}

		float value = length.ToUserUnits(context, axis);
		return float.IsNaN(value) || float.IsInfinity(value) ? null : value;
	}

	private static bool IsAutoOrMissing(SvgElement element, string name)
	{
		string? text = GetValue(element, name);
		return text == null || text.Trim() == "auto";
	}

	private static float? NonNegative(float? value) => value is >= 0f ? value : null;

	private static string? UnwrapCssPath(string text)
	{
		int open = text.IndexOf('(');
		int close = text.LastIndexOf(')');
		if (open < 0 || close <= open)
		{
			return null;
		}

		string inner = text.Substring(open + 1, close - open - 1).Trim();
		if (inner.Length >= 2 && (inner[0] == '"' || inner[0] == '\'') && inner[inner.Length - 1] == inner[0])
		{
			return inner.Substring(1, inner.Length - 2);
		}

		return null;
	}
}
