// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>PackBits run-length coding (TIFF 6.0 section 9).</summary>
internal static class TiffPackBits
{
	/// <summary>Decodes PackBits data into <paramref name="destination"/>; stops when it is full or the data ends.</summary>
	/// <param name="source">The compressed bytes.</param>
	/// <param name="destination">The output.</param>
	/// <returns>The number of bytes written.</returns>
	public static int Decode(ReadOnlySpan<byte> source, Span<byte> destination)
	{
		int p = 0;
		int pos = 0;
		while (p < source.Length && pos < destination.Length)
		{
			int n = (sbyte)source[p++];
			if (n >= 0)
			{
				int count = Math.Min(Math.Min(n + 1, source.Length - p), destination.Length - pos);
				source.Slice(p, count).CopyTo(destination.Slice(pos));
				p += n + 1;
				pos += count;
			}
			else if (n != -128)
			{
				if (p >= source.Length)
				{
					break;
				}

				int count = Math.Min(1 - n, destination.Length - pos);
				destination.Slice(pos, count).Fill(source[p++]);
				pos += count;
			}
		}

		return pos;
	}

	/// <summary>Encodes one row (TIFF requires each row to be packed separately).</summary>
	/// <param name="row">The row bytes.</param>
	/// <param name="output">Receives the packed bytes.</param>
	public static void EncodeRow(ReadOnlySpan<byte> row, TiffByteSink output)
	{
		int i = 0;
		while (i < row.Length)
		{
			// A run of at least 3 equal bytes becomes a replicate run.
			int run = 1;
			while (i + run < row.Length && run < 128 && row[i + run] == row[i])
			{
				run++;
			}

			if (run >= 3)
			{
				output.WriteByte((byte)(1 - run));
				output.WriteByte(row[i]);
				i += run;
				continue;
			}

			// A literal run up to the next run of 3 equal bytes.
			int start = i;
			while (i < row.Length && i - start < 128)
			{
				if (i + 2 < row.Length && row[i] == row[i + 1] && row[i] == row[i + 2])
				{
					break;
				}

				i++;
			}

			output.WriteByte((byte)(i - start - 1));
			output.Write(row.Slice(start, i - start));
		}
	}
}
