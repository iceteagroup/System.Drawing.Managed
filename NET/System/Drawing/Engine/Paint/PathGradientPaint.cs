// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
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
/// a fan triangle (the triangle of the previous pixel is tried first, so a span usually costs one test per pixel), and
/// coloured from a premultiplied table indexed by the blend position when the colour depends on that position only
/// (interpolation colours, or equal surround colours), otherwise by interpolating the corner colours.
/// </remarks>
internal sealed class PathGradientPaint : IPaintSource
{
	private const int TableSize = 1024; // entries at k / TableSize, k = 0..TableSize
	private const double Epsilon = 1e-9;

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
		this.starShaped = this.BuildFan(description);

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
			this.colorTable = new uint[TableSize + 1];
			GradientRamp.FromColorBlend(colors, this.gamma).Fill(this.colorTable, 0, 1f / TableSize);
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
				this.factorTable = new float[TableSize + 1];
				for (int k = 0; k <= TableSize; k++)
				{
					this.factorTable[k] = description.Blend?.Evaluate(k / (float)TableSize) ?? k / (float)TableSize;
				}

				this.vertexChannels = new float[n * 4];
				for (int i = 0; i < n; i++)
				{
					GradientRamp.ToChannels(description.SurroundColorAt(i), this.gamma, this.vertexChannels.AsSpan(i * 4, 4));
				}

				GradientRamp.ToChannels(description.CenterColor, this.gamma, this.centerChannels);
			}
		}

		PaintAffine toDevice = PaintAffine.From(description.Transform).Then(PaintAffine.From(worldToDevice));
		this.valid = toDevice.TryInvert(out this.toBrush)
			&& (!this.tiled || (this.tileW > 0 && this.tileH > 0));
	}

	/// <inheritdoc/>
	/// <remarks>Always false: the brush is transparent outside its boundary.</remarks>
	public bool IsOpaque => false;

	/// <summary>Gets the colours by blend position, for the next paint with the same colours, if there are any.</summary>
	internal uint[]? ColorTable => this.colorTable;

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
		focus = new Vector2((float)((this.cx - this.tileX - rx) / rx), (float)((this.cy - this.tileY - ry) / ry));
		if (!(focus.Length() < 0.95F))
		{
			return false;
		}

		for (int i = 0; i < this.sectorCount; i++)
		{
			if (Off(this.e1x[i] / rx, this.e1y[i] / ry, focus) || Off((this.e1x[i] + this.e2x[i]) / (2 * rx), (this.e1y[i] + this.e2y[i]) / (2 * ry), focus))
			{
				return false;
			}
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
		double x = this.cx - m.X(0, 0), y = this.cy - m.Y(0, 0);
		centerX = (((x * m.M22) - (y * m.M21)) / det) + 0.5 - this.pixelOffset;
		centerY = (((y * m.M11) - (x * m.M12)) / det) + 0.5 - this.pixelOffset;
		return true;

		bool Off(double px, double py, Vector2 from) => Math.Abs(Math.Sqrt(((px + from.X) * (px + from.X)) + ((py + from.Y) * (py + from.Y))) - 1) > tolerance;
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
		if (!this.tiled && this.starShaped && this.uniformFocus)
		{
			this.FanSpan(bx0 - this.cx, by0 - this.cy, m.M11, m.M12, destination);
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
					int found = this.FindSector(dx, dy, out a, out b);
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
	/// Returns the first triangle of the fan (lowest index) whose sector contains the offset from the centre, with its
	/// coordinates, or -1: <see cref="InSector"/> of every triangle in order, several triangles per step in vectors
	/// (the same operations on every element, so the same triangle and coordinates as one at a time). A span that
	/// crosses a flattened ellipse changes triangle every few pixels.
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
				int found = this.FindSector(dx, dy, out a, out b);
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
	// centre, all turning the same way once around).
	private bool BuildFan(PathGradientDescription description)
	{
		int n = this.sectorCount;
		int sign = 0;
		bool consistent = true;
		double angle = 0;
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
			double cross = (ax * by) - (ay * bx);
			this.det[i] = cross;
			double inv = cross != 0 ? 1 / cross : 0;
			this.invDet[i] = MathCompat.IsFinite(inv) ? inv : 0;
			angle += Math.Atan2(cross, (ax * bx) + (ay * by));
			if (cross != 0)
			{
				int s = Math.Sign(cross);
				consistent &= sign == 0 || s == sign;
				sign = s;
			}
			else if ((ax * bx) + (ay * by) < 0)
			{
				// The centre lies on this edge: the fan folds back.
				consistent = false;
			}
		}

		return consistent && sign != 0 && Math.Abs(Math.Abs(angle) - (2 * Math.PI)) < 1e-6;
	}
}
