// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// Scalar colour arithmetic shared by the pixel code: premultiplication in 8-bit and in the 13-bit linear scale of the
/// GDI+ wide formats, the sRGB ↔ linear tables, and the 16bpp bit expansion rules.
/// </summary>
/// <remarks>
/// Colours are packed as GDI+ does: 32-bit 0xAARRGGBB (memory B, G, R, A) and 64-bit
/// 0xAAAA_RRRR_GGGG_BBBB (memory B, G, R, A as little-endian 16-bit words). The wide formats (48bpp, 64bpp) hold
/// linear light on a 0..8192 scale (<see cref="WideOne"/>); 8-bit formats hold sRGB-encoded values.
/// </remarks>
internal static class ColorMath
{
	/// <summary>The value of 1.0 in the 13-bit linear scale of the GDI+ 48bpp/64bpp formats.</summary>
	public const int WideOne = 8192;

	/// <summary>sRGB 8-bit value → linear 0..8192.</summary>
	private static readonly ushort[] ToLinearTable = BuildToLinear();

	/// <summary>Linear 0..8192 → sRGB 8-bit value.</summary>
	private static readonly byte[] FromLinearTable = BuildFromLinear();

	/// <summary>floor(c × 255 / a) clamped to 255, indexed by (a &lt;&lt; 8) | c (64 KiB, exact).</summary>
	private static readonly byte[] UnpremultiplyTable = BuildUnpremultiply();

	/// <summary>Returns round(<paramref name="c"/> × <paramref name="a"/> / 255) for 0..255 operands.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint MulDiv255(uint c, uint a)
	{
		uint t = (c * a) + 128;
		return (t + (t >> 8)) >> 8;
	}

	/// <summary>Premultiplies a straight 0xAARRGGBB colour (round to nearest).</summary>
	/// <remarks>GDI+ parity: unverified (rounding of the premultiplication: round-to-nearest assumed).</remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Premultiply(uint argb)
	{
		uint a = argb >> 24;
		if (a == 255)
		{
			return argb;
		}

		if (a == 0)
		{
			return 0;
		}

		uint r = MulDiv255((argb >> 16) & 0xFF, a);
		uint g = MulDiv255((argb >> 8) & 0xFF, a);
		uint b = MulDiv255(argb & 0xFF, a);
		return (a << 24) | (r << 16) | (g << 8) | b;
	}

	/// <summary>Converts a premultiplied 0xAARRGGBB colour to straight alpha (round to nearest, clamped to 255).</summary>
	/// <remarks>GDI+ parity: unverified (rounding of the division and the colour of alpha 0: 0 assumed).</remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Unpremultiply(uint pargb)
	{
		uint a = pargb >> 24;
		if (a == 255)
		{
			return pargb;
		}

		if (a == 0)
		{
			return 0;
		}

		ref byte t = ref UnpremultiplyTable[a << 8];
		uint r = Unsafe.Add(ref t, (int)((pargb >> 16) & 0xFF));
		uint g = Unsafe.Add(ref t, (int)((pargb >> 8) & 0xFF));
		uint b = Unsafe.Add(ref t, (int)(pargb & 0xFF));
		return (a << 24) | (r << 16) | (g << 8) | b;
	}

	/// <summary>Reference form of the 8-bit unpremultiplication of one channel: floor(c × 255 / a), at most 255.</summary>
	public static uint UnpremultiplyReference(uint c, uint a)
	{
		if (a == 0)
		{
			return 0;
		}

		// truncated, as GDI+ does (goldens: premultiplied 60 at alpha 77 gives 198).
		uint v = (c * 255) / a;
		return v > 255 ? 255 : v;
	}

	/// <summary>Converts an sRGB-encoded 8-bit channel to the linear 0..8192 scale.</summary>
	/// <remarks>
	/// IEC 61966-2-1 (sRGB) transfer function on the 13-bit scale of scRGB (IEC 61966-2-2).
	/// GDI+ parity: unverified (GDI+ may use a pure 2.2 power law instead of the sRGB curve for 48/64bpp).
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ushort ToLinear(uint c) => ToLinearTable[c & 0xFF];

	/// <summary>
	/// Converts a linear 0..8192 channel to sRGB 8-bit. As in GDI+ (goldens), the 16-bit value is signed: values above
	/// 8192 clamp to 8192 and negative values (0x8000 and above) to 0.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte FromLinear(uint v) => FromLinearTable[v >= 0x8000 ? 0 : v > WideOne ? WideOne : v];

	/// <summary>Converts an 8-bit alpha to the 0..8192 scale (truncated, as GDI+ does: 237 gives 7613).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint AlphaToWide(uint a) => (a * WideOne) / 255;

	/// <summary>Converts a 0..8192 alpha (larger values clamp) to 8-bit.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint AlphaFromWide(uint a)
	{
		if (a >= 0x8000)
		{
			return 0;
		}

		if (a >= WideOne)
		{
			return 255;
		}

		// truncated, as GDI+ does (goldens: 3817 gives 118).
		return (a * 255) >> 13;
	}

	/// <summary>Converts a straight 8-bit 0xAARRGGBB colour to straight linear 64-bit.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ulong ArgbToWide(uint argb)
	{
		return ((ulong)AlphaToWide(argb >> 24) << 48)
			| ((ulong)ToLinearTable[(argb >> 16) & 0xFF] << 32)
			| ((ulong)ToLinearTable[(argb >> 8) & 0xFF] << 16)
			| ToLinearTable[argb & 0xFF];
	}

	/// <summary>Converts a straight linear 64-bit colour to straight 8-bit 0xAARRGGBB.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint ArgbFromWide(ulong argb64)
	{
		return (AlphaFromWide((uint)(argb64 >> 48)) << 24)
			| ((uint)FromLinear((uint)(argb64 >> 32) & 0xFFFF) << 16)
			| ((uint)FromLinear((uint)(argb64 >> 16) & 0xFFFF) << 8)
			| FromLinear((uint)argb64 & 0xFFFF);
	}

	/// <summary>Premultiplies a straight linear 64-bit colour (alpha on the 0..8192 scale).</summary>
	/// <remarks>GDI+ parity: unverified (rounding of the 13-bit premultiplication).</remarks>
	public static ulong PremultiplyWide(ulong argb64)
	{
		ulong a = argb64 >> 48;
		if (a == WideOne)
		{
			return argb64;
		}

		if (a == 0)
		{
			return 0;
		}

		if (a > WideOne)
		{
			// Out-of-range alpha (possible in LockBits data): treat as opaque for the colour channels.
			a = WideOne;
		}

		// truncated, as GDI+ does (goldens: 5863 × 7613 / 8192 gives 5448).
		ulong r = (((argb64 >> 32) & 0xFFFF) * a) >> 13;
		ulong g = (((argb64 >> 16) & 0xFFFF) * a) >> 13;
		ulong b = ((argb64 & 0xFFFF) * a) >> 13;
		return (argb64 & 0xFFFF_0000_0000_0000UL) | (r << 32) | (g << 16) | b;
	}

	/// <summary>Converts a premultiplied linear 64-bit colour to straight alpha.</summary>
	/// <remarks>
	/// <para>As in GDI+ (goldens: <c>bitmap/lockbits-write-as-64bpp-pargb</c>), the words are signed 16-bit values and
	/// only an alpha in 1..8191 divides: an alpha of 8192 or more, or a negative one (0x8000 and above), leaves the
	/// colour channels as they are, so the pixel reads like the same bits in 64bpp ARGB. A divided channel is
	/// c × 8192 / alpha computed on the signed value and wrapped to 16 bits, not clamped: premultiplied 31317 at
	/// alpha 3817 gives 67212, which wraps to 1676 (sRGB 125); -32163 at alpha 5873 gives -44862, which wraps to
	/// 20674 (above 8192, so sRGB 255).</para>
	/// <para>GDI+ parity: unverified (rounding of the division: round half away from zero kept; the goldens do not
	/// tell it from truncation; and alpha exactly 0, which gives transparent black).</para>
	/// </remarks>
	public static ulong UnpremultiplyWide(ulong pargb64)
	{
		ulong a = pargb64 >> 48;
		if (a >= WideOne)
		{
			// 8192 (opaque), out of range (8193..32767) or negative (0x8000 and above): no division.
			return pargb64;
		}

		if (a == 0)
		{
			return 0;
		}

		ulong r = Div((pargb64 >> 32) & 0xFFFF, (long)a);
		ulong g = Div((pargb64 >> 16) & 0xFFFF, (long)a);
		ulong b = Div(pargb64 & 0xFFFF, (long)a);
		return (pargb64 & 0xFFFF_0000_0000_0000UL) | (r << 32) | (g << 16) | b;

		static ulong Div(ulong c, long a)
		{
			long n = (short)c * (long)WideOne;
			long v = (n >= 0 ? n + (a / 2) : n - (a / 2)) / a;
			return (ushort)v;
		}
	}

	/// <summary>Expands a 5-bit channel to 8 bits by bit replication ((v &lt;&lt; 3) | (v &gt;&gt; 2)).</summary>
	/// <remarks>GDI+ parity: unverified (bit replication assumed; GDI+ could also use v × 255 / 31).</remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Expand5(uint v) => (v << 3) | (v >> 2);

	/// <summary>Expands a 6-bit channel to 8 bits by bit replication.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Expand6(uint v) => (v << 2) | (v >> 4);

	/// <summary>The luminance GDI+-style conversions use to make a grey level from RGB (Rec. 601 weights).</summary>
	/// <remarks>GDI+ parity: unverified (weights and rounding used by GDI+ for 16bpp greyscale).</remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Luminance(uint argb)
	{
		uint r = (argb >> 16) & 0xFF;
		uint g = (argb >> 8) & 0xFF;
		uint b = argb & 0xFF;
		return ((r * 299) + (g * 587) + (b * 114) + 500) / 1000;
	}

	private static byte[] BuildUnpremultiply()
	{
		byte[] t = new byte[256 * 256];
		for (uint a = 1; a < 256; a++)
		{
			for (uint c = 0; c < 256; c++)
			{
				t[(a << 8) | c] = (byte)UnpremultiplyReference(c, a);
			}
		}

		return t;
	}

	private static ushort[] BuildToLinear()
	{
		ushort[] t = new ushort[256];
		for (int i = 0; i < 256; i++)
		{
			double s = i / 255.0;
			double l = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
			t[i] = (ushort)Math.Round(l * WideOne, MidpointRounding.AwayFromZero);
		}

		return t;
	}

	private static byte[] BuildFromLinear()
	{
		byte[] t = new byte[WideOne + 1];
		for (int i = 0; i <= WideOne; i++)
		{
			double l = i / (double)WideOne;
			double s = l <= 0.0031308 ? l * 12.92 : (1.055 * Math.Pow(l, 1 / 2.4)) - 0.055;
			t[i] = (byte)MathCompat.Clamp(Math.Round(s * 255, MidpointRounding.AwayFromZero), 0, 255);
		}

		return t;
	}
}
