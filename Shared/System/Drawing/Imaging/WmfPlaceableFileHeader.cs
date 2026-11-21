// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a placeable metafile header ([MS-WMF] 2.3.2.3 META_PLACEABLE).
/// </summary>
public sealed class WmfPlaceableFileHeader
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfPlaceableFileHeader"/> class.
	/// </summary>
	public WmfPlaceableFileHeader()
	{
	}

	/// <summary>Gets or sets a value indicating the presence of a placeable metafile header (0x9AC6CDD7).</summary>
	public int Key { get; set; } = unchecked((int)0x9AC6CDD7);

	/// <summary>Gets or sets the handle of the metafile in memory.</summary>
	public short Hmf { get; set; }

	/// <summary>Gets or sets the x-coordinate of the upper-left corner of the bounding rectangle of the metafile image on the output device.</summary>
	public short BboxLeft { get; set; }

	/// <summary>Gets or sets the y-coordinate of the upper-left corner of the bounding rectangle of the metafile image on the output device.</summary>
	public short BboxTop { get; set; }

	/// <summary>Gets or sets the x-coordinate of the lower-right corner of the bounding rectangle of the metafile image on the output device.</summary>
	public short BboxRight { get; set; }

	/// <summary>Gets or sets the y-coordinate of the lower-right corner of the bounding rectangle of the metafile image on the output device.</summary>
	public short BboxBottom { get; set; }

	/// <summary>Gets or sets the number of twips per inch.</summary>
	public short Inch { get; set; }

	/// <summary>Gets or sets a reserved value. Do not use.</summary>
	public int Reserved { get; set; }

	/// <summary>Gets or sets the checksum value for the previous ten WORDs in the header.</summary>
	public short Checksum { get; set; }
}
