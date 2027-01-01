// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Barcodes;

/// <summary>
/// A code that <see cref="BarcodeReader"/> found in an image.
/// </summary>
public sealed class BarcodeResult
{
	private readonly byte[] data;

	internal BarcodeResult(FoundCode code, PointF[] corners)
	{
		this.data = code.Data;
		this.Format = code.Format;
		this.Text = code.Text;
		this.ErrorCorrection = code.Level;
		this.CorrectedErrors = code.Corrected;
		this.Corners = Array.AsReadOnly(corners);
		float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
		foreach (PointF corner in corners)
		{
			left = Math.Min(left, corner.X);
			top = Math.Min(top, corner.Y);
			right = Math.Max(right, corner.X);
			bottom = Math.Max(bottom, corner.Y);
		}

		this.Bounds = RectangleF.FromLTRB(left, top, right, bottom);
	}

	/// <summary>Gets the format.</summary>
	public BarcodeFormat Format { get; }

	/// <summary>
	/// Gets the text, with the check digits that the code has. GS1 data have their application identifiers in parentheses, as
	/// <see cref="Barcode.Create(string, BarcodeFormat, BarcodeOptions?)"/> takes them.
	/// </summary>
	public string Text { get; }

	/// <summary>
	/// Gets the corners of the code in the image, without its quiet zone: the upper left, upper right, lower right and lower left
	/// one of the code itself, which tells how it is turned.
	/// </summary>
	public IReadOnlyList<PointF> Corners { get; }

	/// <summary>Gets the smallest rectangle around the corners.</summary>
	public RectangleF Bounds { get; }

	/// <summary>Gets the error correction of a QR Code, or <see langword="null"/> for the other formats.</summary>
	public BarcodeErrorCorrection? ErrorCorrection { get; }

	/// <summary>Gets the number of wrong codewords of a QR Code or Data Matrix that the error correction made right.</summary>
	public int CorrectedErrors { get; }

	/// <summary>Returns the bytes of the code, which may not be text. GS1 data have the separator 29 between elements.</summary>
	/// <returns>A copy of the bytes.</returns>
	public byte[] GetBytes() => (byte[])this.data.Clone();

	/// <inheritdoc/>
	public override string ToString() => $"{this.Format}: {this.Text}";
}
