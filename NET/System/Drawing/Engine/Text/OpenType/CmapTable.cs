// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>cmap</c> table: all encoding records, the preferred Unicode subtable (chosen like Windows: full-repertoire
/// Unicode first, then BMP, then Symbol, then Macintosh Roman) and the format 14 variation sequences.
/// </summary>
internal sealed class CmapTable
{
	private readonly FontBytes data;
	private readonly int uvsOffset;
	private readonly int uvsCount;
	private readonly Encoding? macRoman;

	private CmapTable(FontBytes data, List<CmapSubtable> subtables, CmapSubtable? preferred, int uvsOffset, int uvsCount)
	{
		this.data = data;
		this.Subtables = subtables;
		this.Preferred = preferred;
		this.uvsOffset = uvsOffset;
		this.uvsCount = uvsCount;
		if (preferred is { PlatformId: 1, EncodingId: 0 })
		{
			try
			{
				this.macRoman = CodePagesEncodingProvider.Instance.GetEncoding(10000, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
			}
			catch (ArgumentException)
			{
				this.macRoman = null;
			}
		}
	}

	/// <summary>Gets every supported subtable.</summary>
	public IReadOnlyList<CmapSubtable> Subtables { get; }

	/// <summary>Gets the subtable used for character lookups, or <see langword="null"/>.</summary>
	public CmapSubtable? Preferred { get; }

	/// <summary>Gets a value indicating whether the preferred subtable is the Windows Symbol subtable (3,0).</summary>
	public bool IsSymbol => this.Preferred?.IsSymbol == true;

	/// <summary>Gets a value indicating whether the table has Unicode variation sequences (format 14).</summary>
	public bool HasVariationSequences => this.uvsCount > 0;

	/// <summary>Parses a copy of the table.</summary>
	public static CmapTable Parse(ReadOnlySpan<byte> table) => Parse(FontBytes.Copy(table));

	/// <summary>Parses the table, whose bytes are kept (not copied).</summary>
	public static CmapTable Parse(FontBytes data)
	{
		ReadOnlySpan<byte> d = data;
		int count = BigEndian.U16(d, 2);
		var subtables = new List<CmapSubtable>();
		int uvsOffset = 0, uvsCount = 0;
		for (int i = 0; i < count; i++)
		{
			int r = 4 + (8 * i);
			if (!BigEndian.InRange(d, r, 8))
			{
				break;
			}

			int platform = BigEndian.U16(d, r);
			int encoding = BigEndian.U16(d, r + 2);
			uint offset = BigEndian.U32(d, r + 4);
			if (offset >= (uint)d.Length - 2)
			{
				continue;
			}

			try
			{
				if (BigEndian.U16(d, (int)offset) == 14)
				{
					if (platform == 0 && encoding == 5 && uvsCount == 0)
					{
						int n = (int)Math.Min(BigEndian.U32(d, (int)offset + 6), (uint)Math.Max(0, (d.Length - (int)offset - 10) / 11));
						uvsOffset = (int)offset;
						uvsCount = n;
					}

					continue;
				}

				CmapSubtable? sub = CmapSubtable.Create(platform, encoding, data, (int)offset);
				if (sub is not null)
				{
					subtables.Add(sub);
				}
			}
			catch (InvalidDataException)
			{
				// A broken subtable is ignored; another one may still be usable.
			}
		}

		return new CmapTable(data, subtables, ChoosePreferred(subtables), uvsOffset, uvsCount);
	}

	/// <summary>
	/// Maps a Unicode code point to a glyph index, or 0. Symbol fonts also map U+0020..U+00FF through U+F020..U+F0FF,
	/// as GDI does for fonts with a (3,0) subtable.
	/// </summary>
	public int GetGlyph(int codePoint)
	{
		CmapSubtable? sub = this.Preferred;
		if (sub is null)
		{
			return 0;
		}

		if (sub.IsSymbol)
		{
			// GDI+ parity: unverified (GDI maps chars 0x20-0xFF of symbol fonts to U+F020-U+F0FF; check direct U+F0xx and
			// chars below 0x20)
			int glyph = sub.Map(codePoint);
			if (glyph == 0 && codePoint is >= 0 and <= 0xFF)
			{
				glyph = sub.Map(0xF000 + codePoint);
			}

			return glyph;
		}

		if (sub.PlatformId == 1 && sub.EncodingId == 0)
		{
			return this.MapMacRoman(sub, codePoint);
		}

		return sub.Map(codePoint);
	}

	/// <summary>
	/// Returns the code points <see cref="GetGlyph(int)"/> maps to a glyph, as a set that does not keep the table, or
	/// <see langword="null"/> when they cannot be listed (a Macintosh Roman subtable, mapped through an encoding; a
	/// malformed table that lists more codes than there are): the caller then asks the table itself.
	/// </summary>
	/// <returns>The set, or <see langword="null"/>.</returns>
	public CodePointSet? GetCoverage()
	{
		CmapSubtable? sub = this.Preferred;
		if (sub is null)
		{
			return CodePointSet.Empty;
		}

		if (sub.PlatformId == 1 && sub.EncodingId == 0)
		{
			return null;
		}

		// As GetGlyph: a symbol font also maps U+0020..U+00FF through U+F020..U+F0FF.
		bool symbol = sub.IsSymbol;
		var builder = new CodePointSet.Builder();
		bool complete = sub.Enumerate((code, glyph) =>
		{
			builder.Add(code);
			if (symbol && code is >= 0xF000 and <= 0xF0FF)
			{
				builder.Add(code - 0xF000);
			}
		});

		return complete ? builder.ToSet() : null;
	}

	/// <summary>
	/// Maps a code point followed by a variation selector (format 14): a non-default mapping, the default glyph when
	/// the
	/// sequence is listed as default, or 0 when the sequence is not supported (callers then use <see
	/// cref="GetGlyph(int)"/>).
	/// </summary>
	public int GetGlyph(int codePoint, int variationSelector)
	{
		ReadOnlySpan<byte> d = this.data;
		int lo = 0, hi = this.uvsCount - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			int r = this.uvsOffset + 10 + (11 * mid);
			int selector = BigEndian.U24(d, r);
			if (variationSelector < selector)
			{
				hi = mid - 1;
			}
			else if (variationSelector > selector)
			{
				lo = mid + 1;
			}
			else
			{
				uint nonDefault = BigEndian.U32(d, r + 7);
				if (nonDefault != 0)
				{
					int glyph = this.FindNonDefault(this.uvsOffset + nonDefault, codePoint);
					if (glyph >= 0)
					{
						return glyph;
					}
				}

				uint defaults = BigEndian.U32(d, r + 3);
				return defaults != 0 && this.IsInDefaultRanges(this.uvsOffset + defaults, codePoint) ? this.GetGlyph(codePoint) : 0;
			}
		}

		return 0;
	}

	private int MapMacRoman(CmapSubtable sub, int codePoint)
	{
		if (codePoint < 0x80)
		{
			return sub.Map(codePoint);
		}

		if (this.macRoman is null || codePoint > 0xFFFF)
		{
			return 0;
		}

		Span<byte> b = stackalloc byte[4];
		Span<char> c = [(char)codePoint];
		try
		{
			return this.macRoman.GetBytes(c, b) == 1 ? sub.Map(b[0]) : 0;
		}
		catch (EncoderFallbackException)
		{
			return 0;
		}
	}

	private int FindNonDefault(long offset, int codePoint)
	{
		ReadOnlySpan<byte> d = this.data;
		if (!BigEndian.InRange(d, offset, 4))
		{
			return -1;
		}

		int o = (int)offset;
		int n = (int)Math.Min(BigEndian.U32(d, o), (uint)Math.Max(0, (d.Length - o - 4) / 5));
		int lo = 0, hi = n - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			int value = BigEndian.U24(d, o + 4 + (5 * mid));
			if (codePoint < value)
			{
				hi = mid - 1;
			}
			else if (codePoint > value)
			{
				lo = mid + 1;
			}
			else
			{
				return BigEndian.U16(d, o + 7 + (5 * mid));
			}
		}

		return -1;
	}

	private bool IsInDefaultRanges(long offset, int codePoint)
	{
		ReadOnlySpan<byte> d = this.data;
		if (!BigEndian.InRange(d, offset, 4))
		{
			return false;
		}

		int o = (int)offset;
		int n = (int)Math.Min(BigEndian.U32(d, o), (uint)Math.Max(0, (d.Length - o - 4) / 4));
		int lo = 0, hi = n - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			int start = BigEndian.U24(d, o + 4 + (4 * mid));
			int extra = d[o + 7 + (4 * mid)];
			if (codePoint < start)
			{
				hi = mid - 1;
			}
			else if (codePoint > start + extra)
			{
				lo = mid + 1;
			}
			else
			{
				return true;
			}
		}

		return false;
	}

	private static CmapSubtable? ChoosePreferred(List<CmapSubtable> subtables)
	{
		CmapSubtable? Find(Func<CmapSubtable, bool> predicate) => subtables.Find(x => predicate(x));

		return Find(x => x.PlatformId == 3 && x.EncodingId == 10 && x.Format is 12 or 13 or 10)
			?? Find(x => x.PlatformId == 0 && x.EncodingId is 4 or 6 && x.Format is 12 or 13 or 10)
			?? Find(x => x.PlatformId == 3 && x.EncodingId == 1 && x.Format is 4 or 6 or 12)
			?? Find(x => x.PlatformId == 0 && x.EncodingId <= 3 && x.Format is 4 or 6 or 12 or 0)
			?? Find(x => x.PlatformId == 3 && x.EncodingId == 0)
			?? Find(x => x.PlatformId == 0)
			?? Find(x => x.PlatformId == 1 && x.EncodingId == 0)
			?? Find(x => x.PlatformId == 3 && x.EncodingId == 1);
	}
}
