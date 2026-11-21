// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// The variable-length-code LZW decompressor of GIF89a (spec section 22 and appendix F).
/// </summary>
/// <remarks>
/// <para>Codes are packed least significant bit first. The code width starts at minimum code size + 1 and grows by one
/// bit whenever the next free table slot reaches 2^width, up to 12 bits. When the table is full (4096 entries) the
/// decoder keeps decoding with the existing table at 12 bits until a Clear code arrives ("deferred clear"), as the
/// specification allows and encoders rely on.</para>
/// <para>Leniency, chosen to match GDI+ which shows what it could decode of damaged files: a missing End of Information
/// code, a truncated stream, a code that is not yet defined (larger than the next free slot), or a first code after a
/// Clear that is not a literal all end the image quietly; the caller treats the rest of the pixels as missing. Data
/// after End of Information is ignored. Streams written with the TIFF-style "early change" (width grown one code too
/// early) cannot be told apart reliably; they stop at the first code that is out of range instead of failing.</para>
/// <para>Minimum code size 1 (not allowed by the spec, which asks for 2 for bilevel images, but written by some
/// encoders) is accepted: after the first code the next slot (4) already equals 2^2, so the width grows to 3 at once.
/// The encoder uses the same rule.</para>
/// The instance holds the 4096-entry tables and is reused across frames; it is not thread-safe.
/// </remarks>
internal sealed class GifLzwDecoder
{
	private readonly ushort[] prefix = new ushort[GifConstants.MaxCodes];
	private readonly byte[] suffix = new byte[GifConstants.MaxCodes];
	private readonly byte[] first = new byte[GifConstants.MaxCodes];
	private readonly ushort[] length = new ushort[GifConstants.MaxCodes];

	/// <summary>Decodes an LZW stream (the concatenated data sub-blocks) into colour indices.</summary>
	/// <param name="data">The compressed bytes, sub-block length bytes removed.</param>
	/// <param name="minCodeSize">The LZW minimum code size (1 to 8).</param>
	/// <param name="output">Receives the indices; decoding stops when it is full.</param>
	/// <returns>The number of indices written (less than the output length when the stream ended early).</returns>
	public int Decode(ReadOnlySpan<byte> data, int minCodeSize, Span<byte> output)
	{
		if (minCodeSize < 1 || minCodeSize > 8)
		{
			throw new InvalidDataException("Invalid GIF LZW minimum code size.");
		}

		ushort[] prefix = this.prefix;
		byte[] suffix = this.suffix;
		byte[] first = this.first;
		ushort[] length = this.length;

		int clear = 1 << minCodeSize;
		int endOfInformation = clear + 1;
		for (int i = 0; i < clear; i++)
		{
			suffix[i] = (byte)i;
			first[i] = (byte)i;
			length[i] = 1;
		}

		int codeSize = minCodeSize + 1;
		int codeMask = (1 << codeSize) - 1;
		int next = endOfInformation + 1;
		int previous = -1;

		ulong bits = 0;
		int bitCount = 0;
		int inPos = 0;
		int outPos = 0;
		int outLength = output.Length;

		while (outPos < outLength)
		{
			while (bitCount < codeSize)
			{
				if (inPos >= data.Length)
				{
					return outPos;
				}

				bits |= (ulong)data[inPos++] << bitCount;
				bitCount += 8;
			}

			int code = (int)bits & codeMask;
			bits >>= codeSize;
			bitCount -= codeSize;

			if (code == clear)
			{
				codeSize = minCodeSize + 1;
				codeMask = (1 << codeSize) - 1;
				next = endOfInformation + 1;
				previous = -1;
				continue;
			}

			if (code == endOfInformation)
			{
				break;
			}

			if (previous < 0)
			{
				// First code after a Clear (or at the start): must be a literal.
				if (code >= clear)
				{
					return outPos;
				}

				output[outPos++] = (byte)code;
				previous = code;
			}
			else
			{
				if (code < next)
				{
					if (next < GifConstants.MaxCodes)
					{
						prefix[next] = (ushort)previous;
						suffix[next] = first[code];
						first[next] = first[previous];
						length[next] = (ushort)(length[previous] + 1);
						next++;
					}
				}
				else if (code == next && next < GifConstants.MaxCodes)
				{
					// The KwKwK case: the code being defined right now (previous string + its first index).
					prefix[next] = (ushort)previous;
					suffix[next] = first[previous];
					first[next] = first[previous];
					length[next] = (ushort)(length[previous] + 1);
					next++;
				}
				else
				{
					return outPos;
				}

				if (code < clear)
				{
					output[outPos++] = (byte)code;
				}
				else
				{
					int count = length[code];
					int end = outPos + count;
					int k = code;
					if (end <= outLength)
					{
						for (int i = end - 1; i >= outPos; i--)
						{
							output[i] = suffix[k];
							k = prefix[k];
						}

						outPos = end;
					}
					else
					{
						for (int i = end - 1; i >= outPos; i--)
						{
							if (i < outLength)
							{
								output[i] = suffix[k];
							}

							k = prefix[k];
						}

						outPos = outLength;
					}
				}

				previous = code;
			}

			if (next >= (1 << codeSize) && codeSize < GifConstants.MaxCodeBits)
			{
				codeSize++;
				codeMask = (1 << codeSize) - 1;
			}
		}

		return outPos;
	}
}
