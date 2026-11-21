// Copyright (c) Ice Tea Group LLC.

using System.IO.Compression;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>Bounded zlib (RFC 1950) helpers over <see cref="ZLibStream"/>.</summary>
internal static class Zlib
{
	/// <summary>The default compression level for image data (zlib level 2).</summary>
	public const int DefaultImageLevel = 2;

	/// <summary>
	/// Decompresses a complete zlib stream of at most <paramref name="maxBytes"/> decompressed bytes. Returns
	/// <c>null</c> when the data is corrupt or decompresses to more than <paramref name="maxBytes"/> (so ancillary
	/// metadata can be skipped instead of failing the image).
	/// </summary>
	/// <param name="data">The zlib stream.</param>
	/// <param name="maxBytes">The largest accepted decompressed size.</param>
	/// <returns>The decompressed bytes, or <c>null</c>.</returns>
	public static byte[]? TryDecompress(ReadOnlyMemory<byte> data, int maxBytes)
	{
		try
		{
			using ZLibStream z = new(new SegmentStream(new[] { data }), CompressionMode.Decompress);
			using MemoryStream output = new();
			byte[] buffer = new byte[Math.Min(16384, maxBytes + 1)];
			while (true)
			{
				int n = z.Read(buffer, 0, buffer.Length);
				if (n <= 0)
				{
					return output.ToArray();
				}

				if (output.Length + n > maxBytes)
				{
					return null;
				}

				output.Write(buffer, 0, n);
			}
		}
		catch (InvalidDataException)
		{
			return null;
		}
		catch (IOException)
		{
			return null;
		}
	}

	/// <summary>
	/// Creates a zlib compressor with a zlib level 0-9. On .NET 9 and later the level is passed to zlib exactly
	/// (ZLibCompressionOptions); on .NET 8 it maps to 0 → NoCompression, 1-3 → Fastest,
	/// 4-7 → Optimal, 8-9 → SmallestSize.
	/// </summary>
	/// <param name="output">The stream receiving the zlib data.</param>
	/// <param name="level">The level, clamped to 0-9.</param>
	/// <param name="leaveOpen">Whether disposing the compressor leaves <paramref name="output"/> open.</param>
	/// <returns>The compressor.</returns>
	public static ZLibStream CreateCompressor(Stream output, int level, bool leaveOpen = false)
	{
		level = MathCompat.Clamp(level, 0, 9);
#if NET9_0_OR_GREATER
		return new ZLibStream(output, new ZLibCompressionOptions { CompressionLevel = level }, leaveOpen);
#else
		CompressionLevel mapped = level switch
		{
			0 => CompressionLevel.NoCompression,
			<= 3 => CompressionLevel.Fastest,
#if NET
			<= 7 => CompressionLevel.Optimal,
			_ => CompressionLevel.SmallestSize,
#else
			_ => CompressionLevel.Optimal,
#endif
		};
		return new ZLibStream(output, mapped, leaveOpen);
#endif
	}

	/// <summary>Compresses bytes to a zlib stream.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="level">The compression level.</param>
	/// <returns>The zlib stream.</returns>
	public static byte[] Compress(ReadOnlySpan<byte> data, CompressionLevel level = CompressionLevel.Optimal)
	{
		using MemoryStream output = new();
		using (ZLibStream z = new(output, level, leaveOpen: true))
		{
			z.Write(data);
		}

		return output.ToArray();
	}

	/// <summary>
	/// Reads exactly <paramref name="buffer"/>.Length bytes from a decompression stream; throws
	/// <see cref="InvalidDataException"/> when the stream ends early or the compressed data is corrupt.
	/// </summary>
	/// <param name="stream">The decompression stream.</param>
	/// <param name="buffer">The destination.</param>
	public static void ReadExactly(Stream stream, Span<byte> buffer)
	{
		try
		{
			while (buffer.Length > 0)
			{
				int n = stream.Read(buffer);
				if (n <= 0)
				{
					throw new InvalidDataException("Not enough compressed image data.");
				}

				buffer = buffer.Slice(n);
			}
		}
		catch (IOException e)
		{
			throw new InvalidDataException("Corrupt compressed image data.", e);
		}
	}
}
