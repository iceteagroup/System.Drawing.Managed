// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Globalization;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Places markers on the vertices of path, line, polyline and polygon (SVG 1.1 §11.6, SVG 2 orient
/// auto-start-reverse and context-fill / context-stroke).
/// </summary>
internal sealed class MarkerRenderer
{
	private readonly RenderContext context;

	public MarkerRenderer(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>Parses orient: "auto", "auto-start-reverse", or an angle (deg default, rad, grad, turn). Returns the angle in degrees, or NaN for auto.</summary>
	public static float ParseOrient(string? text, out bool autoStartReverse)
	{
		autoStartReverse = false;
		if (text == null)
		{
			return 0f;
		}

		text = text.Trim();
		if (text == "auto")
		{
			return float.NaN;
		}

		if (text == "auto-start-reverse")
		{
			autoStartReverse = true;
			return float.NaN;
		}

		float factor = 1f;
		string number = text;
		if (text.EndsWith("deg", StringComparison.Ordinal))
		{
			number = text.Substring(0, text.Length - 3);
		}
		else if (text.EndsWith("grad", StringComparison.Ordinal))
		{
			number = text.Substring(0, text.Length - 4);
			factor = 0.9f;
		}
		else if (text.EndsWith("rad", StringComparison.Ordinal))
		{
			number = text.Substring(0, text.Length - 3);
			factor = (float)(180.0 / Math.PI);
		}
		else if (text.EndsWith("turn", StringComparison.Ordinal))
		{
			number = text.Substring(0, text.Length - 4);
			factor = 360f;
		}

		return float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && !float.IsInfinity(value) ? value * factor : 0f;
	}

	/// <summary>Renders (or measures) the markers of a shape whose geometry is <paramref name="path"/>.</summary>
	public void Render(SvgElement element, ComputedStyle style, SvgPath path, in RenderState state, in SvgLengthContext lengths)
	{
		if (style.MarkerStart == null && style.MarkerMid == null && style.MarkerEnd == null)
		{
			return;
		}

		SvgElement? start = this.Resolve(element, style.MarkerStart);
		SvgElement? mid = this.Resolve(element, style.MarkerMid);
		SvgElement? end = this.Resolve(element, style.MarkerEnd);
		if (start == null && mid == null && end == null)
		{
			return;
		}

		IReadOnlyList<SvgPathVertex> vertices = this.context.Services.GetPathVertices(path);
		if (vertices.Count == 0)
		{
			return;
		}

		float strokeWidth = this.context.Resolve(style.StrokeWidth, lengths, SvgLengthAxis.Other);
		RectangleF bbox = state.Mode == RenderMode.Paint ? this.context.Services.GetPathBounds(path, null) : RectangleF.Empty;

		// marker-start on the first vertex, marker-end on the last (the same one for a single vertex), mid on the others.
		int last = vertices.Count - 1;
		for (int i = 0; i <= last; i++)
		{
			SvgPathVertex vertex = vertices[i];
			if (i == 0)
			{
				this.RenderMarker(start, vertex, true, element, style, state, strokeWidth, bbox);
			}

			if (i > 0 && i < last)
			{
				this.RenderMarker(mid, vertex, false, element, style, state, strokeWidth, bbox);
			}

			if (i == last)
			{
				this.RenderMarker(end, vertex, false, element, style, state, strokeWidth, bbox);
			}
		}
	}

	private SvgElement? Resolve(SvgElement element, SvgUrlReference? reference)
	{
		if (reference == null)
		{
			return null;
		}

		SvgElement? marker = this.context.ResolveReference(element, reference.Url);
		if (marker != null && marker.Is("marker"))
		{
			return marker;
		}

		this.context.Warn(SvgWarningKind.BrokenReference, $"The marker reference \"{reference.Url}\" does not point to a <marker> element.", element);
		return null;
	}

	private void RenderMarker(SvgElement? marker, SvgPathVertex vertex, bool isStart, SvgElement element, ComputedStyle style, in RenderState state, float strokeWidth, RectangleF bbox)
	{
		if (marker == null)
		{
			return;
		}

		ComputedStyle markerStyle = marker.Style;
		SvgLengthContext lengths = this.context.Lengths(state, markerStyle);
		float width = this.context.GetLength(marker, "markerWidth", lengths, SvgLengthAxis.Horizontal, 3f);
		float height = this.context.GetLength(marker, "markerHeight", lengths, SvgLengthAxis.Vertical, 3f);
		if (!(width > 0f) || !(height > 0f))
		{
			return;
		}

		bool strokeUnits = marker.GetAttribute("markerUnits")?.Trim() != "userSpaceOnUse";
		float scale = strokeUnits ? strokeWidth : 1f;
		if (!(scale > 0f))
		{
			return;
		}

		RectangleF? viewBox = this.context.Services.ParseViewBox(marker.GetAttribute("viewBox"));
		SvgPreserveAspectRatio par = this.context.Services.ParsePreserveAspectRatio(marker.GetAttribute("preserveAspectRatio"));
		var viewport = new RectangleF(0, 0, width, height);
		Matrix3x2 viewBoxTransform = viewBox is { } vb ? this.context.Services.ViewBoxTransform(par, vb, viewport) : Matrix3x2.Identity;
		float contentWidth = viewBox?.Width ?? width;
		float contentHeight = viewBox?.Height ?? height;

		var contentLengths = new SvgLengthContext(contentWidth, contentHeight, markerStyle.FontSize, this.context.RootFontSize, this.context.Options.Dpi);
		float refX = this.GetRef(marker, "refX", contentLengths, SvgLengthAxis.Horizontal, viewBox?.X ?? 0f, contentWidth);
		float refY = this.GetRef(marker, "refY", contentLengths, SvgLengthAxis.Vertical, viewBox?.Y ?? 0f, contentHeight);
		Vector2 reference = Vector2.Transform(new Vector2(refX, refY), viewBoxTransform);

		float degrees = ParseOrient(marker.GetAttribute("orient"), out bool autoStartReverse);
		double radians;
		if (float.IsNaN(degrees))
		{
			radians = vertex.Angle;
			if (autoStartReverse && isStart)
			{
				radians += Math.PI;
			}
		}
		else
		{
			radians = degrees * Math.PI / 180.0;
		}

		Matrix3x2 markerToUser = Matrix3x2.CreateTranslation(-reference.X, -reference.Y)
			* Matrix3x2.CreateScale(scale)
			* Matrix3x2.CreateRotation((float)radians)
			* Matrix3x2.CreateTranslation(vertex.Point.X, vertex.Point.Y);

		if (!this.context.CountReferenceInstance(marker) || !this.context.Enter(marker))
		{
			return;
		}

		try
		{
			Matrix3x2 contentToUser = viewBoxTransform * markerToUser;
			Matrix3x2.Invert(contentToUser, out Matrix3x2 userToContent);
			var contextPaint = new ContextPaint(style.Fill, style.Stroke, style, bbox, userToContent);
			RenderState outer = state with
			{
				Transform = markerToUser * state.Transform,
				InShadow = false,
				OpacityFactor = 1f,
				UseTarget = null,
			};

			if (MatrixMath.IsDegenerate(outer.Transform))
			{
				return;
			}

			void Content(RenderState s)
			{
				RenderState inner = s with
				{
					Transform = viewBoxTransform * s.Transform,
					ViewportWidth = contentWidth,
					ViewportHeight = contentHeight,
					Context = contextPaint,
				};

				if (!MatrixMath.IsDegenerate(inner.Transform))
				{
					this.context.Elements.RenderChildren(marker, markerStyle, inner);
				}
			}

			// overflow: auto is the same as visible in SVG (SVG 1.1 §14.3.3, SVG 2 §15.10): only hidden and scroll clip.
			if (markerStyle.Overflow is SvgOverflow.Hidden or SvgOverflow.Scroll)
			{
				this.context.Layers.ClipToRect(viewport, outer, Content);
			}
			else
			{
				Content(outer);
			}
		}
		finally
		{
			this.context.Exit(marker);
		}
	}

	/// <summary>Reads refX / refY: a length in the content's coordinates, or the SVG 2 keywords left/center/right, top/center/bottom.</summary>
	private float GetRef(SvgElement marker, string name, in SvgLengthContext lengths, SvgLengthAxis axis, float origin, float size)
	{
		string? text = marker.GetAttribute(name)?.Trim();
		switch (text)
		{
			case null:
				return 0f;
			case "left":
			case "top":
				return origin;
			case "center":
				return origin + (size / 2f);
			case "right":
			case "bottom":
				return origin + size;
		}

		return this.context.GetLength(marker, name, lengths, axis, 0f);
	}
}
