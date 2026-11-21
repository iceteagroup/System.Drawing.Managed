// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>The playback device context state ([MS-WMF] 3.1.5), saved and restored by SAVEDC/RESTOREDC.</summary>
internal sealed class WmfDeviceContext
{
	/// <summary>MM_TEXT.</summary>
	public const int MapModeText = 1;

	/// <summary>MM_ISOTROPIC.</summary>
	public const int MapModeIsotropic = 7;

	/// <summary>MM_ANISOTROPIC.</summary>
	public const int MapModeAnisotropic = 8;

	/// <summary>TRANSPARENT background mode.</summary>
	public const int Transparent = 1;

	/// <summary>OPAQUE background mode.</summary>
	public const int Opaque = 2;

	/// <summary>Gets or sets the selected pen.</summary>
	public WmfPen Pen { get; set; } = WmfPen.Default;

	/// <summary>Gets or sets the selected brush.</summary>
	public WmfBrush Brush { get; set; } = WmfBrush.Default;

	/// <summary>Gets or sets the selected font.</summary>
	public WmfFont Font { get; set; } = WmfFont.CreateDefault();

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

	/// <summary>Gets or sets the extra space added to each character, in logical units.</summary>
	public int CharExtra { get; set; }

	/// <summary>Gets or sets the number of break characters of SETTEXTJUSTIFICATION.</summary>
	public int BreakCount { get; set; }

	/// <summary>Gets or sets the extra space distributed over the break characters, in logical units.</summary>
	public int BreakExtra { get; set; }

	/// <summary>Gets or sets the mapping mode. Playback starts in MM_ANISOTROPIC so the window maps onto the frame.</summary>
	public int MapMode { get; set; } = MapModeAnisotropic;

	/// <summary>Gets or sets the current position, in logical units.</summary>
	public Vector2 Position { get; set; }

	/// <summary>Gets or sets the window origin.</summary>
	public Vector2 WindowOrg { get; set; }

	/// <summary>Gets or sets the window extent.</summary>
	public Vector2 WindowExt { get; set; } = Vector2.One;

	/// <summary>Gets or sets the viewport origin, in frame units.</summary>
	public Vector2 ViewportOrg { get; set; }

	/// <summary>Gets or sets the viewport extent, in frame units.</summary>
	public Vector2 ViewportExt { get; set; } = Vector2.One;

	/// <summary>Gets or sets a value indicating whether the metafile set the window extent.</summary>
	public bool WindowExtSet { get; set; }

	/// <summary>
	/// Gets or sets the metafile's own clip region in device coordinates, or <c>null</c> when it has none. The effective
	/// clip is the intersection with the clip the caller set (and the destination).
	/// </summary>
	public Region? Clip { get; set; }

	/// <summary>Returns a copy for SAVEDC (the clip region is cloned).</summary>
	/// <returns>The copy.</returns>
	public WmfDeviceContext Clone()
	{
		WmfDeviceContext copy = (WmfDeviceContext)this.MemberwiseClone();
		copy.Clip = this.Clip?.Clone();
		return copy;
	}
}
