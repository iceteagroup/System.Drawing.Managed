// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>The loop restoration parameters of the units of a plane (AV1 specification, 5.11.57-58: LrType, LrWiener, LrSgrSet, LrSgrXqd).</summary>
internal sealed class Av1LrPlane
{
	/// <summary>Initializes a new instance of the <see cref="Av1LrPlane"/> class.</summary>
	/// <param name="unitSize">The unit size (LoopRestorationSize[plane]).</param>
	/// <param name="unitRows">The number of unit rows.</param>
	/// <param name="unitCols">The number of unit columns.</param>
	public Av1LrPlane(int unitSize, int unitRows, int unitCols)
	{
		this.UnitSize = unitSize;
		this.UnitRows = unitRows;
		this.UnitCols = unitCols;
		int n = unitRows * unitCols;
		this.Type = new byte[n];
		this.Wiener = new short[n * 6];
		this.SgrSet = new byte[n];
		this.SgrXqd = new short[n * 2];
	}

	public int UnitSize { get; }

	public int UnitRows { get; }

	public int UnitCols { get; }

	/// <summary>Gets LrType[plane][row][col] at row * UnitCols + col (RESTORE_NONE, RESTORE_WIENER, RESTORE_SGRPROJ).</summary>
	public byte[] Type { get; }

	/// <summary>Gets LrWiener[plane][row][col][pass][i] at ((row * UnitCols + col) * 2 + pass) * 3 + i.</summary>
	public short[] Wiener { get; }

	/// <summary>Gets LrSgrSet[plane][row][col] at row * UnitCols + col.</summary>
	public byte[] SgrSet { get; }

	/// <summary>Gets LrSgrXqd[plane][row][col][i] at (row * UnitCols + col) * 2 + i.</summary>
	public short[] SgrXqd { get; }
}
