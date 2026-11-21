// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Contains attributes of an associated <see cref="Metafile"/>.
/// </summary>
public sealed class MetafileHeader
{
	private readonly MetaHeader? wmfHeader;

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileHeader"/> class.
	/// </summary>
	/// <param name="type">The type of the metafile.</param>
	/// <param name="bounds">The bounds of the metafile, in the units of <paramref name="dpiX"/> and <paramref name="dpiY"/>.</param>
	/// <param name="dpiX">The horizontal resolution.</param>
	/// <param name="dpiY">The vertical resolution.</param>
	/// <param name="metafileSize">The size of the metafile, in bytes.</param>
	/// <param name="version">The version of the metafile.</param>
	/// <param name="wmfHeader">The WMF header of a WMF metafile; otherwise, <see langword="null"/>.</param>
	internal MetafileHeader(MetafileType type, Rectangle bounds, float dpiX, float dpiY, int metafileSize, int version, MetaHeader? wmfHeader)
	{
		this.Type = type;
		this.Bounds = bounds;
		this.DpiX = dpiX;
		this.DpiY = dpiY;
		this.MetafileSize = metafileSize;
		this.Version = version;
		this.wmfHeader = wmfHeader;
	}

	/// <summary>Gets the type of the associated <see cref="Metafile"/>.</summary>
	public MetafileType Type { get; }

	/// <summary>Gets the size, in bytes, of the associated <see cref="Metafile"/>.</summary>
	public int MetafileSize { get; }

	/// <summary>Gets the version number of the associated <see cref="Metafile"/>.</summary>
	public int Version { get; }

	/// <summary>Gets the horizontal resolution, in dots per inch, of the associated <see cref="Metafile"/>.</summary>
	public float DpiX { get; }

	/// <summary>Gets the vertical resolution, in dots per inch, of the associated <see cref="Metafile"/>.</summary>
	public float DpiY { get; }

	/// <summary>Gets a <see cref="Rectangle"/> that bounds the associated <see cref="Metafile"/>.</summary>
	public Rectangle Bounds { get; }

	/// <summary>Gets the size, in bytes, of the enhanced metafile plus header file.</summary>
	public int EmfPlusHeaderSize { get; init; }

	/// <summary>Gets the logical horizontal resolution, in dots per inch, of the associated <see cref="Metafile"/>.</summary>
	public int LogicalDpiX { get; init; }

	/// <summary>Gets the logical vertical resolution, in dots per inch, of the associated <see cref="Metafile"/>.</summary>
	public int LogicalDpiY { get; init; }

	/// <summary>Gets the Windows metafile (WMF) header file for the associated <see cref="Metafile"/>.</summary>
	/// <exception cref="ArgumentException">The metafile is not a WMF.</exception>
	public MetaHeader WmfHeader
		=> this.wmfHeader ?? throw new ArgumentException("Parameter is not valid.");

	/// <summary>Gets a value indicating whether the EMF+ metafile was recorded against a video display device context.</summary>
	internal bool IsDisplayDevice { get; init; }

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is device dependent.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is device dependent; otherwise, <see langword="false"/>.</returns>
	public bool IsDisplay() => this.IsEmfPlus() && this.IsDisplayDevice;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the Windows enhanced metafile format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the Windows enhanced metafile format; otherwise, <see langword="false"/>.</returns>
	public bool IsEmf() => this.Type == MetafileType.Emf;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the Windows enhanced metafile format or the Windows enhanced metafile plus format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the Windows enhanced metafile format or the Windows enhanced metafile plus format; otherwise, <see langword="false"/>.</returns>
	public bool IsEmfOrEmfPlus() => this.Type >= MetafileType.Emf;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the Windows enhanced metafile plus format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the Windows enhanced metafile plus format; otherwise, <see langword="false"/>.</returns>
	public bool IsEmfPlus() => this.Type >= MetafileType.EmfPlusOnly;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the dual enhanced metafile format, which supports both the enhanced and the enhanced plus format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the dual enhanced metafile format; otherwise, <see langword="false"/>.</returns>
	public bool IsEmfPlusDual() => this.Type == MetafileType.EmfPlusDual;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> supports only the Windows enhanced metafile plus format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> supports only the Windows enhanced metafile plus format; otherwise, <see langword="false"/>.</returns>
	public bool IsEmfPlusOnly() => this.Type == MetafileType.EmfPlusOnly;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the Windows metafile format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the Windows metafile format; otherwise, <see langword="false"/>.</returns>
	public bool IsWmf() => this.Type is MetafileType.Wmf or MetafileType.WmfPlaceable;

	/// <summary>Returns a value that indicates whether the associated <see cref="Metafile"/> is in the Windows placeable metafile format.</summary>
	/// <returns><see langword="true"/> if the associated <see cref="Metafile"/> is in the Windows placeable metafile format; otherwise, <see langword="false"/>.</returns>
	public bool IsWmfPlaceable() => this.Type == MetafileType.WmfPlaceable;
}
