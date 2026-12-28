// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
#endif

namespace System.Drawing.Engine.Raster;

/// <content>The sink of the most common fill: a solid colour blended over 32bpp premultiplied pixels.</content>
internal sealed partial class Compositor
{
	/// <summary>Gets a value indicating whether the clip lets every pixel of <see cref="DrawBounds"/> through: no clip, or a rectangle.</summary>
	private bool ClipIsBounds => this.Clip is not { } clip || (clip.Mask == null && clip.Region.IsRectangle);

	/// <summary>
	/// Returns whether fills inside <see cref="DrawBounds"/> can blend through <see cref="SolidSink"/>: a solid colour
	/// with source over on 32bpp premultiplied pixels, no clip but a rectangle (which the bounds are), and vectors.
	/// </summary>
	private bool TryGetSolidSink(out SolidSink sink)
	{
#if NET
		if (SimdMath.UseVector128 && SimdMath.HasShuffle && this.paint == null && !this.gamma && !this.copy
			&& this.target.Layout == PixelLayout.Format32bppPArgb && this.ClipIsBounds)
		{
			sink = new SolidSink(this);
			return true;
		}
#endif

		sink = default;
		return false;
	}

	/// <summary>
	/// The coverage of a shape blended with the solid colour of a compositor, for shapes rasterized inside its bounds.
	/// The box-filter rasterizers recognize it and blend their rows of sample counts straight into the pixels
	/// (<see cref="SolidRow"/>), without coverage spans; other coverage arrives as with <see cref="Sink"/>. The pixels
	/// are the same either way.
	/// </summary>
	internal readonly struct SolidSink : ICoverageSink
	{
		private readonly Compositor compositor;

		public SolidSink(Compositor compositor) => this.compositor = compositor;

		/// <summary>Gets the premultiplied colour.</summary>
		public uint Color => this.compositor.solid;

		/// <summary>Returns the <paramref name="length"/> pixels from <paramref name="x"/> in row <paramref name="y"/>.</summary>
		public Span<uint> Pixels(int y, int x, int length) => MemoryMarshal.Cast<byte, uint>(this.compositor.TargetRow(y)).Slice(x, length);

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.compositor.SpanCore(y, x, coverage);

		public void Run(int y, int x, int length, byte coverage) => this.compositor.RunCore(y, x, length, coverage);
	}
}

/// <summary>
/// Blends the rows of the box-filter rasterizers (samples inside per pixel, 0 to 32) with a solid premultiplied colour,
/// four pixels at a time and in one pass: the same pixels as turning the counts into coverage bytes and blending those
/// (<see cref="PixelMath.BlendCoverage"/>).
/// </summary>
internal static class SolidRow
{
#if NET
	/// <summary>The shortest stretch of equal pixels blended as a run.</summary>
	private const int MinRun = 16;

	/// <summary>
	/// Blends a row given as a difference array: the samples of pixel p are the sum of the entries up to p. Clears the
	/// entries <paramref name="start"/> to <paramref name="end"/>.
	/// </summary>
	/// <param name="pixels">The pixels of the row.</param>
	/// <param name="differences">The differences, at least two entries longer than <paramref name="pixels"/>.</param>
	/// <param name="start">The first entry that can be non-zero.</param>
	/// <param name="end">The last entry that can be non-zero.</param>
	/// <param name="solid">The premultiplied colour.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void BlendDifferences(Span<uint> pixels, Span<int> differences, int start, int end, uint solid)
	{
		ref int acc = ref MemoryMarshal.GetReference(differences.Slice(0, pixels.Length + 2));
		ref uint d = ref MemoryMarshal.GetReference(pixels);
		int stop = Math.Min(end + 1, pixels.Length);
		int vectors = pixels.Length - 4;
		Vector128<byte> color = Vector128.Create(solid).AsByte();
		bool opaque = solid >= 0xFF000000u;
		int sum = 0;
		int p = start;
		while (p < stop)
		{
			if (p > vectors)
			{
				sum += Unsafe.Add(ref acc, p);
				Unsafe.Add(ref acc, p) = 0;
				BlendOne(ref Unsafe.Add(ref d, p), sum, solid);
				p++;
				continue;
			}

			Vector128<int> v = Vector128.LoadUnsafe(ref acc, (nuint)p);
			if (v == Vector128<int>.Zero)
			{
				// No change for four pixels: the constant stretch up to the next one.
				int next = NextDifferent(ref Unsafe.As<int, uint>(ref acc), p + 4, stop, 0);
				if (sum != 0)
				{
					BlendRun(ref Unsafe.Add(ref d, p), next - p, sum, solid);
				}

				p = next;
				continue;
			}

			Vector128<int>.Zero.StoreUnsafe(ref acc, (nuint)p);
			v += SimdMath.ShiftBytesUp(v.AsByte(), 4).AsInt32();
			v += SimdMath.ShiftBytesUp(v.AsByte(), 8).AsInt32();
			v += Vector128.Create(sum);
			sum = v.GetElement(3);
			BlendFour(ref Unsafe.Add(ref d, p), v, color, opaque);
			p += 4;
		}

		// The entries past the last pixel (a stretch that ends at the right edge).
		for (int k = Math.Max(stop, start); k <= end; k++)
		{
			Unsafe.Add(ref acc, k) = 0;
		}
	}

	/// <summary>Blends a row given as one mask of samples per pixel (32 bits) and clears the masks.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="masks">The masks of the pixels.</param>
	/// <param name="solid">The premultiplied colour.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void BlendMasks(Span<uint> pixels, Span<uint> masks, uint solid)
	{
		ref uint m = ref MemoryMarshal.GetReference(masks.Slice(0, pixels.Length));
		ref uint d = ref MemoryMarshal.GetReference(pixels);
		int n = pixels.Length;
		Vector128<byte> color = Vector128.Create(solid).AsByte();
		bool opaque = solid >= 0xFF000000u;
		int p = 0;
		while (p <= n - 4)
		{
			Vector128<uint> v = Vector128.LoadUnsafe(ref m, (nuint)p);
			if (v == Vector128<uint>.Zero)
			{
				p = NextDifferent(ref m, p + 4, n, 0);
				continue;
			}

			uint first = v.ToScalar();
			if (v == Vector128.Create(first))
			{
				int next = NextDifferent(ref m, p + 4, n, first);
				if (next - p >= MinRun)
				{
					masks.Slice(p, next - p).Clear();
					BlendRun(ref Unsafe.Add(ref d, p), next - p, BitOperations.PopCount(first), solid);
					p = next;
					continue;
				}
			}

			Vector128<uint>.Zero.StoreUnsafe(ref m, (nuint)p);
			BlendFour(ref Unsafe.Add(ref d, p), PopCount(v), color, opaque);
			p += 4;
		}

		for (; p < n; p++)
		{
			uint mask = Unsafe.Add(ref m, p);
			Unsafe.Add(ref m, p) = 0;
			BlendOne(ref Unsafe.Add(ref d, p), BitOperations.PopCount(mask), solid);
		}
	}

	/// <summary>Gets the bits set in each lane.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<int> PopCount(Vector128<uint> v)
	{
		if (AdvSimd.IsSupported)
		{
			return AdvSimd.AddPairwiseWidening(AdvSimd.AddPairwiseWidening(AdvSimd.PopCount(v.AsByte()))).AsInt32();
		}

		// The bits of each half byte from a table, then the four bytes of a lane added by a multiplication.
		Vector128<byte> table = Vector128.Create((byte)0, 1, 1, 2, 1, 2, 2, 3, 1, 2, 2, 3, 2, 3, 3, 4);
		Vector128<uint> low = Vector128.Create(0x0F0F0F0Fu);
		Vector128<byte> bytes = SimdMath.Shuffle(table, (v & low).AsByte()) + SimdMath.Shuffle(table, (Vector128.ShiftRightLogical(v, 4) & low).AsByte());
		return Vector128.ShiftRightLogical(bytes.AsUInt32() * Vector128.Create(0x01010101u), 24).AsInt32();
	}

	/// <summary>Blends four pixels with their sample counts (a pixel without samples keeps its value).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void BlendFour(ref uint d, Vector128<int> samples, Vector128<byte> color, bool opaque)
	{
		// Coverage, (255 · samples + 16) / 32, spread to the four bytes of its pixel.
		Vector128<int> coverage = Vector128.ShiftRightLogical(Vector128.ShiftLeft(samples, 8) - samples + Vector128.Create(16), 5);
		Vector128<byte> factor = SimdMath.Shuffle(coverage.AsByte(), Vector128.Create((byte)0, 0, 0, 0, 4, 4, 4, 4, 8, 8, 8, 8, 12, 12, 12, 12));
		Vector128<byte> alphas = Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);
		PixelMath.BlendMask4(Vector128.LoadUnsafe(ref d).AsByte(), factor, color, alphas, opaque).AsUInt32().StoreUnsafe(ref d);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void BlendOne(ref uint d, int samples, uint solid)
	{
		if (samples != 0)
		{
			d = PixelMath.Over(d, PixelMath.Scale(solid, Coverage(samples)));
		}
	}

	/// <summary>Blends <paramref name="length"/> pixels with the same number of samples (not 0).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void BlendRun(ref uint d, int length, int samples, uint solid)
	{
		uint s = PixelMath.Scale(solid, Coverage(samples));
		Span<uint> run = MemoryMarshal.CreateSpan(ref d, length);
		if (s >= 0xFF000000u)
		{
			run.Fill(s);
		}
		else
		{
			PixelMath.AddScaled(run, s, 255 - (s >> 24));
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Coverage(int samples) => (uint)((samples * 255) + 16) / 32;

	/// <summary>Returns the first index from <paramref name="start"/> below <paramref name="end"/> whose value is not <paramref name="value"/>, or <paramref name="end"/>.</summary>
	private static int NextDifferent(ref uint values, int start, int end, uint value)
	{
		int i = start;
		Vector128<uint> same = Vector128.Create(value);
		for (; i <= end - 16; i += 16)
		{
			// Four vectors per test (the horizontal test is the slow part on ARM64).
			Vector128<uint> a = (Vector128.LoadUnsafe(ref values, (nuint)i) ^ same) | (Vector128.LoadUnsafe(ref values, (nuint)i + 4) ^ same);
			Vector128<uint> b = (Vector128.LoadUnsafe(ref values, (nuint)i + 8) ^ same) | (Vector128.LoadUnsafe(ref values, (nuint)i + 12) ^ same);
			if ((a | b) != Vector128<uint>.Zero)
			{
				break;
			}
		}

		while (i < end && Unsafe.Add(ref values, i) == value)
		{
			i++;
		}

		return i;
	}
#endif
}
