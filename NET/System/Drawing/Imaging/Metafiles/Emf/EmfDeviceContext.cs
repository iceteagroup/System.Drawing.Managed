// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>
/// The EMF playback device context state ([MS-EMF] 3.1: graphics state), saved and restored by EMR_SAVEDC and
/// EMR_RESTOREDC.
/// </summary>
internal sealed class EmfDeviceContext
{
	/// <summary>MM_TEXT.</summary>
	public const int MapModeText = 1;

	/// <summary>MM_ISOTROPIC.</summary>
	public const int MapModeIsotropic = 7;

	/// <summary>MM_ANISOTROPIC.</summary>
	public const int MapModeAnisotropic = 8;

	/// <summary>OPAQUE background mode.</summary>
	public const int Opaque = 2;

	/// <summary>Gets or sets the selected pen.</summary>
	public EmfPen Pen { get; set; } = EmfPen.Default;

	/// <summary>Gets or sets the selected brush.</summary>
	public WmfBrush Brush { get; set; } = WmfBrush.Default;

	/// <summary>Gets or sets the selected font.</summary>
	public WmfFont Font { get; set; } = EmfStockObjects.PlaceholderFont;

	/// <summary>Gets or sets the selected palette, or <c>null</c> for the default palette.</summary>
	public WmfPalette? Palette { get; set; }

	/// <summary>Gets or sets the background mode (TRANSPARENT = 1, OPAQUE = 2).</summary>
	public int BkMode { get; set; } = Opaque;

	/// <summary>Gets or sets the background COLORREF.</summary>
	public uint BkColor { get; set; } = 0xFFFFFF;

	/// <summary>Gets or sets the text COLORREF.</summary>
	public uint TextColor { get; set; }

	/// <summary>Gets or sets the TextAlignmentMode flags.</summary>
	public int TextAlign { get; set; }

	/// <summary>Gets or sets the PolyFillMode (ALTERNATE = 1, WINDING = 2).</summary>
	public int PolyFillMode { get; set; } = 1;

	/// <summary>Gets or sets the ROP2 code.</summary>
	public int Rop2 { get; set; } = WmfRasterOps.R2CopyPen;

	/// <summary>Gets or sets the StretchMode (BLACKONWHITE = 1 ... HALFTONE = 4).</summary>
	public int StretchMode { get; set; } = 1;

	/// <summary>Gets or sets the arc direction (AD_COUNTERCLOCKWISE = 1, AD_CLOCKWISE = 2).</summary>
	public int ArcDirection { get; set; } = 1;

	/// <summary>Gets or sets the miter limit of geometric pens.</summary>
	public float MiterLimit { get; set; } = 10;

	/// <summary>Gets or sets the extra space added to each character, in logical units.</summary>
	public int CharExtra { get; set; }

	/// <summary>Gets or sets the number of break characters of SETTEXTJUSTIFICATION.</summary>
	public int BreakCount { get; set; }

	/// <summary>Gets or sets the extra space distributed over the break characters, in logical units.</summary>
	public int BreakExtra { get; set; }

	/// <summary>Gets or sets the mapping mode.</summary>
	public int MapMode { get; set; } = MapModeText;

	/// <summary>Gets or sets the current position, in logical units.</summary>
	public Vector2 Position { get; set; }

	/// <summary>Gets or sets the brush origin, in device units.</summary>
	public Vector2 BrushOrigin { get; set; }

	/// <summary>Gets or sets the window origin.</summary>
	public Vector2 WindowOrg { get; set; }

	/// <summary>Gets or sets the window extent.</summary>
	public Vector2 WindowExt { get; set; } = Vector2.One;

	/// <summary>Gets or sets the viewport origin, in device units.</summary>
	public Vector2 ViewportOrg { get; set; }

	/// <summary>Gets or sets the viewport extent, in device units.</summary>
	public Vector2 ViewportExt { get; set; } = Vector2.One;

	/// <summary>Gets or sets the world transform (world to page space).</summary>
	public Matrix3x2 World { get; set; } = Matrix3x2.Identity;

	/// <summary>
	/// Gets or sets the clip region in target device pixels, or <c>null</c> when there is none. The effective clip is
	/// the intersection with <see cref="MetaClip"/> and the clip the caller set (and the destination).
	/// </summary>
	public Region? Clip { get; set; }

	/// <summary>Gets or sets the meta region (EMR_SETMETARGN) in target device pixels, or <c>null</c>.</summary>
	public Region? MetaClip { get; set; }

	/// <summary>Returns a copy for SAVEDC (the regions are cloned).</summary>
	/// <returns>The copy.</returns>
	public EmfDeviceContext Clone()
	{
		EmfDeviceContext copy = (EmfDeviceContext)this.MemberwiseClone();
		copy.Clip = this.Clip?.Clone();
		copy.MetaClip = this.MetaClip?.Clone();
		return copy;
	}

	/// <summary>Disposes the regions.</summary>
	public void DisposeRegions()
	{
		this.Clip?.Dispose();
		this.MetaClip?.Dispose();
		this.Clip = null;
		this.MetaClip = null;
	}
}

/// <summary>
/// The stock objects ([MS-EMF] 2.1.31 StockObject: indexes with the high bit set), created per playback because fonts
/// cache their resolved family and size.
/// </summary>
internal sealed class EmfStockObjects : IDisposable
{
	/// <summary>A font that is never drawn with: replaced by <see cref="DefaultFont"/> when a playback starts.</summary>
	public static readonly WmfFont PlaceholderFont = new() { Height = 16, Weight = 700, Face = "System" };

	private readonly WmfObject?[] objects;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfStockObjects"/> class.
	/// </summary>
	public EmfStockObjects()
	{
		this.DefaultFont = new WmfFont { Height = 16, Weight = 700, Face = "System" };
		this.objects = new WmfObject?[]
		{
			new WmfBrush(0, 0xFFFFFF, 0, null), // WHITE_BRUSH
			new WmfBrush(0, 0xC0C0C0, 0, null), // LTGRAY_BRUSH
			new WmfBrush(0, 0x808080, 0, null), // GRAY_BRUSH
			new WmfBrush(0, 0x404040, 0, null), // DKGRAY_BRUSH
			new WmfBrush(0, 0x000000, 0, null), // BLACK_BRUSH
			new WmfBrush(1, 0, 0, null), // NULL_BRUSH
			new EmfPen { Style = 0, Width = 0, Color = 0xFFFFFF }, // WHITE_PEN
			EmfPen.Default, // BLACK_PEN
			new EmfPen { Style = 5 }, // NULL_PEN
			null,
			new WmfFont { Height = 12, Weight = 400, Face = "Courier New", PitchAndFamily = 0x31, CharSet = 255 }, // OEM_FIXED_FONT
			new WmfFont { Height = 12, Weight = 400, Face = "Courier New", PitchAndFamily = 0x31 }, // ANSI_FIXED_FONT
			new WmfFont { Height = 12, Weight = 400, Face = "MS Sans Serif" }, // ANSI_VAR_FONT
			this.DefaultFont, // SYSTEM_FONT
			this.DefaultFont, // DEVICE_DEFAULT_FONT
			null, // DEFAULT_PALETTE
			new WmfFont { Height = 16, Weight = 400, Face = "Fixedsys", PitchAndFamily = 0x31 }, // SYSTEM_FIXED_FONT
			new WmfFont { Height = -11, Weight = 400, Face = "MS Shell Dlg" }, // DEFAULT_GUI_FONT
			new WmfBrush(0, 0xFFFFFF, 0, null), // DC_BRUSH
			EmfPen.Default, // DC_PEN
		};
	}

	/// <summary>Gets the default font of a device context (a stand-in for SYSTEM_FONT).</summary>
	public WmfFont DefaultFont { get; }

	/// <summary>Returns a stock object, or <c>null</c> for an unknown index or the default palette.</summary>
	/// <param name="index">The index without the high bit.</param>
	/// <returns>The object.</returns>
	public WmfObject? Get(uint index) => index < this.objects.Length ? this.objects[index] : null;

	/// <summary>Returns whether an object is a stock object (disposed with this instance only).</summary>
	/// <param name="o">The object.</param>
	/// <returns><c>true</c> for a stock object.</returns>
	public bool IsStock(WmfObject o) => Array.IndexOf(this.objects, o) >= 0 || ReferenceEquals(o, WmfBrush.Default) || ReferenceEquals(o, PlaceholderFont);

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (WmfObject? o in this.objects)
		{
			o?.Dispose();
		}
	}
}
