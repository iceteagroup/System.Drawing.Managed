// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>An entry of the WMF object table ([MS-WMF] 3.1.4.1).</summary>
internal abstract class WmfObject : IDisposable
{
	/// <inheritdoc/>
	public virtual void Dispose()
	{
	}
}

/// <summary>
/// An object the player does not use (or could not decode). It still takes its slot so the indexes of later objects
/// stay right.
/// </summary>
internal sealed class WmfPlaceholderObject : WmfObject
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfPlaceholderObject"/> class.
	/// </summary>
	/// <param name="function">The record that created the object.</param>
	public WmfPlaceholderObject(ushort function) => this.Function = function;

	/// <summary>Gets the record that created the object.</summary>
	public ushort Function { get; }
}

/// <summary>A logical pen ([MS-WMF] 2.2.1.4 Pen Object).</summary>
internal sealed class WmfPen : WmfObject
{
	/// <summary>The default pen of a device context (BLACK_PEN).</summary>
	public static readonly WmfPen Default = new(0, 0, 0);

	/// <summary>
	/// Initializes a new instance of the <see cref="WmfPen"/> class.
	/// </summary>
	/// <param name="style">The PenStyle value, with the end cap and join flags.</param>
	/// <param name="width">The width in logical units (0: one device pixel).</param>
	/// <param name="color">The COLORREF.</param>
	public WmfPen(int style, int width, uint color)
	{
		this.Style = style;
		this.Width = width;
		this.Color = color;
	}

	/// <summary>Gets the PenStyle value, with the end cap and join flags.</summary>
	public int Style { get; }

	/// <summary>Gets the line style (the low nibble of <see cref="Style"/>).</summary>
	public int LineStyle => this.Style & 0x0F;

	/// <summary>Gets the width in logical units.</summary>
	public int Width { get; }

	/// <summary>Gets the COLORREF.</summary>
	public uint Color { get; }
}

/// <summary>A logical brush ([MS-WMF] 2.2.2.10 LogBrush Object, or a pattern brush).</summary>
internal sealed class WmfBrush : WmfObject
{
	/// <summary>The default brush of a device context (WHITE_BRUSH).</summary>
	public static readonly WmfBrush Default = new(0, 0xFFFFFF, 0, null);

	private Bitmap? cachedPattern;
	private (uint Fore, uint Back) cachedColors;

	/// <summary>
	/// Initializes a new instance of the <see cref="WmfBrush"/> class.
	/// </summary>
	/// <param name="style">The BrushStyle (BS_*).</param>
	/// <param name="color">The COLORREF.</param>
	/// <param name="hatch">The HatchStyle (HS_*).</param>
	/// <param name="pattern">The pattern of BS_PATTERN and BS_DIBPATTERN brushes.</param>
	public WmfBrush(int style, uint color, int hatch, WmfRaster? pattern)
	{
		this.Style = style;
		this.Color = color;
		this.Hatch = hatch;
		this.Pattern = pattern;
	}

	/// <summary>Gets the BrushStyle (BS_*).</summary>
	public int Style { get; }

	/// <summary>Gets the COLORREF.</summary>
	public uint Color { get; }

	/// <summary>Gets the HatchStyle (HS_*).</summary>
	public int Hatch { get; }

	/// <summary>Gets the pattern of pattern brushes.</summary>
	public WmfRaster? Pattern { get; }

	/// <summary>
	/// Returns the pattern as a bitmap. A monochrome (Bitmap16) pattern takes the text colour for its 0 bits and the
	/// background colour for its 1 bits when it is used, as in GDI.
	/// </summary>
	/// <param name="fore">The resolved text colour (ARGB).</param>
	/// <param name="back">The resolved background colour (ARGB).</param>
	/// <returns>The bitmap, owned by this brush.</returns>
	public Bitmap? GetPatternBitmap(uint fore, uint back)
	{
		if (this.Pattern is null)
		{
			return null;
		}

		if (this.cachedPattern is not null && (!this.Pattern.IsMonochrome || this.cachedColors == (fore, back)))
		{
			return this.cachedPattern;
		}

		this.cachedPattern?.Dispose();
		this.cachedPattern = this.Pattern.ToBitmap(fore, back);
		this.cachedColors = (fore, back);
		return this.cachedPattern;
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		this.cachedPattern?.Dispose();
		this.cachedPattern = null;
	}
}

/// <summary>A logical font ([MS-WMF] 2.2.1.2 Font Object).</summary>
internal sealed class WmfFont : WmfObject
{
	private Font? cachedFont;
	private float cachedSize;

	/// <summary>Gets the height in logical units (negative: character height; positive: cell height).</summary>
	public int Height { get; init; }

	/// <summary>Gets the average character width in logical units (0: the natural width).</summary>
	public int Width { get; init; }

	/// <summary>Gets the escapement in tenths of a degree.</summary>
	public int Escapement { get; init; }

	/// <summary>Gets the orientation in tenths of a degree.</summary>
	public int Orientation { get; init; }

	/// <summary>Gets the weight (400 normal, 700 bold).</summary>
	public int Weight { get; init; }

	/// <summary>Gets a value indicating whether the font is italic.</summary>
	public bool Italic { get; init; }

	/// <summary>Gets a value indicating whether the font is underlined.</summary>
	public bool Underline { get; init; }

	/// <summary>Gets a value indicating whether the font is struck out.</summary>
	public bool StrikeOut { get; init; }

	/// <summary>Gets the CharacterSet.</summary>
	public int CharSet { get; init; }

	/// <summary>Gets the PitchAndFamily byte.</summary>
	public int PitchAndFamily { get; init; }

	/// <summary>Gets the face name.</summary>
	public string Face { get; init; } = string.Empty;

	/// <summary>Gets or sets the substituted family, resolved once per playback.</summary>
	public FontFamily? Family { get; set; }

	/// <summary>Gets or sets the kind of symbol mapping the face needs.</summary>
	public WmfSymbolKind SymbolKind { get; set; }

	/// <summary>Gets or sets a value indicating whether <see cref="Family"/> and <see cref="SymbolKind"/> are resolved.</summary>
	public bool Resolved { get; set; }

	/// <summary>Gets the GDI+ style of the font.</summary>
	public FontStyle Style
		=> (this.Weight >= 600 ? FontStyle.Bold : FontStyle.Regular)
			| (this.Italic ? FontStyle.Italic : FontStyle.Regular)
			| (this.Underline ? FontStyle.Underline : FontStyle.Regular)
			| (this.StrikeOut ? FontStyle.Strikeout : FontStyle.Regular);

	/// <summary>Creates the default font of a device context (a stand-in for SYSTEM_FONT).</summary>
	/// <returns>The font.</returns>
	public static WmfFont CreateDefault() => new() { Weight = 400, Face = "System" };

	/// <summary>Returns a font of the resolved family with the given em size in world units, cached per size.</summary>
	/// <param name="emSize">The em size.</param>
	/// <returns>The font, owned by this object.</returns>
	public Font GetFont(float emSize)
	{
		if (this.cachedFont is null || this.cachedSize != emSize)
		{
			this.cachedFont?.Dispose();
			this.cachedFont = new Font(this.Family ?? FontFamily.GenericSansSerif, emSize, this.Style, GraphicsUnit.Pixel);
			this.cachedSize = emSize;
		}

		return this.cachedFont;
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		this.cachedFont?.Dispose();
		this.cachedFont = null;
	}
}

/// <summary>A logical palette ([MS-WMF] 2.2.1.3 Palette Object).</summary>
internal sealed class WmfPalette : WmfObject
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfPalette"/> class.
	/// </summary>
	/// <param name="entries">The entries as 0x00bbggrr values.</param>
	public WmfPalette(uint[] entries) => this.Entries = entries;

	/// <summary>Gets or sets the entries as 0x00bbggrr values.</summary>
	public uint[] Entries { get; set; }
}

/// <summary>A region ([MS-WMF] 2.2.1.5 Region Object) as rectangles in logical units.</summary>
internal sealed class WmfRegion : WmfObject
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfRegion"/> class.
	/// </summary>
	/// <param name="rectangles">The rectangles (right and bottom edges exclusive).</param>
	public WmfRegion(Rectangle[] rectangles) => this.Rectangles = rectangles;

	/// <summary>Gets the rectangles.</summary>
	public Rectangle[] Rectangles { get; }

	/// <summary>Creates the region in device coordinates.</summary>
	/// <param name="logicalToDevice">The mapping of logical coordinates to device coordinates.</param>
	/// <returns>The region; the caller owns it.</returns>
	public Region ToDeviceRegion(Matrix3x2 logicalToDevice)
	{
		if (this.Rectangles.Length == 0)
		{
			Region empty = new();
			empty.MakeEmpty();
			return empty;
		}

		using GraphicsPath path = new(FillMode.Winding);
		foreach (Rectangle rectangle in this.Rectangles)
		{
			path.AddRectangle(rectangle);
		}

		Region region = new(path);
		using Matrix matrix = new(logicalToDevice);
		region.Transform(matrix);
		return region;
	}
}
