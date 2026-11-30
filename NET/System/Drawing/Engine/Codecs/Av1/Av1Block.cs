// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>The block being decoded: the syntax elements and state prediction and reconstruction read (specification names).</summary>
internal sealed class Av1Block
{
	/// <summary>The width of the color maps.</summary>
	public const int ColorMapStride = 64;

	public int MiRow { get; set; }

	public int MiCol { get; set; }

	public int MiSize { get; set; }

	public bool HasChroma { get; set; }

	public bool AvailU { get; set; }

	public bool AvailL { get; set; }

	public bool AvailUChroma { get; set; }

	public bool AvailLChroma { get; set; }

	public int SegmentId { get; set; }

	public bool Skip { get; set; }

	public bool Lossless { get; set; }

	public int YMode { get; set; }

	public int UVMode { get; set; }

	public int AngleDeltaY { get; set; }

	public int AngleDeltaUV { get; set; }

	public bool UseFilterIntra { get; set; }

	public int FilterIntraMode { get; set; }

	public int CflAlphaU { get; set; }

	public int CflAlphaV { get; set; }

	/// <summary>Gets or sets MaxLumaW: the right edge (in luma samples) of the luma transform blocks decoded in the block, for CfL.</summary>
	public int MaxLumaW { get; set; }

	/// <summary>Gets or sets MaxLumaH: the bottom edge (in luma samples) of the luma transform blocks decoded in the block, for CfL.</summary>
	public int MaxLumaH { get; set; }

	public int PaletteSizeY { get; set; }

	public int PaletteSizeUV { get; set; }

	/// <summary>Gets palette_colors_y.</summary>
	public ushort[] PaletteColorsY { get; } = new ushort[8];

	/// <summary>Gets palette_colors_u.</summary>
	public ushort[] PaletteColorsU { get; } = new ushort[8];

	/// <summary>Gets palette_colors_v.</summary>
	public ushort[] PaletteColorsV { get; } = new ushort[8];

	/// <summary>Gets ColorMapY[i][j] at i * ColorMapStride + j.</summary>
	public byte[] ColorMapY { get; } = new byte[ColorMapStride * ColorMapStride];

	/// <summary>Gets ColorMapUV[i][j] at i * ColorMapStride + j.</summary>
	public byte[] ColorMapUV { get; } = new byte[ColorMapStride * ColorMapStride];
}
