// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// The engine description of a GDI+ <c>LinearGradientBrush</c>. Create one with <see cref="FromPoints"/>,
/// <see cref="FromRectangle"/> or <see cref="FromAngle"/>, set the optional properties, then create the paint source
/// for a fill with <see cref="CreatePaint"/>.
/// </summary>
/// <remarks>
/// <para>
/// Geometry, as in GDI+: in gradient space the colour varies along x only, from <see cref="Rectangle"/>.Left (t = 0,
/// <see cref="Color1"/>) to Right (t = 1, <see cref="Color2"/>); lines of equal colour are vertical. The
/// <see cref="GradientMatrix"/> made by the factory rotates this band about the rectangle centre to the gradient angle
/// and stretches it so that the band spans the projection of the whole rectangle on the gradient direction: the two
/// rectangle corners that are first and last along the direction get exactly <see cref="Color1"/> and
/// <see cref="Color2"/>. Outside the band the gradient repeats (<see cref="WrapMode"/>, Tile by default).
/// </para>
/// <para>
/// The full mapping from gradient space to device space is <c>GradientMatrix, then Transform, then world-to-device</c>.
/// <see cref="Transform"/> is the user brush transform (<c>LinearGradientBrush.Transform</c>, <c>MultiplyTransform</c>,
/// ...). GDI+ parity: unverified (whether GDI+ reports the angle rotation inside <c>LinearGradientBrush.Transform</c>
/// or keeps it separate as here; the coordinator can fold it either way since the composition is the same).
/// </para>
/// <para>
/// The colour ramp (two colours with <see cref="Blend"/>, or <see cref="InterpolationColors"/>) is sampled into a
/// 1024-entry premultiplied table (2048 mirrored entries for the flip modes) that is cached here, so repeated fills with
/// the same brush reuse it (the sampled-brush cache).
/// </para>
/// </remarks>
internal sealed class LinearGradientDescription
{
	/// <summary>The number of table entries per gradient period.</summary>
	internal const int LutSize = 1024;

	private GradientBlend? blend;
	private GradientColorBlend? interpolationColors;
	private PaintWrapMode wrapMode;
	private Matrix3x2 transform = Matrix3x2.Identity;
	private bool gammaCorrection;
	private uint[]? lut;
	private uint[]? flipLut;
	private bool? opaque;

	// A description with the same colour ramp (colours, blend, interpolation colours and gamma correction) whose
	// tables are used instead of building new ones (see ShareRamp).
	private LinearGradientDescription? rampSource;

	private LinearGradientDescription(RectangleF rectangle, uint color1, uint color2, PaintAffine gradientMatrix)
	{
		this.Rectangle = rectangle;
		this.Color1 = color1;
		this.Color2 = color2;
		this.GradientAffine = gradientMatrix;
	}

	/// <summary>Gets the gradient rectangle: its width along the gradient is the band of one colour ramp.</summary>
	public RectangleF Rectangle { get; }

	/// <summary>Gets the start colour (straight ARGB), <c>LinearColors[0]</c>.</summary>
	public uint Color1 { get; }

	/// <summary>Gets the end colour (straight ARGB), <c>LinearColors[1]</c>.</summary>
	public uint Color2 { get; }

	/// <summary>Gets the matrix from gradient space (horizontal band) to brush space, made from the constructor arguments.</summary>
	public Matrix3x2 GradientMatrix
		=> new((float)this.GradientAffine.M11, (float)this.GradientAffine.M12, (float)this.GradientAffine.M21, (float)this.GradientAffine.M22, (float)this.GradientAffine.Dx, (float)this.GradientAffine.Dy);

	/// <summary>Gets or sets the blend (factors along the gradient); <c>null</c> is the linear default.</summary>
	public GradientBlend? Blend
	{
		get => this.blend;
		set
		{
			this.blend = value;
			this.Invalidate();
		}
	}

	/// <summary>
	/// Gets or sets the interpolation colours; when not <c>null</c> they replace <see cref="Color1"/>,
	/// <see cref="Color2"/> and <see cref="Blend"/>.
	/// </summary>
	public GradientColorBlend? InterpolationColors
	{
		get => this.interpolationColors;
		set
		{
			this.interpolationColors = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets or sets the wrap mode (Tile by default).</summary>
	/// <exception cref="ArgumentException">
	/// The value is <see cref="PaintWrapMode.Clamp"/> (GDI+ does not support it for linear gradients and returns
	/// InvalidParameter) or not a wrap mode.
	/// </exception>
	public PaintWrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			PaintMath.ValidateWrapMode(value, nameof(value));
			if (value == PaintWrapMode.Clamp)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.wrapMode = value;
		}
	}

	/// <summary>Gets or sets the user brush transform (identity by default).</summary>
	/// <exception cref="ArgumentException">The matrix is not invertible or not finite.</exception>
	public Matrix3x2 Transform
	{
		get => this.transform;
		set
		{
			PaintMath.ValidateBrushTransform(value, nameof(value));
			this.transform = value;
		}
	}

	/// <summary>Gets or sets a value indicating whether colours are interpolated in linear light.</summary>
	public bool GammaCorrection
	{
		get => this.gammaCorrection;
		set
		{
			this.gammaCorrection = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets a value indicating whether every colour of the gradient is opaque.</summary>
	public bool IsOpaque => this.opaque ??= this.rampSource?.IsOpaque ?? this.CreateRamp().IsOpaque;

	/// <summary>Gets <see cref="GradientMatrix"/> in double precision.</summary>
	internal PaintAffine GradientAffine { get; }

	/// <summary>
	/// Creates the gradient of <c>LinearGradientBrush(PointF, PointF, Color, Color)</c>: <paramref name="color1"/> at
	/// <paramref name="point1"/>, <paramref name="color2"/> at <paramref name="point2"/>, lines of equal colour
	/// perpendicular to the line between them. The rectangle is the bounding box of the points, made square around the
	/// line when it is horizontal or vertical (GDI+ reports that rectangle).
	/// </summary>
	/// <exception cref="OutOfMemoryException">The points are equal (what GDI+ returns).</exception>
	/// <exception cref="ArgumentException">A coordinate is not finite.</exception>
	public static LinearGradientDescription FromPoints(PointF point1, PointF point2, uint color1, uint color2)
	{
		if (!MathCompat.IsFinite(point1.X) || !MathCompat.IsFinite(point1.Y) || !MathCompat.IsFinite(point2.X) || !MathCompat.IsFinite(point2.Y))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(point1));
		}

		if (point1 == point2)
		{
			throw new OutOfMemoryException();
		}

		RectangleF rect = RectangleF.FromLTRB(
			MathF.Min(point1.X, point2.X),
			MathF.Min(point1.Y, point2.Y),
			MathF.Max(point1.X, point2.X),
			MathF.Max(point1.Y, point2.Y));
		if (rect.Width == 0)
		{
			rect.X -= rect.Height / 2;
			rect.Width = rect.Height;
		}
		else if (rect.Height == 0)
		{
			rect.Y -= rect.Width / 2;
			rect.Height = rect.Width;
		}

		double radians = Math.Atan2((double)point2.Y - point1.Y, (double)point2.X - point1.X);
		return new LinearGradientDescription(rect, color1, color2, BandMatrix(rect, radians));
	}

	/// <summary>Creates the gradient of <c>LinearGradientBrush(RectangleF, Color, Color, LinearGradientMode)</c>.</summary>
	/// <remarks>
	/// Horizontal is 0 degrees and Vertical 90 degrees. The diagonal modes run corner to corner (upper left to lower
	/// right, upper right to lower left) with the line of the middle colour through the two other corners, which is
	/// 45 / 135 degrees with <c>isAngleScaleable</c> = true. GDI+ parity: unverified (diagonal modes on a non-square
	/// rectangle: the current SDM public code uses 45 degrees without angle scaling).
	/// </remarks>
	/// <exception cref="ArgumentException">The rectangle is empty or not finite, or the mode is not valid.</exception>
	public static LinearGradientDescription FromRectangle(RectangleF rect, uint color1, uint color2, PaintLinearGradientMode mode)
		=> mode switch
		{
			PaintLinearGradientMode.Horizontal => FromAngle(rect, color1, color2, 0, false),
			PaintLinearGradientMode.Vertical => FromAngle(rect, color1, color2, 90, false),
			PaintLinearGradientMode.ForwardDiagonal => FromAngle(rect, color1, color2, 45, true),
			PaintLinearGradientMode.BackwardDiagonal => FromAngle(rect, color1, color2, 135, true),
			_ => throw new ArgumentException("Parameter is not valid.", nameof(mode)),
		};

	/// <summary>
	/// Creates the gradient of <c>LinearGradientBrush(RectangleF, Color, Color, float angle, bool isAngleScaleable)</c>.
	/// The angle is clockwise from the x axis in degrees.
	/// </summary>
	/// <remarks>
	/// With <paramref name="isAngleScaleable"/> the angle is measured in the unit square that is stretched to the
	/// rectangle (so 45 degrees always runs corner to corner): the gradient direction becomes
	/// <c>atan2(sin(angle) * width, cos(angle) * height)</c>, which keeps lines of equal colour parallel to the image of
	/// the 45-degree lines of the unit square.
	/// </remarks>
	/// <exception cref="ArgumentException">The rectangle has a zero width or height, or a value is not finite.</exception>
	public static LinearGradientDescription FromAngle(RectangleF rect, uint color1, uint color2, float angle, bool isAngleScaleable)
	{
		if (!MathCompat.IsFinite(rect.X) || !MathCompat.IsFinite(rect.Y) || !MathCompat.IsFinite(rect.Width) || !MathCompat.IsFinite(rect.Height)
			|| !MathCompat.IsFinite(angle))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(rect));
		}

		if (rect.Width == 0 || rect.Height == 0)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(rect));
		}

		double degrees = angle % 360.0;
		if (degrees < 0)
		{
			degrees += 360;
		}

		double radians = degrees * Math.PI / 180;
		if (isAngleScaleable)
		{
			radians = Math.Atan2(SnapToZero(Math.Sin(radians)) * rect.Width, SnapToZero(Math.Cos(radians)) * rect.Height);
		}

		return new LinearGradientDescription(rect, color1, color2, BandMatrix(rect, radians));
	}

	/// <summary>Creates the paint source for one fill.</summary>
	/// <param name="worldToDevice">The Graphics world-to-device transform (world, page unit and scale).</param>
	/// <param name="pixelOffset">0 for PixelOffsetMode None/HighSpeed/Default, 0.5 for Half/HighQuality.</param>
	public LinearGradientPaint CreatePaint(Matrix3x2 worldToDevice, float pixelOffset)
		=> new(this, worldToDevice, pixelOffset);

	/// <summary>
	/// Gets the cached premultiplied colour table: <see cref="LutSize"/> entries sampled at the cell centres
	/// <c>(i + 0.5) / LutSize</c>, or, for <paramref name="flip"/>, twice as many with the second half mirrored.
	/// </summary>
	internal uint[] GetLut(bool flip)
	{
		if (this.rampSource is { } source)
		{
			return source.GetLut(flip);
		}

		if (flip)
		{
			return this.flipLut ??= this.BuildFlipLut();
		}

		return this.lut ??= this.BuildLut();
	}

	/// <summary>Creates the colour ramp of the current colours, blend and gamma setting.</summary>
	internal GradientRamp CreateRamp()
		=> this.interpolationColors is { } colors
			? GradientRamp.FromColorBlend(colors, this.gammaCorrection)
			: GradientRamp.FromColors(this.Color1, this.Color2, this.blend, this.gammaCorrection);

	// Rotates the band about the rectangle centre to the gradient direction and scales it so that it covers the
	// projection of the rectangle onto that direction (and its perpendicular).
	private static PaintAffine BandMatrix(RectangleF rect, double radians)
	{
		double cos = SnapToZero(Math.Cos(radians));
		double sin = SnapToZero(Math.Sin(radians));
		double w = rect.Width;
		double h = rect.Height;
		double widthRatio = ((Math.Abs(cos) * w) + (Math.Abs(sin) * h)) / w;
		double heightRatio = ((Math.Abs(sin) * w) + (Math.Abs(cos) * h)) / h;
		double cx = rect.X + (w / 2);
		double cy = rect.Y + (h / 2);
		return new PaintAffine(1, 0, 0, 1, -cx, -cy)
			.Then(new PaintAffine(widthRatio, 0, 0, heightRatio, 0, 0))
			.Then(new PaintAffine(cos, sin, -sin, cos, 0, 0))
			.Then(new PaintAffine(1, 0, 0, 1, cx, cy));
	}

	private static double SnapToZero(double value) => Math.Abs(value) < 1e-12 ? 0 : value;

	/// <summary>
	/// Uses the colour tables of <paramref name="source"/>, which has the same colour ramp (colours, blend, interpolation
	/// colours and gamma correction), instead of building them again: a brush drawn many times builds them once. A
	/// later change of the ramp of this description ends the sharing.
	/// </summary>
	/// <param name="source">A description with the same ramp; its tables are built when first needed.</param>
	internal void ShareRamp(LinearGradientDescription source)
	{
		if (!ReferenceEquals(source, this))
		{
			this.Invalidate();
			this.rampSource = source.rampSource ?? source;
		}
	}

	private void Invalidate()
	{
		this.rampSource = null;
		this.lut = null;
		this.flipLut = null;
		this.opaque = null;
	}

	// The colour tables of plain two-colour gradients, shared by every brush with those colours: controls create a
	// brush, fill once and dispose it on every paint, and each would build its 4 KB table again. A table is never
	// written to after it is built. At most SharedLutCount tables (and as many mirrored ones) are kept.
	private const int SharedLutCount = 64;
	private static readonly SharedLut?[] SharedLuts = new SharedLut?[SharedLutCount];
	private static readonly SharedLut?[] SharedFlipLuts = new SharedLut?[SharedLutCount];

	private bool HasPlainRamp => this.interpolationColors == null && this.blend == null;

	private int SharedLutIndex => (int)((((this.Color1 * 0x9E3779B1U) ^ (this.Color2 * 0x85EBCA6BU)) >> 8) + (this.gammaCorrection ? 1U : 0U)) & (SharedLutCount - 1);

	private uint[] BuildLut()
	{
		if (this.HasPlainRamp)
		{
			int index = this.SharedLutIndex;
			SharedLut? shared = Volatile.Read(ref SharedLuts[index]);
			if (shared != null && shared.Matches(this.Color1, this.Color2, this.gammaCorrection))
			{
				return shared.Table;
			}

			uint[] built = this.BuildLutCore();
			Volatile.Write(ref SharedLuts[index], new SharedLut(this.Color1, this.Color2, this.gammaCorrection, built));
			return built;
		}

		return this.BuildLutCore();
	}

	private uint[] BuildLutCore()
	{
		if (this.interpolationColors is { } colors)
		{
			return GradientTables.Get(colors, this.gammaCorrection, LutSize, 0.5f / LutSize, 1f / LutSize);
		}

		uint[] table = new uint[LutSize];
		this.CreateRamp().Fill(table, 0.5f / LutSize, 1f / LutSize);
		return table;
	}

	private uint[] BuildFlipLut()
	{
		if (this.HasPlainRamp)
		{
			int index = this.SharedLutIndex;
			SharedLut? shared = Volatile.Read(ref SharedFlipLuts[index]);
			if (shared != null && shared.Matches(this.Color1, this.Color2, this.gammaCorrection))
			{
				return shared.Table;
			}

			uint[] built = this.BuildFlipLutCore();
			Volatile.Write(ref SharedFlipLuts[index], new SharedLut(this.Color1, this.Color2, this.gammaCorrection, built));
			return built;
		}

		return this.BuildFlipLutCore();
	}

	private sealed class SharedLut(uint color1, uint color2, bool gamma, uint[] table)
	{
		public uint[] Table { get; } = table;

		public bool Matches(uint first, uint second, bool gammaCorrection) => color1 == first && color2 == second && gamma == gammaCorrection;
	}

	private uint[] BuildFlipLutCore()
	{
		uint[] table = new uint[LutSize * 2];
		this.GetLut(false).CopyTo(table, 0);
		for (int i = 0; i < LutSize; i++)
		{
			table[LutSize + i] = table[LutSize - 1 - i];
		}

		return table;
	}
}
