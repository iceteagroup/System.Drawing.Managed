// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>post</c> table (versions 1.0, 2.0, 2.5 and 3.0): italic angle, underline metrics, fixed pitch flag and
/// glyph names.
/// </summary>
internal sealed class PostTable
{
	/// <summary>
	/// The 258 standard Macintosh glyph names (Apple TrueType Reference Manual, "post" table), used by versions 1.0,
	/// 2.0 (indices below 258) and 2.5.
	/// </summary>
	internal static readonly string[] StandardNames = BuildStandardNames();

	private readonly FontBytes data;
	private string?[]? names;

	private PostTable(FontBytes data)
	{
		this.data = data;
	}

	/// <summary>Gets the table version as 16.16 (e.g. 0x00020000).</summary>
	public uint Version { get; private init; }

	/// <summary>Gets the italic angle in degrees counter-clockwise from vertical.</summary>
	public float ItalicAngle { get; private init; }

	/// <summary>Gets the underline position (top of the underline, font units, usually negative).</summary>
	public short UnderlinePosition { get; private init; }

	/// <summary>Gets the underline thickness in font units.</summary>
	public short UnderlineThickness { get; private init; }

	/// <summary>Gets a value indicating whether the font is monospaced.</summary>
	public bool IsFixedPitch { get; private init; }

	/// <summary>Parses a copy of the table.</summary>
	public static PostTable Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 32)
		{
			throw BigEndian.Invalid("The post table is too short.");
		}

		return Parse(FontBytes.Copy(data));
	}

	/// <summary>Parses the table, whose bytes are kept (not copied).</summary>
	public static PostTable Parse(FontBytes table)
	{
		ReadOnlySpan<byte> data = table;
		if (data.Length < 32)
		{
			throw BigEndian.Invalid("The post table is too short.");
		}

		return new PostTable(table)
		{
			Version = BigEndian.U32(data, 0),
			ItalicAngle = BigEndian.Fixed(data, 4),
			UnderlinePosition = BigEndian.I16(data, 8),
			UnderlineThickness = BigEndian.I16(data, 10),
			IsFixedPitch = BigEndian.U32(data, 12) != 0,
		};
	}

	/// <summary>Returns the name of <paramref name="glyph"/>, or <see langword="null"/> when the table has none.</summary>
	public string? GetGlyphName(int glyph)
	{
		string?[] table = this.names ??= this.ParseNames();
		return (uint)glyph < (uint)table.Length ? table[glyph] : null;
	}

	private string?[] ParseNames()
	{
		ReadOnlySpan<byte> d = this.data;
		try
		{
			switch (this.Version)
			{
				case 0x00010000:
					return StandardNames;

				case 0x00020000:
				{
					int count = BigEndian.U16(d, 32);
					count = Math.Min(count, (d.Length - 34) / 2);
					var custom = new List<string>();
					int pos = 34 + (2 * count);
					while (pos < d.Length)
					{
						int len = d[pos];
						if (pos + 1 + len > d.Length)
						{
							break;
						}

						custom.Add(RuntimeCompat.Latin1.GetString(d.Slice(pos + 1, len)));
						pos += 1 + len;
					}

					var result = new string?[count];
					for (int i = 0; i < count; i++)
					{
						int index = BigEndian.U16(d, 34 + (2 * i));
						result[i] = index < 258 ? StandardNames[index] : (index - 258 < custom.Count ? custom[index - 258] : null);
					}

					return result;
				}

				case 0x00025000:
				{
					int count = BigEndian.U16(d, 32);
					count = Math.Min(count, d.Length - 34);
					var result = new string?[count];
					for (int i = 0; i < count; i++)
					{
						int index = i + (sbyte)d[34 + i];
						result[i] = (uint)index < 258u ? StandardNames[index] : null;
					}

					return result;
				}

				default:
					return [];
			}
		}
		catch (InvalidDataException)
		{
			return [];
		}
	}

	private static string[] BuildStandardNames()
	{
		var list = new List<string> { ".notdef", ".null", "nonmarkingreturn" };
		list.AddRange(
			"space exclam quotedbl numbersign dollar percent ampersand quotesingle parenleft parenright asterisk plus comma hyphen period slash"
			.Split(' '));
		list.AddRange("zero one two three four five six seven eight nine".Split(' '));
		list.AddRange("colon semicolon less equal greater question at".Split(' '));
		for (char c = 'A'; c <= 'Z'; c++)
		{
			list.Add(c.ToString());
		}

		list.AddRange("bracketleft backslash bracketright asciicircum underscore grave".Split(' '));
		for (char c = 'a'; c <= 'z'; c++)
		{
			list.Add(c.ToString());
		}

		list.AddRange((
			"braceleft bar braceright asciitilde Adieresis Aring Ccedilla Eacute Ntilde Odieresis Udieresis aacute agrave " +
			"acircumflex adieresis atilde aring ccedilla eacute egrave ecircumflex edieresis iacute igrave icircumflex " +
			"idieresis ntilde oacute ograve ocircumflex odieresis otilde uacute ugrave ucircumflex udieresis dagger degree " +
			"cent sterling section bullet paragraph germandbls registered copyright trademark acute dieresis notequal AE " +
			"Oslash infinity plusminus lessequal greaterequal yen mu partialdiff summation product pi integral ordfeminine " +
			"ordmasculine Omega ae oslash questiondown exclamdown logicalnot radical florin approxequal Delta guillemotleft " +
			"guillemotright ellipsis nonbreakingspace Agrave Atilde Otilde OE oe endash emdash quotedblleft quotedblright " +
			"quoteleft quoteright divide lozenge ydieresis Ydieresis fraction currency guilsinglleft guilsinglright fi fl " +
			"daggerdbl periodcentered quotesinglbase quotedblbase perthousand Acircumflex Ecircumflex Aacute Edieresis " +
			"Egrave Iacute Icircumflex Idieresis Igrave Oacute Ocircumflex apple Ograve Uacute Ucircumflex Ugrave dotlessi " +
			"circumflex tilde macron breve dotaccent ring cedilla hungarumlaut ogonek caron Lslash lslash Scaron scaron " +
			"Zcaron zcaron brokenbar Eth eth Yacute yacute Thorn thorn minus multiply onesuperior twosuperior threesuperior " +
			"onehalf onequarter threequarters franc Gbreve gbreve Idotaccent Scedilla scedilla Cacute cacute Ccaron ccaron " +
			"dcroat").Split(' '));
		return list.ToArray();
	}
}
