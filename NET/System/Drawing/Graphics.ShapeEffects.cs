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
	private bool CanCalculateShapes => Engine.DrawingExtras.Used && Engine.PixelAccelerator.Current is not null && this.recorder is null && this.Antialias;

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

	private float GetDeviceBlur(in Matrix3x2 toDevice)
	{
		float deviation = this.blurRadius > 0F ? this.blurRadius * MathF.Sqrt(Math.Abs(toDevice.GetDeterminant())) : 0F;
		return deviation > 0.01F ? Math.Min(deviation, Imaging.ImageEffects.MaxBlurRadius) : 0F;
	}

	/// <summary>Returns the width in pixels of a pen that draws one solid line along the centre of the shape.</summary>
	private bool TryGetLine(Pen pen, in Matrix3x2 toDevice, out float width)
	{
		width = 0F;
		pen.FillDescription(this.PenDescription);
		Engine.Geometry.PenDescription d = this.PenDescription;
		float x = (toDevice.M11 * toDevice.M11) + (toDevice.M12 * toDevice.M12), y = (toDevice.M21 * toDevice.M21) + (toDevice.M22 * toDevice.M22);
		if (d.DashStyle != Engine.Geometry.DashPatternStyle.Solid || d.CompoundArray != null || d.Alignment != Engine.Geometry.PenAlign.Center || !d.Transform.IsIdentity
			|| !(Math.Abs(x - y) <= 1e-3F * x) || !(Math.Abs((toDevice.M11 * toDevice.M21) + (toDevice.M12 * toDevice.M22)) <= 1e-3F * x))
		{
			return false;
		}

		width = Math.Max(pen.Width * MathF.Sqrt(x), 1F);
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
