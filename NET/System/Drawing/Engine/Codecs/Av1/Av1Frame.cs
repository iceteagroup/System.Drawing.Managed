// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// An intra frame being decoded: the sample planes (CurrFrame) and the mode info the reconstruction and the post
/// filters read, with the names of the AV1 specification.
/// </summary>
/// <remarks>
/// Mode info is stored per 4x4 luma unit ("mi"), row-major: index <c>row * MiCols + col</c>. The planes cover the frame
/// rounded up to 8 luma samples (MiCols * 4 by MiRows * 4 luma samples) plus <see cref="Padding"/> luma samples to the
/// right and below (chroma planes that size shifted by the subsampling, rounded up): prediction and reconstruction
/// write whole transform blocks, which may lie partly outside the visible frame. Every block of an intra frame is intra coded: IsInters is false and RefFrames[0] is INTRA_FRAME.
/// </remarks>
internal sealed class Av1Frame
{
	/// <summary>The padding of the planes beyond MiCols * 4 and MiRows * 4, in luma samples.</summary>
	public const int Padding = 64;

	/// <summary>Initializes a new instance of the <see cref="Av1Frame"/> class.</summary>
	/// <param name="sequence">The sequence header.</param>
	/// <param name="header">The frame header.</param>
	public Av1Frame(Av1SequenceHeader sequence, Av1FrameHeader header)
	{
		this.Sequence = sequence;
		this.Header = header;
		this.BitDepth = sequence.BitDepth;
		this.SubX = sequence.SubsamplingX;
		this.SubY = sequence.SubsamplingY;
		this.NumPlanes = sequence.NumPlanes;
		this.MiRows = header.MiRows;
		this.MiCols = header.MiCols;
		this.CurrFrame = new Av1Plane[this.NumPlanes];

		// Transform blocks that start inside the frame may extend 64 samples past MiCols * 4 (and CfL reads the luma
		// there): the planes are padded by 64 luma samples to the right and below, as the specification's CurrFrame.
		int lumaW = (this.MiCols * 4) + Padding, lumaH = (this.MiRows * 4) + Padding;
		for (int plane = 0; plane < this.NumPlanes; plane++)
		{
			int sx = plane > 0 ? this.SubX : 0, sy = plane > 0 ? this.SubY : 0;
			this.CurrFrame[plane] = new Av1Plane((lumaW + sx) >> sx, (lumaH + sy) >> sy);
		}

		int mis = this.MiRows * this.MiCols;
		this.MiSizes = new byte[mis];
		this.YModes = new byte[mis];
		this.UVModes = new byte[mis];
		this.SegmentIds = new byte[mis];
		this.Skips = new bool[mis];
		this.PaletteSizes = new byte[mis * 2];
		this.PaletteColors = new ushort[mis * 2 * 8];
		this.LoopfilterTxSizes = new byte[][] { new byte[mis], new byte[mis], new byte[mis] };
		this.DeltaLFs = new sbyte[mis * 4];
		this.CdefRows = (this.MiRows + 15) >> 4;
		this.CdefCols = (this.MiCols + 15) >> 4;
		this.CdefIdx = new sbyte[this.CdefRows * this.CdefCols];
		this.CdefIdx.AsSpan().Fill(-1);
		this.Lr = new Av1LrPlane?[3];
	}

	public Av1SequenceHeader Sequence { get; }

	public Av1FrameHeader Header { get; }

	/// <summary>Gets BitDepth.</summary>
	public int BitDepth { get; }

	/// <summary>Gets subsampling_x.</summary>
	public int SubX { get; }

	/// <summary>Gets subsampling_y.</summary>
	public int SubY { get; }

	public int NumPlanes { get; }

	public int MiRows { get; }

	public int MiCols { get; }

	/// <summary>Gets CurrFrame[plane].</summary>
	public Av1Plane[] CurrFrame { get; }

	/// <summary>Gets MiSizes[row][col].</summary>
	public byte[] MiSizes { get; }

	/// <summary>Gets YModes[row][col].</summary>
	public byte[] YModes { get; }

	/// <summary>Gets UVModes[row][col] (meaningful where the block has chroma).</summary>
	public byte[] UVModes { get; }

	/// <summary>Gets SegmentIds[row][col].</summary>
	public byte[] SegmentIds { get; }

	/// <summary>Gets Skips[row][col] (the skip flag: the block has no residual).</summary>
	public bool[] Skips { get; }

	/// <summary>Gets PaletteSizes[plane type][row][col] at (row * MiCols + col) * 2 + planeType (0: Y, 1: UV).</summary>
	public byte[] PaletteSizes { get; }

	/// <summary>Gets PaletteColors[plane type][row][col][i] at ((row * MiCols + col) * 2 + planeType) * 8 + i.</summary>
	public ushort[] PaletteColors { get; }

	/// <summary>Gets LoopfilterTxSizes[plane][row][col] (the transform size of each mi, per plane, as the loop filter sees it).</summary>
	public byte[][] LoopfilterTxSizes { get; }

	/// <summary>Gets DeltaLFs[row][col][i] at (row * MiCols + col) * 4 + i.</summary>
	public sbyte[] DeltaLFs { get; }

	/// <summary>Gets the number of rows of 64x64 CDEF blocks.</summary>
	public int CdefRows { get; }

	/// <summary>Gets the number of columns of 64x64 CDEF blocks.</summary>
	public int CdefCols { get; }

	/// <summary>Gets cdef_idx[row][col] of each 64x64 block at (row >> 4) * CdefCols + (col >> 4); -1 where none was read.</summary>
	public sbyte[] CdefIdx { get; }

	/// <summary>Gets the loop restoration units of each plane, or null for a plane without loop restoration.</summary>
	public Av1LrPlane?[] Lr { get; }

	/// <summary>Returns the index of a mi in the mode info arrays.</summary>
	/// <param name="row">The mi row.</param>
	/// <param name="col">The mi column.</param>
	/// <returns>The index.</returns>
	public int Mi(int row, int col) => (row * this.MiCols) + col;
}
