// Copyright (c) Ice Tea Group LLC.

using static System.Drawing.Engine.Codecs.Av1.Av1Const;

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>The coefficient scan orders of the transform sizes (AV1 specification, get_default_scan, get_mrow_scan, get_mcol_scan).</summary>
internal static class Av1Scans
{
	private static readonly short[] Default4x4 = Widen(Av1Tables.DefaultScan4x4);
	private static readonly short[] Default4x8 = Widen(Av1Tables.DefaultScan4x8);
	private static readonly short[] Default8x4 = Widen(Av1Tables.DefaultScan8x4);
	private static readonly short[] Default8x8 = Widen(Av1Tables.DefaultScan8x8);
	private static readonly short[] Default8x16 = Widen(Av1Tables.DefaultScan8x16);
	private static readonly short[] Default16x8 = Widen(Av1Tables.DefaultScan16x8);
	private static readonly short[] Default16x16 = Widen(Av1Tables.DefaultScan16x16);
	private static readonly short[] Default16x32 = Widen(Av1Tables.DefaultScan16x32);
	private static readonly short[] Default32x16 = Widen(Av1Tables.DefaultScan32x16);
	private static readonly short[] Default4x16 = Widen(Av1Tables.DefaultScan4x16);
	private static readonly short[] Default16x4 = Widen(Av1Tables.DefaultScan16x4);
	private static readonly short[] Default8x32 = Widen(Av1Tables.DefaultScan8x32);
	private static readonly short[] Default32x8 = Widen(Av1Tables.DefaultScan32x8);
	private static readonly short[] Default32x32 = Widen(Av1Tables.DefaultScan32x32);
	private static readonly short[] Mrow4x4 = Widen(Av1Tables.MrowScan4x4);
	private static readonly short[] Mrow4x8 = Widen(Av1Tables.MrowScan4x8);
	private static readonly short[] Mrow8x4 = Widen(Av1Tables.MrowScan8x4);
	private static readonly short[] Mrow8x8 = Widen(Av1Tables.MrowScan8x8);
	private static readonly short[] Mrow8x16 = Widen(Av1Tables.MrowScan8x16);
	private static readonly short[] Mrow16x8 = Widen(Av1Tables.MrowScan16x8);
	private static readonly short[] Mrow16x16 = Widen(Av1Tables.MrowScan16x16);
	private static readonly short[] Mrow4x16 = Widen(Av1Tables.MrowScan4x16);
	private static readonly short[] Mrow16x4 = Widen(Av1Tables.MrowScan16x4);
	private static readonly short[] Mcol4x4 = Widen(Av1Tables.McolScan4x4);
	private static readonly short[] Mcol4x8 = Widen(Av1Tables.McolScan4x8);
	private static readonly short[] Mcol8x4 = Widen(Av1Tables.McolScan8x4);
	private static readonly short[] Mcol8x8 = Widen(Av1Tables.McolScan8x8);
	private static readonly short[] Mcol8x16 = Widen(Av1Tables.McolScan8x16);
	private static readonly short[] Mcol16x8 = Widen(Av1Tables.McolScan16x8);
	private static readonly short[] Mcol16x16 = Widen(Av1Tables.McolScan16x16);
	private static readonly short[] Mcol4x16 = Widen(Av1Tables.McolScan4x16);
	private static readonly short[] Mcol16x4 = Widen(Av1Tables.McolScan16x4);

	/// <summary>Returns get_default_scan( txSz ).</summary>
	public static short[] Default(int txSz) => txSz switch
	{
		TX_4X4 => Default4x4,
		TX_4X8 => Default4x8,
		TX_8X4 => Default8x4,
		TX_8X8 => Default8x8,
		TX_8X16 => Default8x16,
		TX_16X8 => Default16x8,
		TX_16X16 => Default16x16,
		TX_16X32 => Default16x32,
		TX_32X16 => Default32x16,
		TX_4X16 => Default4x16,
		TX_16X4 => Default16x4,
		TX_8X32 => Default8x32,
		TX_32X8 => Default32x8,
		_ => Default32x32,
	};

	/// <summary>Returns get_mrow_scan( txSz ).</summary>
	public static short[] Mrow(int txSz) => txSz switch
	{
		TX_4X4 => Mrow4x4,
		TX_4X8 => Mrow4x8,
		TX_8X4 => Mrow8x4,
		TX_8X8 => Mrow8x8,
		TX_8X16 => Mrow8x16,
		TX_16X8 => Mrow16x8,
		TX_16X16 => Mrow16x16,
		TX_4X16 => Mrow4x16,
		_ => Mrow16x4,
	};

	/// <summary>Returns get_mcol_scan( txSz ).</summary>
	public static short[] Mcol(int txSz) => txSz switch
	{
		TX_4X4 => Mcol4x4,
		TX_4X8 => Mcol4x8,
		TX_8X4 => Mcol8x4,
		TX_8X8 => Mcol8x8,
		TX_8X16 => Mcol8x16,
		TX_16X8 => Mcol16x8,
		TX_16X16 => Mcol16x16,
		TX_4X16 => Mcol4x16,
		_ => Mcol16x4,
	};

	private static short[] Widen(byte[] scan) => Array.ConvertAll(scan, v => (short)v);

	private static short[] Widen(ushort[] scan) => Array.ConvertAll(scan, v => (short)v);
}
