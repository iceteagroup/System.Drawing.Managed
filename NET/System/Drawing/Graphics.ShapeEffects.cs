// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Raster;
using System.Numerics;

namespace System.Drawing;

/// <content>Glows: blurred shapes and colours that are added.</content>
public sealed partial class Graphics
{
	private bool additiveBlending;
	private float blurRadius;
	private bool effectsHeld;

	/// <summary>What <see cref="GetCompositor"/> applies of the effects.</summary>
	private enum ShapeEffects
	{
		None,
		Blending,
		All,
	}

	/// <summary>
	/// Gets or sets a value indicating whether colours are added to the pixels instead of being drawn over them, as light
	/// is: overlapping glows get brighter. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// Every premultiplied channel of a pixel, alpha included, becomes its sum with the colour times the coverage, at most
	/// 255 (<c>plus-lighter</c> of CSS, <c>SKBlendMode.Plus</c> of SkiaSharp). It applies to shapes, text and images, but
	/// not to <see cref="Clear"/>; <see cref="CompositingMode"/> and <see cref="CompositingQuality"/> then have no effect.
	/// The value is saved and restored with the state of the <see cref="Graphics"/>. Metafiles, PDF pages and printers do
	/// not support it.
	/// </remarks>
	public bool AdditiveBlending
	{
		get => this.additiveBlending;
		set
		{
			this.ThrowIfDisposed();
			this.additiveBlending = value;
			Engine.DrawingExtras.Used |= value;
		}
	}

	/// <summary>
	/// Gets or sets the radius of the blur of everything that is filled, stroked or written, in world units: the standard
	/// deviation of a Gaussian, as in <see cref="Imaging.ImageEffects"/>. 0, the default, draws sharp shapes. This is an
	/// extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The coverage of a shape is blurred, and the brush paints through it: a gradient keeps its colours. The glow of a line
	/// is the line drawn with a blur, then once more without; <see cref="AdditiveBlending"/> makes glows add up. A text is
	/// blurred as a whole. The clip applies after the blur. Images, colour glyphs and <see cref="Clear"/> stay sharp.
	/// </para>
	/// <para>
	/// The world transformation scales the radius, by the square root of its determinant when it scales both axes
	/// differently. The value is saved and restored with the state of the <see cref="Graphics"/>. Metafiles, PDF pages and
	/// printers do not support it.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
	public float BlurRadius
	{
		get => this.blurRadius;
		set
		{
			this.ThrowIfDisposed();
			if (!(value >= 0))
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The radius must be 0 or more.");
			}

			this.blurRadius = value;
			Engine.DrawingExtras.Used |= value > 0;
		}
	}

	/// <summary>
	/// Gets a value indicating whether <see cref="TryFillShape"/> and the like are worth a call: only the GPU package
	/// calculates shapes.
	/// </summary>
	private bool CanCalculateShapes => this.IsGpuCanvas && this.Antialias;

	/// <summary>
	/// Gets the same for <see cref="FillEllipse(Brush, float, float, float, float)"/>: under a wide blur, nobody can see
	/// whether the edge of an ellipse was smooth.
	/// </summary>
	private bool CanCalculateEllipses => this.IsGpuCanvas && (this.Antialias || (this.blurRadius > 0F && this.GetDeviceBlur(this.GetWorldToDevice()) >= 16F));

	private bool IsGpuCanvas => Engine.DrawingExtras.Used && Engine.PixelAccelerator.Current is not null && this.recorder is null;

	/// <summary>Draws a shadow as a shape with a blur, when the GPU package draws: a layer for it would take longer.</summary>
	/// <param name="shape">The shape.</param>
	/// <param name="color">The colour.</param>
	/// <param name="radius">The standard deviation of the blur, in world units.</param>
	/// <param name="offset">The offset, in world units.</param>
	/// <returns><see langword="false"/> when nothing was drawn.</returns>
	internal bool TryDrawShadow(GraphicsPath shape, Color color, float radius, PointF offset)
	{
		if (!this.IsGpuCanvas || this.additiveBlending || this.CompositingMode != Drawing2D.CompositingMode.SourceOver || this.CompositingQuality == Drawing2D.CompositingQuality.GammaCorrected
			|| !this.GetCompositor(this.FillPixelCenter).HasShapes)
		{
			return false;
		}

		GraphicsState state = this.Save();
		try
		{
			this.BlurRadius = radius;
			this.TranslateTransform(offset.X, offset.Y);
			using SolidBrush brush = new(color);
			if (!TryGetEllipse(shape, out RectangleF ellipse) || !this.CanCalculateEllipses || !this.TryFillShape(brush, ellipse, ellipse.Size))
			{
				this.FillPath(brush, shape);
			}
		}
		finally
		{
			this.Restore(state);
		}

		return true;
	}

	/// <summary>Returns the rectangle of a path that is what <see cref="GraphicsPath.AddEllipse(RectangleF)"/> adds.</summary>
	private static bool TryGetEllipse(GraphicsPath path, out RectangleF ellipse)
	{
		ellipse = default;
		if (path.PointCount != 13)
		{
			return false;
		}

		Engine.Geometry.PathGeometry geometry = path.ToGeometry();
		ReadOnlySpan<PointF> points = geometry.Points;
		ellipse = RectangleF.FromLTRB(Math.Min(points[0].X, points[6].X), Math.Min(points[3].Y, points[9].Y), Math.Max(points[0].X, points[6].X), Math.Max(points[3].Y, points[9].Y));
		if (!(ellipse.Width > 0F) || !(ellipse.Height > 0F))
		{
			return false;
		}

		using GraphicsPath added = new();
		added.AddEllipse(ellipse);
		Engine.Geometry.PathGeometry expected = added.ToGeometry();
		if (!geometry.Types.SequenceEqual(expected.Types))
		{
			return false;
		}

		float tolerance = Math.Max(ellipse.Width, ellipse.Height) * 1e-5F;
		for (int i = 0; i < points.Length; i++)
		{
			if (!(Math.Abs(points[i].X - expected.Points[i].X) <= tolerance) || !(Math.Abs(points[i].Y - expected.Points[i].Y) <= tolerance))
			{
				return false;
			}
		}

		return true;
	}

	private void SetEffects(Compositor compositor, ShapeEffects effects)
	{
		float deviation = 0F;
		if (effects == ShapeEffects.All && this.blurRadius > 0F)
		{
			deviation = Math.Min(Imaging.ImageEffects.MaxBlurRadius, this.blurRadius * MathF.Sqrt(Math.Abs(this.GetWorldToDevice().GetDeterminant())));
			if (!(deviation > 0.01F))
			{
				deviation = 0F;
			}
		}

		compositor.SetEffects(effects != ShapeEffects.None && this.additiveBlending, deviation, this.effectsHeld);
	}

	/// <summary>Blurs the shapes up to <see cref="ReleaseEffects"/> together, where they have the same colour.</summary>
	/// <returns>Whether <see cref="ReleaseEffects"/> has to draw them.</returns>
	private bool HoldEffects(Compositor? compositor)
	{
		if (this.blurRadius == 0F || this.effectsHeld)
		{
			return false;
		}

		this.effectsHeld = true;
		compositor?.HoldEffects();
		return true;
	}

	private void ReleaseEffects(bool held)
	{
		if (held)
		{
			this.effectsHeld = false;
			this.compositor?.ReleaseEffects();
		}
	}

	/// <summary>Fills a rectangle with round corners whose coverage the GPU calculates.</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="corner">Twice the radii of the corners: the size of the rectangle for an ellipse.</param>
	/// <returns><see langword="false"/> when nothing was drawn.</returns>
	private bool TryFillShape(Brush brush, RectangleF rect, SizeF corner)
	{
		Matrix3x2 toDevice = this.GetWorldToDevice();
		if (!TryGetBox(toDevice, rect, corner, this.FillPixelCenter, out CanvasShape box))
		{
			return false;
		}

		Compositor compositor = this.GetCompositor(this.FillPixelCenter);
		return compositor.HasShapes && (!this.SetSource(compositor, brush, toDevice) || compositor.TryFillShape(new CanvasShape
		{
			Center = box.Center,
			Axis = box.Axis,
			Half = box.Half,
			Radii = box.Radii,
			Deviation = this.GetDeviceBlur(toDevice),
		}));
	}

	/// <summary>Strokes a rectangle with round corners; see <see cref="TryFillShape"/>.</summary>
	private bool TryStrokeShape(Pen pen, RectangleF rect, SizeF corner)
	{
		Matrix3x2 toDevice = this.GetWorldToDevice();
		if (!TryGetBox(toDevice, rect, corner, this.StrokePixelCenter, out CanvasShape box) || !this.TryGetLine(pen, toDevice, out float width))
		{
			return false;
		}

		LineJoin join = pen.LineJoin;
		bool sharp = box.Radii == Vector2.Zero && join is LineJoin.Miter or LineJoin.MiterClipped;
		if (box.Radii == Vector2.Zero && (join == LineJoin.Bevel || (sharp && pen.MiterLimit < 1.5F)))
		{
			return false;
		}

		Compositor compositor = this.GetCompositor(this.StrokePixelCenter);
		var half = new Vector2(width / 2);
		return compositor.HasShapes && (!this.SetSource(compositor, pen.StrokeBrush, toDevice) || compositor.TryFillShape(new CanvasShape
		{
			Center = box.Center,
			Axis = box.Axis,
			Half = box.Half + half,
			Radii = sharp ? Vector2.Zero : box.Radii + half,
			Line = width,
			HoleRadii = Vector2.Max(box.Radii - half, Vector2.Zero),
			Deviation = this.GetDeviceBlur(toDevice),
		}));
	}

	/// <summary>Strokes a line; see <see cref="TryFillShape"/>.</summary>
	private bool TryStrokeLine(Pen pen, PointF from, PointF to)
	{
		Matrix3x2 toDevice = this.GetWorldToDevice();
		if (!this.TryGetLine(pen, toDevice, out float width) || pen.StartCap != pen.EndCap || pen.StartCap is not (LineCap.Flat or LineCap.Round or LineCap.Square))
		{
			return false;
		}

		Vector2 a = Vector2.Transform(from.ToVector2(), toDevice), b = Vector2.Transform(to.ToVector2(), toDevice), along = b - a;
		float length = along.Length();
		if (!(length > 1e-3F) || !MathCompat.IsFinite(length))
		{
			return false;
		}

		// A line thinner than a pixel is drawn one pixel wide, without caps.
		float half = width / 2, cap = pen.StartCap == LineCap.Flat || pen.Width * DeviceScale(toDevice) < 1F ? 0F : half;
		Compositor compositor = this.GetCompositor(this.StrokePixelCenter);
		return compositor.HasShapes && (!this.SetSource(compositor, pen.StrokeBrush, toDevice) || compositor.TryFillShape(new CanvasShape
		{
			Center = ((a + b) / 2) + new Vector2(0.5F - this.StrokePixelCenter),
			Axis = along / length,
			Half = new Vector2((length / 2) + cap, half),
			Radii = pen.StartCap == LineCap.Round && cap > 0 ? new Vector2(half) : Vector2.Zero,
			Deviation = this.GetDeviceBlur(toDevice),
		}));
	}

	/// <summary>Strokes lines and curves; see <see cref="TryFillShape"/>.</summary>
	/// <param name="geometry">The path, in world coordinates.</param>
	/// <param name="compositor">The compositor, with the brush of the pen.</param>
	/// <param name="toDevice">The transformation.</param>
	/// <returns><see langword="false"/> when nothing was drawn: the pen or a point needs the outline of the stroke.</returns>
	private bool TryStrokeGeometry(Engine.Geometry.PenDescription pen, Engine.Geometry.PathGeometry geometry, Compositor compositor, in Matrix3x2 toDevice)
	{
		// What the recording takes for one shape is limited.
		const int MaximumPoints = 1 << 15;
		if (!compositor.HasShapes || geometry.Count > MaximumPoints || !TryGetWidth(pen, toDevice, out float device)
			|| pen.StartCap != pen.EndCap || pen.StartCap is not (Engine.Geometry.CapStyle.Flat or Engine.Geometry.CapStyle.Round or Engine.Geometry.CapStyle.Square))
		{
			return false;
		}

		// A line of up to a pixel is drawn one pixel wide, without caps and joins.
		bool thin = device <= 1F, miter = !thin && pen.LineJoin is Engine.Geometry.JoinStyle.Miter or Engine.Geometry.JoinStyle.MiterClipped;
		if (!thin && !miter && pen.LineJoin != Engine.Geometry.JoinStyle.Round)
		{
			return false;
		}

		float half = Math.Max(device, 1F) / 2, limit = Math.Max(1F, MathCompat.IsFinite(pen.MiterLimit) ? pen.MiterLimit : 10F);
		Engine.Geometry.Polylines lines = this.Scratch.StrokeOutline;
		lines.Clear();
		Engine.Geometry.PathFlattener.ToPolylines(geometry, toDevice, FlatteningTolerance, lines, half);
		if (lines.PointCount > 2 * MaximumPoints || !CanStroke(lines, miter, limit, out float reach))
		{
			return false;
		}

		return compositor.TryStroke(lines, new CanvasStroke
		{
			Half = half,
			Cap = thin || pen.StartCap == Engine.Geometry.CapStyle.Flat ? 0F : half,
			RoundCaps = !thin && pen.StartCap == Engine.Geometry.CapStyle.Round,
			Miter = miter,
			Reach = reach,
			Offset = new Vector2(0.5F - this.StrokePixelCenter),
		});
	}

	/// <summary>Returns whether every figure is a line with joins that the GPU calculates, and how far they reach.</summary>
	private static bool CanStroke(Engine.Geometry.Polylines lines, bool miter, float limit, out float reach)
	{
		// The cosine of the angle from which on a miter is longer than its limit.
		float least = (2F / (limit * limit)) - 1F, cosine = 1F;
		reach = 1F;
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> points = lines.GetFigure(f);
			bool closed = lines.IsClosed(f);
			Vector2 before = points[0].ToVector2(), direction = default, first = default;
			int segments = 0;
			for (int i = 1; i <= points.Length; i++)
			{
				if (i == points.Length && !closed)
				{
					break;
				}

				Vector2 next = points[i == points.Length ? 0 : i].ToVector2(), along = next - before;
				float square = along.LengthSquared();

				// Coordinates far outside have no precision left.
				if (!(square < 1e9F) || !(Math.Abs(next.X) + Math.Abs(next.Y) < 1e6F))
				{
					return false;
				}

				if (square < CanvasStroke.Shortest)
				{
					continue;
				}

				if (miter)
				{
					along /= MathF.Sqrt(square);
					if (segments == 0)
					{
						first = along;
					}
					else
					{
						cosine = Math.Min(cosine, Vector2.Dot(direction, along));
					}

					direction = along;
				}

				segments++;
				before = next;
			}

			if (segments < (closed ? 3 : 1))
			{
				return false;
			}

			if (closed && miter)
			{
				cosine = Math.Min(cosine, Vector2.Dot(direction, first));
			}
		}

		if (!miter)
		{
			return true;
		}

		reach = 1F / MathF.Sqrt(Math.Max((1F + cosine) / 2F, 1e-6F));
		return cosine > least;
	}

	private float GetDeviceBlur(in Matrix3x2 toDevice)
	{
		float deviation = this.blurRadius > 0F ? this.blurRadius * MathF.Sqrt(Math.Abs(toDevice.GetDeterminant())) : 0F;
		return deviation > 0.01F ? Math.Min(deviation, Imaging.ImageEffects.MaxBlurRadius) : 0F;
	}

	/// <summary>Returns the width in pixels of a pen that draws one solid line along the centre of the shape.</summary>
	private bool TryGetLine(Pen pen, in Matrix3x2 toDevice, out float width)
	{
		pen.FillDescription(this.PenDescription);
		bool solid = TryGetWidth(this.PenDescription, toDevice, out width);
		width = Math.Max(width, 1F);
		return solid;
	}

	private static bool TryGetWidth(Engine.Geometry.PenDescription d, in Matrix3x2 toDevice, out float width)
	{
		width = 0F;
		float x = (toDevice.M11 * toDevice.M11) + (toDevice.M12 * toDevice.M12), y = (toDevice.M21 * toDevice.M21) + (toDevice.M22 * toDevice.M22);
		if (d.DashStyle != Engine.Geometry.DashPatternStyle.Solid || d.CompoundArray != null || d.Alignment != Engine.Geometry.PenAlign.Center || !d.Transform.IsIdentity
			|| !(Math.Abs(x - y) <= 1e-3F * x) || !(Math.Abs((toDevice.M11 * toDevice.M21) + (toDevice.M12 * toDevice.M22)) <= 1e-3F * x))
		{
			return false;
		}

		width = Math.Abs(d.Width) * MathF.Sqrt(x);
		return MathCompat.IsFinite(width);
	}

	/// <summary>Maps a rectangle to a box, if the transformation leaves its corners square.</summary>
	private static bool TryGetBox(in Matrix3x2 toDevice, RectangleF rect, SizeF corner, float pixelCenter, out CanvasShape box)
	{
		box = default;
		if (!(rect.Width > 0 && rect.Height > 0) || !(corner.Width >= 0 && corner.Height >= 0) || corner.Width > rect.Width || corner.Height > rect.Height)
		{
			return false;
		}

		Vector2 x = new(toDevice.M11, toDevice.M12), y = new(toDevice.M21, toDevice.M22);
		float scaleX = x.Length(), scaleY = y.Length();
		if (!(scaleX > 0 && scaleY > 0) || !(Math.Abs(Vector2.Dot(x, y)) <= 1e-3F * scaleX * scaleY))
		{
			return false;
		}

		var scale = new Vector2(scaleX / 2, scaleY / 2);
		Vector2 center = Vector2.Transform(new Vector2(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)), toDevice) + new Vector2(0.5F - pixelCenter);
		if (!MathCompat.IsFinite(center.X + center.Y) || !MathCompat.IsFinite((rect.Width * scaleX) + (rect.Height * scaleY)))
		{
			return false;
		}

		box = new CanvasShape
		{
			Center = center,
			Axis = x / scaleX,
			Half = new Vector2(rect.Width, rect.Height) * scale,
			Radii = corner.Width == 0 || corner.Height == 0 ? Vector2.Zero : new Vector2(corner.Width, corner.Height) * scale,
		};
		return true;
	}
}
