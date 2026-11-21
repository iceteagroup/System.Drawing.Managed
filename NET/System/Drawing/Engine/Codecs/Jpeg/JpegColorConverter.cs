// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Upsampling of the component planes and conversion to the GDI+ output layout.</summary>
internal static class JpegColorConverter
{
	// JFIF 1.02: R = Y + 1.402 (Cr - 128), G = Y - 0.344136 (Cb - 128) - 0.714136 (Cr - 128), B = Y + 1.772 (Cb - 128).
	// The fractional parts are applied in Q15 with rounding, (a × c + 2^14) >> 15, identically in the scalar and the
	// SIMD code: 1.402 = 1 + 13173/32768, 1.772 = 1 + 25297/32768, 0.344136 = 11277/32768, 0.714136 = 23401/32768.
	private const short CrR = 13173;
	private const short CbB = 25297;
	private const short CbG = 11277;
	private const short CrG = 23401;

	// Offset of 0 in RangeLimit: the sums of YCbCrToRgb lie in -227 .. 482.
	private const int RangeOffset = 256;

#if NET
	private static readonly Vector128<byte>[] InterleaveMasks = CreateInterleaveMasks();
#endif

	// Per chroma value v (0..255), with c = v - 128: c + Q15(c, CbB), Q15(c, CbG), Q15(c, CrG), c + Q15(c, CrR).
	private static readonly int[] ChromaTerms = CreateChromaTerms();

	// RangeLimit[RangeOffset + s] = Clamp(s).
	private static readonly byte[] RangeLimit = CreateRangeLimit();

	/// <summary>Gets the layout GDI+ reports for a colour space: 8bpp indexed (grey palette) or 24bpp RGB.</summary>
	public static PixelLayout LayoutFor(JpegColorSpace colorSpace) =>
		colorSpace == JpegColorSpace.Grayscale ? PixelLayout.Format8bppIndexed : PixelLayout.Format24bppRgb;

	/// <summary>Creates the output buffer of <paramref name="frame"/> at its output (possibly reduced) size.</summary>
	/// <param name="frame">The frame, its geometry computed.</param>
	/// <param name="colorSpace">The colour model of the components.</param>
	/// <returns>The buffer, with the grey palette for greyscale files.</returns>
	public static PixelBuffer CreateOutput(JpegFrame frame, JpegColorSpace colorSpace)
	{
		var output = new PixelBuffer(frame.OutputWidth, frame.OutputHeight, LayoutFor(colorSpace));
		if (colorSpace == JpegColorSpace.Grayscale)
		{
			uint[] palette = output.Palette!;
			for (int i = 0; i < 256; i++)
			{
				palette[i] = 0xFF000000u | ((uint)i * 0x010101u);
			}
		}

		return output;
	}

	/// <summary>Converts the decoded planes of <paramref name="frame"/> to a new pixel buffer (all planes complete).</summary>
	/// <param name="frame">The frame whose component planes are complete.</param>
	/// <param name="colorSpace">The colour model of the components.</param>
	/// <param name="adobeInverted">Whether CMYK/YCCK samples use the Adobe convention (0 = full ink).</param>
	/// <returns>The pixels.</returns>
	public static PixelBuffer Convert(JpegFrame frame, JpegColorSpace colorSpace, bool adobeInverted)
	{
		PixelBuffer output = CreateOutput(frame, colorSpace);
		new RowConverter(frame, colorSpace, adobeInverted, output).Convert(0, output.Height);
		return output;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Clamp(int value) => (uint)value <= 255 ? (byte)value : value < 0 ? (byte)0 : (byte)255;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Q15(int value, int constant) => ((value * constant) + 16384) >> 15;

	private static int[] CreateChromaTerms()
	{
		var terms = new int[256 * 4];
		for (int v = 0; v < 256; v++)
		{
			int c = v - 128;
			terms[(v * 4) + 0] = c + Q15(c, CbB);
			terms[(v * 4) + 1] = Q15(c, CbG);
			terms[(v * 4) + 2] = Q15(c, CrG);
			terms[(v * 4) + 3] = c + Q15(c, CrR);
		}

		return terms;
	}

	private static byte[] CreateRangeLimit()
	{
		var table = new byte[1024];
		for (int i = 0; i < table.Length; i++)
		{
			table[i] = Clamp(i - RangeOffset);
		}

		return table;
	}

	/// <summary>Converts one YCbCr sample triple to R, G, B (scalar reference of the SIMD path).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static void YCbCrToRgb(int luma, int cb, int cr, out byte r, out byte g, out byte b)
	{
		cb -= 128;
		cr -= 128;
		r = Clamp(luma + cr + Q15(cr, CrR));
		g = Clamp(luma - Q15(cb, CbG) - Q15(cr, CrG));
		b = Clamp(luma + cb + Q15(cb, CbB));
	}

	/// <summary>Converts one row of YCbCr samples to B, G, R bytes.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	internal static unsafe void YCbCrToBgr(ReadOnlySpan<byte> yRow, ReadOnlySpan<byte> cbRow, ReadOnlySpan<byte> crRow, Span<byte> bgr)
	{
		int n = yRow.Length;
		cbRow = cbRow[..n];
		crRow = crRow[..n];
		bgr = bgr[..(n * 3)];
		int x = 0;
#if NET
		if (n >= 16 && !(Ssse3.IsSupported && SimdMath.UseNative) && SimdMath.UseVector128 && SimdMath.HasShuffle)
		{
			fixed (byte* py = yRow, pcb = cbRow, pcr = crRow, po = bgr)
			{
				Vector128<byte>[] masks = InterleaveMasks;
				Vector128<short> bias = Vector128.Create((short)128);
				for (; x + 16 <= n; x += 16)
				{
					(Vector128<ushort> y0, Vector128<ushort> y1) = Vector128.Widen(Vector128.Load(py + x));
					(Vector128<ushort> cb0, Vector128<ushort> cb1) = Vector128.Widen(Vector128.Load(pcb + x));
					(Vector128<ushort> cr0, Vector128<ushort> cr1) = Vector128.Widen(Vector128.Load(pcr + x));
					Convert8(y0.AsInt16(), cb0.AsInt16() - bias, cr0.AsInt16() - bias, out Vector128<short> r0, out Vector128<short> g0, out Vector128<short> b0);
					Convert8(y1.AsInt16(), cb1.AsInt16() - bias, cr1.AsInt16() - bias, out Vector128<short> r1, out Vector128<short> g1, out Vector128<short> b1);
					Vector128<byte> r = NarrowSaturate(r0, r1);
					Vector128<byte> g = NarrowSaturate(g0, g1);
					Vector128<byte> b = NarrowSaturate(b0, b1);
					byte* o = po + (x * 3);
					(SimdMath.Shuffle(b, masks[0]) | SimdMath.Shuffle(g, masks[1]) | SimdMath.Shuffle(r, masks[2])).Store(o);
					(SimdMath.Shuffle(b, masks[3]) | SimdMath.Shuffle(g, masks[4]) | SimdMath.Shuffle(r, masks[5])).Store(o + 16);
					(SimdMath.Shuffle(b, masks[6]) | SimdMath.Shuffle(g, masks[7]) | SimdMath.Shuffle(r, masks[8])).Store(o + 32);
				}
			}
		}
		else if (Ssse3.IsSupported && SimdMath.UseNative && n >= 16)
		{
			fixed (byte* py = yRow, pcb = cbRow, pcr = crRow, po = bgr)
			{
				Vector128<byte>[] masks = InterleaveMasks;
				Vector128<short> bias = Vector128.Create((short)128);
				Vector128<short> crR = Vector128.Create(CrR);
				Vector128<short> cbB = Vector128.Create(CbB);
				Vector128<short> cbG = Vector128.Create(CbG);
				Vector128<short> crG = Vector128.Create(CrG);
				for (; x + 16 <= n; x += 16)
				{
					Vector128<byte> vy = Sse2.LoadVector128(py + x);
					Vector128<byte> vcb = Sse2.LoadVector128(pcb + x);
					Vector128<byte> vcr = Sse2.LoadVector128(pcr + x);
					Convert8(Sse2.UnpackLow(vy, Vector128<byte>.Zero).AsInt16(), Sse2.UnpackLow(vcb, Vector128<byte>.Zero).AsInt16() - bias, Sse2.UnpackLow(vcr, Vector128<byte>.Zero).AsInt16() - bias, crR, cbB, cbG, crG, out Vector128<short> r0, out Vector128<short> g0, out Vector128<short> b0);
					Convert8(Sse2.UnpackHigh(vy, Vector128<byte>.Zero).AsInt16(), Sse2.UnpackHigh(vcb, Vector128<byte>.Zero).AsInt16() - bias, Sse2.UnpackHigh(vcr, Vector128<byte>.Zero).AsInt16() - bias, crR, cbB, cbG, crG, out Vector128<short> r1, out Vector128<short> g1, out Vector128<short> b1);
					Vector128<byte> r = Sse2.PackUnsignedSaturate(r0, r1);
					Vector128<byte> g = Sse2.PackUnsignedSaturate(g0, g1);
					Vector128<byte> b = Sse2.PackUnsignedSaturate(b0, b1);
					byte* o = po + (x * 3);
					Sse2.Store(o, Ssse3.Shuffle(b, masks[0]) | Ssse3.Shuffle(g, masks[1]) | Ssse3.Shuffle(r, masks[2]));
					Sse2.Store(o + 16, Ssse3.Shuffle(b, masks[3]) | Ssse3.Shuffle(g, masks[4]) | Ssse3.Shuffle(r, masks[5]));
					Sse2.Store(o + 32, Ssse3.Shuffle(b, masks[6]) | Ssse3.Shuffle(g, masks[7]) | Ssse3.Shuffle(r, masks[8]));
				}
			}
		}
#endif

		if (x < n)
		{
			fixed (byte* py = yRow, pcb = cbRow, pcr = crRow, po = bgr)
			{
				// YCbCrToRgb with its per-chroma terms from tables (ChromaTerms) and the clamp from a range table, on
				// pointers: the scalar code Mono runs.
				fixed (int* terms = ChromaTerms)
				{
					fixed (byte* range = RangeLimit)
					{
						byte* limit = range + RangeOffset;
						for (; x < n; x++)
						{
							int luma = py[x];
							int* cb = terms + (pcb[x] * 4);
							int* cr = terms + (pcr[x] * 4);
							byte* o = po + (x * 3);
							o[0] = limit[luma + cb[0]];
							o[1] = limit[luma - cb[1] - cr[2]];
							o[2] = limit[luma + cr[3]];
						}
					}
				}
			}
		}
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Convert8(
		Vector128<short> luma,
		Vector128<short> cb,
		Vector128<short> cr,
		Vector128<short> crR,
		Vector128<short> cbB,
		Vector128<short> cbG,
		Vector128<short> crG,
		out Vector128<short> r,
		out Vector128<short> g,
		out Vector128<short> b)
	{
		r = luma + cr + Ssse3.MultiplyHighRoundScale(cr, crR);
		g = luma - Ssse3.MultiplyHighRoundScale(cb, cbG) - Ssse3.MultiplyHighRoundScale(cr, crG);
		b = luma + cb + Ssse3.MultiplyHighRoundScale(cb, cbB);
	}

	/// <summary>The 128-bit form of the conversion (ARM64): the same Q15 products, rounded and saturated alike.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Convert8(Vector128<short> luma, Vector128<short> cb, Vector128<short> cr, out Vector128<short> r, out Vector128<short> g, out Vector128<short> b)
	{
		r = luma + cr + MultiplyQ15(cr, CrR);
		g = luma - MultiplyQ15(cb, CbG) - MultiplyQ15(cr, CrG);
		b = luma + cb + MultiplyQ15(cb, CbB);
	}

	/// <summary>(a × c + 2^14) &gt;&gt; 15 per lane: ARM64 SQRDMULH, x86 PMULHRSW (no saturation occurs: |a| &lt; 256).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<short> MultiplyQ15(Vector128<short> a, short c)
	{
		if (AdvSimd.IsSupported)
		{
			return AdvSimd.MultiplyRoundedDoublingSaturateHigh(a, Vector128.Create(c));
		}

		if (Ssse3.IsSupported)
		{
			return Ssse3.MultiplyHighRoundScale(a, Vector128.Create(c));
		}

		(Vector128<int> lo, Vector128<int> hi) = Vector128.Widen(a);
		Vector128<int> k = Vector128.Create((int)c);
		Vector128<int> half = Vector128.Create(16384);
		return Vector128.Narrow(Vector128.ShiftRightArithmetic((lo * k) + half, 15), Vector128.ShiftRightArithmetic((hi * k) + half, 15));
	}

	/// <summary>Packs 16-bit lanes to bytes with unsigned saturation.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<byte> NarrowSaturate(Vector128<short> lo, Vector128<short> hi)
	{
		if (AdvSimd.IsSupported)
		{
			return AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(lo), hi);
		}

		if (Sse2.IsSupported)
		{
			return Sse2.PackUnsignedSaturate(lo, hi);
		}

		Vector128<short> max = Vector128.Create((short)255);
		return Vector128.Narrow(
			Vector128.Max(Vector128.Min(lo, max), Vector128<short>.Zero).AsUInt16(),
			Vector128.Max(Vector128.Min(hi, max), Vector128<short>.Zero).AsUInt16());
	}

	/// <summary>Shuffle masks interleaving 16 B, 16 G and 16 R bytes into 48 bytes B, G, R, B, G, R, ...</summary>
	private static Vector128<byte>[] CreateInterleaveMasks()
	{
		var masks = new Vector128<byte>[9];
		Span<byte> m = stackalloc byte[16];
		for (int part = 0; part < 3; part++)
		{
			for (int channel = 0; channel < 3; channel++)
			{
				for (int i = 0; i < 16; i++)
				{
					int j = (part * 16) + i;
					m[i] = j % 3 == channel ? (byte)(j / 3) : (byte)0x80;
				}

				masks[(part * 3) + channel] = Vector128.Create((ReadOnlySpan<byte>)m);
			}
		}

		return masks;
	}
#endif

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void RgbToBgr(ReadOnlySpan<byte> r, ReadOnlySpan<byte> g, ReadOnlySpan<byte> b, Span<byte> bgr)
	{
		for (int x = 0; x < r.Length; x++)
		{
			bgr[x * 3] = b[x];
			bgr[(x * 3) + 1] = g[x];
			bgr[(x * 3) + 2] = r[x];
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void CmykToBgr(ReadOnlySpan<byte> c0, ReadOnlySpan<byte> c1, ReadOnlySpan<byte> c2, ReadOnlySpan<byte> k, Span<byte> bgr, bool inverted, bool ycck)
	{
		// GDI+ parity: unverified (GDI+ converts CMYK JPEGs to 24bpp RGB without colour management; check the exact
		// formula and rounding against WIC/GDI+ output of an Adobe CMYK and a YCCK file).
		for (int x = 0; x < k.Length; x++)
		{
			int c;
			int m;
			int ye;
			if (ycck)
			{
				// YCCK: the YCbCr transform encodes (255 - C, 255 - M, 255 - Y) of the stored CMY (Adobe TN 5116).
				YCbCrToRgb(c0[x], c1[x], c2[x], out byte r, out byte g, out byte b);
				c = 255 - r;
				m = 255 - g;
				ye = 255 - b;
			}
			else
			{
				c = c0[x];
				m = c1[x];
				ye = c2[x];
			}

			int kk = k[x];
			if (!inverted)
			{
				c = 255 - c;
				m = 255 - m;
				ye = 255 - ye;
				kk = 255 - kk;
			}

			// The values now mean "amount of light": R = (255 - C) (255 - K) / 255 in ink terms.
			int o = x * 3;
			bgr[o] = (byte)(((ye * kk) + 127) / 255);
			bgr[o + 1] = (byte)(((m * kk) + 127) / 255);
			bgr[o + 2] = (byte)(((c * kk) + 127) / 255);
		}
	}

	/// <summary>
	/// Converts output rows from the component planes, which may be rings of a few MCU lines (the rows a call converts,
	/// and the rows next to them, must still be in the rings).
	/// </summary>
	internal sealed class RowConverter
	{
		private readonly JpegColorSpace colorSpace;
		private readonly bool adobeInverted;
		private readonly PixelBuffer output;
		private readonly RowSource[] sources;

		/// <summary>Initializes a new instance of the <see cref="RowConverter"/> class.</summary>
		/// <param name="frame">The frame, its geometry computed.</param>
		/// <param name="colorSpace">The colour model of the components.</param>
		/// <param name="adobeInverted">Whether CMYK/YCCK samples use the Adobe convention (0 = full ink).</param>
		/// <param name="output">The destination, <see cref="JpegFrame.OutputWidth"/> × <see cref="JpegFrame.OutputHeight"/>.</param>
		public RowConverter(JpegFrame frame, JpegColorSpace colorSpace, bool adobeInverted, PixelBuffer output)
		{
			this.colorSpace = colorSpace;
			this.adobeInverted = adobeInverted;
			this.output = output;
			this.sources = new RowSource[frame.Components.Length];
			for (int i = 0; i < this.sources.Length; i++)
			{
				this.sources[i] = new RowSource(frame, frame.Components[i]);
			}
		}

		/// <summary>Converts the output rows <paramref name="y0"/> (inclusive) to <paramref name="y1"/> (exclusive).</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public void Convert(int y0, int y1)
		{
			PixelBuffer output = this.output;
			RowSource[] sources = this.sources;
			int width = output.Width;
			byte[] data = output.Data;
			for (int y = y0; y < y1; y++)
			{
				Span<byte> row = data.AsSpan(y * output.Stride, this.colorSpace == JpegColorSpace.Grayscale ? width : width * 3);
				switch (this.colorSpace)
				{
					case JpegColorSpace.Grayscale:
						sources[0].GetRow(y).CopyTo(row);
						break;
					case JpegColorSpace.YCbCr:
						YCbCrToBgr(sources[0].GetRow(y), sources[1].GetRow(y), sources[2].GetRow(y), row);
						break;
					case JpegColorSpace.Rgb:
						RgbToBgr(sources[0].GetRow(y), sources[1].GetRow(y), sources[2].GetRow(y), row);
						break;
					case JpegColorSpace.Cmyk:
						CmykToBgr(sources[0].GetRow(y), sources[1].GetRow(y), sources[2].GetRow(y), sources[3].GetRow(y), row, this.adobeInverted, false);
						break;
					default:
						CmykToBgr(sources[0].GetRow(y), sources[1].GetRow(y), sources[2].GetRow(y), sources[3].GetRow(y), row, this.adobeInverted, true);
						break;
				}
			}
		}
	}

	/// <summary>
	/// Produces full-resolution rows of one component. Subsampled components are interpolated linearly between sample
	/// centres (the "triangle" filter: 3/4 and 1/4 weights for 2:1), with the samples at the image edges replicated.
	/// 2:1 ratios have exact integer fast paths; other ratios (3:1, 4:1, 3:2, ...) use 8-bit fixed-point weights.
	/// </summary>
	/// <remarks>
	/// GDI+ parity: unverified (GDI+ uses its own chroma upsampling; check a 4:2:0 file with sharp chroma edges against
	/// Bitmap.GetPixel on Windows and decide whether replication is closer).
	/// </remarks>
	private sealed class RowSource
	{
		private readonly JpegComponent component;
		private readonly int width;
		private readonly int ratioH;
		private readonly int ratioV;
		private readonly int factorV;
		private readonly int maxV;
		private readonly int[]? x0;
		private readonly int[]? x1;
		private readonly int[]? w1;
		private readonly int[]? vertical;
		private readonly short[]? verticalShort;
		private readonly byte[]? row;

		public RowSource(JpegFrame frame, JpegComponent component)
		{
			this.component = component;
			this.width = frame.OutputWidth;

			// 1 = same resolution (also a component the reduced decode brought to the output grid), 2 = exactly half,
			// 0 = any other ratio.
			this.ratioH = !component.UpsampleH ? 1 : component.H * 2 == frame.MaxH ? 2 : 0;
			this.ratioV = !component.UpsampleV ? 1 : component.V * 2 == frame.MaxV ? 2 : 0;
			this.factorV = component.V;
			this.maxV = frame.MaxV;
			if (this.ratioH == 1 && this.ratioV == 1)
			{
				return;
			}

			if (this.ratioH == 0)
			{
				this.x0 = new int[this.width];
				this.x1 = new int[this.width];
				this.w1 = new int[this.width];
				for (int x = 0; x < this.width; x++)
				{
					Position(x, component.H, frame.MaxH, component.OutWidth, out this.x0[x], out this.x1[x], out this.w1[x]);
				}
			}

			this.vertical = new int[component.OutWidth];
			this.verticalShort = new short[component.OutWidth];
			this.row = new byte[this.width];
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public ReadOnlySpan<byte> GetRow(int y)
		{
			JpegComponent c = this.component;
			byte[] plane = c.Plane!;
			int stride = c.PlaneStride;
			int rows = c.PlaneRows;
			if (this.ratioH == 1 && this.ratioV == 1)
			{
				return plane.AsSpan((y % rows) * stride, this.width);
			}

#if NET
			if (this.ratioH == 2 && (this.ratioV == 1 || this.ratioV == 2) && SimdMath.UseVector128)
			{
				return this.UpsampleH2(y);
			}
#endif

			if (this.ratioH == 2 && (this.ratioV == 1 || this.ratioV == 2))
			{
				return this.UpsampleH2Scalar(y);
			}

			// Vertical pass into 'vertical', with the scale 2^shift.
			int[] vertical = this.vertical!;
			int cw = c.OutWidth;

			// The loops below index through references (Mono checks every span index); the spans taken above and
			// the buffers sized at construction (vertical: the component width, row: the output width) bound them.
			ref int vr = ref ArrayCompat.GetDataReference(vertical);
			int ch = c.OutHeight;
			int shift;
			if (this.ratioV == 1)
			{
				ReadOnlySpan<byte> r = plane.AsSpan((y % rows) * stride, cw);
				ref byte rr = ref MemoryMarshal.GetReference(r);
				for (int x = 0; x < cw; x++)
				{
					Unsafe.Add(ref vr, x) = Unsafe.Add(ref rr, x);
				}

				shift = 0;
			}
			else if (this.ratioV == 2)
			{
				int near = y >> 1;
				int far = MathCompat.Clamp((y & 1) == 0 ? near - 1 : near + 1, 0, ch - 1);
				near = Math.Min(near, ch - 1);
				ref byte rn = ref MemoryMarshal.GetReference(plane.AsSpan((near % rows) * stride, cw));
				ref byte rf = ref MemoryMarshal.GetReference(plane.AsSpan((far % rows) * stride, cw));
				for (int x = 0; x < cw; x++)
				{
					Unsafe.Add(ref vr, x) = (3 * Unsafe.Add(ref rn, x)) + Unsafe.Add(ref rf, x);
				}

				shift = 2;
			}
			else
			{
				Position(y, this.factorV, this.maxV, ch, out int y0, out int y1, out int wy);
				ref byte r0 = ref MemoryMarshal.GetReference(plane.AsSpan((y0 % rows) * stride, cw));
				ref byte r1 = ref MemoryMarshal.GetReference(plane.AsSpan((y1 % rows) * stride, cw));
				int wy0 = 256 - wy;
				for (int x = 0; x < cw; x++)
				{
					Unsafe.Add(ref vr, x) = (Unsafe.Add(ref r0, x) * wy0) + (Unsafe.Add(ref r1, x) * wy);
				}

				shift = 8;
			}

			// Horizontal pass.
			byte[] result = this.row!;
			int n = result.Length;
			if (this.ratioH == 1)
			{
				int round = (1 << shift) >> 1;
				ref byte o = ref ArrayCompat.GetDataReference(result);
				_ = vertical.AsSpan(0, n);
				for (int x = 0; x < n; x++)
				{
					Unsafe.Add(ref o, x) = (byte)((Unsafe.Add(ref vr, x) + round) >> shift);
				}
			}
			else if (this.ratioH == 2)
			{
				// out[2i] = (3 v[i] + v[i - 1]) / 4, out[2i + 1] = (3 v[i] + v[i + 1]) / 4, edges replicated.
				int total = shift + 2;
				int round = 1 << (total - 1);
				int last = cw - 1;
				int pairs = n >> 1;
				int interior = Math.Min(pairs, last);
				Span<byte> o = result.AsSpan(0, n);
				ReadOnlySpan<int> v = vertical.AsSpan(0, cw);
				if (pairs > 0)
				{
					int c0 = 3 * v[0];
					o[0] = (byte)((c0 + v[0] + round) >> total);
					o[1] = (byte)((c0 + v[Math.Min(1, last)] + round) >> total);
				}

				// interior <= min(n / 2, cw - 1): v[i + 1] and o[2i + 1] stay in range.
				ref byte op = ref MemoryMarshal.GetReference(o);
				for (int i = 1; i < interior; i++)
				{
					int center = (3 * Unsafe.Add(ref vr, i)) + round;
					Unsafe.Add(ref op, 2 * i) = (byte)((center + Unsafe.Add(ref vr, i - 1)) >> total);
					Unsafe.Add(ref op, (2 * i) + 1) = (byte)((center + Unsafe.Add(ref vr, i + 1)) >> total);
				}

				for (int x = Math.Max(2 * interior, 2); x < n; x++)
				{
					int i = x >> 1;
					int j = (x & 1) == 0 ? Math.Max(i - 1, 0) : Math.Min(i + 1, last);
					o[x] = (byte)(((3 * v[i]) + v[j] + round) >> total);
				}

				if (n == 1)
				{
					o[0] = (byte)((v[0] + (round >> 2)) >> shift);
				}
			}
			else
			{
				int[] x0 = this.x0!;
				int[] x1 = this.x1!;
				int[] w1 = this.w1!;
				int total = shift + 8;
				long round = 1L << (total - 1);
				for (int x = 0; x < n; x++)
				{
					int w = w1[x];
					result[x] = (byte)((((long)vertical[x0[x]] * (256 - w)) + ((long)vertical[x1[x]] * w) + round) >> total);
				}
			}

			return result;
		}

		/// <summary>
		/// The 2:1 horizontal case (4:2:0 and 4:2:2) on the scalar path (Mono): the arithmetic of the generic path with
		/// both passes fused, the vertical sums of the previous, current and next sample kept in locals.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private ReadOnlySpan<byte> UpsampleH2Scalar(int y)
		{
			JpegComponent c = this.component;
			byte[] plane = c.Plane!;
			int stride = c.PlaneStride;
			int rows = c.PlaneRows;
			int cw = c.OutWidth;
			int ch = c.OutHeight;
			bool twoRows = this.ratioV == 2;
			int near = twoRows ? Math.Min(y >> 1, ch - 1) : y;
			int far = twoRows ? MathCompat.Clamp((y & 1) == 0 ? (y >> 1) - 1 : (y >> 1) + 1, 0, ch - 1) : y;

			// Vertical: 3 near + far (scale 4), or the row itself (scale 1); far is near when there is one row.
			int nearWeight = twoRows ? 3 : 1;
			int farWeight = twoRows ? 1 : 0;
			int total = (twoRows ? 2 : 0) + 2;
			int round = 1 << (total - 1);
			ref byte rn = ref MemoryMarshal.GetReference(plane.AsSpan((near % rows) * stride, cw));
			ref byte rf = ref MemoryMarshal.GetReference(plane.AsSpan((far % rows) * stride, cw));
			byte[] result = this.row!;
			int n = result.Length;
			ref byte o = ref ArrayCompat.GetDataReference(result);
			int last = cw - 1;
			int pairs = n >> 1;

			// Horizontal: out[2i] = (3 v[i] + v[i - 1] + round) >> total, out[2i + 1] = (3 v[i] + v[i + 1] + round) >> total,
			// edges replicated. The output has 2 cw - 1 or 2 cw pixels, so pairs <= cw and every i read is in range.
			int previous = (nearWeight * rn) + (farWeight * rf);
			int current = previous;
			int interior = Math.Min(pairs, last);
			int i = 0;
			for (; i < interior; i++)
			{
				int next = (nearWeight * Unsafe.Add(ref rn, i + 1)) + (farWeight * Unsafe.Add(ref rf, i + 1));
				int center = (3 * current) + round;
				Unsafe.Add(ref o, 2 * i) = (byte)((center + previous) >> total);
				Unsafe.Add(ref o, (2 * i) + 1) = (byte)((center + next) >> total);
				previous = current;
				current = next;
			}

			for (; i < pairs; i++)
			{
				// The last sample (i == last): its right neighbour is itself.
				int center = (3 * current) + round;
				Unsafe.Add(ref o, 2 * i) = (byte)((center + previous) >> total);
				Unsafe.Add(ref o, (2 * i) + 1) = (byte)((center + current) >> total);
				previous = current;
			}

			if ((n & 1) != 0)
			{
				// An odd width ends with an even pixel of sample 'pairs' (in range: cw = pairs + 1).
				Unsafe.Add(ref o, n - 1) = (byte)(((3 * current) + previous + round) >> total);
			}

			return result;
		}

#if NET
		/// <summary>
		/// The 2:1 horizontal case (4:2:0 and 4:2:2) with SSE2 or 128-bit vectors (ARM64): the same integer arithmetic as
		/// the generic path, 8 chroma samples (16 output pixels) per step.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private unsafe ReadOnlySpan<byte> UpsampleH2(int y)
		{
			JpegComponent c = this.component;
			byte[] plane = c.Plane!;
			int stride = c.PlaneStride;
			int cw = c.OutWidth;
			int ch = c.OutHeight;
			short[] v = this.verticalShort!;
			int shift;
			int near = this.ratioV == 2 ? Math.Min(y >> 1, ch - 1) : y;
			int far = this.ratioV == 2 ? MathCompat.Clamp((y & 1) == 0 ? (y >> 1) - 1 : (y >> 1) + 1, 0, ch - 1) : y;
			byte[] result = this.row!;
			int n = result.Length;
			bool sse2 = Sse2.IsSupported && SimdMath.UseNative;
			fixed (byte* pn = &plane[(near % c.PlaneRows) * stride], pf = &plane[(far % c.PlaneRows) * stride])
			{
				fixed (short* pv = v)
				{
					fixed (byte* po = result)
					{
						// Vertical: 3 near + far (scale 4), or the row itself (scale 1).
						int x = 0;
						if (this.ratioV == 2)
						{
							shift = 2;
							for (; !sse2 && x + 16 <= cw; x += 16)
							{
								(Vector128<ushort> a0, Vector128<ushort> a1) = Vector128.Widen(Vector128.Load(pn + x));
								(Vector128<ushort> b0, Vector128<ushort> b1) = Vector128.Widen(Vector128.Load(pf + x));
								(a0 + a0 + a0 + b0).AsInt16().Store(pv + x);
								(a1 + a1 + a1 + b1).AsInt16().Store(pv + x + 8);
							}

							for (; sse2 && x + 16 <= cw; x += 16)
							{
								Vector128<byte> a = Sse2.LoadVector128(pn + x);
								Vector128<byte> b = Sse2.LoadVector128(pf + x);
								Vector128<short> a0 = Sse2.UnpackLow(a, Vector128<byte>.Zero).AsInt16();
								Vector128<short> a1 = Sse2.UnpackHigh(a, Vector128<byte>.Zero).AsInt16();
								Vector128<short> b0 = Sse2.UnpackLow(b, Vector128<byte>.Zero).AsInt16();
								Vector128<short> b1 = Sse2.UnpackHigh(b, Vector128<byte>.Zero).AsInt16();
								Sse2.Store(pv + x, a0 + a0 + a0 + b0);
								Sse2.Store(pv + x + 8, a1 + a1 + a1 + b1);
							}

							for (; x < cw; x++)
							{
								pv[x] = (short)((3 * pn[x]) + pf[x]);
							}
						}
						else
						{
							shift = 0;
							for (; x < cw; x++)
							{
								pv[x] = pn[x];
							}
						}

						// Horizontal: out[2i] = (3 v[i] + v[i - 1] + round) >> total, out[2i + 1] = (3 v[i] + v[i + 1] + round) >> total.
						int total = shift + 2;
						short round = (short)(1 << (total - 1));
						int last = cw - 1;
						int i = 1;
						Vector128<short> roundV = Vector128.Create(round);
						for (; !sse2 && i + 8 <= last && (2 * (i + 8)) <= n; i += 8)
						{
							Vector128<ushort> center = Vector128.Load(pv + i).AsUInt16();
							Vector128<ushort> left = Vector128.Load(pv + i - 1).AsUInt16();
							Vector128<ushort> right = Vector128.Load(pv + i + 1).AsUInt16();
							Vector128<ushort> c3 = center + center + center + roundV.AsUInt16();

							// Both results fit in a byte: the odd one goes to the high byte of each lane.
							Vector128<ushort> even = Vector128.ShiftRightLogical(c3 + left, total);
							Vector128<ushort> odd = Vector128.ShiftRightLogical(c3 + right, total);
							(even | Vector128.ShiftLeft(odd, 8)).AsByte().Store(po + (2 * i));
						}

						for (; sse2 && i + 8 <= last && (2 * (i + 8)) <= n; i += 8)
						{
							Vector128<short> center = Sse2.LoadVector128(pv + i);
							Vector128<short> left = Sse2.LoadVector128(pv + i - 1);
							Vector128<short> right = Sse2.LoadVector128(pv + i + 1);
							Vector128<short> c3 = center + center + center + roundV;
							Vector128<short> even = Vector128.ShiftRightLogical(c3 + left, total);
							Vector128<short> odd = Vector128.ShiftRightLogical(c3 + right, total);
							Vector128<byte> packed = Sse2.PackUnsignedSaturate(Sse2.UnpackLow(even, odd), Sse2.UnpackHigh(even, odd));
							Sse2.Store(po + (2 * i), packed);
						}

						// Edges and the remainder.
						for (int o = 0; o < n; o++)
						{
							if (o >= 2 && o < 2 * i)
							{
								o = (2 * i) - 1;
								continue;
							}

							int k = o >> 1;
							int j = (o & 1) == 0 ? Math.Max(k - 1, 0) : Math.Min(k + 1, last);
							po[o] = (byte)(((3 * pv[k]) + pv[j] + round) >> total);
						}
					}
				}
			}

			return result;
		}
#endif

		/// <summary>Maps output index <paramref name="i"/> to the two nearest sample centres and the weight of the second.</summary>
		private static void Position(int i, int factor, int maxFactor, int size, out int i0, out int i1, out int weight1)
		{
			// Sample centre position in component coordinates: (i + 0.5) × factor / maxFactor - 0.5, in 1/256 units.
			long numerator = 128L * ((((2L * i) + 1) * factor) - maxFactor);
			long p = numerator >= 0 ? numerator / maxFactor : -((-numerator + maxFactor - 1) / maxFactor);
			int a = (int)(p >> 8);
			weight1 = (int)(p & 255);
			i0 = MathCompat.Clamp(a, 0, size - 1);
			i1 = MathCompat.Clamp(a + 1, 0, size - 1);
		}
	}
}
