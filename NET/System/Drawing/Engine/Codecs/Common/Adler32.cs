// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// Adler-32, the checksum of zlib streams (RFC 1950, section 8.2): two sums modulo 65521, s2 in the high 16 bits.
/// </summary>
/// <remarks>
/// <see cref="System.IO.Compression.ZLibStream"/> computes and verifies Adler-32 itself; this helper is for codecs
/// that frame raw deflate data themselves (e.g. a zlib stream split across containers) and for tests.
/// </remarks>
internal static class Adler32
{
	/// <summary>The running value to start with.</summary>
	public const uint Initial = 1;

	private const uint Modulus = 65521;

	// the largest n such that 255 n (n + 1) / 2 + (n + 1) (Modulus - 1) fits in 32 bits (RFC 1950 sample code's NMAX).
	private const int BlockSize = 5552;

	/// <summary>Computes the Adler-32 of <paramref name="data"/>.</summary>
	/// <param name="data">The bytes.</param>
	/// <returns>The checksum.</returns>
	public static uint Compute(ReadOnlySpan<byte> data) => Update(Initial, data);

	/// <summary>Adds bytes to a running checksum (Adler-32 needs no finishing step).</summary>
	/// <param name="running">The running checksum, <see cref="Initial"/> for the first piece.</param>
	/// <param name="data">The bytes to add.</param>
	/// <returns>The new checksum.</returns>
	public static uint Update(uint running, ReadOnlySpan<byte> data)
	{
		uint s1 = running & 0xFFFF;
		uint s2 = running >> 16;
		while (data.Length > 0)
		{
			int n = Math.Min(data.Length, BlockSize);
			ReadOnlySpan<byte> block = data.Slice(0, n);
			int i = 0;
			for (; i + 4 <= n; i += 4)
			{
				s1 += block[i];
				s2 += s1;
				s1 += block[i + 1];
				s2 += s1;
				s1 += block[i + 2];
				s2 += s1;
				s1 += block[i + 3];
				s2 += s1;
			}

			for (; i < n; i++)
			{
				s1 += block[i];
				s2 += s1;
			}

			s1 %= Modulus;
			s2 %= Modulus;
			data = data.Slice(n);
		}

		return (s2 << 16) | s1;
	}
}
