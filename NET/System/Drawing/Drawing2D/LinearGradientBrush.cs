// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Engine.Paint;
using System.Numerics;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a <see cref="Brush" /> with a linear gradient. This class cannot be inherited.
/// </summary>
public class LinearGradientBrush : Brush
{
	private Matrix3x2 transform;
	private Blend blend;
	private ColorBlend? interpolationColors;
	private Color[] linearColors = [];
	private WrapMode wrapMode;

	// The description of the last paint and the ramp inputs it was made from: the next paint with the same colours,
	// blend, interpolation colours and gamma correction shares its colour tables. Every setter replaces those inputs
	// (the arrays are copied in and out), so reference equality identifies an unchanged ramp.
	private RampCache? rampCache;
	private PaintCache? paintCache;

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush" /> class with the specified points and colors.
	/// </summary>
	/// <param name="point1">A <see cref="PointF" /> structure that represents the starting point of the linear gradient.</param>
	/// <param name="point2">A <see cref="PointF" /> structure that represents the endpoint of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color of the linear gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color of the linear gradient.</param>
	/// <exception cref="OutOfMemoryException"><paramref name="point1" /> and <paramref name="point2" /> are the same point
	/// (<see cref="System.Runtime.InteropServices.ExternalException"/> on .NET 10 and later).</exception>
	public LinearGradientBrush(PointF point1, PointF point2, Color color1, Color color2)
		: base(BrushType.LinearGradient, false)
	{
		if (point1 == point2)
		{
			// GDI+ fails with OutOfMemory when both points are the same.
			throw GdiPlusStatus.OutOfMemory(null);
		}

		// GDI+ uses the bounding box of the two points as the gradient rectangle. When the points
		// are on a horizontal or vertical line, the rectangle is made square around that line.
		RectangleF rect = RectangleF.FromLTRB(
			MathF.Min(point1.X, point2.X),
			MathF.Min(point1.Y, point2.Y),
			MathF.Max(point1.X, point2.X),
			MathF.Max(point1.Y, point2.Y));

		if (rect.Width == 0)
		{
			rect.X -= rect.Height / 2F;
			rect.Width = rect.Height;
		}
		else if (rect.Height == 0)
		{
			rect.Y -= rect.Width / 2F;
			rect.Height = rect.Width;
		}

		this.Rectangle = rect;
		this.LinearColors = [color1, color2];
		this.blend = DefaultBlend();
		this.wrapMode = WrapMode.Tile;
		this.transform = ComputeTransform(rect, MathF.Atan2(point2.Y - point1.Y, point2.X - point1.X));
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush" /> class with the specified points and colors.
	/// </summary>
	/// <param name="point1">A <see cref="Point" /> structure that represents the starting point of the linear gradient.</param>
	/// <param name="point2">A <see cref="Point" /> structure that represents the endpoint of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color of the linear gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color of the linear gradient.</param>
	public LinearGradientBrush(Point point1, Point point2, Color color1, Color color2)
		: this((PointF)point1, (PointF)point2, color1, color2)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation mode.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="linearGradientMode">
	/// A <see cref="LinearGradientMode" /> enumeration element that specifies the orientation of the gradient.
	/// The orientation determines the starting and ending points of the gradient.
	/// For example, <see langword="LinearGradientMode.ForwardDiagonal" /> specifies that the starting point is the
	/// upper-left corner of the rectangle and the ending point is the lower-right corner of the rectangle.
	/// </param>
	public LinearGradientBrush(RectangleF rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
		: this(rect, color1, color2, ToAngle(linearGradientMode), true, true)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and orientation.
	/// </summary>
	/// <param name="rect">A <see cref="T:System.Drawing.Rectangle" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="linearGradientMode">
	/// A <see cref="LinearGradientMode" /> enumeration element that specifies the orientation of the gradient.
	/// The orientation determines the starting and ending points of the gradient.
	/// For example, <see langword="LinearGradientMode.ForwardDiagonal" /> specifies that the starting point is the
	/// upper-left corner of the rectangle and the ending point is the lower-right corner of the rectangle.
	/// </param>
	public LinearGradientBrush(Rectangle rect, Color color1, Color color2, LinearGradientMode linearGradientMode)
		: this((RectangleF)rect, color1, color2, linearGradientMode)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="angle">The angle, measured in degrees clockwise from the x-axis, of the gradient's orientation line.</param>
	public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle)
		: this(rect, color1, color2, angle, true)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.
	/// </summary>
	/// <param name="rect">A <see cref="T:System.Drawing.Rectangle" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="angle">The angle, measured in degrees clockwise from the x-axis, of the gradient's orientation line.</param>
	public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle)
		: this((RectangleF)rect, color1, color2, angle)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.
	/// </summary>
	/// <param name="rect">A <see cref="RectangleF" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="angle">The angle, measured in degrees clockwise from the x-axis, of the gradient's orientation line.</param>
	/// <param name="isAngleScalable">
	/// Set to <see langword="true" /> to specify that the angle is affected by the transform associated with
	/// this <see cref="LinearGradientBrush" />; otherwise, <see langword="false" />.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="rect" /> has a width or height of 0.</exception>
	public LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle, bool isAngleScalable)
		: this(rect, color1, color2, angle, isAngleScalable, false)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class.
	/// </summary>
	/// <remarks>
	/// GDI+ goldens: the angle given to the angle constructors is used as is in the brush transformation
	/// (<paramref name="isAngleScalable"/> only matters when the brush transformation is changed later), while the
	/// diagonal <see cref="LinearGradientMode"/> values follow the diagonal of the rectangle (the angle is scaled).
	/// </remarks>
	/// <param name="rect">The gradient rectangle.</param>
	/// <param name="color1">The start colour.</param>
	/// <param name="color2">The end colour.</param>
	/// <param name="angle">The angle in degrees.</param>
	/// <param name="isAngleScalable">Whether a later brush transformation scales the angle.</param>
	/// <param name="scaleAngle">Whether the angle is scaled to the rectangle now (diagonal modes).</param>
	private LinearGradientBrush(RectangleF rect, Color color1, Color color2, float angle, bool isAngleScalable, bool scaleAngle)
		: base(BrushType.LinearGradient, false)
	{
		_ = isAngleScalable;
		if (rect.Width == 0 || rect.Height == 0)
		{
			throw new ArgumentException($"Rectangle '{rect}' cannot have a width or height equal to 0.", nameof(rect));
		}

		double radians = angle % 360D;
		if (radians < 0)
		{
			radians += 360D;
		}

		radians *= Math.PI / 180D;

		if (scaleAngle)
		{
			// The angle is defined in the unit square that is stretched to the rectangle,
			// so the lines of equal color keep their orientation relative to the rectangle.
			radians = Math.Atan2(Math.Sin(radians) * rect.Width, Math.Cos(radians) * rect.Height);
		}

		this.Rectangle = rect;
		this.LinearColors = [color1, color2];
		this.blend = DefaultBlend();
		this.wrapMode = WrapMode.Tile;
		this.transform = ComputeTransform(rect, (float)radians);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LinearGradientBrush"/> class based on a rectangle, starting and ending colors, and an orientation angle.
	/// </summary>
	/// <param name="rect">A <see cref="T:System.Drawing.Rectangle" /> structure that specifies the bounds of the linear gradient.</param>
	/// <param name="color1">A <see cref="Color" /> structure that represents the starting color for the gradient.</param>
	/// <param name="color2">A <see cref="Color" /> structure that represents the ending color for the gradient.</param>
	/// <param name="angle">The angle, measured in degrees clockwise from the x-axis, of the gradient's orientation line.</param>
	/// <param name="isAngleScalable">
	/// Set to <see langword="true" /> to specify that the angle is affected by the transform associated with
	/// this <see cref="LinearGradientBrush" />; otherwise, <see langword="false" />.
	/// </param>
	public LinearGradientBrush(Rectangle rect, Color color1, Color color2, float angle, bool isAngleScalable)
		: this((RectangleF)rect, color1, color2, angle, isAngleScalable)
	{
	}

	private LinearGradientBrush(LinearGradientBrush other)
		: base(BrushType.LinearGradient, false)
	{
		this.Rectangle = other.Rectangle;
		this.LinearColors = [.. other.LinearColors];
		this.GammaCorrection = other.GammaCorrection;
		this.transform = other.transform;
		this.blend = new(other.blend.Factors.Length)
		{
			Factors = [.. other.blend.Factors],
			Positions = [.. other.blend.Positions]
		};
		this.interpolationColors = other.interpolationColors is null
			? null
			: new(other.interpolationColors.Colors.Length)
			{
				Colors = [.. other.interpolationColors.Colors],
				Positions = [.. other.interpolationColors.Positions]
			};
		this.wrapMode = other.wrapMode;
	}

	/// <summary>
	/// Gets or sets the starting and ending colors of the gradient.
	/// </summary>
	/// <returns>An array of two <see cref="Color" /> structures that represents the starting and ending colors of the gradient.</returns>
	/// <remarks>As in GDI+, the getter returns a copy and the setter copies the array.</remarks>
	public Color[] LinearColors
	{
		get => (Color[])this.linearColors.Clone();
		set => this.linearColors = (Color[])value.Clone();
	}

	/// <summary>
	/// Gets a rectangular region that defines the starting and ending points of the gradient.
	/// </summary>
	/// <returns>A <see cref="RectangleF" /> structure that specifies the starting and ending points of the gradient.</returns>
	public RectangleF Rectangle
	{
		get;
	}

	/// <summary>
	/// Gets or sets a value indicating whether gamma correction is enabled for this <see cref="LinearGradientBrush" />.
	/// </summary>
	/// <returns>The value is <see langword="true" /> if gamma correction is enabled for this <see cref="LinearGradientBrush" />; otherwise, <see langword="false" />.</returns>
	public bool GammaCorrection { get; set; }

	/// <summary>
	/// Gets or sets a <see cref="Drawing2D.Blend" /> that specifies positions and factors that define a custom falloff for the gradient.
	/// </summary>
	/// <returns>A <see cref="Drawing2D.Blend" /> that represents a custom falloff for the gradient.</returns>
	/// <remarks>As in GDI+, the getter returns a copy and the setter copies the blend and its arrays.</remarks>
	/// <exception cref="ArgumentException">The factors or the positions are <see langword="null"/> (GDI+ InvalidParameter).</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The factors and the positions have different lengths (.NET 8: System.Drawing.Common 8.0; on .NET 9
	/// <see cref="ArgumentException"/>, as System.Drawing.Common 9.0 throws).
	/// </exception>
	public Blend Blend
	{
		get => this.blend.Copy();
		set
		{
			Arguments.ThrowIfNull(value);
			if (value.Factors == null || value.Positions == null)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			if (value.Factors.Length != value.Positions.Length)
			{
				// System.Drawing.Common 8.0 throws ArgumentOutOfRangeException, 9.0 ArgumentException (goldens
				// brushes/linear-interpolation-invalid).
#if NET9_0_OR_GREATER
				throw new ArgumentException("The factors and the positions of the blend have different lengths.", nameof(value));
#else
				throw new ArgumentOutOfRangeException(nameof(value));
#endif
			}

			this.blend = value.Copy();
			this.interpolationColors = null;
		}
	}

	/// <summary>
	/// Gets or sets a <see cref="ColorBlend" /> that defines a multicolor linear gradient.
	/// </summary>
	/// <returns>A <see cref="ColorBlend" /> that defines a multicolor linear gradient.</returns>
	/// <remarks>As in GDI+, the getter returns a copy and the setter copies the blend and its arrays.</remarks>
	/// <exception cref="ArgumentException">
	/// There are fewer than two colors, the colors and the positions have different lengths, or the positions do not
	/// start at 0 and end at 1 (GDI+ InvalidParameter).
	/// </exception>
	public ColorBlend? InterpolationColors
	{
		get => this.interpolationColors?.Copy();
		set
		{
			if (value != null)
			{
				ValidateColorBlend(value);
			}

			this.interpolationColors = value?.Copy();
		}
	}

	/// <summary>
	/// Gets or sets a <see cref="Drawing2D.WrapMode" /> enumeration that indicates the wrap mode for this <see cref="LinearGradientBrush" />.
	/// </summary>
	/// <returns>A <see cref="Drawing2D.WrapMode" /> that specifies how fills drawn with this <see cref="LinearGradientBrush" /> are tiled.</returns>
	/// <exception cref="InvalidEnumArgumentException">The value is not a valid <see cref="Drawing2D.WrapMode" />.</exception>
	/// <exception cref="ArgumentException">The value is <see cref="WrapMode.Clamp" />, which GDI+ does not support for a linear gradient.</exception>
	public WrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			if (value is < WrapMode.Tile or > WrapMode.Clamp)
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(WrapMode));
			}

			if (value == WrapMode.Clamp)
			{
				throw new ArgumentException("WrapMode.Clamp is not supported by a LinearGradientBrush.", nameof(value));
			}

			this.wrapMode = value;
		}
	}

	/// <summary>
	/// Gets or sets a copy <see cref="Matrix" /> that defines a local geometric transform for this <see cref="LinearGradientBrush" />.
	/// </summary>
	/// <returns>A copy of the <see cref="Matrix" /> that defines a geometric transform that applies only to fills drawn with this <see cref="LinearGradientBrush" />.</returns>
	/// <remarks>
	/// As in GDI+, the gradient runs horizontally across <see cref="Rectangle" /> and the transform rotates it to its
	/// orientation, so the transform of a gradient that is not horizontal is not the identity matrix.
	/// </remarks>
	public Matrix Transform
	{
		get => new(this.transform);
		set
		{
			Arguments.ThrowIfNull(value);
			this.transform = value.MatrixElements;
		}
	}

	/// <summary>
	/// Creates an exact copy of this <see cref="LinearGradientBrush" />.
	/// </summary>
	/// <returns>The <see cref="LinearGradientBrush" /> this method creates, cast as an object.</returns>
	public override object Clone()
		=> new LinearGradientBrush(this);

	/// <summary>
	/// Creates a gradient falloff based on a bell-shaped curve.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the starting color and ending color are blended equally).</param>
	public void SetSigmaBellShape(float focus)
		=> this.SetSigmaBellShape(focus, 1F);

	/// <summary>
	/// Creates a gradient falloff based on a bell-shaped curve.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	/// <param name="scale">A value from 0 through 1 that specifies how fast the colors falloff from the <paramref name="focus" />.</param>
	public void SetSigmaBellShape(float focus, float scale)
		=> this.Blend = GeometryUtilities.CreateSigmaBellShape(focus, scale);

	/// <summary>
	/// Creates a linear gradient with a center color and a linear falloff to a single color on both ends.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	public void SetBlendTriangularShape(float focus)
		=> this.SetBlendTriangularShape(focus, 1F);

	/// <summary>
	/// Creates a linear gradient with a center color and a linear falloff to a single color on both ends.
	/// </summary>
	/// <param name="focus">A value from 0 through 1 that specifies the center of the gradient (the point where the gradient is composed of only the ending color).</param>
	/// <param name="scale">A value from 0 through1 that specifies how fast the colors falloff from the starting color to <paramref name="focus" /> (ending color)</param>
	public void SetBlendTriangularShape(float focus, float scale)
		=> this.Blend = GeometryUtilities.CreateTriangularShape(focus, scale);

	/// <summary>
	/// Resets the <see cref="Transform" /> property to identity.
	/// </summary>
	public void ResetTransform()
		=> this.transform = Matrix3x2.Identity;

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> that represents the local geometric transform of this <see cref="LinearGradientBrush" /> by the specified <see cref="Matrix" /> by prepending the specified <see cref="Matrix" />.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> by which to multiply the geometric transform.</param>
	public void MultiplyTransform(Matrix matrix)
		=> this.UpdateTransform(m => m.Multiply(matrix));

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> that represents the local geometric transform of this <see cref="LinearGradientBrush" /> by the specified <see cref="Matrix" /> in the specified order.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> by which to multiply the geometric transform.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies in which order to multiply the two matrices.</param>
	public void MultiplyTransform(Matrix matrix, MatrixOrder order)
		=> this.UpdateTransform(m => m.Multiply(matrix, order));

	/// <summary>
	/// Translates the local geometric transform of this <see cref="LinearGradientBrush" /> by the specified dimensions. This method prepends the translation to the transform.
	/// </summary>
	/// <param name="dx">The dimension by which to translate the transformation in the x direction.</param>
	/// <param name="dy">The dimension by which to translate the transformation in the y direction.</param>
	public void TranslateTransform(float dx, float dy)
		=> this.UpdateTransform(m => m.Translate(dx, dy));

	/// <summary>
	/// Translates the local geometric transform by the specified dimensions in the specified order.
	/// </summary>
	/// <param name="dx">The value of the translation in x.</param>
	/// <param name="dy">The value of the translation in y.</param>
	/// <param name="order">The order (prepend or append) in which to apply the translation.</param>
	public void TranslateTransform(float dx, float dy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Translate(dx, dy, order));

	/// <summary>
	/// Scales the local geometric transform by the specified amounts. This method prepends the scaling matrix to the transform.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transform in the x-axis direction.</param>
	/// <param name="sy">The amount by which to scale the transform in the y-axis direction.</param>
	public void ScaleTransform(float sx, float sy)
		=> this.UpdateTransform(m => m.Scale(sx, sy));

	/// <summary>
	/// Scales the local geometric transform by the specified amounts in the specified order.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transform in the x-axis direction.</param>
	/// <param name="sy">The amount by which to scale the transform in the y-axis direction.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies whether to append or prepend the scaling matrix.</param>
	public void ScaleTransform(float sx, float sy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Scale(sx, sy, order));

	/// <summary>
	/// Rotates the local geometric transform by the specified amount. This method prepends the rotation to the transform.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	public void RotateTransform(float angle)
		=> this.UpdateTransform(m => m.Rotate(angle));

	/// <summary>
	/// Rotates the local geometric transform by the specified amount in the specified order.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> that specifies whether to append or prepend the rotation matrix.</param>
	public void RotateTransform(float angle, MatrixOrder order)
		=> this.UpdateTransform(m => m.Rotate(angle, order));

	/// <summary>
	/// Validates a <see cref="ColorBlend"/> as GDI+ does: at least two colors, as many positions as colors, from 0 to 1.
	/// </summary>
	/// <param name="colorBlend">The blend.</param>
	/// <exception cref="ArgumentException">The blend is not valid (GDI+ InvalidParameter).</exception>
	private static void ValidateColorBlend(ColorBlend colorBlend)
	{
		Color[]? colors = colorBlend.Colors;
		float[]? positions = colorBlend.Positions;
		if (colors == null || positions == null || colors.Length < 2 || colors.Length != positions.Length
			|| positions[0] != 0F || positions[^1] != 1F)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(colorBlend));
		}
	}

	/// <inheritdoc/>
	internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
	{
		solidArgb = 0;
		Color[] colors = this.linearColors;

		// The paint of the previous fill serves again while nothing it was made from has changed (a paint is
		// immutable): a control that fills its background with the same gradient on every paint allocates nothing.
		PaintCache? last = this.paintCache;
		if (last != null && last.Matches(this, colors, worldToDevice, pixelOffset))
		{
			return last.Paint;
		}

		uint color1 = colors is { Length: > 0 } ? (uint)colors[0].ToArgb() : 0U;
		uint color2 = colors is { Length: > 1 } ? (uint)colors[1].ToArgb() : color1;

		// The gradient band is horizontal across the rectangle in brush space; this.transform maps brush space to
		// world space (the band matrix of the constructor included), so the engine's band matrix is undone.
		LinearGradientDescription description = LinearGradientDescription.FromAngle(this.Rectangle, color1, color2, 0F, false);
		Matrix3x2 transform = this.transform;
		if (Matrix3x2.Invert(description.GradientMatrix, out Matrix3x2 inverse))
		{
			transform = inverse * transform;
		}

		if (!Matrix3x2.Invert(transform, out _) || !MathCompat.IsFinite(transform.M11 + transform.M12 + transform.M21 + transform.M22 + transform.M31 + transform.M32))
		{
			// A singular brush transform paints nothing.
			return new SolidPaint(0);
		}

		description.Transform = transform;
		description.WrapMode = (PaintWrapMode)this.wrapMode;
		description.GammaCorrection = this.GammaCorrection;
		GradientColorBlend? colorBlend = ToGradientColorBlend(this.interpolationColors);
		if (colorBlend != null)
		{
			description.InterpolationColors = colorBlend;
		}
		else
		{
			description.Blend = ToGradientBlend(this.blend);
		}

		RampCache? cache = this.rampCache;
		if (cache != null && ReferenceEquals(cache.Colors, colors) && ReferenceEquals(cache.Blend, this.blend)
			&& ReferenceEquals(cache.InterpolationColors, this.interpolationColors) && cache.GammaCorrection == this.GammaCorrection)
		{
			description.ShareRamp(cache.Description);
		}
		else
		{
			this.rampCache = new RampCache(colors, this.blend, this.interpolationColors, this.GammaCorrection, description);
		}

		LinearGradientPaint paint = description.CreatePaint(worldToDevice, pixelOffset);
		this.paintCache = new PaintCache(this, colors, worldToDevice, pixelOffset, paint);
		return paint;
	}

	private static Blend DefaultBlend()
		=> new(2)
		{
			Factors = [0, 1F],
			Positions = [0, 1F]
		};

	private static Matrix3x2 ComputeTransform(RectangleF rect, float radians)
	{
		// Same as GDI+: rotate the rectangle about its center to the gradient direction and scale it
		// so that the gradient spans the projection of the whole rectangle onto that direction.
		float cos = SnapToZero(MathF.Cos(radians));
		float sin = SnapToZero(MathF.Sin(radians));
		float absCos = MathF.Abs(cos);
		float absSin = MathF.Abs(sin);
		float widthRatio = ((absCos * rect.Width) + (absSin * rect.Height)) / rect.Width;
		float heightRatio = ((absSin * rect.Width) + (absCos * rect.Height)) / rect.Height;
		Vector2 center = new(rect.X + (rect.Width / 2F), rect.Y + (rect.Height / 2F));

		return Matrix3x2.CreateTranslation(-center)
			* Matrix3x2.CreateScale(widthRatio, heightRatio)
			* new Matrix3x2(cos, sin, -sin, cos, 0, 0)
			* Matrix3x2.CreateTranslation(center);

		static float SnapToZero(float value) => MathF.Abs(value) < 1E-6F ? 0F : value;
	}

	private void UpdateTransform(Action<Matrix> update)
	{
		using Matrix matrix = new(this.transform);
		update(matrix);
		this.transform = matrix.MatrixElements;
	}

	private static float ToAngle(LinearGradientMode mode)
	{
		return mode switch
		{
			LinearGradientMode.Vertical => 90F,
			LinearGradientMode.ForwardDiagonal => 45F,
			LinearGradientMode.BackwardDiagonal => 135F,
			_ => 0,
		};
	}

	/// <summary>The ramp inputs of a paint description (see <see cref="rampCache"/>).</summary>
	/// <summary>The paint of the last fill and everything it was made from.</summary>
	private sealed class PaintCache(LinearGradientBrush brush, Color[] colors, Matrix3x2 worldToDevice, float pixelOffset, LinearGradientPaint paint)
	{
		private readonly Color[] colors = colors;
		private readonly Blend blend = brush.blend;
		private readonly ColorBlend? interpolationColors = brush.interpolationColors;
		private readonly bool gammaCorrection = brush.GammaCorrection;
		private readonly WrapMode wrapMode = brush.wrapMode;
		private readonly Matrix3x2 transform = brush.transform;
		private readonly RectangleF rectangle = brush.Rectangle;
		private readonly Matrix3x2 worldToDevice = worldToDevice;
		private readonly float pixelOffset = pixelOffset;

		public LinearGradientPaint Paint { get; } = paint;

		public bool Matches(LinearGradientBrush brush, Color[] colors, in Matrix3x2 worldToDevice, float pixelOffset)
			=> ReferenceEquals(this.colors, colors) && ReferenceEquals(this.blend, brush.blend)
				&& ReferenceEquals(this.interpolationColors, brush.interpolationColors) && this.gammaCorrection == brush.GammaCorrection
				&& this.wrapMode == brush.wrapMode && this.transform == brush.transform && this.rectangle == brush.Rectangle
				&& this.worldToDevice == worldToDevice && this.pixelOffset == pixelOffset;
	}

	private sealed class RampCache(Color[] colors, Blend blend, ColorBlend? interpolationColors, bool gammaCorrection, LinearGradientDescription description)
	{
		public Color[] Colors { get; } = colors;

		public Blend Blend { get; } = blend;

		public ColorBlend? InterpolationColors { get; } = interpolationColors;

		public bool GammaCorrection { get; } = gammaCorrection;

		public LinearGradientDescription Description { get; } = description;
	}
}
