// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// TIFF LZW (TIFF 6.0 section 13): 9- to 12-bit codes, MSB first, ClearCode 256, EndOfInformation 257, and the code
/// width growing one code "early" (the decoder widens after its table reaches 511, 1023 and 2047 entries).
/// </summary>
/// <remarks>
/// Pre-6.0 writers produced LSB-first codes that widen at 512, 1024 and 2048 entries (the GIF convention). Such data
/// starts with a ClearCode whose LSB-first form is the bytes 0x00, 0x01; it is recognised by that start and decoded
/// with those rules. The decoder never writes past the destination (strips are decoded into a buffer of their exact
/// expected size), so a "decompression bomb" cannot produce more than the image needs.
/// </remarks>
internal static class TiffLzw
{
	private const int Clear = 256;
	private const int EndOfInformation = 257;
	private const int FirstFree = 258;
	private const int MaxCodes = 4096;

	/// <summary>Decodes LZW data into <paramref name="destination"/>.</summary>
	/// <param name="source">The compressed bytes.</param>
	/// <param name="destination">The output; decoding stops when it is full.</param>
	/// <returns>The number of bytes written. Invalid codes end the data (the rest stays as it is).</returns>
	public static int Decode(ReadOnlySpan<byte> source, Span<byte> destination)
	{
		bool oldStyle = source.Length >= 2 && source[0] == 0 && (source[1] & 1) != 0;
		Span<int> offsets = stackalloc int[MaxCodes];
		Span<short> lengths = stackalloc short[MaxCodes];
		return oldStyle ? DecodeCore(source, destination, offsets, lengths, false) : DecodeCore(source, destination, offsets, lengths, true);
	}

	/// <summary>Encodes <paramref name="source"/> as one TIFF LZW stream (ClearCode first, EndOfInformation last).</summary>
	/// <param name="source">The bytes (one strip or tile).</param>
	/// <param name="output">Receives the compressed bytes.</param>
	public static void Encode(ReadOnlySpan<byte> source, TiffByteSink output)
	{
		new Encoder().Run(source, output);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int WidthFor(int next, bool early)
	{
		if (early)
		{
			return next >= 2047 ? 12 : next >= 1023 ? 11 : next >= 511 ? 10 : 9;
		}

		return next >= 2048 ? 12 : next >= 1024 ? 11 : next >= 512 ? 10 : 9;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe int DecodeCore(ReadOnlySpan<byte> src, Span<byte> dst, Span<int> offsets, Span<short> lengths, bool msbFirst)
	{
		int limit = dst.Length;
		int length = src.Length;
		fixed (byte* input = src)
		{
			fixed (byte* output = dst)
			{
				fixed (int* offs = offsets)
				{
					fixed (short* lens = lengths)
					{
						int p = 0;
						ulong bitBuffer = 0;
						int bitCount = 0;
						int width = 9;
						int next = FirstFree;
						int pos = 0;
						int prevPos = -1;
						int prevLen = 0;
						while (pos < limit)
						{
							// Read one code. MSB first: the buffer is left-aligned; LSB first: right-aligned.
							if (bitCount < width)
							{
								if (p + 8 <= length)
								{
									if (msbFirst)
									{
										ulong v = BinaryPrimitives.ReadUInt64BigEndian(new ReadOnlySpan<byte>(input + p, 8));
										bitBuffer |= v >> bitCount;
									}
									else
									{
										ulong v = BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(input + p, 8));
										bitBuffer |= v << bitCount;
									}

									int taken = (63 - bitCount) >> 3;
									p += taken;
									bitCount += taken * 8;
								}
								else
								{
									while (bitCount < width)
									{
										if (p >= length)
										{
											return pos;
										}

										if (msbFirst)
										{
											bitBuffer |= (ulong)input[p++] << (56 - bitCount);
										}
										else
										{
											bitBuffer |= (ulong)input[p++] << bitCount;
										}

										bitCount += 8;
									}
								}
							}

							int code;
							if (msbFirst)
							{
								code = (int)(bitBuffer >> (64 - width));
								bitBuffer <<= width;
							}
							else
							{
								code = (int)bitBuffer & ((1 << width) - 1);
								bitBuffer >>= width;
							}

							bitCount -= width;

							if (code < 256)
							{
								output[pos] = (byte)code;
								if (prevPos >= 0 && next < MaxCodes)
								{
									offs[next] = prevPos;
									lens[next] = (short)Math.Min(prevLen + 1, short.MaxValue);
									next++;
								}

								prevPos = pos++;
								prevLen = 1;
								width = WidthFor(next, msbFirst);
								continue;
							}

							if (code == Clear)
							{
								next = FirstFree;
								width = 9;
								prevPos = -1;
								continue;
							}

							if (code == EndOfInformation || prevPos < 0)
							{
								// The first code after a ClearCode must be a literal.
								return pos;
							}

							int start = pos;
							int stringLength;
							if (code < next)
							{
								stringLength = lens[code];
								int available = Math.Min(stringLength, limit - pos);
								CopyWithin(output, offs[code], pos, available, limit);
								pos += available;
								if (available < stringLength)
								{
									return pos;
								}
							}
							else if (code == next)
							{
								// KwKwK: the previous string followed by its own first byte.
								stringLength = prevLen + 1;
								int available = Math.Min(prevLen, limit - pos);
								CopyWithin(output, prevPos, pos, available, limit);
								pos += available;
								if (available < prevLen || pos >= limit)
								{
									return pos;
								}

								output[pos++] = output[prevPos];
							}
							else
							{
								return pos;
							}

							if (next < MaxCodes)
							{
								// The new entry is the previous string plus the first byte of this one: exactly the output bytes
								// that start at the previous string.
								offs[next] = prevPos;
								lens[next] = (short)Math.Min(prevLen + 1, short.MaxValue);
								next++;
							}

							prevPos = start;
							prevLen = stringLength;
							width = WidthFor(next, msbFirst);
						}

						return pos;
					}
				}
			}
		}
	}

	/// <summary>
	/// Copies <paramref name="count"/> earlier output bytes (which all end before <paramref name="to"/>) forward. Copies
	/// whole 16-byte blocks while they fit in the buffer; bytes past the count are rewritten by later codes.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void CopyWithin(byte* buffer, int from, int to, int count, int limit)
	{
		if (to + count + 16 <= limit)
		{
			int done = 0;
			do
			{
#if NET
				Unsafe.WriteUnaligned(buffer + to + done, Unsafe.ReadUnaligned<Vector128<byte>>(buffer + from + done));
#else
				Unsafe.CopyBlockUnaligned(buffer + to + done, buffer + from + done, 16);
#endif
				done += 16;
			}
			while (done < count);
			return;
		}

		for (int i = 0; i < count; i++)
		{
			buffer[to + i] = buffer[from + i];
		}
	}

	/// <summary>The LZW encoder: an open-addressing table of (prefix code, byte) → code, cleared at every ClearCode.</summary>
	private sealed class Encoder
	{
		private const int TableBits = 13;
		private const int TableSize = 1 << TableBits;
		private const int LastBeforeClear = 4094;

		[ThreadStatic]
		private static uint[]? sharedTable;

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public unsafe void Run(ReadOnlySpan<byte> source, TiffByteSink output)
		{
			uint[] table = sharedTable ??= new uint[TableSize];
			Array.Clear(table, 0, table.Length);

			// Worst case: 12 bits per input byte plus the control codes and 8 bytes of flush slack.
			Span<byte> span = output.GetSpan(checked((source.Length * 3 / 2) + 32));
			fixed (byte* outStart = span)
			{
				fixed (byte* input = source)
				{
					fixed (uint* entries = table)
					{
						byte* o = outStart;
						ulong bits = 0;
						int count = 0;
						int next = FirstFree;

						// Entries hold ((prefix << 8 | byte) + 1) << 12 | code; 0 is empty.
						Put(ref o, ref bits, ref count, Clear, 9);
						if (source.Length > 0)
						{
							int w = input[0];
							int n = source.Length;
							for (int i = 1; i < n; i++)
							{
								int k = input[i];
								uint key = (uint)((w << 8) | k) + 1;
								uint h = (key * 0x9E3779B1u) >> (32 - TableBits);
								while (true)
								{
									uint e = entries[h];
									if ((e >> 12) == key)
									{
										w = (int)(e & 0xFFF);
										goto Found;
									}

									if (e == 0)
									{
										break;
									}

									h = (h + 1) & (TableSize - 1);
								}

								Put(ref o, ref bits, ref count, w, WidthFor(next - 1, true));
								entries[h] = (key << 12) | (uint)next;
								next++;
								if (next == LastBeforeClear)
								{
									Put(ref o, ref bits, ref count, Clear, WidthFor(next - 1, true));
									next = FirstFree;
									new Span<uint>(entries, TableSize).Clear();
								}

								w = k;
							Found:
								;
							}

							Put(ref o, ref bits, ref count, w, WidthFor(next - 1, true));

							// The decoder adds an entry for the last code too, so EndOfInformation uses the next width.
							Put(ref o, ref bits, ref count, EndOfInformation, WidthFor(next, true));
						}
						else
						{
							Put(ref o, ref bits, ref count, EndOfInformation, 9);
						}

						while (count > 0)
						{
							*o++ = (byte)(bits >> 56);
							bits <<= 8;
							count -= 8;
						}

						output.Advance((int)(o - outStart));
					}
				}
			}
		}

		/// <summary>Appends a code; the buffer is left-aligned and flushed 32 bits at a time.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static unsafe void Put(ref byte* o, ref ulong bits, ref int count, int code, int width)
		{
			bits |= (ulong)(uint)code << (64 - width - count);
			count += width;
			if (count >= 32)
			{
				BinaryPrimitives.WriteUInt32BigEndian(new Span<byte>(o, 4), (uint)(bits >> 32));
				o += 4;
				bits <<= 32;
				count -= 32;
			}
		}
	}
}
