// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// Swaps the first and third byte of every 3- or 4-byte pixel (RGB ↔ BGR, RGBA ↔ BGRA), vectorized with
/// SSSE3 PSHUFB or ARM64 TBL (scalar elsewhere).
/// </summary>
internal static class ChannelSwap
{
	/// <summary>Copies 3-byte pixels swapping bytes 0 and 2.</summary>
	/// <param name="source">The source pixels.</param>
	/// <param name="destination">The destination, at least as long as the source (it must not overlap it).</param>
	/// <param name="count">The number of pixels.</param>
	public static void Swap24(ReadOnlySpan<byte> source, Span<byte> destination, int count)
	{
		int n = count * 3;
		if (source.Length < n || destination.Length < n)
		{
			throw new ArgumentException("Buffers too short.");
		}

		ref byte s = ref MemoryMarshal.GetReference(source);
		ref byte d = ref MemoryMarshal.GetReference(destination);
		int i = 0;
#if NET
		if (SimdMath.UseVector128 && SimdMath.HasShuffle)
		{
			// 5 pixels (15 bytes) per step; the 16th byte written is rewritten by the next step.
			Vector128<byte> indices = Vector128.Create((byte)2, 1, 0, 5, 4, 3, 8, 7, 6, 11, 10, 9, 14, 13, 12, 15);
			for (; i + 16 <= n; i += 15)
			{
				SimdMath.Shuffle(Vector128.LoadUnsafe(ref s, (nuint)i), indices).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i += 3)
		{
			byte r = Unsafe.Add(ref s, i);
			Unsafe.Add(ref d, i) = Unsafe.Add(ref s, i + 2);
			Unsafe.Add(ref d, i + 1) = Unsafe.Add(ref s, i + 1);
			Unsafe.Add(ref d, i + 2) = r;
		}
	}

	/// <summary>Copies 4-byte pixels swapping bytes 0 and 2 (source and destination may be the same).</summary>
	/// <param name="source">The source pixels.</param>
	/// <param name="destination">The destination, at least as long as the source.</param>
	/// <param name="count">The number of pixels.</param>
	public static void Swap32(ReadOnlySpan<byte> source, Span<byte> destination, int count)
	{
		int n = count * 4;
		if (source.Length < n || destination.Length < n)
		{
			throw new ArgumentException("Buffers too short.");
		}

		ref byte s = ref MemoryMarshal.GetReference(source);
		ref byte d = ref MemoryMarshal.GetReference(destination);
		int i = 0;
#if NET
		if (SimdMath.UseVector128 && SimdMath.HasShuffle)
		{
			Vector128<byte> indices = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
			for (; i + 16 <= n; i += 16)
			{
				SimdMath.Shuffle(Vector128.LoadUnsafe(ref s, (nuint)i), indices).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i += 4)
		{
			uint v = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref s, i));
			v = BitConverter.IsLittleEndian
				? (v & 0xFF00FF00u) | ((v & 0xFFu) << 16) | ((v >> 16) & 0xFFu)
				: (v & 0x00FF00FFu) | ((v & 0xFF00u) << 16) | ((v >> 16) & 0xFF00u);
			Unsafe.WriteUnaligned(ref Unsafe.Add(ref d, i), v);
		}
	}
}
