// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The transform of a VarDCT block.</summary>
internal enum JxlTransformType
{
	/// <summary>A cosine transform of the whole block.</summary>
	Dct,

	/// <summary>Differences to the averages of the quarters of the block.</summary>
	Identity,

	/// <summary>Cosine transforms of 2x2 samples in three levels.</summary>
	Dct2,

	/// <summary>Four cosine transforms of 4x4 samples.</summary>
	Dct4X4,

	/// <summary>Two cosine transforms of 4 rows and 8 columns.</summary>
	Dct4X8,

	/// <summary>Two cosine transforms of 8 rows and 4 columns.</summary>
	Dct8X4,

	/// <summary>A special transform for an edge in the upper left corner.</summary>
	Afv0,

	/// <summary>A special transform for an edge in the upper right corner.</summary>
	Afv1,

	/// <summary>A special transform for an edge in the lower left corner.</summary>
	Afv2,

	/// <summary>A special transform for an edge in the lower right corner.</summary>
	Afv3,
}

/// <summary>A kind of VarDCT block (ISO/IEC 18181-1, table C.16).</summary>
/// <param name="Transform">The transform.</param>
/// <param name="Rows">The number of 8x8 blocks from top to bottom.</param>
/// <param name="Columns">The number of 8x8 blocks from left to right.</param>
/// <param name="Order">The index of the order of the coefficients.</param>
/// <param name="QuantTable">The index of the quantization table.</param>
internal readonly record struct JxlBlockKind(JxlTransformType Transform, int Rows, int Columns, int Order, int QuantTable)
{
	/// <summary>The number of orders of coefficients.</summary>
	public const int OrderCount = 13;

	/// <summary>Gets all kinds of blocks.</summary>
	public static JxlBlockKind[] All { get; } =
	{
		new(JxlTransformType.Dct, 1, 1, 0, 0),
		new(JxlTransformType.Identity, 1, 1, 1, 1),
		new(JxlTransformType.Dct2, 1, 1, 1, 2),
		new(JxlTransformType.Dct4X4, 1, 1, 1, 3),
		new(JxlTransformType.Dct, 2, 2, 2, 4),
		new(JxlTransformType.Dct, 4, 4, 3, 5),
		new(JxlTransformType.Dct, 2, 1, 4, 6),
		new(JxlTransformType.Dct, 1, 2, 4, 6),
		new(JxlTransformType.Dct, 4, 1, 5, 7),
		new(JxlTransformType.Dct, 1, 4, 5, 7),
		new(JxlTransformType.Dct, 4, 2, 6, 8),
		new(JxlTransformType.Dct, 2, 4, 6, 8),
		new(JxlTransformType.Dct4X8, 1, 1, 1, 9),
		new(JxlTransformType.Dct8X4, 1, 1, 1, 9),
		new(JxlTransformType.Afv0, 1, 1, 1, 10),
		new(JxlTransformType.Afv1, 1, 1, 1, 10),
		new(JxlTransformType.Afv2, 1, 1, 1, 10),
		new(JxlTransformType.Afv3, 1, 1, 1, 10),
		new(JxlTransformType.Dct, 8, 8, 7, 11),
		new(JxlTransformType.Dct, 8, 4, 8, 12),
		new(JxlTransformType.Dct, 4, 8, 8, 12),
		new(JxlTransformType.Dct, 16, 16, 9, 13),
		new(JxlTransformType.Dct, 16, 8, 10, 14),
		new(JxlTransformType.Dct, 8, 16, 10, 14),
		new(JxlTransformType.Dct, 32, 32, 11, 15),
		new(JxlTransformType.Dct, 32, 16, 12, 16),
		new(JxlTransformType.Dct, 16, 32, 12, 16),
	};
}
