// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>name</c> table, versions 0 and 1, all platforms and encodings. Strings are decoded eagerly (the table is
/// small); records whose string lies outside the storage area or whose encoding is unknown are skipped.
/// </summary>
internal sealed class NameTable
{
	/// <summary>Windows LCID of English (United States), the fallback language.</summary>
	public const int EnglishUnitedStates = 0x0409;

	private static readonly string[] MacLanguageTags = ["en", "fr", "de", "it", "nl", "sv", "es", "da", "pt", "no", "he", "ja", "ar", "fi", "el", "is", "mt", "tr", "hr", "zh-Hant", "ur", "hi", "th", "ko", "lt", "pl", "hu", "et", "lv", "se", "fo", "fa", "ru", "zh-Hans"];

	private readonly NameRecord[] records;

	private NameTable(NameRecord[] records, string[] languageTags)
	{
		this.records = records;
		this.LanguageTags = languageTags;
	}

	/// <summary>Gets all decoded records.</summary>
	public IReadOnlyList<NameRecord> Records => this.records;

	/// <summary>Gets the language tags of a version 1 table (language IDs 0x8000 + index).</summary>
	public IReadOnlyList<string> LanguageTags { get; }

	/// <summary>Creates a table of decoded records (the font index cache).</summary>
	/// <param name="records">The records.</param>
	/// <param name="languageTags">The language tags of a version 1 table.</param>
	/// <returns>The table.</returns>
	internal static NameTable Create(NameRecord[] records, string[] languageTags) => new(records, languageTags);

	/// <summary>
	/// Returns a table with the records that name the face only: family, subfamily, full and PostScript names, and the
	/// typographic and WWS family and subfamily names. The font index keeps this for every installed face; the
	/// copyright, trademark, description and license texts of the whole table, in every language of the font, were
	/// most of what the index held in memory and on disk, and nothing reads them from it.
	/// </summary>
	/// <returns>The reduced table (this one when it has no other record).</returns>
	public NameTable NamingOnly()
	{
		int kept = 0;
		foreach (NameRecord r in this.records)
		{
			kept += IsNaming(r.NameId) ? 1 : 0;
		}

		if (kept == this.records.Length)
		{
			return this;
		}

		var result = new NameRecord[kept];
		int n = 0;
		foreach (NameRecord r in this.records)
		{
			if (IsNaming(r.NameId))
			{
				result[n++] = r;
			}
		}

		return new NameTable(result, [.. this.LanguageTags]);

		static bool IsNaming(int nameId) => nameId is NameIds.FamilyName or NameIds.SubfamilyName or NameIds.FullName or NameIds.PostScriptName
			or NameIds.TypographicFamilyName or NameIds.TypographicSubfamilyName or NameIds.WwsFamilyName or NameIds.WwsSubfamilyName;
	}

	/// <summary>Parses the table.</summary>
	public static NameTable Parse(ReadOnlySpan<byte> data)
	{
		ushort version = BigEndian.U16(data, 0);
		int count = BigEndian.U16(data, 2);
		int storage = BigEndian.U16(data, 4);
		int end = 6 + (12 * count);
		var tags = new List<string>();
		if (version >= 1 && end + 2 <= data.Length)
		{
			int tagCount = BigEndian.U16(data, end);
			for (int i = 0; i < tagCount; i++)
			{
				int o = end + 2 + (4 * i);
				if (!BigEndian.InRange(data, o, 4))
				{
					break;
				}

				int len = BigEndian.U16(data, o);
				int off = storage + BigEndian.U16(data, o + 2);
				tags.Add(BigEndian.InRange(data, off, len) ? DecodeUtf16(data.Slice(off, len)) : string.Empty);
			}
		}

		var list = new List<NameRecord>(Math.Min(count, FontLimits.MaxNameRecords));
		for (int i = 0; i < count; i++)
		{
			int r = 6 + (12 * i);
			if (!BigEndian.InRange(data, r, 12))
			{
				break;
			}

			int platform = BigEndian.U16(data, r);
			int encoding = BigEndian.U16(data, r + 2);
			int language = BigEndian.U16(data, r + 4);
			int nameId = BigEndian.U16(data, r + 6);
			int length = BigEndian.U16(data, r + 8);
			int offset = storage + BigEndian.U16(data, r + 10);
			if (!BigEndian.InRange(data, offset, length))
			{
				continue;
			}

			string? value = Decode(platform, encoding, data.Slice(offset, length));
			if (value is not null)
			{
				list.Add(new NameRecord(platform, encoding, language, nameId, value));
			}
		}

		return new NameTable(list.ToArray(), tags.ToArray());
	}

	/// <summary>
	/// Returns the name <paramref name="nameId"/> in the language <paramref name="lcid"/> (a Windows LCID), falling
	/// back like GDI: the exact LCID, then the same primary language, then English (United States), then any Windows
	/// record, then Unicode-platform and Macintosh English records, then any record.
	/// </summary>
	// GDI+ parity: unverified (exact fallback order GDI+ FontFamily.GetName uses when the requested language is missing)
	public string? GetName(int nameId, int lcid = EnglishUnitedStates)
	{
		NameRecord? best = null;
		int bestScore = int.MaxValue;
		foreach (NameRecord r in this.records)
		{
			if (r.NameId != nameId || r.Value.Length == 0)
			{
				continue;
			}

			int score;
			if (r.PlatformId == 3)
			{
				score = r.LanguageId == lcid ? 0
					: (r.LanguageId & 0x3FF) == (lcid & 0x3FF) ? 1
					: r.LanguageId == EnglishUnitedStates ? 2
					: (r.LanguageId & 0x3FF) == 0x09 ? 3
					: 6;

				// Symbol encoding (3,0) names are still UTF-16; prefer Unicode BMP/full records.
				score = (score * 2) + (r.EncodingId == 0 ? 1 : 0);
			}
			else if (r.PlatformId == 0)
			{
				score = 14;
			}
			else if (r.PlatformId == 1)
			{
				score = r.LanguageId == 0 ? 15 : 17;
			}
			else
			{
				score = 18;
			}

			if (score < bestScore)
			{
				bestScore = score;
				best = r;
			}
		}

		return best?.Value;
	}

	/// <summary>Returns every distinct value of <paramref name="nameId"/> across platforms and languages.</summary>
	public IReadOnlyList<string> GetAllNames(int nameId)
	{
		var result = new List<string>();
		foreach (NameRecord r in this.records)
		{
			if (r.NameId == nameId && r.Value.Length > 0 && !result.Contains(r.Value, StringComparer.OrdinalIgnoreCase))
			{
				result.Add(r.Value);
			}
		}

		return result;
	}

	/// <summary>Returns the BCP 47 tag of a record's language, or <see langword="null"/> when unknown.</summary>
	public string? GetLanguageTag(NameRecord record)
	{
		if (record.LanguageId >= 0x8000)
		{
			int index = record.LanguageId - 0x8000;
			return index < this.LanguageTags.Count ? this.LanguageTags[index] : null;
		}

		if (record.PlatformId == 3)
		{
			try
			{
				return Globalization.CultureInfo.GetCultureInfo(record.LanguageId).Name;
			}
			catch (ArgumentException)
			{
				return null;
			}
		}

		return record.PlatformId == 1 && record.LanguageId < MacLanguageTags.Length ? MacLanguageTags[record.LanguageId] : null;
	}

	private static string? Decode(int platform, int encoding, ReadOnlySpan<byte> bytes)
	{
		switch (platform)
		{
			case 0:
			case 3:
				// OpenType: all platform 0 and 3 strings are UTF-16BE (including the symbol encoding).
				return DecodeUtf16(bytes);

			case 1:
				return DecodeMac(encoding, bytes);

			case 2:
				// ISO platform (deprecated): 0 ASCII, 1 ISO 10646, 2 ISO 8859-1.
				return encoding == 1 ? DecodeUtf16(bytes) : RuntimeCompat.Latin1.GetString(bytes);

			default:
				return null;
		}
	}

	private static string DecodeUtf16(ReadOnlySpan<byte> bytes)
	{
		int n = bytes.Length / 2;
		char[] chars = new char[n];
		for (int i = 0; i < n; i++)
		{
			chars[i] = (char)((bytes[2 * i] << 8) | bytes[(2 * i) + 1]);
		}

		return new string(chars).TrimEnd('\0');
	}

	private static string DecodeMac(int encoding, ReadOnlySpan<byte> bytes)
	{
		// Macintosh script codes to Windows code pages of the classic Mac encodings.
		int codePage = encoding switch
		{
			0 => 10000,
			1 => 10001,
			2 => 10002,
			3 => 10003,
			4 => 10004,
			5 => 10005,
			6 => 10006,
			7 => 10007,
			21 => 10021,
			25 => 10008,
			29 => 10029,
			_ => 0,
		};

		Encoding? decoder = null;
		if (codePage != 0)
		{
			try
			{
				decoder = CodePagesEncodingProvider.Instance.GetEncoding(codePage);
			}
			catch (ArgumentException)
			{
				decoder = null;
			}
		}

		return (decoder ?? RuntimeCompat.Latin1).GetString(bytes).TrimEnd('\0');
	}
}
