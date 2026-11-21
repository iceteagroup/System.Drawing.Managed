// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Name IDs of the <c>name</c> table used by this engine.</summary>
internal static class NameIds
{
	/// <summary>Copyright notice.</summary>
	public const int Copyright = 0;

	/// <summary>Font family name (legacy, at most four styles per family: the name GDI groups by).</summary>
	public const int FamilyName = 1;

	/// <summary>Font subfamily name (Regular, Bold, Italic, Bold Italic).</summary>
	public const int SubfamilyName = 2;

	/// <summary>Unique font identifier.</summary>
	public const int UniqueId = 3;

	/// <summary>Full font name.</summary>
	public const int FullName = 4;

	/// <summary>Version string.</summary>
	public const int Version = 5;

	/// <summary>PostScript name.</summary>
	public const int PostScriptName = 6;

	/// <summary>Typographic family name.</summary>
	public const int TypographicFamilyName = 16;

	/// <summary>Typographic subfamily name.</summary>
	public const int TypographicSubfamilyName = 17;

	/// <summary>WWS family name.</summary>
	public const int WwsFamilyName = 21;

	/// <summary>WWS subfamily name.</summary>
	public const int WwsSubfamilyName = 22;
}
