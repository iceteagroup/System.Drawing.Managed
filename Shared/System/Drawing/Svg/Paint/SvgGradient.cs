// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Paint;

/// <summary>spreadMethod values.</summary>
internal enum SvgSpreadMethod : byte
{
	Pad,
	Reflect,
	Repeat,
}

/// <summary>
/// A length attribute of a paint server with the font size of the element that declared it (for em/ex).
/// </summary>
/// <param name="Length">The parsed length.</param>
/// <param name="FontSize">The computed font-size of the declaring element.</param>
internal readonly record struct SvgPaintLength(SvgLength Length, float FontSize)
{
	/// <summary>Resolves to a fraction of the bbox (objectBoundingBox) or to user units (userSpaceOnUse).</summary>
	public float Resolve(bool userSpace, in SvgLengthContext context, SvgLengthAxis axis)
	{
		// objectBoundingBox: numbers are fractions and percentages are divided by 100; other units are user units.
		if (!userSpace && this.Length.Unit == SvgLengthUnit.Percent)
		{
			return this.Length.Value / 100f;
		}

		// em / ex refer to the font size of the element that declared the length.
		return this.Length.ToUserUnits(context with { FontSize = this.FontSize }, axis);
	}

	/// <summary>
	/// Returns true when this length and <paramref name="other"/> are known to be equal without a length context.
	/// </summary>
	public bool StaticallyEquals(SvgPaintLength other, bool userSpace)
	{
		if (this.Length == other.Length && (this.Length.Unit is not (SvgLengthUnit.Em or SvgLengthUnit.Ex) || this.FontSize == other.FontSize))
		{
			return true;
		}

		if (!userSpace && IsFractionUnit(this.Length.Unit) && IsFractionUnit(other.Length.Unit))
		{
			return Fraction(this.Length) == Fraction(other.Length);
		}

		return false;

		static bool IsFractionUnit(SvgLengthUnit unit) => unit is SvgLengthUnit.Number or SvgLengthUnit.Px or SvgLengthUnit.Percent;

		static float Fraction(SvgLength length) => length.Unit == SvgLengthUnit.Percent ? length.Value / 100f : length.Value;
	}
}

/// <summary>
/// A linearGradient or radialGradient with its href inheritance resolved: attributes, stops and the
/// color interpolation space. Built from the DOM per use; immutable.
/// </summary>
internal sealed class SvgGradient
{
	private static readonly SvgPaintLength Zero = new(new SvgLength(0f, SvgLengthUnit.Percent), 16f);
	private static readonly SvgPaintLength Half = new(new SvgLength(50f, SvgLengthUnit.Percent), 16f);
	private static readonly SvgPaintLength Full = new(new SvgLength(100f, SvgLengthUnit.Percent), 16f);

	private SvgGradientLut? lut;
	private Color lutTint;

	private SvgGradient(SvgElement element, bool isRadial)
	{
		this.Element = element;
		this.IsRadial = isRadial;
	}

	/// <summary>Gets the element the gradient was resolved for (the referenced one, first in the href chain).</summary>
	public SvgElement Element { get; }

	/// <summary>Gets a value indicating whether this is a radialGradient.</summary>
	public bool IsRadial { get; }

	/// <summary>Gets a value indicating whether gradientUnits is userSpaceOnUse.</summary>
	public bool UserSpaceOnUse { get; private set; }

	/// <summary>Gets the gradientTransform (identity when absent or invalid).</summary>
	public Matrix3x2 GradientTransform { get; private set; } = Matrix3x2.Identity;

	/// <summary>Gets the spreadMethod.</summary>
	public SvgSpreadMethod Spread { get; private set; }

	/// <summary>Gets a value indicating whether colors interpolate in linearRGB.</summary>
	public bool LinearRgb { get; private set; }

	/// <summary>Gets x1 (linear).</summary>
	public SvgPaintLength X1 { get; private set; } = Zero;

	/// <summary>Gets y1 (linear).</summary>
	public SvgPaintLength Y1 { get; private set; } = Zero;

	/// <summary>Gets x2 (linear).</summary>
	public SvgPaintLength X2 { get; private set; } = Full;

	/// <summary>Gets y2 (linear).</summary>
	public SvgPaintLength Y2 { get; private set; } = Zero;

	/// <summary>Gets cx (radial).</summary>
	public SvgPaintLength Cx { get; private set; } = Half;

	/// <summary>Gets cy (radial).</summary>
	public SvgPaintLength Cy { get; private set; } = Half;

	/// <summary>Gets r (radial).</summary>
	public SvgPaintLength R { get; private set; } = Half;

	/// <summary>Gets fx (radial), or null to use cx.</summary>
	public SvgPaintLength? Fx { get; private set; }

	/// <summary>Gets fy (radial), or null to use cy.</summary>
	public SvgPaintLength? Fy { get; private set; }

	/// <summary>Gets fr (radial, SVG 2).</summary>
	public SvgPaintLength Fr { get; private set; } = Zero;

	/// <summary>Gets the stop offsets, clamped to 0..1 and non-decreasing.</summary>
	public float[] Offsets { get; private set; } = Array.Empty<float>();

	/// <summary>Gets the stop colors (stop-color with stop-opacity folded into alpha).</summary>
	public Color[] Colors { get; private set; } = Array.Empty<Color>();

	/// <summary>
	/// Resolves <paramref name="element"/> (a linearGradient or radialGradient) with its href chain.
	/// Returns null for other elements.
	/// </summary>
	public static SvgGradient? Resolve(SvgElement element, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		bool isRadial = element.Is("radialGradient");
		if (!isRadial && !element.Is("linearGradient"))
		{
			return null;
		}

		List<SvgElement> chain = SvgPaintReferences.BuildChain(element, SvgPaintReferences.IsGradient, warn);
		var gradient = new SvgGradient(element, isRadial)
		{
			LinearRgb = element.Style.ColorInterpolation == SvgColorInterpolation.LinearRgb,
		};

		// Common attributes come from any gradient in the chain.
		if (Find(chain, "gradientUnits", null, static v => v is "userSpaceOnUse" or "objectBoundingBox") is { } units)
		{
			gradient.UserSpaceOnUse = units.Value == "userSpaceOnUse";
		}

		foreach (SvgElement e in chain)
		{
			if (e.GetAttribute("gradientTransform") is { } text && Geometry.SvgGeometryParser.ParseTransform(text) is { } transform)
			{
				gradient.GradientTransform = transform;
				break;
			}
		}

		if (Find(chain, "spreadMethod", null, static v => v is "pad" or "reflect" or "repeat") is { } spread)
		{
			gradient.Spread = spread.Value switch
			{
				"reflect" => SvgSpreadMethod.Reflect,
				"repeat" => SvgSpreadMethod.Repeat,
				_ => SvgSpreadMethod.Pad,
			};
		}

		// Geometry attributes only come from gradients of the same kind.
		string kind = isRadial ? "radialGradient" : "linearGradient";
		if (isRadial)
		{
			gradient.Cx = FindLength(chain, "cx", kind) ?? Half;
			gradient.Cy = FindLength(chain, "cy", kind) ?? Half;
			gradient.R = FindLength(chain, "r", kind) ?? Half;
			gradient.Fx = FindLength(chain, "fx", kind);
			gradient.Fy = FindLength(chain, "fy", kind);
			gradient.Fr = FindLength(chain, "fr", kind) ?? Zero;
		}
		else
		{
			gradient.X1 = FindLength(chain, "x1", kind) ?? Zero;
			gradient.Y1 = FindLength(chain, "y1", kind) ?? Zero;
			gradient.X2 = FindLength(chain, "x2", kind) ?? Full;
			gradient.Y2 = FindLength(chain, "y2", kind) ?? Zero;
		}

		// Stops come from the first element in the chain that has any.
		foreach (SvgElement e in chain)
		{
			if (ReadStops(e, out float[] offsets, out Color[] colors))
			{
				gradient.Offsets = offsets;
				gradient.Colors = colors;
				break;
			}
		}

		return gradient;
	}

	/// <summary>
	/// Returns true when the gradient is known to paint a single color (one stop, coincident linear end points,
	/// r = 0) without needing a bounding box or length context. <paramref name="color"/> is then that color.
	/// </summary>
	public bool TryGetStaticSolidColor(out Color color)
	{
		color = Color.Empty;
		if (this.Colors.Length == 0)
		{
			return false;
		}

		Color last = this.Colors[this.Colors.Length - 1];
		if (this.Colors.Length == 1)
		{
			color = last;
			return true;
		}

		bool user = this.UserSpaceOnUse;
		if (this.IsRadial)
		{
			if (this.R.Length.Value == 0f)
			{
				color = last;
				return true;
			}
		}
		else if (this.X1.StaticallyEquals(this.X2, user) && this.Y1.StaticallyEquals(this.Y2, user))
		{
			color = last;
			return true;
		}

		return false;
	}

	/// <summary>Renders the gradient over <paramref name="context"/>'s device bounds. See <see cref="SvgPaintServer.Render"/>.</summary>
	public SvgPixelBuffer? Render(in SvgPaintContext context)
	{
		Rectangle bounds = context.DeviceBounds;
		if (this.Colors.Length > 0 && (bounds.Width <= 0 || bounds.Height <= 0))
		{
			return new SvgPixelBuffer(Math.Max(0, bounds.Width), Math.Max(0, bounds.Height));
		}

		switch (this.Prepare(context, out Setup setup))
		{
			case SetupKind.Solid:
				return SvgPaintPixels.Solid(bounds.Size, SvgTint.Apply(setup.Solid, context.Tint), context.Opacity);
			case SetupKind.Linear:
			{
				var table = new SvgGradientColorTable(this.Offsets, SvgTint.Apply(this.Colors, context.Tint), this.LinearRgb, context.Opacity);
				var buffer = new SvgPixelBuffer(bounds.Width, bounds.Height);
				var shader = new LinearShader(setup.Inverse, setup.X1, setup.Y1, setup.Ux, setup.Uy, this.Spread, table, buffer, bounds);
				SvgPaintPixels.ForRows(bounds.Height, bounds.Width, shader.Row);
				return buffer;
			}

			case SetupKind.Radial:
			{
				var table = new SvgGradientColorTable(this.Offsets, SvgTint.Apply(this.Colors, context.Tint), this.LinearRgb, context.Opacity);
				var buffer = new SvgPixelBuffer(bounds.Width, bounds.Height);
				var radial = new RadialShader(setup.Inverse, setup.Fx, setup.Fy, setup.Fr, setup.Cx, setup.Cy, setup.R, this.Spread, table, buffer, bounds);
				SvgPaintPixels.ForRows(bounds.Height, bounds.Width, radial.Row);
				return buffer;
			}

			default:
				return null;
		}
	}

	/// <summary>
	/// Returns an engine paint source for the gradient (premultiplied device spans, <see cref="SvgPaintContext.Opacity"/>
	/// included), or null when the gradient cannot paint. <see cref="SvgPaintContext.DeviceBounds"/> is not used.
	/// </summary>
	public SvgSpanShader? CreateShader(in SvgPaintContext context)
	{
		switch (this.Prepare(context, out Setup setup))
		{
			case SetupKind.Solid:
				return new SvgSolidShader(SvgTint.Apply(setup.Solid, context.Tint), context.Opacity);
			case SetupKind.Linear:
				return new SvgLinearGradientShader(setup.Inverse, setup.X1, setup.Y1, setup.Ux, setup.Uy, this.Spread, this.GetLut(context.Opacity, context.Tint));
			case SetupKind.Radial:
				return new SvgRadialGradientShader(setup.Inverse, setup.Fx, setup.Fy, setup.Fr, setup.Cx, setup.Cy, setup.R, this.Spread, this.GetLut(context.Opacity, context.Tint));
			default:
				return null;
		}
	}

	/// <summary>
	/// Returns the gradient as a GDI+ brush for a metafile recording (whose records cannot hold an engine shader): a
	/// <see cref="LinearGradientBrush"/> or a <see cref="PathGradientBrush"/>, so the gradient stays vectors, or a
	/// <see cref="SolidBrush"/>. Returns null when no GDI+ brush paints the gradient over
	/// <paramref name="deviceBounds"/> as the shader does (a focal radius, or a radial gradient whose spread shows
	/// outside its circle there); the caller then records the shader's raster.
	/// </summary>
	/// <param name="context">The paint context (as for <see cref="CreateShader"/>).</param>
	/// <param name="deviceToWorld">The inverse of the world transform of the fill (device pixels to brush space).</param>
	/// <param name="deviceBounds">The device bounds of the painted shape.</param>
	/// <param name="paintsNothing">Set when the gradient paints nothing (no brush is needed either).</param>
	/// <returns>The brush, owned by the caller, or null.</returns>
	/// <remarks>
	/// Stops of the same opacity in sRGB map directly to blend entries; other intervals (linearRGB, or opacity changes,
	/// which SVG blends unpremultiplied) are sampled 16 times. A linear gradient with pad
	/// spread is stretched over the bounds (GDI+ tiles beyond the ends of a linear gradient) with the end colours
	/// repeated; reflect and repeat map to TileFlipX and Tile. A radial gradient is a path gradient over its circle with
	/// the focal point as centre point (both interpolate along the rays from the focal point, as SVG 1.1 defines); a
	/// path gradient paints nothing outside its path, which is the pad spread only when the circle covers the bounds or
	/// the last stop is transparent.
	/// </remarks>
	public Brush? CreateRecordingBrush(in SvgPaintContext context, Matrix3x2 deviceToWorld, RectangleF deviceBounds, out bool paintsNothing)
	{
		paintsNothing = false;
		SetupKind kind = this.Prepare(context, out Setup setup);
		if (kind == SetupKind.None)
		{
			paintsNothing = true;
			return null;
		}

		Color tint = context.Tint;
		float opacity = Math.Min(1f, Math.Max(0f, context.Opacity));
		if (kind == SetupKind.Solid)
		{
			Color solid = SvgTint.Apply(setup.Solid, tint);
			return new SolidBrush(Color.FromArgb((int)Math.Round(solid.A * opacity), solid.R, solid.G, solid.B));
		}

		if (!Matrix3x2.Invert(setup.Inverse, out Matrix3x2 toDevice))
		{
			return null;
		}

		// The corners of the shape's bounds in gradient space.
		Span<Vector2> corners = stackalloc Vector2[4];
		corners[0] = Vector2.Transform(new Vector2(deviceBounds.Left, deviceBounds.Top), setup.Inverse);
		corners[1] = Vector2.Transform(new Vector2(deviceBounds.Right, deviceBounds.Top), setup.Inverse);
		corners[2] = Vector2.Transform(new Vector2(deviceBounds.Right, deviceBounds.Bottom), setup.Inverse);
		corners[3] = Vector2.Transform(new Vector2(deviceBounds.Left, deviceBounds.Bottom), setup.Inverse);
		SvgGradientColorTable table = new(this.Offsets, SvgTint.Apply(this.Colors, tint), this.LinearRgb, opacity);
		using Matrix transform = new(toDevice * deviceToWorld);

		if (kind == SetupKind.Linear)
		{
			double lo = 0, hi = 1;
			WrapMode wrap = this.Spread switch
			{
				SvgSpreadMethod.Reflect => WrapMode.TileFlipX,
				SvgSpreadMethod.Repeat => WrapMode.Tile,
				_ => WrapMode.Tile,
			};
			if (this.Spread == SvgSpreadMethod.Pad)
			{
				foreach (Vector2 c in corners)
				{
					double t = ((c.X - setup.X1) * setup.Ux) + ((c.Y - setup.Y1) * setup.Uy);
					lo = Math.Min(lo, t);
					hi = Math.Max(hi, t);
				}
			}

			if (!(hi - lo < 1e6))
			{
				return null;
			}

			// The gradient vector is d = U / |U|^2 (U = d / |d|^2).
			double len2 = (setup.Ux * setup.Ux) + (setup.Uy * setup.Uy);
			double dx = setup.Ux / len2, dy = setup.Uy / len2;
			PointF start = new((float)(setup.X1 + (lo * dx)), (float)(setup.Y1 + (lo * dy)));
			PointF end = new((float)(setup.X1 + (hi * dx)), (float)(setup.Y1 + (hi * dy)));
			ColorBlend blend = this.SampleBlend(table, lo, hi, reverse: false, tint, opacity);
			LinearGradientBrush linear = new(start, end, blend.Colors[0], blend.Colors[blend.Colors.Length - 1])
			{
				InterpolationColors = blend,
				WrapMode = wrap,
				GammaCorrection = false,
			};
			linear.MultiplyTransform(transform, MatrixOrder.Append);
			return linear;
		}

		if (setup.Fr > 0f)
		{
			return null;
		}

		bool covered = true;
		foreach (Vector2 c in corners)
		{
			float ddx = c.X - setup.Cx, ddy = c.Y - setup.Cy;
			covered &= (ddx * ddx) + (ddy * ddy) <= setup.R * setup.R;
		}

		if (!covered && !(this.Spread == SvgSpreadMethod.Pad && this.Colors[this.Colors.Length - 1].A == 0))
		{
			return null;
		}

		// The circle and the focal point in brush (world) space: a path is flattened before the brush transform applies,
		// so a circle in gradient space (radius 0.5 in objectBoundingBox units) would become a polygon.
		using GraphicsPath circle = new();
		circle.AddEllipse(setup.Cx - setup.R, setup.Cy - setup.R, 2 * setup.R, 2 * setup.R);
		circle.Transform(transform);
		Vector2 focal = Vector2.Transform(new Vector2(setup.Fx, setup.Fy), toDevice * deviceToWorld);
		return new PathGradientBrush(circle)
		{
			CenterPoint = new PointF(focal.X, focal.Y),
			InterpolationColors = this.SampleBlend(table, 0, 1, reverse: true, tint, opacity),
			WrapMode = WrapMode.Clamp,
		};
	}

	/// <summary>
	/// The colour blend of the gradient for gradient parameters lo..hi mapped to blend positions 0..1 (reversed: 1..0,
	/// for path gradients, whose blend runs from the edge to the centre): the stop colours (a hard stop as two entries
	/// 1e-5 apart) and 15 samples of the colour table inside each interval that GDI+ would blend differently (in
	/// linearRGB, or between stops of different opacity).
	/// </summary>
	private ColorBlend SampleBlend(SvgGradientColorTable table, double lo, double hi, bool reverse, Color tint, float opacity)
	{
		Color[] stops = SvgTint.Apply(this.Colors, tint);
		List<double> ts = new();
		List<Color> colors = new();
		float[] px = new float[4];
		for (int i = 0; i < stops.Length; i++)
		{
			double t = Math.Min(1f, Math.Max(0f, this.Offsets[i]));
			// GDI+ blends premultiplied between blend entries; SVG blends unpremultiplied (a transparent stop still pulls the
			// hue towards its colour) and maybe in linearRGB: sample such intervals.
			if (i > 0 && (this.LinearRgb || stops[i].A != stops[i - 1].A))
			{
				double t0 = ts[ts.Count - 1];
				for (int k = 1; k < 16 && t > t0; k++)
				{
					double tk = t0 + ((t - t0) * k / 16.0);
					table.Write(tk, px, 0);
					float a = px[3];
					ts.Add(tk);
					colors.Add(a > 0 ? Color.FromArgb(ToByte(a), ToByte(px[0] / a), ToByte(px[1] / a), ToByte(px[2] / a)) : Color.Transparent);
				}
			}

			if (ts.Count > 0 && t <= ts[ts.Count - 1])
			{
				t = ts[ts.Count - 1] + 1e-5;
			}

			ts.Add(t);
			Color c = stops[i];
			colors.Add(Color.FromArgb((int)Math.Round(c.A * opacity), c.R, c.G, c.B));
		}

		double range = hi - lo;
		List<float> positions = ts.Select(t => (float)((t - lo) / range)).ToList();

		// the pad spread (and stops that do not reach 0 or 1): the end colours over the rest of 0..1.
		if (positions[0] > 0)
		{
			positions.Insert(0, 0);
			colors.Insert(0, colors[0]);
		}

		if (positions[positions.Count - 1] < 1)
		{
			positions.Add(1);
			colors.Add(colors[colors.Count - 1]);
		}

		for (int i = 1; i < positions.Count; i++)
		{
			positions[i] = Math.Min(1f, Math.Max(positions[i], positions[i - 1]));
		}

		positions[positions.Count - 1] = 1;
		if (reverse)
		{
			positions.Reverse();
			colors.Reverse();
			for (int i = 0; i < positions.Count; i++)
			{
				positions[i] = 1 - positions[i];
			}
		}

		return new ColorBlend { Positions = positions.ToArray(), Colors = colors.ToArray() };

		static int ToByte(float v) => (int)Math.Round(Math.Min(1f, Math.Max(0f, v)) * 255);
	}

	private SvgGradientLut GetLut(float opacity, Color tint)
	{
		SvgGradientLut? lut = this.lut;
		if (lut == null || lut.Opacity != opacity || this.lutTint != tint)
		{
			lut = this.lut = new SvgGradientLut(new SvgGradientColorTable(this.Offsets, SvgTint.Apply(this.Colors, tint), this.LinearRgb, opacity), this.Offsets, opacity);
			this.lutTint = tint;
		}

		return lut;
	}

	/// <summary>Resolves the geometry of the gradient in device space (shared by the float and the span paths).</summary>
	private SetupKind Prepare(in SvgPaintContext context, out Setup setup)
	{
		setup = default;
		if (this.Colors.Length == 0)
		{
			return SetupKind.None;
		}

		Color last = this.Colors[this.Colors.Length - 1];
		setup.Solid = last;
		if (this.Colors.Length == 1)
		{
			return SetupKind.Solid;
		}

		bool user = this.UserSpaceOnUse;
		Matrix3x2 toUser = this.GradientTransform;
		if (!user)
		{
			RectangleF bbox = context.ObjectBoundingBox;
			if (!(bbox.Width > 0f) || !(bbox.Height > 0f))
			{
				return SetupKind.None;
			}

			toUser *= new Matrix3x2(bbox.Width, 0f, 0f, bbox.Height, bbox.X, bbox.Y);
		}

		Matrix3x2 toDevice = toUser * context.UserToDevice;
		SvgLengthContext lengths = context.Lengths;

		if (!this.IsRadial)
		{
			float x1 = this.X1.Resolve(user, lengths, SvgLengthAxis.Horizontal);
			float y1 = this.Y1.Resolve(user, lengths, SvgLengthAxis.Vertical);
			float x2 = this.X2.Resolve(user, lengths, SvgLengthAxis.Horizontal);
			float y2 = this.Y2.Resolve(user, lengths, SvgLengthAxis.Vertical);
			double dx = (double)x2 - x1;
			double dy = (double)y2 - y1;
			double len2 = (dx * dx) + (dy * dy);
			if (!(len2 > 0.0) || double.IsInfinity(len2))
			{
				return SetupKind.Solid;
			}

			if (!Matrix3x2.Invert(toDevice, out Matrix3x2 inverse))
			{
				return SetupKind.None;
			}

			setup.Inverse = inverse;
			setup.X1 = x1;
			setup.Y1 = y1;
			setup.Ux = dx / len2;
			setup.Uy = dy / len2;
			return SetupKind.Linear;
		}

		float cx = this.Cx.Resolve(user, lengths, SvgLengthAxis.Horizontal);
		float cy = this.Cy.Resolve(user, lengths, SvgLengthAxis.Vertical);
		float r = this.R.Resolve(user, lengths, SvgLengthAxis.Other);
		float fx = this.Fx is { } fxLength ? fxLength.Resolve(user, lengths, SvgLengthAxis.Horizontal) : cx;
		float fy = this.Fy is { } fyLength ? fyLength.Resolve(user, lengths, SvgLengthAxis.Vertical) : cy;
		float fr = this.Fr.Resolve(user, lengths, SvgLengthAxis.Other);
		if (r < 0f || fr < 0f || float.IsNaN(r) || float.IsNaN(fr))
		{
			context.Warn(SvgWarningKind.InvalidValue, "A negative radius disables the radial gradient.", this.Element);
			return SetupKind.None;
		}

		if (r == 0f)
		{
			return SetupKind.Solid;
		}

		// SVG 1.1: a focal point outside the end circle is moved onto it (slightly inside, so the cone does not degenerate).
		double fdx = (double)fx - cx;
		double fdy = (double)fy - cy;
		double focalDistance = Math.Sqrt((fdx * fdx) + (fdy * fdy));
		double maxDistance = r * 0.999;
		if (focalDistance > maxDistance)
		{
			double k = maxDistance / focalDistance;
			fx = (float)(cx + (fdx * k));
			fy = (float)(cy + (fdy * k));
		}

		if (!Matrix3x2.Invert(toDevice, out Matrix3x2 radialInverse))
		{
			return SetupKind.None;
		}

		setup.Inverse = radialInverse;
		setup.Fx = fx;
		setup.Fy = fy;
		setup.Fr = fr;
		setup.Cx = cx;
		setup.Cy = cy;
		setup.R = r;
		return SetupKind.Radial;
	}

	/// <summary>Applies the spread method to a gradient parameter.</summary>
	internal static double ApplySpread(double t, SvgSpreadMethod spread)
	{
		switch (spread)
		{
			case SvgSpreadMethod.Repeat:
				return t - Math.Floor(t);
			case SvgSpreadMethod.Reflect:
				double m = t - (2.0 * Math.Floor(t / 2.0));
				return m > 1.0 ? 2.0 - m : m;
			default:
				return t < 0.0 ? 0.0 : t > 1.0 ? 1.0 : t;
		}
	}

	private static KeyValuePair<SvgElement, string>? Find(List<SvgElement> chain, string name, string? kind, Func<string, bool> valid)
	{
		foreach (SvgElement e in chain)
		{
			if ((kind is null || e.LocalName == kind) && e.GetAttribute(name) is { } value)
			{
				string trimmed = value.Trim();
				if (valid(trimmed))
				{
					return new KeyValuePair<SvgElement, string>(e, trimmed);
				}
			}
		}

		return null;
	}

	private static SvgPaintLength? FindLength(List<SvgElement> chain, string name, string kind)
	{
		foreach (SvgElement e in chain)
		{
			if (e.LocalName == kind && SvgLength.TryParse(e.GetAttribute(name), out SvgLength length))
			{
				return new SvgPaintLength(length, e.Style.FontSize);
			}
		}

		return null;
	}

	private static bool ReadStops(SvgElement element, out float[] offsets, out Color[] colors)
	{
		int count = 0;
		foreach (SvgElement child in element.ChildElements)
		{
			if (child.Is("stop"))
			{
				count++;
			}
		}

		offsets = new float[count];
		colors = new Color[count];
		if (count == 0)
		{
			return false;
		}

		int i = 0;
		float previous = 0f;
		foreach (SvgElement child in element.ChildElements)
		{
			if (!child.Is("stop"))
			{
				continue;
			}

			float offset = ParseOffset(child.GetAttribute("offset"));
			offset = Math.Max(offset, previous);
			previous = offset;
			offsets[i] = offset;

			ComputedStyle style = child.Style;
			Color stopColor = style.StopColor;
			float opacity = Math.Min(1f, Math.Max(0f, style.StopOpacity));
			int alpha = (int)Math.Round(stopColor.A * opacity);
			colors[i] = Color.FromArgb(alpha, stopColor.R, stopColor.G, stopColor.B);
			i++;
		}

		return true;
	}

	/// <summary>Parses a stop offset (number or percentage) clamped to 0..1; invalid values are 0.</summary>
	internal static float ParseOffset(string? text)
	{
		if (text is null)
		{
			return 0f;
		}

		string trimmed = text.Trim();
		float value;
		if (trimmed.EndsWith("%", StringComparison.Ordinal))
		{
			if (!SvgValueParser.TryParseNumber(trimmed.Substring(0, trimmed.Length - 1), out value))
			{
				return 0f;
			}

			value /= 100f;
		}
		else if (!SvgValueParser.TryParseNumber(trimmed, out value))
		{
			return 0f;
		}

		return value < 0f ? 0f : value > 1f ? 1f : value;
	}

	private enum SetupKind
	{
		None,
		Solid,
		Linear,
		Radial,
	}

	/// <summary>The device-space geometry of a gradient (see <see cref="Prepare"/>).</summary>
	private struct Setup
	{
		public Color Solid;
		public Matrix3x2 Inverse;
		public float X1;
		public float Y1;
		public double Ux;
		public double Uy;
		public float Fx;
		public float Fy;
		public float Fr;
		public float Cx;
		public float Cy;
		public float R;
	}

	/// <summary>Per-row evaluation of a linear gradient. The parameter t is affine in device space.</summary>
	private sealed class LinearShader
	{
		private readonly double tx;
		private readonly double ty;
		private readonly double t0;
		private readonly SvgSpreadMethod spread;
		private readonly SvgGradientColorTable table;
		private readonly SvgPixelBuffer buffer;
		private readonly Rectangle bounds;

		public LinearShader(Matrix3x2 inverse, float x1, float y1, double ux, double uy, SvgSpreadMethod spread, SvgGradientColorTable table, SvgPixelBuffer buffer, Rectangle bounds)
		{
			// g = device * inverse; t = (g - p1) · u, with u = d / |d|².
			this.tx = (inverse.M11 * ux) + (inverse.M12 * uy);
			this.ty = (inverse.M21 * ux) + (inverse.M22 * uy);
			this.t0 = ((inverse.M31 - x1) * ux) + ((inverse.M32 - y1) * uy);
			this.spread = spread;
			this.table = table;
			this.buffer = buffer;
			this.bounds = bounds;
		}

		public void Row(int row)
		{
			float[] data = this.buffer.Data;
			int width = this.bounds.Width;
			double py = this.bounds.Y + row + 0.5;
			double px = this.bounds.X + 0.5;
			double t = (this.tx * px) + (this.ty * py) + this.t0;
			int o = row * width * 4;
			for (int x = 0; x < width; x++, o += 4)
			{
				this.table.Write(ApplySpread(t + (this.tx * x), this.spread), data, o);
			}
		}
	}

	/// <summary>Per-row evaluation of a two-circle radial gradient (focal circle at t = 0, end circle at t = 1).</summary>
	private sealed class RadialShader
	{
		private readonly Matrix3x2 inverse;
		private readonly double fx;
		private readonly double fy;
		private readonly double fr;
		private readonly double cdx;
		private readonly double cdy;
		private readonly double dr;
		private readonly double a;
		private readonly SvgSpreadMethod spread;
		private readonly SvgGradientColorTable table;
		private readonly SvgPixelBuffer buffer;
		private readonly Rectangle bounds;

		public RadialShader(Matrix3x2 inverse, float fx, float fy, float fr, float cx, float cy, float r, SvgSpreadMethod spread, SvgGradientColorTable table, SvgPixelBuffer buffer, Rectangle bounds)
		{
			this.inverse = inverse;
			this.fx = fx;
			this.fy = fy;
			this.fr = fr;
			this.cdx = (double)cx - fx;
			this.cdy = (double)cy - fy;
			this.dr = (double)r - fr;
			this.a = (this.cdx * this.cdx) + (this.cdy * this.cdy) - (this.dr * this.dr);
			this.spread = spread;
			this.table = table;
			this.buffer = buffer;
			this.bounds = bounds;
		}

		public void Row(int row)
		{
			float[] data = this.buffer.Data;
			int width = this.bounds.Width;
			Matrix3x2 m = this.inverse;
			double py = this.bounds.Y + row + 0.5;
			double px0 = this.bounds.X + 0.5;
			double gx = (px0 * m.M11) + (py * m.M21) + m.M31 - this.fx;
			double gy = (px0 * m.M12) + (py * m.M22) + m.M32 - this.fy;
			double a = this.a;
			bool linear = Math.Abs(a) < 1e-9 * Math.Max(1.0, this.dr * this.dr);
			int o = row * width * 4;
			for (int x = 0; x < width; x++, o += 4, gx += m.M11, gy += m.M12)
			{
				// |p - c(t)| = r(t) with c(t) = f + t·(c - f), r(t) = fr + t·(r - fr):
				// a·t² − 2·b·t + c = 0 with a = |cd|² − dr², b = pd·cd + fr·dr, c = |pd|² − fr².
				double b = (gx * this.cdx) + (gy * this.cdy) + (this.fr * this.dr);
				double c = (gx * gx) + (gy * gy) - (this.fr * this.fr);
				double t;
				if (linear)
				{
					if (b == 0.0)
					{
						continue;
					}

					t = c / (2.0 * b);
					if (this.fr + (t * this.dr) < 0.0)
					{
						continue;
					}
				}
				else
				{
					double disc = (b * b) - (a * c);
					if (disc < 0.0)
					{
						continue;
					}

					double sq = Math.Sqrt(disc);
					double t1 = (b + sq) / a;
					double t2 = (b - sq) / a;
					double hi = Math.Max(t1, t2);
					double lo = Math.Min(t1, t2);
					if (this.fr + (hi * this.dr) >= 0.0)
					{
						t = hi;
					}
					else if (this.fr + (lo * this.dr) >= 0.0)
					{
						t = lo;
					}
					else
					{
						continue;
					}
				}

				this.table.Write(ApplySpread(t, this.spread), data, o);
			}
		}
	}
}
