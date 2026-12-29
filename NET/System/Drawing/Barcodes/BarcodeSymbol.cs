// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// The modules of a code, as an encoder makes them.
/// </summary>
internal sealed class BarcodeSymbol
{
	/// <summary>Initializes a new instance of the <see cref="BarcodeSymbol"/> class.</summary>
	/// <param name="columns">The number of columns.</param>
	/// <param name="rows">The number of rows: 1 for a linear code.</param>
	/// <param name="dark">The modules, row by row.</param>
	public BarcodeSymbol(int columns, int rows, bool[] dark)
	{
		this.Columns = columns;
		this.Rows = rows;
		this.Dark = dark;
	}

	/// <summary>Gets the number of columns.</summary>
	public int Columns { get; }

	/// <summary>Gets the number of rows.</summary>
	public int Rows { get; }

	/// <summary>Gets the modules, row by row.</summary>
	public bool[] Dark { get; }

	/// <summary>Gets the error correction of a QR Code.</summary>
	public BarcodeErrorCorrection? Level { get; init; }

	/// <summary>Gets the codeword that each module of a QR Code belongs to, or -1.</summary>
	public int[]? CodewordOfModule { get; init; }

	/// <summary>Gets the block that each codeword of a QR Code belongs to.</summary>
	public int[]? BlockOfCodeword { get; init; }

	/// <summary>Gets the number of error correction codewords of each block of a QR Code. Half as many errors can be corrected.</summary>
	public int CorrectionOfBlock { get; init; }
}
