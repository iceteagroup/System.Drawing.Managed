// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Contains information about a Windows-format (WMF) metafile: the META_HEADER record ([MS-WMF] 2.3.2.2).
/// </summary>
/// <remarks>
/// Like GDI+, the values are the raw fields of the header: <see cref="HeaderSize"/> and <see cref="Size"/> are in
/// 16-bit words.
/// </remarks>
public sealed class MetaHeader
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MetaHeader"/> class.
	/// </summary>
	public MetaHeader()
	{
	}

	/// <summary>Gets or sets the type of the associated <see cref="Metafile"/> (1 in memory, 2 on disk).</summary>
	public short Type { get; set; }

	/// <summary>Gets or sets the size of the header, in 16-bit words.</summary>
	public short HeaderSize { get; set; }

	/// <summary>Gets or sets the version number of the header format (0x0100 or 0x0300).</summary>
	public short Version { get; set; }

	/// <summary>Gets or sets the size of the associated <see cref="Metafile"/>, in 16-bit words.</summary>
	public int Size { get; set; }

	/// <summary>Gets or sets the maximum number of objects that exist in the <see cref="Metafile"/> at the same time.</summary>
	public short NoObjects { get; set; }

	/// <summary>Gets or sets the size, in 16-bit words, of the largest record in the associated <see cref="Metafile"/>.</summary>
	public int MaxRecord { get; set; }

	/// <summary>Gets or sets the number of parameters. Not used: always 0.</summary>
	public short NoParameters { get; set; }
}
