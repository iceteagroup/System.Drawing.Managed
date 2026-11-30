// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The adaptive CDFs of a tile of an intra frame (the specification's Tile* arrays): copies of the default CDFs
/// (init_non_coeff_cdfs) and of the coefficient CDFs of the frame's quantizer (init_coeff_cdfs), flattened like
/// <see cref="Av1Tables"/>. A CDF of N symbols takes N + 1 values; the strides below give the offset of each context.
/// </summary>
internal sealed class Av1Cdfs
{
	/// <summary>Initializes a new instance of the <see cref="Av1Cdfs"/> class.</summary>
	/// <param name="baseQIdx">base_q_idx, which selects the coefficient CDFs.</param>
	public Av1Cdfs(int baseQIdx)
	{
		this.IntraFrameYMode = Copy(Av1Tables.DefaultIntraFrameYModeCdf);
		this.UVModeCflNotAllowed = Copy(Av1Tables.DefaultUvModeCflNotAllowedCdf);
		this.UVModeCflAllowed = Copy(Av1Tables.DefaultUvModeCflAllowedCdf);
		this.AngleDelta = Copy(Av1Tables.DefaultAngleDeltaCdf);
		this.Intrabc = Copy(Av1Tables.DefaultIntrabcCdf);
		this.PartitionW8 = Copy(Av1Tables.DefaultPartitionW8Cdf);
		this.PartitionW16 = Copy(Av1Tables.DefaultPartitionW16Cdf);
		this.PartitionW32 = Copy(Av1Tables.DefaultPartitionW32Cdf);
		this.PartitionW64 = Copy(Av1Tables.DefaultPartitionW64Cdf);
		this.PartitionW128 = Copy(Av1Tables.DefaultPartitionW128Cdf);
		this.SegmentId = Copy(Av1Tables.DefaultSegmentIdCdf);
		this.Tx8x8 = Copy(Av1Tables.DefaultTx8x8Cdf);
		this.Tx16x16 = Copy(Av1Tables.DefaultTx16x16Cdf);
		this.Tx32x32 = Copy(Av1Tables.DefaultTx32x32Cdf);
		this.Tx64x64 = Copy(Av1Tables.DefaultTx64x64Cdf);
		this.FilterIntraMode = Copy(Av1Tables.DefaultFilterIntraModeCdf);
		this.FilterIntra = Copy(Av1Tables.DefaultFilterIntraCdf);
		this.Skip = Copy(Av1Tables.DefaultSkipCdf);
		this.PaletteYMode = Copy(Av1Tables.DefaultPaletteYModeCdf);
		this.PaletteUVMode = Copy(Av1Tables.DefaultPaletteUvModeCdf);
		this.PaletteYSize = Copy(Av1Tables.DefaultPaletteYSizeCdf);
		this.PaletteUVSize = Copy(Av1Tables.DefaultPaletteUvSizeCdf);
		this.PaletteYColor = new[]
		{
			Copy(Av1Tables.DefaultPaletteSize2YColorCdf), Copy(Av1Tables.DefaultPaletteSize3YColorCdf), Copy(Av1Tables.DefaultPaletteSize4YColorCdf),
			Copy(Av1Tables.DefaultPaletteSize5YColorCdf), Copy(Av1Tables.DefaultPaletteSize6YColorCdf), Copy(Av1Tables.DefaultPaletteSize7YColorCdf),
			Copy(Av1Tables.DefaultPaletteSize8YColorCdf),
		};
		this.PaletteUVColor = new[]
		{
			Copy(Av1Tables.DefaultPaletteSize2UvColorCdf), Copy(Av1Tables.DefaultPaletteSize3UvColorCdf), Copy(Av1Tables.DefaultPaletteSize4UvColorCdf),
			Copy(Av1Tables.DefaultPaletteSize5UvColorCdf), Copy(Av1Tables.DefaultPaletteSize6UvColorCdf), Copy(Av1Tables.DefaultPaletteSize7UvColorCdf),
			Copy(Av1Tables.DefaultPaletteSize8UvColorCdf),
		};
		this.DeltaQ = Copy(Av1Tables.DefaultDeltaQCdf);
		this.DeltaLF = Copy(Av1Tables.DefaultDeltaLfCdf);
		this.DeltaLFMulti = new[] { Copy(Av1Tables.DefaultDeltaLfCdf), Copy(Av1Tables.DefaultDeltaLfCdf), Copy(Av1Tables.DefaultDeltaLfCdf), Copy(Av1Tables.DefaultDeltaLfCdf) };
		this.IntraTxTypeSet1 = Copy(Av1Tables.DefaultIntraTxTypeSet1Cdf);
		this.IntraTxTypeSet2 = Copy(Av1Tables.DefaultIntraTxTypeSet2Cdf);
		this.CflSign = Copy(Av1Tables.DefaultCflSignCdf);
		this.CflAlpha = Copy(Av1Tables.DefaultCflAlphaCdf);
		this.UseWiener = Copy(Av1Tables.DefaultUseWienerCdf);
		this.UseSgrproj = Copy(Av1Tables.DefaultUseSgrprojCdf);
		this.RestorationType = Copy(Av1Tables.DefaultRestorationTypeCdf);

		int idx = baseQIdx <= 20 ? 0 : baseQIdx <= 60 ? 1 : baseQIdx <= 120 ? 2 : 3;
		this.TxbSkip = Slice(Av1Tables.DefaultTxbSkipCdf, idx);
		this.EobPt16 = Slice(Av1Tables.DefaultEobPt16Cdf, idx);
		this.EobPt32 = Slice(Av1Tables.DefaultEobPt32Cdf, idx);
		this.EobPt64 = Slice(Av1Tables.DefaultEobPt64Cdf, idx);
		this.EobPt128 = Slice(Av1Tables.DefaultEobPt128Cdf, idx);
		this.EobPt256 = Slice(Av1Tables.DefaultEobPt256Cdf, idx);
		this.EobPt512 = Slice(Av1Tables.DefaultEobPt512Cdf, idx);
		this.EobPt1024 = Slice(Av1Tables.DefaultEobPt1024Cdf, idx);
		this.EobExtra = Slice(Av1Tables.DefaultEobExtraCdf, idx);
		this.DcSign = Slice(Av1Tables.DefaultDcSignCdf, idx);
		this.CoeffBaseEob = Slice(Av1Tables.DefaultCoeffBaseEobCdf, idx);
		this.CoeffBase = Slice(Av1Tables.DefaultCoeffBaseCdf, idx);
		this.CoeffBr = Slice(Av1Tables.DefaultCoeffBrCdf, idx);
	}

	/// <summary>Gets IntraFrameYModeCdf[5][5][13 + 1].</summary>
	public ushort[] IntraFrameYMode { get; }

	/// <summary>Gets UVModeCflNotAllowedCdf[13][13 + 1].</summary>
	public ushort[] UVModeCflNotAllowed { get; }

	/// <summary>Gets UVModeCflAllowedCdf[13][14 + 1].</summary>
	public ushort[] UVModeCflAllowed { get; }

	/// <summary>Gets AngleDeltaCdf[8][7 + 1].</summary>
	public ushort[] AngleDelta { get; }

	/// <summary>Gets IntrabcCdf[2 + 1].</summary>
	public ushort[] Intrabc { get; }

	/// <summary>Gets PartitionW8Cdf[4][4 + 1].</summary>
	public ushort[] PartitionW8 { get; }

	/// <summary>Gets PartitionW16Cdf[4][10 + 1].</summary>
	public ushort[] PartitionW16 { get; }

	/// <summary>Gets PartitionW32Cdf[4][10 + 1].</summary>
	public ushort[] PartitionW32 { get; }

	/// <summary>Gets PartitionW64Cdf[4][10 + 1].</summary>
	public ushort[] PartitionW64 { get; }

	/// <summary>Gets PartitionW128Cdf[4][8 + 1].</summary>
	public ushort[] PartitionW128 { get; }

	/// <summary>Gets SegmentIdCdf[3][8 + 1].</summary>
	public ushort[] SegmentId { get; }

	/// <summary>Gets Tx8x8Cdf[3][2 + 1].</summary>
	public ushort[] Tx8x8 { get; }

	/// <summary>Gets Tx16x16Cdf[3][3 + 1].</summary>
	public ushort[] Tx16x16 { get; }

	/// <summary>Gets Tx32x32Cdf[3][3 + 1].</summary>
	public ushort[] Tx32x32 { get; }

	/// <summary>Gets Tx64x64Cdf[3][3 + 1].</summary>
	public ushort[] Tx64x64 { get; }

	/// <summary>Gets FilterIntraModeCdf[5 + 1].</summary>
	public ushort[] FilterIntraMode { get; }

	/// <summary>Gets FilterIntraCdf[22][2 + 1].</summary>
	public ushort[] FilterIntra { get; }

	/// <summary>Gets SkipCdf[3][2 + 1].</summary>
	public ushort[] Skip { get; }

	/// <summary>Gets PaletteYModeCdf[7][3][2 + 1].</summary>
	public ushort[] PaletteYMode { get; }

	/// <summary>Gets PaletteUVModeCdf[2][2 + 1].</summary>
	public ushort[] PaletteUVMode { get; }

	/// <summary>Gets PaletteYSizeCdf[7][7 + 1].</summary>
	public ushort[] PaletteYSize { get; }

	/// <summary>Gets PaletteUVSizeCdf[7][7 + 1].</summary>
	public ushort[] PaletteUVSize { get; }

	/// <summary>Gets PaletteSize{n}YColorCdf[5][n + 1] at [n - 2].</summary>
	public ushort[][] PaletteYColor { get; }

	/// <summary>Gets PaletteSize{n}UVColorCdf[5][n + 1] at [n - 2].</summary>
	public ushort[][] PaletteUVColor { get; }

	/// <summary>Gets DeltaQCdf[4 + 1].</summary>
	public ushort[] DeltaQ { get; }

	/// <summary>Gets DeltaLFCdf[4 + 1].</summary>
	public ushort[] DeltaLF { get; }

	/// <summary>Gets DeltaLFMultiCdf[i][4 + 1].</summary>
	public ushort[][] DeltaLFMulti { get; }

	/// <summary>Gets IntraTxTypeSet1Cdf[2][13][7 + 1].</summary>
	public ushort[] IntraTxTypeSet1 { get; }

	/// <summary>Gets IntraTxTypeSet2Cdf[3][13][5 + 1].</summary>
	public ushort[] IntraTxTypeSet2 { get; }

	/// <summary>Gets CflSignCdf[8 + 1].</summary>
	public ushort[] CflSign { get; }

	/// <summary>Gets CflAlphaCdf[6][16 + 1].</summary>
	public ushort[] CflAlpha { get; }

	/// <summary>Gets UseWienerCdf[2 + 1].</summary>
	public ushort[] UseWiener { get; }

	/// <summary>Gets UseSgrprojCdf[2 + 1].</summary>
	public ushort[] UseSgrproj { get; }

	/// <summary>Gets RestorationTypeCdf[3 + 1].</summary>
	public ushort[] RestorationType { get; }

	/// <summary>Gets TxbSkipCdf[5][13][2 + 1].</summary>
	public ushort[] TxbSkip { get; }

	/// <summary>Gets EobPt16Cdf[2][2][5 + 1].</summary>
	public ushort[] EobPt16 { get; }

	/// <summary>Gets EobPt32Cdf[2][2][6 + 1].</summary>
	public ushort[] EobPt32 { get; }

	/// <summary>Gets EobPt64Cdf[2][2][7 + 1].</summary>
	public ushort[] EobPt64 { get; }

	/// <summary>Gets EobPt128Cdf[2][2][8 + 1].</summary>
	public ushort[] EobPt128 { get; }

	/// <summary>Gets EobPt256Cdf[2][2][9 + 1].</summary>
	public ushort[] EobPt256 { get; }

	/// <summary>Gets EobPt512Cdf[2][10 + 1].</summary>
	public ushort[] EobPt512 { get; }

	/// <summary>Gets EobPt1024Cdf[2][11 + 1].</summary>
	public ushort[] EobPt1024 { get; }

	/// <summary>Gets EobExtraCdf[5][2][9][2 + 1].</summary>
	public ushort[] EobExtra { get; }

	/// <summary>Gets DcSignCdf[2][3][2 + 1].</summary>
	public ushort[] DcSign { get; }

	/// <summary>Gets CoeffBaseEobCdf[5][2][4][3 + 1].</summary>
	public ushort[] CoeffBaseEob { get; }

	/// <summary>Gets CoeffBaseCdf[5][2][42][4 + 1].</summary>
	public ushort[] CoeffBase { get; }

	/// <summary>Gets CoeffBrCdf[5][2][21][4 + 1].</summary>
	public ushort[] CoeffBr { get; }

	private static ushort[] Copy(ushort[] source) => (ushort[])source.Clone();

	/// <summary>Copies the part of a coefficient CDF table for one of the 4 quantizer contexts (its first dimension).</summary>
	private static ushort[] Slice(ushort[] source, int idx)
	{
		int size = source.Length / 4;
		var result = new ushort[size];
		Array.Copy(source, idx * size, result, 0, size);
		return result;
	}
}
