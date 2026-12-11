// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// One <c>cmap</c> subtable (formats 0, 2, 4, 6, 8 rejected, 10, 12 and 13). Lookups never throw: codes outside the
/// subtable, or whose data lies outside the table, map to glyph 0.
/// </summary>
internal sealed class CmapSubtable
{
	private readonly FontBytes table;
	private readonly int start;
	private readonly int end;

	// Format 4 / 12 / 13 pre-validated counts.
	private readonly int count;

	private CmapSubtable(int platformId, int encodingId, int format, FontBytes table, int start, int end, int count)
	{
		this.PlatformId = platformId;
		this.EncodingId = encodingId;
		this.Format = format;
		this.table = table;
		this.start = start;
		this.end = end;
		this.count = count;
	}

	/// <summary>Gets the platform ID of the encoding record.</summary>
	public int PlatformId { get; }

	/// <summary>Gets the encoding ID of the encoding record.</summary>
	public int EncodingId { get; }

	/// <summary>Gets the subtable format.</summary>
	public int Format { get; }

	/// <summary>Gets a value indicating whether the subtable maps Unicode code points (platform 0, or platform 3 encodings 1 and 10).</summary>
	public bool IsUnicode => this.PlatformId == 0 || (this.PlatformId == 3 && this.EncodingId is 1 or 10);

	/// <summary>Gets a value indicating whether this is the Windows Symbol subtable (3,0).</summary>
	public bool IsSymbol => this.PlatformId == 3 && this.EncodingId == 0;

	/// <summary>Parses the subtable at <paramref name="offset"/>, or returns <see langword="null"/> when unsupported.</summary>
	internal static CmapSubtable? Create(int platformId, int encodingId, FontBytes table, int offset)
	{
		ReadOnlySpan<byte> d = table;
		int format = BigEndian.U16(d, offset);
		int end = d.Length;
		int count = 0;
		switch (format)
		{
			case 0:
				BigEndian.Slice(d, offset + 6, 256);
				break;

			case 2:
				BigEndian.Slice(d, offset + 6, 512);
				break;

			case 4:
			{
				int segCountX2 = BigEndian.U16(d, offset + 6);
				count = segCountX2 / 2;
				BigEndian.Slice(d, offset + 14, (segCountX2 * 4) + 2);
				break;
			}

			case 6:
				count = BigEndian.U16(d, offset + 8);
				count = Math.Min(count, Math.Max(0, (end - offset - 10) / 2));
				break;

			case 10:
				count = (int)Math.Min(BigEndian.U32(d, offset + 16), (uint)Math.Max(0, (end - offset - 20) / 2));
				break;

			case 12:
			case 13:
				count = (int)Math.Min(BigEndian.U32(d, offset + 12), (uint)Math.Max(0, (end - offset - 16) / 12));
				break;

			default:
				// Format 8 (mixed 16/32-bit) is deprecated and unused by Windows; format 14 is handled separately.
				return null;
		}

		return new CmapSubtable(platformId, encodingId, format, table, offset, end, count);
	}

	/// <summary>Maps a character code to a glyph index, or 0.</summary>
	public int Map(int code)
	{
		if (code < 0)
		{
			return 0;
		}

		ReadOnlySpan<byte> d = this.table;
		int s = this.start;
		switch (this.Format)
		{
			case 0:
				return code < 256 ? d[s + 6 + code] : 0;

			case 2:
				return this.MapFormat2(code);

			case 4:
				return code <= 0xFFFF ? this.MapFormat4(code) : 0;

			case 6:
			{
				int first = BigEndian.U16(d, s + 6);
				int index = code - first;
				return index >= 0 && index < this.count ? BigEndian.U16(d, s + 10 + (2 * index)) : 0;
			}

			case 10:
			{
				long index = (long)code - BigEndian.U32(d, s + 12);
				return index >= 0 && index < this.count ? BigEndian.U16(d, s + 20 + (2 * (int)index)) : 0;
			}

			case 12:
			case 13:
				return this.MapGroups(code);

			default:
				return 0;
		}
	}

	/// <summary>Calls <paramref name="action"/> for each mapped (code, glyph) pair, up to <paramref name="limit"/> pairs.</summary>
	/// <returns>
	/// Whether every mapped pair was passed: <see langword="false"/> when the limit, or the budget of codes examined,
	/// may have ended the enumeration early.
	/// </returns>
	public bool Enumerate(Action<int, int> action, int limit = 0x110000)
	{
		ReadOnlySpan<byte> d = this.table;
		int s = this.start;
		int produced = 0;

		// Every code examined counts against the budget, mapped or not, so huge empty ranges cannot stall the caller.
		long budget = 4L * 0x110000;
		void Emit(int code, int glyph)
		{
			budget--;
			if (glyph != 0 && produced < limit)
			{
				produced++;
				action(code, glyph);
			}
		}

		switch (this.Format)
		{
			case 0:
			case 2:
			case 6:
			case 10:
			{
				int lo = this.Format == 6 ? BigEndian.U16(d, s + 6) : this.Format == 10 ? (int)Math.Min(BigEndian.U32(d, s + 12), 0x10FFFFu) : 0;
				int hi = this.Format switch { 0 => 255, 2 => 0xFFFF, _ => Math.Min(0x10FFFF, lo + this.count - 1) };
				for (int c = lo; c <= hi && produced < limit && budget > 0; c++)
				{
					Emit(c, this.Map(c));
				}

				break;
			}

			case 4:
				for (int i = 0; i < this.count && produced < limit && budget > 0; i++)
				{
					int endCode = BigEndian.U16(d, s + 14 + (2 * i));
					int startCode = BigEndian.U16(d, s + 16 + (2 * this.count) + (2 * i));
					for (int c = startCode; c <= endCode && produced < limit && budget > 0; c++)
					{
						Emit(c, this.MapFormat4(c));
					}
				}

				break;

			case 12:
			case 13:
				for (int i = 0; i < this.count && produced < limit && budget > 0; i++)
				{
					int g = s + 16 + (12 * i);
					uint startCode = BigEndian.U32(d, g);
					uint endCode = Math.Min(BigEndian.U32(d, g + 4), 0x10FFFFu);
					for (uint c = startCode; c <= endCode && produced < limit && budget > 0; c++)
					{
						Emit((int)c, this.MapGroups((int)c));
					}
				}

				break;
		}

		return produced < limit && budget > 0;
	}

	private int MapFormat2(int code)
	{
		ReadOnlySpan<byte> d = this.table;
		int s = this.start;
		int high = code >> 8;
		int low = code & 0xFF;
		if (high > 0xFF)
		{
			return 0;
		}

		int key;
		if (high == 0)
		{
			// Single-byte code: valid only when the byte is not a lead byte (subHeaderKey 0).
			key = BigEndian.U16(d, s + 6 + (2 * low));
			if (key != 0)
			{
				return 0;
			}
		}
		else
		{
			key = BigEndian.U16(d, s + 6 + (2 * high));
			if (key == 0)
			{
				return 0;
			}
		}

		int header = s + 6 + 512 + key;
		if (!BigEndian.InRange(d, header, 8))
		{
			return 0;
		}

		int firstCode = BigEndian.U16(d, header);
		int entryCount = BigEndian.U16(d, header + 2);
		short idDelta = BigEndian.I16(d, header + 4);
		int idRangeOffset = BigEndian.U16(d, header + 6);
		int index = low - firstCode;
		if (index < 0 || index >= entryCount)
		{
			return 0;
		}

		int at = header + 6 + idRangeOffset + (2 * index);
		if (!BigEndian.InRange(d, at, 2))
		{
			return 0;
		}

		int glyph = BigEndian.U16(d, at);
		return glyph == 0 ? 0 : (glyph + idDelta) & 0xFFFF;
	}

	private int MapFormat4(int code)
	{
		ReadOnlySpan<byte> d = this.table;
		int s = this.start;
		int segCount = this.count;
		int endCodes = s + 14;
		int lo = 0, hi = segCount - 1;
		while (lo < hi)
		{
			int mid = (lo + hi) >> 1;
			if (BigEndian.U16(d, endCodes + (2 * mid)) < code)
			{
				lo = mid + 1;
			}
			else
			{
				hi = mid;
			}
		}

		if (segCount == 0 || BigEndian.U16(d, endCodes + (2 * lo)) < code)
		{
			return 0;
		}

		int startCodes = endCodes + (2 * segCount) + 2;
		int startCode = BigEndian.U16(d, startCodes + (2 * lo));
		if (code < startCode)
		{
			return 0;
		}

		int idDeltaAt = startCodes + (2 * segCount) + (2 * lo);
		int idRangeAt = idDeltaAt + (2 * segCount);
		int idDelta = BigEndian.U16(d, idDeltaAt);
		int idRangeOffset = BigEndian.U16(d, idRangeAt);
		if (idRangeOffset == 0)
		{
			return (code + idDelta) & 0xFFFF;
		}

		long at = idRangeAt + (long)idRangeOffset + (2L * (code - startCode));
		if (!BigEndian.InRange(d, at, 2))
		{
			return 0;
		}

		int glyph = BigEndian.U16(d, (int)at);
		return glyph == 0 ? 0 : (glyph + idDelta) & 0xFFFF;
	}

	private int MapGroups(int code)
	{
		ReadOnlySpan<byte> d = this.table;
		int groups = this.start + 16;
		int lo = 0, hi = this.count - 1;
		uint c = (uint)code;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			int g = groups + (12 * mid);
			uint startCode = BigEndian.U32(d, g);
			uint endCode = BigEndian.U32(d, g + 4);
			if (c < startCode)
			{
				hi = mid - 1;
			}
			else if (c > endCode)
			{
				lo = mid + 1;
			}
			else
			{
				uint startGlyph = BigEndian.U32(d, g + 8);
				uint glyph = this.Format == 12 ? startGlyph + (c - startCode) : startGlyph;
				return glyph <= 0xFFFF ? (int)glyph : 0;
			}
		}

		return 0;
	}
}
