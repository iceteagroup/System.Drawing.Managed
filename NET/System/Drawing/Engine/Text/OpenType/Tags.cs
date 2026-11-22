// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>OpenType table tags as big-endian 32-bit values.</summary>
internal static class Tags
{
	/// <summary>The <c>head</c> table.</summary>
	public const uint Head = 0x68656164;

	/// <summary>The <c>hhea</c> table.</summary>
	public const uint Hhea = 0x68686561;

	/// <summary>The <c>hmtx</c> table.</summary>
	public const uint Hmtx = 0x686D7478;

	/// <summary>The <c>maxp</c> table.</summary>
	public const uint Maxp = 0x6D617870;

	/// <summary>The <c>OS/2</c> table.</summary>
	public const uint Os2 = 0x4F532F32;

	/// <summary>The <c>name</c> table.</summary>
	public const uint Name = 0x6E616D65;

	/// <summary>The <c>post</c> table.</summary>
	public const uint Post = 0x706F7374;

	/// <summary>The <c>cmap</c> table.</summary>
	public const uint Cmap = 0x636D6170;

	/// <summary>The <c>loca</c> table.</summary>
	public const uint Loca = 0x6C6F6361;

	/// <summary>The <c>glyf</c> table.</summary>
	public const uint Glyf = 0x676C7966;

	/// <summary>The <c>CFF </c> table.</summary>
	public const uint Cff = 0x43464620;

	/// <summary>The <c>CFF2</c> table.</summary>
	public const uint Cff2 = 0x43464632;

	/// <summary>The <c>kern</c> table.</summary>
	public const uint Kern = 0x6B65726E;

	/// <summary>The <c>GPOS</c> table.</summary>
	public const uint Gpos = 0x47504F53;

	/// <summary>The <c>GSUB</c> table.</summary>
	public const uint Gsub = 0x47535542;

	/// <summary>The <c>GDEF</c> table.</summary>
	public const uint Gdef = 0x47444546;

	/// <summary>The <c>vhea</c> table.</summary>
	public const uint Vhea = 0x76686561;

	/// <summary>The <c>vmtx</c> table.</summary>
	public const uint Vmtx = 0x766D7478;

	/// <summary>The <c>gasp</c> table.</summary>
	public const uint Gasp = 0x67617370;

	/// <summary>The <c>VDMX</c> table (vertical device metrics).</summary>
	public const uint Vdmx = 0x56444D58;

	/// <summary>The <c>fpgm</c> table (TrueType font program).</summary>
	public const uint Fpgm = 0x6670676D;

	/// <summary>The <c>prep</c> table (TrueType control value program).</summary>
	public const uint Prep = 0x70726570;

	/// <summary>The <c>cvt </c> table (TrueType control values).</summary>
	public const uint Cvt = 0x63767420;

	/// <summary>The <c>fvar</c> table.</summary>
	public const uint Fvar = 0x66766172;

	/// <summary>The <c>STAT</c> table (style attributes).</summary>
	public const uint Stat = 0x53544154;

	/// <summary>The <c>gvar</c> table.</summary>
	public const uint Gvar = 0x67766172;

	/// <summary>The <c>cvar</c> table (control value variations).</summary>
	public const uint Cvar = 0x63766172;

	/// <summary>The <c>avar</c> table.</summary>
	public const uint Avar = 0x61766172;

	/// <summary>The <c>HVAR</c> table.</summary>
	public const uint Hvar = 0x48564152;

	/// <summary>The <c>MVAR</c> table.</summary>
	public const uint Mvar = 0x4D564152;

	/// <summary>The <c>CBDT</c> table (color bitmaps).</summary>
	public const uint Cbdt = 0x43424454;

	/// <summary>The <c>CBLC</c> table (color bitmap locations).</summary>
	public const uint Cblc = 0x43424C43;

	/// <summary>The <c>EBDT</c> table (bitmaps).</summary>
	public const uint Ebdt = 0x45424454;

	/// <summary>The <c>EBLC</c> table (bitmap locations).</summary>
	public const uint Eblc = 0x45424C43;

	/// <summary>The <c>sbix</c> table (Apple bitmaps).</summary>
	public const uint Sbix = 0x73626978;

	/// <summary>The <c>COLR</c> table (color layers).</summary>
	public const uint Colr = 0x434F4C52;

	/// <summary>The <c>CPAL</c> table (color palettes of <c>COLR</c>).</summary>
	public const uint Cpal = 0x4350414C;

	/// <summary>The <c>SVG </c> table (SVG glyphs).</summary>
	public const uint SvgTable = 0x53564720;

	/// <summary>The <c>kern</c> feature tag.</summary>
	public const uint KernFeature = 0x6B65726E;

	/// <summary>The <c>liga</c> feature tag.</summary>
	public const uint LigaFeature = 0x6C696761;

	/// <summary>The <c>DFLT</c> script tag.</summary>
	public const uint DefaultScript = 0x44464C54;

	/// <summary>The <c>latn</c> script tag.</summary>
	public const uint LatinScript = 0x6C61746E;

	/// <summary>Builds a tag from its four-character string.</summary>
	public static uint Make(string tag)
	{
		Arguments.ThrowIfNull(tag);
		if (tag.Length != 4)
		{
			throw new ArgumentException("A tag has four characters.", nameof(tag));
		}

		return ((uint)(byte)tag[0] << 24) | ((uint)(byte)tag[1] << 16) | ((uint)(byte)tag[2] << 8) | (byte)tag[3];
	}

	/// <summary>Returns the four-character string of a tag.</summary>
	public static string ToString(uint tag)
	{
		Span<char> span = stackalloc char[4];
		for (int i = 0; i < 4; i++)
		{
			char c = (char)((tag >> (24 - (8 * i))) & 0xFF);
			span[i] = c is >= ' ' and <= '~' ? c : '?';
		}

		return span.ToString();
	}
}
