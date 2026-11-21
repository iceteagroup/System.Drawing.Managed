// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>The 'ALPH' chunk (RFC 9649 section 2.7.1.2): alpha planes of lossy images, raw or VP8L-compressed, with prediction filters.</summary>
internal static class WebPAlpha
{
	/// <summary>Filtering method: none.</summary>
	public const int FilterNone = 0;

	/// <summary>Filtering method: horizontal (predict from the left).</summary>
	public const int FilterHorizontal = 1;

	/// <summary>Filtering method: vertical (predict from above).</summary>
	public const int FilterVertical = 2;

	/// <summary>Filtering method: gradient (clip(left + above - above-left)).</summary>
	public const int FilterGradient = 3;

	/// <summary>Decodes an ALPH chunk payload to <paramref name="width"/> × <paramref name="height"/> alpha values.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The payload offset.</param>
	/// <param name="length">The payload length.</param>
	/// <param name="width">The image width.</param>
	/// <param name="height">The image height.</param>
	/// <returns>The alpha plane.</returns>
	public static byte[] Decode(byte[] data, int offset, int length, int width, int height)
	{
		if (length < 1)
		{
			throw new InvalidDataException("The alpha chunk is empty.");
		}

		int header = data[offset];
		int compression = header & 3;
		int filter = (header >> 2) & 3;
		int count = checked(width * height);
		byte[] alpha;
		if (compression == 0)
		{
			if (length - 1 < count)
			{
				throw new InvalidDataException("The alpha chunk is truncated.");
			}

			alpha = data.AsSpan(offset + 1, count).ToArray();
		}
		else if (compression == 1)
		{
			uint[] argb = Vp8LDecoder.DecodeStream(data, offset + 1, length - 1, width, height);
			alpha = new byte[count];
			for (int i = 0; i < count; i++)
			{
				alpha[i] = (byte)(argb[i] >> 8);
			}
		}
		else
		{
			throw new InvalidDataException("The alpha chunk uses an unknown compression method.");
		}

		Unfilter(alpha, width, height, filter);
		return alpha;
	}

	/// <summary>Reverses a prediction filter in place.</summary>
	/// <param name="alpha">The residuals; receives the alpha values.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="filter">The filtering method.</param>
	public static void Unfilter(byte[] alpha, int width, int height, int filter)
	{
		if (filter == FilterNone)
		{
			return;
		}

		// Top row: the first pixel is predicted by 0, the others by the left pixel (all three methods).
		for (int x = 1; x < width; x++)
		{
			alpha[x] += alpha[x - 1];
		}

		for (int y = 1; y < height; y++)
		{
			int row = y * width;
			int up = row - width;

			// Left column: predicted by the pixel above (all three methods).
			alpha[row] += alpha[up];
			switch (filter)
			{
				case FilterHorizontal:
					for (int x = 1; x < width; x++)
					{
						alpha[row + x] += alpha[row + x - 1];
					}

					break;
				case FilterVertical:
					for (int x = 1; x < width; x++)
					{
						alpha[row + x] += alpha[up + x];
					}

					break;
				default:
					for (int x = 1; x < width; x++)
					{
						int g = alpha[row + x - 1] + alpha[up + x] - alpha[up + x - 1];
						alpha[row + x] += (byte)(g < 0 ? 0 : g > 255 ? 255 : g);
					}

					break;
			}
		}
	}

	/// <summary>Applies a prediction filter (the inverse of <see cref="Unfilter"/>) into <paramref name="residuals"/>.</summary>
	/// <param name="alpha">The alpha values.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="filter">The filtering method.</param>
	/// <param name="residuals">Receives the residuals.</param>
	public static void Filter(ReadOnlySpan<byte> alpha, int width, int height, int filter, Span<byte> residuals)
	{
		if (filter == FilterNone)
		{
			alpha.Slice(0, width * height).CopyTo(residuals);
			return;
		}

		residuals[0] = alpha[0];
		for (int x = 1; x < width; x++)
		{
			residuals[x] = (byte)(alpha[x] - alpha[x - 1]);
		}

		for (int y = 1; y < height; y++)
		{
			int row = y * width;
			int up = row - width;
			residuals[row] = (byte)(alpha[row] - alpha[up]);
			for (int x = 1; x < width; x++)
			{
				int prediction = filter switch
				{
					FilterHorizontal => alpha[row + x - 1],
					FilterVertical => alpha[up + x],
					_ => MathCompat.Clamp(alpha[row + x - 1] + alpha[up + x] - alpha[up + x - 1], 0, 255),
				};
				residuals[row + x] = (byte)(alpha[row + x] - prediction);
			}
		}
	}
}
