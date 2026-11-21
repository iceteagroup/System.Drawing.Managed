// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>Reads codec input from streams with an explicit size limit.</summary>
internal static class CodecInput
{
	/// <summary>The default largest encoded file read into memory (1 GiB).</summary>
	public const long DefaultMaxFileBytes = 1L << 30;

	/// <summary>
	/// Reads the rest of <paramref name="stream"/> into memory. Seekable streams are read with one allocation of
	/// the exact size; others grow geometrically. Input longer than <paramref name="maxBytes"/> throws
	/// <see cref="InvalidDataException"/> before the excess is allocated.
	/// </summary>
	/// <param name="stream">The stream, positioned at the start of the data.</param>
	/// <param name="maxBytes">The largest accepted size.</param>
	/// <returns>The bytes.</returns>
	public static byte[] ReadAll(Stream stream, long maxBytes = DefaultMaxFileBytes)
	{
		Arguments.ThrowIfNull(stream);
		maxBytes = Math.Min(maxBytes, ArrayCompat.MaxLength);
		if (stream.CanSeek)
		{
			long length = stream.Length - stream.Position;
			if (length > maxBytes)
			{
				throw new InvalidDataException("The image data is too large.");
			}

			byte[] data = new byte[Math.Max(0, length)];
			int read = 0;
			while (read < data.Length)
			{
				int n = stream.Read(data, read, data.Length - read);
				if (n <= 0)
				{
					Array.Resize(ref data, read);
					break;
				}

				read += n;
			}

			return data;
		}

		using MemoryStream buffer = new();
		byte[] chunk = new byte[81920];
		while (true)
		{
			int n = stream.Read(chunk, 0, chunk.Length);
			if (n <= 0)
			{
				break;
			}

			if (buffer.Length + n > maxBytes)
			{
				throw new InvalidDataException("The image data is too large.");
			}

			buffer.Write(chunk, 0, n);
		}

		return buffer.ToArray();
	}

	/// <summary>
	/// Reads the rest of a seekable <paramref name="stream"/> of at least <paramref name="minBytes"/> into an array
	/// rented from <see cref="LargeArrayPool{T}"/> (the caller owns it and gives it back with
	/// <see cref="LargeArrayPool{T}.Return"/>); <see langword="null"/> for other streams, which the caller reads with
	/// <see cref="ReadAll"/>. Only the first <paramref name="length"/> bytes are the file: the rest of the array holds
	/// whatever it held before, so readers must stop at <paramref name="length"/>.
	/// </summary>
	/// <param name="stream">The stream, positioned at the start of the data.</param>
	/// <param name="minBytes">The smallest data read this way.</param>
	/// <param name="length">The number of bytes read.</param>
	/// <param name="maxBytes">The largest accepted size.</param>
	/// <returns>The rented array, or <see langword="null"/>.</returns>
	/// <exception cref="InvalidDataException">The data is larger than <paramref name="maxBytes"/>.</exception>
	public static byte[]? TryReadPooled(Stream stream, int minBytes, out int length, long maxBytes = DefaultMaxFileBytes)
	{
		Arguments.ThrowIfNull(stream);
		length = 0;
		if (!stream.CanSeek)
		{
			return null;
		}

		long remaining = stream.Length - stream.Position;
		if (remaining < minBytes)
		{
			return null;
		}

		if (remaining > Math.Min(maxBytes, ArrayCompat.MaxLength))
		{
			throw new InvalidDataException("The image data is too large.");
		}

		byte[] array = LargeArrayPool<byte>.Rent((int)remaining);
		try
		{
			int read = 0;
			while (read < remaining)
			{
				int n = stream.Read(array, read, (int)remaining - read);
				if (n <= 0)
				{
					break;
				}

				read += n;
			}

			length = read;
			return array;
		}
		catch
		{
			LargeArrayPool<byte>.Return(array);
			throw;
		}
	}
}
