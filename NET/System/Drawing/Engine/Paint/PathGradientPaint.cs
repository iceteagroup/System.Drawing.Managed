// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A path gradient (GDI+ <c>PathGradientBrush</c>) bound to a world-to-device transform and a pixel offset. Create it
/// with <see cref="PathGradientDescription.CreatePaint"/>; the colour model is described there.
/// </summary>
/// <remarks>
/// Per pixel: the device point is mapped to brush space incrementally, wrapped into the tile when tiling, located in
/// a fan triangle (the triangle of the previous pixel is tried first, then its neighbours, so a span usually costs one
/// test per pixel), and coloured from a premultiplied table indexed by the blend position when the colour depends on
/// that position only (interpolation colours, or equal surround colours), otherwise by interpolating the corner colours.
/// An ellipse with such a table needs no triangles: the blend position is calculated from the distance to the centre
/// (<see cref="RadialSpan"/>). Where the colour depends on the direction only (all blend factors are 0: a gradient around
/// the centre), a large ellipse has a table by angle.
/// </remarks>
internal sealed class PathGradientPaint : IBlendingPaintSource
{
	private const int TableSize = 1024; // entries at k / TableSize, k = 0..TableSize
	private const double Epsilon = 1e-9;

	// The blend position of an ellipse is calculated when it is this close to that of the flattened outline: one entry of
	// the table. Pixels this close to the outline (and a little more, for the single precision) are looked up in the fan.
	private const double RadialTolerance = 1.0 / TableSize;
	private const float RadialEdge = (float)RadialTolerance + 1e-4f;

	// The factors without a Blend: the same array for all paints, so that the GPU gets it once.
	private static readonly float[] LinearFactors = Factors(null);

	// The values of radial.
	private const int RadialUnknown = 0;
	private const int RadialNo = 1;
	private const int RadialByDistance = 2;
	private const int RadialByDirection = 3;

	// The pixels of a block of RadialSpan.
	private const int RadialBlockSize = 64;

	// The table by angle has entries at k / DirectionSize turns, k = 0..DirectionSize. It takes about as long as this many
	// pixels of the fan, so an ellipse smaller than that has none.
	private const int DirectionSize = 4096;
	private const double DirectionMinimumArea = 65536;

	private readonly PaintAffine toBrush;
	private readonly bool valid;
	private readonly float pixelOffset;

	// Tiling.
	private readonly bool tiled;
	private readonly bool flipX;
	private readonly bool flipY;
	private readonly double tileX;
	private readonly double tileY;
	private readonly double tileW;
	private readonly double tileH;

	// Fan: centre and, per triangle i, the edge vectors from the centre and the inverse determinant.
	private readonly double cx;
	private readonly double cy;
	private readonly double[] e1x;
	private readonly double[] e1y;
	private readonly double[] e2x;
	private readonly double[] e2y;
	private readonly double[] det;
	private readonly double[] invDet;
	private readonly bool starShaped;
	private readonly int sectorCount;
	private readonly double certain; // see WalkToSector

	// Focus.
	private readonly double focusX;
	private readonly double focusY;
	private readonly bool uniformFocus;

	// Colours: a table by blend position, or per-vertex channels (interpolation space) and a factor table.
	private readonly uint[]? colorTable;
	private readonly float[]? factorTable;
	private readonly float[]? vertexChannels;
	private readonly float[] centerChannels = new float[4];
	private readonly bool gamma;
#if NET
	private Vector128<float>[]? fanEdges;
#endif

	// Whether the outline is an ellipse and the colour depends on the blend position only: found out by the first span,
	// because the GPU does not ask for one. Threads that find it out at the same time get the same result.
	private int radial;
	private bool radialOpaque; // all colours of the table are
	private uint[]? directionColors;
	private bool[]? directionSteps; // the entries that are not close to the colours around them, if there are any

	/// <summary>Initializes a new instance of the <see cref="PathGradientPaint"/> class.</summary>
	public PathGradientPaint(PathGradientDescription description, Matrix3x2 worldToDevice, float pixelOffset)
	{
		Arguments.ThrowIfNull(description);
		PaintMath.ValidatePixelOffset(pixelOffset);
		this.pixelOffset = pixelOffset;
		this.gamma = description.GammaCorrection;

		int n = description.PointCount;
		this.e1x = new double[n];
		this.e1y = new double[n];
		this.e2x = new double[n];
		this.e2y = new double[n];
		this.det = new double[n];
		this.invDet = new double[n];
		this.sectorCount = n;

		PointF center = description.CenterPoint;
		this.cx = center.X;
		this.cy = center.Y;
		this.starShaped = this.BuildFan(description, out double reach);
		this.certain = 4 * Epsilon * reach;

		this.focusX = MathCompat.Clamp((double)description.FocusScales.X, 0, 1);
		this.focusY = MathCompat.Clamp((double)description.FocusScales.Y, 0, 1);
		this.uniformFocus = this.focusX == this.focusY;

		RectangleF bounds = description.Rectangle;
		this.tiled = description.WrapMode != PaintWrapMode.Clamp;
		this.flipX = description.WrapMode is PaintWrapMode.TileFlipX or PaintWrapMode.TileFlipXY;
		this.flipY = description.WrapMode is PaintWrapMode.TileFlipY or PaintWrapMode.TileFlipXY;
		this.tileX = bounds.X;
		this.tileY = bounds.Y;
		this.tileW = bounds.Width;
		this.tileH = bounds.Height;

		// Colour setup.
		if (description.ColorTable is { } known)
		{
			this.colorTable = known;
		}
		else if (description.InterpolationColors is { } colors)
		{
			this.colorTable = GradientTables.Get(colors, this.gamma, TableSize + 1, 0, 1f / TableSize);
		}
		else
		{
			bool sameSurround = true;
			uint first = description.SurroundColorAt(0);
			for (int i = 1; i < n; i++)
			{
				sameSurround &= description.SurroundColorAt(i) == first;
			}

			if (sameSurround)
			{
				// boundary -> centre along the blend position: the ramp of (surround, centre) with the blend.
				this.colorTable = new uint[TableSize + 1];
				GradientRamp.FromColors(first, description.CenterColor, description.Blend, this.gamma)
					.Fill(this.colorTable, 0, 1f / TableSize);
			}
			else
			{
				this.factorTable = description.Blend is { } blend ? Factors(blend) : LinearFactors;

				this.vertexChannels = new float[n * 4];
				for (int i = 0; i < n; i++)
				{
					GradientRamp.ToChannels(description.SurroundColorAt(i), this.gamma, this.vertexChannels.AsSpan(i * 4, 4));
				}

				GradientRamp.ToChannels(description.CenterColor, this.gamma, this.centerChannels);
			}
		}

		this.Slope = FindSlope(description);
		PaintAffine toDevice = PaintAffine.From(description.Transform).Then(PaintAffine.From(worldToDevice));
		this.valid = toDevice.TryInvert(out this.toBrush)
			&& (!this.tiled || (this.tileW > 0 && this.tileH > 0));
	}

	/// <inheritdoc/>
	/// <remarks>Always false: the brush is transparent outside its boundary.</remarks>
	public bool IsOpaque => false;

	private bool IsSimpleFan => !this.tiled && this.starShaped && this.uniformFocus;

	/// <summary>
	/// Gets the two colours of a gradient that has one change of colour between two blend positions, and is even before and
	/// after it: an accelerator calculates that faster than it looks a colour up.
	/// </summary>
	internal GradientSlope? Slope { get; }

	/// <summary>Gets the colours by blend position, for the next paint with the same colours, if there are any.</summary>
	internal uint[]? ColorTable => this.colorTable;

	private static GradientSlope? FindSlope(PathGradientDescription description)
	{
		if (description.GammaCorrection)
		{
			return null;
		}

		if (description.InterpolationColors is not { } stops)
		{
			uint edge = description.SurroundColorAt(0);
			for (int i = 1; i < description.PointCount; i++)
			{
				if (description.SurroundColorAt(i) != edge)
				{
					return null;
				}
			}

			return description.Blend is null ? new GradientSlope(PaintColor.Premultiply(edge), PaintColor.Premultiply(description.CenterColor), 0, 1) : null;
		}

		GradientSlope? slope = null;
		for (int i = 1; i < stops.Colors.Length; i++)
		{
			if (stops.Colors[i] != stops.Colors[i - 1])
			{
				if (slope is not null || !(stops.Positions[i] > stops.Positions[i - 1]))
				{
					return null;
				}

				slope = new GradientSlope(PaintColor.Premultiply(stops.Colors[i - 1]), PaintColor.Premultiply(stops.Colors[i]), stops.Positions[i - 1], stops.Positions[i]);
			}
		}

		return slope;
	}

	/// <summary>
	/// Describes the gradient of an ellipse: the colour depends on the distance from the centre point, relative to that of
	/// the edge in the same direction, or only on the direction (all <see cref="Blend.Factors"/> are 0).
	/// </summary>
	/// <param name="colors">The premultiplied colours, 1025 of them: from the edge to the centre, or by direction.</param>
	/// <param name="byDirection">Whether the colours are by direction, from the x axis of the circle to its y axis.</param>
	/// <param name="toCircle">The matrix from device pixels to a circle of radius 1; it has no translation.</param>
	/// <param name="centerX">The centre point in device pixels, where the first pixel is from 0 to 1.</param>
	/// <param name="centerY">See <paramref name="centerX"/>.</param>
	/// <param name="focus">The centre point in the circle: (0, 0) in its middle.</param>
	/// <returns><see langword="false"/> for all other gradients.</returns>
	internal bool TryDescribeRadial(out uint[] colors, out bool byDirection, out Matrix3x2 toCircle, out double centerX, out double centerY, out Vector2 focus)
	{
		colors = this.colorTable!;
		byDirection = this.colorTable is null && Array.TrueForAll(this.factorTable!, static factor => factor == 0F);
		toCircle = default;
		centerX = centerY = 0;
		focus = default;
		double det = (this.toBrush.M11 * this.toBrush.M22) - (this.toBrush.M12 * this.toBrush.M21);
		double rx = this.tileW / 2, ry = this.tileH / 2;
		if ((this.colorTable is null && !byDirection) || !this.valid || this.tiled || this.focusX != 0 || this.focusY != 0 || this.sectorCount < 8 || det == 0 || !(rx > 0 && ry > 0))
		{
			return false;
		}

		// The boundary is a polygon: it may be off the ellipse by half a pixel, or by what nobody sees in a large one.
		double pixel = Math.Sqrt(Math.Abs(det) / (rx * ry)), tolerance = Math.Max(0.015, Math.Min(0.5 * pixel, 0.1));
		focus = this.FocusInCircle();
		if (!(focus.Length() < 0.95F) || this.EllipseDeviation(focus) > tolerance)
		{
			return false;
		}

		if (byDirection)
		{
			colors = new uint[TableSize + 1];
			int sector = 0;
			for (int k = 0; k <= TableSize; k++)
			{
				// The first and the last direction are on both sides of a step in the colours.
				double angle = 2 * Math.PI * Math.Max(1e-5, Math.Min(1 - 1e-5, k / (double)TableSize));
				colors[k] = this.Shade(rx * Math.Cos(angle) / 32, ry * Math.Sin(angle) / 32, ref sector);
			}
		}

		PaintAffine m = this.toBrush;
		toCircle = new Matrix3x2((float)(m.M11 / rx), (float)(m.M12 / ry), (float)(m.M21 / rx), (float)(m.M22 / ry), 0, 0);
		(centerX, centerY) = this.CenterInDevice(det);
		return true;
	}

	/// <summary>
	/// Describes the gradient of a polygon with few corners whose triangles around the centre point do not overlap.
	/// </summary>
	/// <param name="triangles">
	/// Eight numbers per triangle: what an offset from the centre point in device pixels is multiplied with for its share
	/// of the first corner (two numbers) and of the second one, and the premultiplied colour (ARGB) of the first corner.
	/// The colour of the centre follows. The second corner is the first one of the next triangle.
	/// </param>
	/// <param name="colors">The premultiplied colours from the edge to the centre, 1025 of them, when the corners have the same one.</param>
	/// <param name="factors">Else how much of the colour of the centre there is, from the edge to the centre.</param>
	/// <param name="centerX">The centre point in device pixels, where the first pixel is from 0 to 1.</param>
	/// <param name="centerY">See <paramref name="centerX"/>.</param>
	/// <param name="focus">The part of the polygon around the centre point that has the colour of the centre.</param>
	/// <returns><see langword="false"/> for all other gradients.</returns>
	internal bool TryDescribeFan(out float[] triangles, out uint[]? colors, out float[]? factors, out double centerX, out double centerY, out float focus)
	{
		const int MaxTriangles = 32;
		triangles = null!;
		colors = this.colorTable;
		factors = this.factorTable;
		centerX = centerY = 0;
		focus = (float)this.focusX;
		PaintAffine m = this.toBrush;
		double det = (m.M11 * m.M22) - (m.M12 * m.M21);
		if (!this.valid || !this.IsSimpleFan || this.sectorCount > MaxTriangles || (this.gamma && colors is null) || det == 0)
		{
			return false;
		}

		triangles = new float[(8 * this.sectorCount) + 4];
		for (int i = 0; i < this.sectorCount; i++)
		{
			Span<float> to = triangles.AsSpan(8 * i, 8);
			to[0] = (float)(((m.M11 * this.e2y[i]) - (m.M12 * this.e2x[i])) * this.invDet[i]);
			to[1] = (float)(((m.M21 * this.e2y[i]) - (m.M22 * this.e2x[i])) * this.invDet[i]);
			to[2] = (float)(((this.e1x[i] * m.M12) - (this.e1y[i] * m.M11)) * this.invDet[i]);
			to[3] = (float)(((this.e1x[i] * m.M22) - (this.e1y[i] * m.M21)) * this.invDet[i]);
			this.vertexChannels?.AsSpan(4 * i, 4).CopyTo(to.Slice(4));
		}

		this.centerChannels.CopyTo(triangles, 8 * this.sectorCount);
		(centerX, centerY) = this.CenterInDevice(det);
		return true;
	}

	/// <inheritdoc/>
	public bool TryBlend(int x, int y, Span<uint> destination)
	{
		if (!this.valid || !this.IsSimpleFan || this.RadialKind() == RadialNo || !this.radialOpaque)
		{
			return false;
		}

		this.RadialSpan(x, y + this.pixelOffset, destination, true);
		return true;
	}

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void GetSpan(int x, int y, Span<uint> destination)
	{
		if (!this.valid)
		{
			destination.Clear();
			return;
		}

		PaintAffine m = this.toBrush;
		double px = x + this.pixelOffset;
		double py = y + this.pixelOffset;
		double bx0 = m.X(px, py);
		double by0 = m.Y(px, py);
		if (this.IsSimpleFan)
		{
			if (this.RadialKind() != RadialNo)
			{
				this.RadialSpan(x, py, destination, false);
			}
			else
			{
				this.FanSpan(bx0 - this.cx, by0 - this.cy, m.M11, m.M12, destination);
			}

			return;
		}

		int sector = 0;
		for (int i = 0; i < destination.Length; i++)
		{
			double bx = bx0 + (m.M11 * i);
			double by = by0 + (m.M12 * i);
			if (this.tiled)
			{
				bx = PaintMath.WrapCoordinate(bx, this.tileX, this.tileW, this.flipX);
				by = PaintMath.WrapCoordinate(by, this.tileY, this.tileH, this.flipY);
			}

			destination[i] = this.Shade(bx - this.cx, by - this.cy, ref sector);
		}
	}

	private static float[] Factors(GradientBlend? blend)
	{
		float[] factors = new float[TableSize + 1];
		for (int k = 0; k <= TableSize; k++)
		{
			factors[k] = blend?.Evaluate(k / (float)TableSize) ?? k / (float)TableSize;
		}

		return factors;
	}

	/// <summary>The centre point in device pixels, where the first pixel is from 0 to 1.</summary>
	private (double X, double Y) CenterInDevice(double det)
	{
		PaintAffine m = this.toBrush;
		double x = this.cx - m.X(0, 0), y = this.cy - m.Y(0, 0);
		return ((((x * m.M22) - (y * m.M21)) / det) + 0.5 - this.pixelOffset, (((y * m.M11) - (x * m.M12)) / det) + 0.5 - this.pixelOffset);
	}

	/// <summary>The centre point in the unit circle of the ellipse that fills the bounds: (0, 0) in its middle.</summary>
	private Vector2 FocusInCircle()
	{
		double rx = this.tileW / 2, ry = this.tileH / 2;
		return new Vector2((float)((this.cx - this.tileX - rx) / rx), (float)((this.cy - this.tileY - ry) / ry));
	}

	/// <summary>
	/// The angle of an offset in turns, from 0 to 1. The polynomial is the usual one for the arc tangent from 0 to 1, with
	/// an error of about 1e-6.
	/// </summary>
	private static float Turns(float x, float y)
	{
		float ax = Math.Abs(x), ay = Math.Abs(y);
		float slope = Math.Min(ax, ay) / (Math.Max(ax, ay) + 1e-30f), q = slope * slope;
		float t = ((((((((((-0.0018654868f * q) + 0.0083800369f) * q) - 0.018530868f) * q) + 0.030803398f) * q) - 0.052938670f) * q) + 0.15915132f) * slope;
		t = ax < ay ? 0.25f - t : t;
		t = x < 0 ? 0.5f - t : t;
		return y < 0 ? 1 - t : t;
	}

	private static bool AllOpaque(uint[] colors) => Array.TrueForAll(colors, static color => color >= 0xFF000000u);

	private static bool IsClose(uint a, uint b)
	{
		for (int shift = 0; shift < 32; shift += 8)
		{
			if (Math.Abs((int)((a >> shift) & 255) - (int)((b >> shift) & 255)) > 1)
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>How <see cref="RadialSpan"/> can draw the spans, if it can; for a star-shaped fan with a uniform focus and no tiling.</summary>
	private int RadialKind()
	{
		int kind = Volatile.Read(ref this.radial);
		if (kind == RadialUnknown)
		{
			kind = RadialNo;
			if (this.focusX < 1 && this.sectorCount >= 8 && this.tileW > 0 && this.tileH > 0
				&& (this.colorTable is not null || this.IsLargeDirectional()))
			{
				// The blend position is relative to the distance of the outline from the centre point: at least 1 - |focus|.
				Vector2 focus = this.FocusInCircle();
				double nearest = 1 - focus.Length();
				if (nearest > 0.05 && this.EllipseDeviation(focus) <= RadialTolerance * nearest)
				{
					if (this.colorTable is { } table)
					{
						this.radialOpaque = AllOpaque(table);
						kind = RadialByDistance;
					}
					else if (this.TryCreateDirections())
					{
						kind = RadialByDirection;
					}
				}
			}

			Volatile.Write(ref this.radial, kind);
		}

		return kind;
	}

	private bool IsLargeDirectional()
	{
		double det = Math.Abs((this.toBrush.M11 * this.toBrush.M22) - (this.toBrush.M12 * this.toBrush.M21));
		return this.tileW * this.tileH >= DirectionMinimumArea * det
			&& Array.TrueForAll(this.factorTable!, static factor => factor == 0F);
	}

	/// <summary>
	/// Creates the colours by angle. An entry with a larger step next to it, or with a vertex of another colour, is marked:
	/// its pixels are looked up in the fan. So the colours are at most 1 off.
	/// </summary>
	/// <returns><see langword="false"/> when too many entries are marked.</returns>
	private bool TryCreateDirections()
	{
		double rx = this.tileW / 2, ry = this.tileH / 2;
		uint[] colors = new uint[DirectionSize + 1];
		int sector = 0;
		for (int k = 0; k < DirectionSize; k++)
		{
			double angle = 2 * Math.PI * k / DirectionSize;
			colors[k] = this.Shade(rx * Math.Cos(angle) / 32, ry * Math.Sin(angle) / 32, ref sector);
		}

		colors[DirectionSize] = colors[0];
		bool[]? steps = null;
		int marked = 0;
		void Mark(int k)
		{
			steps ??= new bool[DirectionSize + 1];
			marked += steps[k] ? 0 : 1;
			steps[k] = true;
			if (k is 0 or DirectionSize)
			{
				steps[0] = steps[DirectionSize] = true;
			}
		}

		for (int k = 0; k < DirectionSize; k++)
		{
			if (!IsClose(colors[k], colors[k + 1]))
			{
				Mark(k);
				Mark(k + 1);
			}
		}

		// Between two entries the colours are those between the vertices there.
		for (int i = 0; i < this.sectorCount; i++)
		{
			int k = (int)((Turns((float)(this.e1x[i] / rx), (float)(this.e1y[i] / ry)) * DirectionSize) + 0.5f);
			if (!IsClose(colors[k], this.Colour(i, 1, 0)))
			{
				Mark(Math.Max(k - 1, 0));
				Mark(k);
				Mark(Math.Min(k + 1, DirectionSize));
			}
		}

		if (marked > DirectionSize / 8)
		{
			return false;
		}

		this.directionColors = colors;
		this.directionSteps = steps;
		this.radialOpaque = AllOpaque(colors);
		return true;
	}

	/// <summary>
	/// How far the outline is from the ellipse that fills its bounds, at most, relative to the radius: at the vertices and
	/// in the middle of the edges.
	/// </summary>
	private double EllipseDeviation(Vector2 focus)
	{
		double sx = 2 / this.tileW, sy = 2 / this.tileH, fx = focus.X, fy = focus.Y;
		double nearest = 1, farthest = 1; // squares of distances from the middle
		for (int i = 0; i < this.sectorCount; i++)
		{
			double x = (this.e1x[i] * sx) + fx, y = (this.e1y[i] * sy) + fy;
			double square = (x * x) + (y * y);
			nearest = square < nearest ? square : nearest;
			farthest = square > farthest ? square : farthest;
			x = ((this.e1x[i] + this.e2x[i]) * 0.5 * sx) + fx;
			y = ((this.e1y[i] + this.e2y[i]) * 0.5 * sy) + fy;
			square = (x * x) + (y * y);
			nearest = square < nearest ? square : nearest;
			farthest = square > farthest ? square : farthest;
		}

		return Math.Max(1 - Math.Sqrt(nearest), Math.Sqrt(farthest) - 1);
	}

	/// <summary>
	/// The span of an ellipse whose colour depends on the blend position or the direction only. With the ellipse as the
	/// unit circle, the centre point at F and the pixel at F + d, the line from F through the pixel meets the circle at
	/// F + d / s, where s is what the fan calls a + b: |F + d / s| = 1 gives
	/// s = (d.F + sqrt((d.F)^2 + (1 - F.F) d.d)) / (1 - F.F), and |d| for a centre point in the middle.
	/// </summary>
	/// <param name="x">The first pixel.</param>
	/// <param name="py">The y coordinate of the row, with the pixel offset.</param>
	/// <param name="destination">The pixels.</param>
	/// <param name="blend">Whether to blend over the pixels; only for opaque colours.</param>
	/// <remarks>
	/// The outline stays that of the fan: a pixel close to it is looked up there. The positions are calculated from every
	/// 64th pixel of the device, not from the start of the span, so a pixel has the same colour in every span.
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void RadialSpan(int x, double py, Span<uint> destination, bool blend)
	{
		const int Block = RadialBlockSize;
		Span<int> ks = stackalloc int[Block]; // the entry of the table, -1 outside or -2 where the fan is asked
		Span<uint> colors = stackalloc uint[Block];
		bool byDirection = this.radial == RadialByDirection;
		uint[] table = byDirection ? this.directionColors! : this.colorTable!;
		PaintAffine m = this.toBrush;
		double scaleX = 2 / this.tileW, scaleY = 2 / this.tileH;
		float stepX = (float)(m.M11 * scaleX), stepY = (float)(m.M12 * scaleY);
		Vector2 focus = this.FocusInCircle();
		int sector = 0;
		bool centred = !byDirection && focus == Vector2.Zero && this.focusX == 0;
		int first = x & (Block - 1);
		for (int start = -first; start < destination.Length; start += Block)
		{
			double px = (double)x + start + this.pixelOffset;
			float x0 = (float)((m.X(px, py) - this.cx) * scaleX), y0 = (float)((m.Y(px, py) - this.cy) * scaleY);
			if (centred && start >= 0 && start + Block <= destination.Length && TryLookUpCentred(table, x0, y0, stepX, stepY, ref destination[start]))
			{
				continue;
			}

			bool plain = this.RadialBlock(x0, y0, stepX, stepY, focus, byDirection, ks);
			int begin = Math.Max(0, -start), end = Math.Min(Block, destination.Length - start);
			Span<uint> pixels = destination.Slice(start + begin, end - begin);
			if (plain)
			{
				LookUp(table, ks.Slice(begin, end - begin), pixels);
				continue;
			}

			Span<uint> to = blend ? colors.Slice(0, pixels.Length) : pixels;
			for (int j = begin; j < end; j++)
			{
				int k = ks[j];
				if (k >= 0)
				{
					to[j - begin] = table[k];
				}
				else if (k == -1)
				{
					to[j - begin] = 0;
				}
				else
				{
					double at = px + j;
					to[j - begin] = this.Shade(m.X(at, py) - this.cx, m.Y(at, py) - this.cy, ref sector);
				}
			}

			if (blend)
			{
				PixelMath.Over(pixels, to);
			}
		}
	}

	/// <summary>
	/// Writes the colours of a block when all of it is inside the ellipse and the centre point is in the middle: what
	/// <see cref="RadialBlock"/> calculates is then the distance, with the same bits, and needs no test per pixel.
	/// </summary>
	/// <returns><see langword="false"/> when nothing was written.</returns>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static bool TryLookUpCentred(uint[] table, float x0, float y0, float stepX, float stepY, ref uint destination)
	{
#if NET
		// The farthest pixel is at one of the ends; the margin is far more than the rounding.
		float x1 = x0 + ((RadialBlockSize - 1) * stepX), y1 = y0 + ((RadialBlockSize - 1) * stepY);
		const float Reach = (1 - RadialEdge) * (1 - RadialEdge) * 0.999f;
		if (!SimdMath.UseVector256 || !SimdMath.UseAvx2 || !((x0 * x0) + (y0 * y0) < Reach && (x1 * x1) + (y1 * y1) < Reach))
		{
			return false;
		}

		unsafe
		{
			fixed (uint* start = table)
			{
				Vector256<float> index = Vector256.Create(0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f), one = Vector256.Create(1f), half = Vector256.Create(0.5f);
				Vector256<float> fromX = Vector256.Create(x0), fromY = Vector256.Create(y0), alongX = Vector256.Create(stepX), alongY = Vector256.Create(stepY);
				Vector256<float> size = Vector256.Create((float)TableSize), eight = Vector256.Create(8f);
				for (nuint i = 0; i < RadialBlockSize; i += 8)
				{
					Vector256<float> dx = fromX + (index * alongX), dy = fromY + (index * alongY);
					Vector256<float> position = (one - Vector256.Sqrt((dx * dx) + (dy * dy))) * size;
					Avx2.GatherVector256(start, SimdMath.ToUInt32Truncate(position + half).AsInt32(), 4).StoreUnsafe(ref destination, i);
					index += eight;
				}
			}
		}

		return true;
#else
		return false;
#endif
	}

	/// <summary>Writes the colours of table entries, which all exist.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void LookUp(uint[] table, ReadOnlySpan<int> ks, Span<uint> destination)
	{
		// RadialBlock gives pixels inside the ellipse an entry of the table: from 0 to TableSize or DirectionSize.
		ref uint colors = ref ArrayCompat.GetDataReference(table);
		ref int k = ref MemoryMarshal.GetReference(ks);
		ref uint to = ref MemoryMarshal.GetReference(destination);
		int i = 0;
#if NET
		if (SimdMath.UseAvx2)
		{
			unsafe
			{
				fixed (uint* start = table)
				{
					for (; i <= destination.Length - 8; i += 8)
					{
						Avx2.GatherVector256(start, Vector256.LoadUnsafe(ref k, (nuint)i), 4).StoreUnsafe(ref to, (nuint)i);
					}
				}
			}
		}
#endif

		for (; i <= destination.Length - 4; i += 4)
		{
			Unsafe.Add(ref to, i) = Unsafe.Add(ref colors, Unsafe.Add(ref k, i));
			Unsafe.Add(ref to, i + 1) = Unsafe.Add(ref colors, Unsafe.Add(ref k, i + 1));
			Unsafe.Add(ref to, i + 2) = Unsafe.Add(ref colors, Unsafe.Add(ref k, i + 2));
			Unsafe.Add(ref to, i + 3) = Unsafe.Add(ref colors, Unsafe.Add(ref k, i + 3));
		}

		for (; i < destination.Length; i++)
		{
			Unsafe.Add(ref to, i) = Unsafe.Add(ref colors, Unsafe.Add(ref k, i));
		}
	}

	/// <summary>
	/// The table entries of a block of <see cref="RadialSpan"/>, from the offset of its first pixel from the centre point
	/// in the unit circle. The vector forms do the same operations in the same order as the scalar one.
	/// </summary>
	/// <returns>Whether all pixels have an entry.</returns>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool RadialBlock(float x0, float y0, float stepX, float stepY, Vector2 focus, bool byDirection, Span<int> ks)
	{
		float fx = focus.X, fy = focus.Y;
		float q = 1 - ((fx * fx) + (fy * fy)), scale = 1 / q;
		float f = (float)this.focusX, focusScale = 1 / (1 - f);
		int i = 0;
		bool plain = true;
#if NET
		if (SimdMath.UseVector256)
		{
			Vector256<float> index = Vector256.Create(0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f), one = Vector256.Create(1f), half = Vector256.Create(0.5f);
			Vector256<int> all = Vector256<int>.AllBitsSet;
			for (; i <= ks.Length - Vector256<float>.Count; i += Vector256<float>.Count)
			{
				Vector256<float> dx = Vector256.Create(x0) + (index * stepX);
				Vector256<float> dy = Vector256.Create(y0) + (index * stepY);
				Vector256<float> dot = (dx * fx) + (dy * fy);
				Vector256<float> s = (dot + Vector256.Sqrt((dot * dot) + (((dx * dx) + (dy * dy)) * q))) * scale;
				Vector256<float> position;
				if (byDirection)
				{
					Vector256<float> ax = Vector256.Abs(dx), ay = Vector256.Abs(dy);
					Vector256<float> steep = Vector256.LessThan(ax, ay);
					Vector256<float> slope = Vector256.ConditionalSelect(steep, ax, ay) / (Vector256.ConditionalSelect(steep, ay, ax) + Vector256.Create(1e-30f)), z = slope * slope;
					Vector256<float> t = (z * -0.0018654868f) + Vector256.Create(0.0083800369f);
					t = (t * z) - Vector256.Create(0.018530868f);
					t = (t * z) + Vector256.Create(0.030803398f);
					t = (t * z) - Vector256.Create(0.052938670f);
					t = ((t * z) + Vector256.Create(0.15915132f)) * slope;
					t = Vector256.ConditionalSelect(steep, Vector256.Create(0.25f) - t, t);
					t = Vector256.ConditionalSelect(Vector256.LessThan(dx, Vector256<float>.Zero), half - t, t);
					position = Vector256.ConditionalSelect(Vector256.LessThan(dy, Vector256<float>.Zero), one - t, t) * (float)DirectionSize;
				}
				else
				{
					Vector256<float> level = (s - Vector256.Create(f)) * focusScale;
					position = (one - (level & Vector256.GreaterThan(level, Vector256<float>.Zero))) * (float)TableSize;
				}

				Vector256<int> k = SimdMath.ToUInt32Truncate(position + half).AsInt32();
				Vector256<int> inside = Vector256.LessThan(s, Vector256.Create(1 - RadialEdge)).AsInt32();
				Vector256<int> near = Vector256.LessThanOrEqual(s, Vector256.Create(1 + RadialEdge)).AsInt32();
				Vector256.ConditionalSelect(inside, k, Vector256.Create(-1) + near)
					.StoreUnsafe(ref MemoryMarshal.GetReference(ks), (nuint)i);
				all &= inside;
				index += Vector256.Create(8f);
			}

			plain = Vector256.EqualsAll(all, Vector256<int>.AllBitsSet);
		}
		else if (SimdMath.UseVector128Basic)
		{
			Vector128<float> index = Vector128.Create(0f, 1f, 2f, 3f), one = Vector128.Create(1f), half = Vector128.Create(0.5f);
			Vector128<int> all = Vector128<int>.AllBitsSet;
			for (; i <= ks.Length - Vector128<float>.Count; i += Vector128<float>.Count)
			{
				Vector128<float> dx = Vector128.Create(x0) + (index * stepX);
				Vector128<float> dy = Vector128.Create(y0) + (index * stepY);
				Vector128<float> dot = (dx * fx) + (dy * fy);
				Vector128<float> s = (dot + Vector128.Sqrt((dot * dot) + (((dx * dx) + (dy * dy)) * q))) * scale;
				Vector128<float> position;
				if (byDirection)
				{
					Vector128<float> ax = Vector128.Abs(dx), ay = Vector128.Abs(dy);
					Vector128<float> steep = Vector128.LessThan(ax, ay);
					Vector128<float> slope = Vector128.ConditionalSelect(steep, ax, ay) / (Vector128.ConditionalSelect(steep, ay, ax) + Vector128.Create(1e-30f)), z = slope * slope;
					Vector128<float> t = (z * -0.0018654868f) + Vector128.Create(0.0083800369f);
					t = (t * z) - Vector128.Create(0.018530868f);
					t = (t * z) + Vector128.Create(0.030803398f);
					t = (t * z) - Vector128.Create(0.052938670f);
					t = ((t * z) + Vector128.Create(0.15915132f)) * slope;
					t = Vector128.ConditionalSelect(steep, Vector128.Create(0.25f) - t, t);
					t = Vector128.ConditionalSelect(Vector128.LessThan(dx, Vector128<float>.Zero), half - t, t);
					position = Vector128.ConditionalSelect(Vector128.LessThan(dy, Vector128<float>.Zero), one - t, t) * (float)DirectionSize;
				}
				else
				{
					Vector128<float> level = (s - Vector128.Create(f)) * focusScale;
					position = (one - (level & Vector128.GreaterThan(level, Vector128<float>.Zero))) * (float)TableSize;
				}

				Vector128<int> k = Vector128.ConvertToInt32(position + half);
				Vector128<int> inside = Vector128.LessThan(s, Vector128.Create(1 - RadialEdge)).AsInt32();
				Vector128<int> near = Vector128.LessThanOrEqual(s, Vector128.Create(1 + RadialEdge)).AsInt32();
				Vector128.ConditionalSelect(inside, k, Vector128.Create(-1) + near)
					.StoreUnsafe(ref MemoryMarshal.GetReference(ks), (nuint)i);
				all &= inside;
				index += Vector128.Create(4f);
			}

			plain = Vector128.EqualsAll(all, Vector128<int>.AllBitsSet);
		}
#endif

		for (; i < ks.Length; i++)
		{
			float dx = x0 + (i * stepX);
			float dy = y0 + (i * stepY);
			float dot = (dx * fx) + (dy * fy);
			float s = (dot + MathF.Sqrt((dot * dot) + (((dx * dx) + (dy * dy)) * q))) * scale;
			if (s < 1 - RadialEdge)
			{
				ks[i] = (int)((byDirection
					? Turns(dx, dy) * DirectionSize
					: (1 - Math.Max((s - f) * focusScale, 0)) * TableSize) + 0.5f);
			}
			else
			{
				ks[i] = s <= 1 + RadialEdge ? -2 : -1;
				plain = false;
			}
		}

		if (byDirection && this.directionSteps is { } steps)
		{
			for (int j = 0; j < ks.Length; j++)
			{
				if (ks[j] >= 0 && steps[ks[j]])
				{
					ks[j] = -2;
					plain = false;
				}
			}
		}

		return plain;
	}

	// The common case (simple fan, uniform focus, no tiling): within a triangle the barycentric coordinates a and b
	// are affine along the span, so they are stepped instead of recomputed, and the triangle is looked up again only
	// when the span leaves it (and every 256 pixels, to bound the drift).
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void FanSpan(double dx0, double dy0, double stepX, double stepY, Span<uint> destination)
	{
		// The walk through the triangles records the sum s = a + b, b and the triangle of every pixel (the triangle -1
		// for a pixel outside); the colours of a block are then computed together (ShadeBlock).
		const int Block = 64;
		Span<double> sums = stackalloc double[Block];
		Span<double> bs = stackalloc double[Block];
		Span<int> sectors = stackalloc int[Block];
		int sector = 0;
		double a = 0, b = 0, da = 0, db = 0;
		bool located = false;
		int start = 0;
		for (int i = 0; i < destination.Length; i++)
		{
			int j = i - start;
			if (j == Block)
			{
				this.ShadeBlock(sums, bs, sectors, destination.Slice(start, Block));
				start = i;
				j = 0;
			}

			if (!located || (i & 255) == 0 || !(a >= -Epsilon && b >= -Epsilon))
			{
				double dx = dx0 + (stepX * i);
				double dy = dy0 + (stepY * i);
				if (!this.InSector(sector, dx, dy, out a, out b))
				{
					int found = located ? this.WalkToSector(sector, dx, dy, ref a, ref b) : this.FindSector(dx, dy, out a, out b);
					if (found < 0)
					{
						located = false;
						sectors[j] = -1;
						continue;
					}

					sector = found;
				}

				located = true;
				da = ((stepX * this.e2y[sector]) - (stepY * this.e2x[sector])) * this.invDet[sector];
				db = ((this.e1x[sector] * stepY) - (this.e1y[sector] * stepX)) * this.invDet[sector];
			}

			double s = a + b;
			if (s > 1 + Epsilon)
			{
				sectors[j] = -1;
			}
			else
			{
				sectors[j] = sector;
				sums[j] = s;
				bs[j] = b;
			}

			a += da;
			b += db;
		}

		int rest = destination.Length - start;
		if (rest > 0)
		{
			this.ShadeBlock(sums.Slice(0, rest), bs.Slice(0, rest), sectors.Slice(0, rest), destination.Slice(start, rest));
		}
	}

	/// <summary>
	/// The colours of a block of <see cref="FanSpan"/>: per pixel the level <c>(s - f) / (1 - f)</c>, the edge
	/// parameter <c>b / s</c> and then <see cref="Colour"/>. The vector form computes the table index and the
	/// single-precision edge parameter of several pixels at once, then each colour with its four channels in one
	/// vector (the same operations in the same order on every channel).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void ShadeBlock(Span<double> sums, Span<double> bs, ReadOnlySpan<int> sectors, Span<uint> destination)
	{
		int n = destination.Length;
		double f = this.focusX;
		bool flat = f >= 1;
#if NET
		if (!SimdMath.UseVector128Basic || this.gamma || (this.colorTable == null && this.vertexChannels == null))
#endif
		{
			for (int j = 0; j < n; j++)
			{
				int sector = sectors[j];
				double s = sums[j];
				destination[j] = sector < 0 ? 0 : this.Colour(sector, flat ? 0 : (s - f) / (1 - f), s > 0 ? bs[j] / s : 0);
			}

			return;
		}

#if NET
		Span<int> ks = stackalloc int[n + 4];
		Span<float> fus = stackalloc float[n + 4];
		ref double s0 = ref MemoryMarshal.GetReference(sums);
		ref double b0 = ref MemoryMarshal.GetReference(bs);
		int i = 0;
		if (!SimdMath.UseVector128)
		{
			// The basic level (Mono): the index and the edge parameter per pixel as in Colour, the colours below in
			// vectors.
			for (; i < n; i++)
			{
				double s = Unsafe.Add(ref s0, i);
				double level = flat ? 0 : (s - f) / (1 - f);
				ks[i] = (int)(((1 - Math.Clamp(level, 0, 1)) * TableSize) + 0.5);
				fus[i] = (float)(s > 0 ? Unsafe.Add(ref b0, i) / s : 0);
			}
		}
		else if (SimdMath.UseVector256 && Avx.IsSupported)
		{
			Vector256<double> fv = Vector256.Create(f), inv = Vector256.Create(1 - f), one = Vector256.Create(1.0);
			Vector256<double> size = Vector256.Create((double)TableSize), half = Vector256.Create(0.5);
			for (; i < n; i += 4)
			{
				Vector256<double> s = Vector256.LoadUnsafe(ref s0, (nuint)i);
				Vector256<double> b = Vector256.LoadUnsafe(ref b0, (nuint)i);
				Vector256<double> u = Vector256.ConditionalSelect(Vector256.GreaterThan(s, Vector256<double>.Zero), b / s, Vector256<double>.Zero);
				Vector256<double> level = flat ? Vector256<double>.Zero : (s - fv) / inv;
				Vector256<double> pos = one - Vector256.Min(Vector256.Max(level, Vector256<double>.Zero), one);
				Avx.ConvertToVector128Single(u).StoreUnsafe(ref MemoryMarshal.GetReference(fus), (nuint)i);
				Avx.ConvertToVector128Int32WithTruncation((pos * size) + half).StoreUnsafe(ref MemoryMarshal.GetReference(ks), (nuint)i);
			}
		}
		else
		{
			Vector128<double> fv = Vector128.Create(f), inv = Vector128.Create(1 - f), one = Vector128.Create(1.0);
			Vector128<double> size = Vector128.Create((double)TableSize), half = Vector128.Create(0.5);
			for (; i < n; i += 4)
			{
				Vector128<double> sa = Vector128.LoadUnsafe(ref s0, (nuint)i), sb = Vector128.LoadUnsafe(ref s0, (nuint)i + 2);
				Vector128<double> ba = Vector128.LoadUnsafe(ref b0, (nuint)i), bb = Vector128.LoadUnsafe(ref b0, (nuint)i + 2);
				Vector128<double> ua = Vector128.ConditionalSelect(Vector128.GreaterThan(sa, Vector128<double>.Zero), ba / sa, Vector128<double>.Zero);
				Vector128<double> ub = Vector128.ConditionalSelect(Vector128.GreaterThan(sb, Vector128<double>.Zero), bb / sb, Vector128<double>.Zero);
				Vector128<double> la = flat ? Vector128<double>.Zero : (sa - fv) / inv;
				Vector128<double> lb = flat ? Vector128<double>.Zero : (sb - fv) / inv;
				Vector128<double> pa = one - Vector128.Min(Vector128.Max(la, Vector128<double>.Zero), one);
				Vector128<double> pb = one - Vector128.Min(Vector128.Max(lb, Vector128<double>.Zero), one);
				Vector128.Narrow(ua, ub).StoreUnsafe(ref MemoryMarshal.GetReference(fus), (nuint)i);
				Vector128.Narrow(Vector128.ConvertToInt64((pa * size) + half), Vector128.ConvertToInt64((pb * size) + half))
					.StoreUnsafe(ref MemoryMarshal.GetReference(ks), (nuint)i);
			}
		}

		if (this.colorTable is { } table)
		{
			for (int j = 0; j < n; j++)
			{
				destination[j] = sectors[j] < 0 ? 0 : table[ks[j]];
			}

			return;
		}

		Vector128<float>[] edges = this.fanEdges ??= this.CreateFanEdges();
		float[] factors = this.factorTable!;
		Vector128<float> center = Vector128.Create(this.centerChannels[3], this.centerChannels[2], this.centerChannels[1], this.centerChannels[0]);
		for (int j = 0; j < n; j++)
		{
			int sector = sectors[j];
			if (sector < 0)
			{
				destination[j] = 0;
				continue;
			}

			Vector128<float> edge = edges[2 * sector] + (edges[(2 * sector) + 1] * fus[j]);
			Vector128<float> bgra = edge + ((center - edge) * factors[ks[j]]);
			destination[j] = SimdMath.UseVector128 ? PackBgra(bgra) : PackBgraBasic(bgra);
		}
#endif
	}

#if NET
	/// <summary>
	/// <see cref="PackBgra"/> at the basic level (Mono): scaled, clamped and rounded in the vector, the premultiplication
	/// (<see cref="PaintColor.Mul255"/>) per channel.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint PackBgraBasic(Vector128<float> bgra)
	{
		float a = bgra.GetElement(3);
		if (!(a > 0.5f))
		{
			return 0;
		}

		float k = 255f / a;
		Vector128<float> scaled = Vector128.Min(Vector128.Max(bgra * Vector128.Create(k, k, k, 1f), Vector128<float>.Zero), Vector128.Create(255f));
		Vector128<int> bytes = Vector128.ConvertToInt32(scaled + Vector128.Create(0.5f));
		uint ia = (uint)bytes.GetElement(3);
		uint ir = (uint)bytes.GetElement(2);
		uint ig = (uint)bytes.GetElement(1);
		uint ib = (uint)bytes.GetElement(0);
		if (ia == 255)
		{
			return 0xFF000000u | (ir << 16) | (ig << 8) | ib;
		}

		return (ia << 24) | (PaintColor.Mul255(ir, ia) << 16) | (PaintColor.Mul255(ig, ia) << 8) | PaintColor.Mul255(ib, ia);
	}

	/// <summary>
	/// Per triangle the colour of its first vertex and the difference to the next one, as (B, G, R, A) lanes: the
	/// terms <c>vc[v0]</c> and <c>vc[v1] - vc[v0]</c> of <see cref="Colour"/>.
	/// </summary>
	private Vector128<float>[] CreateFanEdges()
	{
		float[] vc = this.vertexChannels!;
		var edges = new Vector128<float>[2 * this.sectorCount];
		for (int sector = 0; sector < this.sectorCount; sector++)
		{
			int v0 = sector * 4;
			int v1 = ((sector + 1) % this.sectorCount) * 4;
			edges[2 * sector] = Vector128.Create(vc[v0 + 3], vc[v0 + 2], vc[v0 + 1], vc[v0]);
			edges[(2 * sector) + 1] = Vector128.Create(vc[v1 + 3] - vc[v0 + 3], vc[v1 + 2] - vc[v0 + 2], vc[v1 + 1] - vc[v0 + 1], vc[v1] - vc[v0]);
		}

		return edges;
	}

	/// <summary>
	/// <see cref="GradientRamp.Pack"/> without gamma for the channels in (B, G, R, A) lanes: the same single-precision
	/// arithmetic and rounding (<see cref="PaintColor.PackPremultiplied"/>), the colour channels in one vector.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint PackBgra(Vector128<float> bgra)
	{
		float a = bgra.GetElement(3);
		if (!(a > 0.5f))
		{
			return 0;
		}

		float k = 255f / a;

		// PaintColor.ToByte per lane: 0 at or below 0, 255 at or above 255, else truncate(v + 0.5).
		Vector128<float> scaled = Vector128.Min(Vector128.Max(bgra * Vector128.Create(k, k, k, 1f), Vector128<float>.Zero), Vector128.Create(255f));
		Vector128<int> bytes = Vector128.ConvertToInt32(scaled + Vector128.Create(0.5f));
		int ia = bytes.GetElement(3);
		if (ia != 255)
		{
			// Mul255(c, a) per colour lane: x = c·a + 128, (x + (x >> 8)) >> 8.
			Vector128<int> x = (bytes * ia) + Vector128.Create(128);
			bytes = Vector128.ShiftRightLogical(x + Vector128.ShiftRightLogical(x, 8), 8).WithElement(3, ia);
		}

		Vector128<ushort> words = Vector128.Narrow(bytes.AsUInt32(), bytes.AsUInt32());
		return Vector128.Narrow(words, words).AsUInt32().ToScalar();
	}
#endif

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private bool InSector(int i, double dx, double dy, out double a, out double b)
	{
		a = ((dx * this.e2y[i]) - (dy * this.e2x[i])) * this.invDet[i];
		b = ((this.e1x[i] * dy) - (this.e1y[i] * dx)) * this.invDet[i];
		return a >= -Epsilon && b >= -Epsilon && this.invDet[i] != 0;
	}

	/// <summary>
	/// <see cref="FindSector"/> for a star-shaped fan, starting at the neighbours of a triangle that the offset has just
	/// left: a span that crosses a flattened ellipse changes triangle every few pixels. The result is the same.
	/// </summary>
	/// <param name="sector">The triangle that was left.</param>
	/// <param name="dx">The offset from the centre.</param>
	/// <param name="dy">See <paramref name="dx"/>.</param>
	/// <param name="a">The coordinates in <paramref name="sector"/>, then those in the triangle found.</param>
	/// <param name="b">See <paramref name="a"/>.</param>
	/// <remarks>
	/// Because of the tolerance of <see cref="InSector"/> an offset next to an edge is in more than one triangle, and the
	/// lowest index counts. Another triangle can only take it within Epsilon times the longest edge vector of the edge.
	/// An offset that is further inside than that (<c>certain</c>, with a margin) is in this triangle alone; all others are
	/// left to <see cref="FindSector"/>, as is a triangle too far away to be worth the walk.
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private int WalkToSector(int sector, double dx, double dy, ref double a, ref double b)
	{
		// d = a * e1 + b * e2: with a negative a it is beyond e2, in one of the next triangles.
		int n = this.sectorCount;
		int step = a < b ? 1 : n - 1;
		for (int i = sector, left = Math.Min(n - 1, (n / 4) + 2); left > 0; left--)
		{
			i += step;
			i = i >= n ? i - n : i;
			if (this.InSector(i, dx, dy, out a, out b))
			{
				if (Math.Min(a, b) * Math.Abs(this.det[i]) > this.certain)
				{
					return i;
				}

				break;
			}
		}

		return this.FindSector(dx, dy, out a, out b);
	}

	/// <summary>
	/// Returns the first triangle of the fan (lowest index) whose sector contains the offset from the centre, with its
	/// coordinates, or -1: <see cref="InSector"/> of every triangle in order, several triangles per step in vectors
	/// (the same operations on every element, so the same triangle and coordinates as one at a time).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private int FindSector(double dx, double dy, out double a, out double b)
	{
		int n = this.sectorCount;
		int i = 0;
#if NET
		if (SimdMath.UseVector256 && n >= Vector256<double>.Count)
		{
			ref double e1x = ref MemoryMarshal.GetArrayDataReference(this.e1x);
			ref double e1y = ref MemoryMarshal.GetArrayDataReference(this.e1y);
			ref double e2x = ref MemoryMarshal.GetArrayDataReference(this.e2x);
			ref double e2y = ref MemoryMarshal.GetArrayDataReference(this.e2y);
			ref double inv = ref MemoryMarshal.GetArrayDataReference(this.invDet);
			Vector256<double> vdx = Vector256.Create(dx), vdy = Vector256.Create(dy), limit = Vector256.Create(-Epsilon);
			for (; i <= n - Vector256<double>.Count; i += Vector256<double>.Count)
			{
				Vector256<double> vi = Vector256.LoadUnsafe(ref inv, (nuint)i);
				Vector256<double> va = ((vdx * Vector256.LoadUnsafe(ref e2y, (nuint)i)) - (vdy * Vector256.LoadUnsafe(ref e2x, (nuint)i))) * vi;
				Vector256<double> vb = ((Vector256.LoadUnsafe(ref e1x, (nuint)i) * vdy) - (Vector256.LoadUnsafe(ref e1y, (nuint)i) * vdx)) * vi;
				Vector256<double> inside = Vector256.GreaterThanOrEqual(va, limit) & Vector256.GreaterThanOrEqual(vb, limit)
					& ~Vector256.Equals(vi, Vector256<double>.Zero);
				uint bits = inside.ExtractMostSignificantBits();
				if (bits != 0)
				{
					int k = BitOperations.TrailingZeroCount(bits);
					a = va.GetElement(k);
					b = vb.GetElement(k);
					return i + k;
				}
			}
		}
		else if (SimdMath.UseVector128 && n >= Vector128<double>.Count)
		{
			ref double e1x = ref MemoryMarshal.GetArrayDataReference(this.e1x);
			ref double e1y = ref MemoryMarshal.GetArrayDataReference(this.e1y);
			ref double e2x = ref MemoryMarshal.GetArrayDataReference(this.e2x);
			ref double e2y = ref MemoryMarshal.GetArrayDataReference(this.e2y);
			ref double inv = ref MemoryMarshal.GetArrayDataReference(this.invDet);
			Vector128<double> vdx = Vector128.Create(dx), vdy = Vector128.Create(dy), limit = Vector128.Create(-Epsilon);
			for (; i <= n - Vector128<double>.Count; i += Vector128<double>.Count)
			{
				Vector128<double> vi = Vector128.LoadUnsafe(ref inv, (nuint)i);
				Vector128<double> va = ((vdx * Vector128.LoadUnsafe(ref e2y, (nuint)i)) - (vdy * Vector128.LoadUnsafe(ref e2x, (nuint)i))) * vi;
				Vector128<double> vb = ((Vector128.LoadUnsafe(ref e1x, (nuint)i) * vdy) - (Vector128.LoadUnsafe(ref e1y, (nuint)i) * vdx)) * vi;
				Vector128<double> inside = Vector128.GreaterThanOrEqual(va, limit) & Vector128.GreaterThanOrEqual(vb, limit)
					& ~Vector128.Equals(vi, Vector128<double>.Zero);
				uint bits = inside.ExtractMostSignificantBits();
				if (bits != 0)
				{
					int k = BitOperations.TrailingZeroCount(bits);
					a = va.GetElement(k);
					b = vb.GetElement(k);
					return i + k;
				}
			}
		}
#endif

		for (; i < n; i++)
		{
			if (this.InSector(i, dx, dy, out a, out b))
			{
				return i;
			}
		}

		a = b = 0;
		return -1;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private uint Shade(double dx, double dy, ref int sector)
	{
		double a, b;
		if (this.starShaped)
		{
			if (!this.InSector(sector, dx, dy, out a, out b))
			{
				int found = this.WalkToSector(sector, dx, dy, ref a, ref b);
				if (found < 0)
				{
					return 0;
				}

				sector = found;
			}

			if (a + b > 1 + Epsilon)
			{
				return 0;
			}
		}
		else
		{
			// Overlapping fan: the last triangle containing the point wins.
			int found = -1;
			a = b = 0;
			for (int i = this.sectorCount - 1; i >= 0; i--)
			{
				if (this.InSector(i, dx, dy, out a, out b) && a + b <= 1 + Epsilon)
				{
					found = i;
					break;
				}
			}

			if (found < 0)
			{
				return 0;
			}

			sector = found;
		}

		double s = a + b;
		double u = s > 0 ? b / s : 0;
		double level;
		if (this.uniformFocus)
		{
			double f = this.focusX;
			level = f >= 1 ? 0 : (s - f) / (1 - f);
		}
		else
		{
			level = this.SolveLevel(sector, dx, dy, ref u);
		}

		return this.Colour(sector, level, u);
	}

	// The colour at a level (0 = centre region, 1 = boundary) and edge parameter u in a triangle.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private uint Colour(int sector, double level, double u)
	{
		// Blend position: 0 on the boundary, 1 at the centre.
		double pos = 1 - MathCompat.Clamp(level, 0, 1);
		int k = (int)((pos * TableSize) + 0.5);
		if (this.colorTable is { } table)
		{
			return table[k];
		}

		float factor = this.factorTable![k];
		int v0 = sector * 4;
		int v1 = ((sector + 1) % this.sectorCount) * 4;
		float fu = (float)u;
		float[] vc = this.vertexChannels!;
		float[] cc = this.centerChannels;
		float ba = vc[v0] + ((vc[v1] - vc[v0]) * fu);
		float br = vc[v0 + 1] + ((vc[v1 + 1] - vc[v0 + 1]) * fu);
		float bg = vc[v0 + 2] + ((vc[v1 + 2] - vc[v0 + 2]) * fu);
		float bb = vc[v0 + 3] + ((vc[v1 + 3] - vc[v0 + 3]) * fu);
		return GradientRamp.Pack(
			ba + ((cc[0] - ba) * factor),
			br + ((cc[1] - br) * factor),
			bg + ((cc[2] - bg) * factor),
			bb + ((cc[3] - bb) * factor),
			this.gamma);
	}

	// Non-uniform focus scales: finds the level L (0 = inner polygon, 1 = boundary) of the polygon scaled about the
	// centre by k(L) = f + L * (1 - f) per axis whose edge of this triangle passes through d, and the edge parameter u.
	private double SolveLevel(int i, double dx, double dy, ref double u)
	{
		double gx = this.e2x[i] - this.e1x[i];
		double gy = this.e2y[i] - this.e1y[i];
		double hx = 1 - this.focusX;
		double hy = 1 - this.focusY;
		double fx = this.focusX;
		double fy = this.focusY;
		double d = this.det[i];

		// dx * ky * gy - dy * kx * gx - det * kx * ky = 0, quadratic in L.
		double qa = -d * hx * hy;
		double qb = (dx * gy * hy) - (dy * gx * hx) - (d * ((fx * hy) + (fy * hx)));
		double qc = (dx * gy * fy) - (dy * gx * fx) - (d * fx * fy);
		double level;
		if (Math.Abs(qa) < 1e-300)
		{
			level = qb != 0 ? -qc / qb : 0;
		}
		else
		{
			double disc = (qb * qb) - (4 * qa * qc);
			if (disc < 0)
			{
				return 0;
			}

			double r = Math.Sqrt(disc);
			level = Math.Max((-qb + r) / (2 * qa), (-qb - r) / (2 * qa));
		}

		double kx = fx + (level * hx);
		double ky = fy + (level * hy);
		if (!(kx > 0 && ky > 0))
		{
			return 0;
		}

		double qx = (dx / kx) - this.e1x[i];
		double qy = (dy / ky) - this.e1y[i];
		double gg = (gx * gx) + (gy * gy);
		u = gg > 0 ? MathCompat.Clamp(((qx * gx) + (qy * gy)) / gg, 0, 1) : 0;
		return level;
	}

	// Builds the fan triangles and reports whether they tile the polygon without overlap (star-shaped from the
	// centre, all turning the same way once around), and the square of the longest edge vector.
	private bool BuildFan(PathGradientDescription description, out double reach)
	{
		reach = 0;
		int n = this.sectorCount;
		int sign = 0;
		bool consistent = true;
		int up = 0, down = 0;
		for (int i = 0; i < n; i++)
		{
			PointF v0 = description.PointAt(i);
			PointF v1 = description.PointAt((i + 1) % n);
			double ax = v0.X - this.cx, ay = v0.Y - this.cy;
			double bx = v1.X - this.cx, by = v1.Y - this.cy;
			this.e1x[i] = ax;
			this.e1y[i] = ay;
			this.e2x[i] = bx;
			this.e2y[i] = by;
			reach = Math.Max(reach, (ax * ax) + (ay * ay));
			double cross = (ax * by) - (ay * bx);
			this.det[i] = cross;
			double inv = cross != 0 ? 1 / cross : 0;
			this.invDet[i] = MathCompat.IsFinite(inv) ? inv : 0;
			up += ay < 0 && by >= 0 ? 1 : 0;
			down += ay >= 0 && by < 0 ? 1 : 0;
			if (cross != 0)
			{
				int s = Math.Sign(cross);
				consistent &= sign == 0 || s == sign;
				sign = s;
			}
			else if ((ax * bx) + (ay * by) <= 0)
			{
				// The centre lies on this edge or is a point of it: the fan folds back.
				consistent = false;
			}
		}

		// When every edge turns the same way, by less than half a turn, it is once around when the ray to the right is
		// crossed once.
		return consistent && sign != 0 && (sign > 0 ? up : down) == 1;
	}
}
