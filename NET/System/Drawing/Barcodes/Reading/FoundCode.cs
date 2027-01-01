// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// A code that was found in a picture, or at a smaller size of it.
/// </summary>
internal sealed class FoundCode
{
	/// <summary>Initializes a new instance of the <see cref="FoundCode"/> class.</summary>
	/// <param name="format">The format.</param>
	/// <param name="text">The text.</param>
	/// <param name="data">The bytes.</param>
	/// <param name="corners">The upper left, upper right, lower right and lower left corner of the code.</param>
	public FoundCode(BarcodeFormat format, string text, byte[] data, Vector2[] corners)
	{
		this.Format = format;
		this.Text = text;
		this.Data = data;
		this.Corners = corners;
	}

	/// <summary>Gets the format.</summary>
	public BarcodeFormat Format { get; }

	/// <summary>Gets the text.</summary>
	public string Text { get; }

	/// <summary>Gets the bytes.</summary>
	public byte[] Data { get; }

	/// <summary>Gets the corners.</summary>
	public Vector2[] Corners { get; }

	/// <summary>Gets the error correction of a QR Code.</summary>
	public BarcodeErrorCorrection? Level { get; init; }

	/// <summary>Gets the number of codewords that were corrected.</summary>
	public int Corrected { get; init; }

	/// <summary>Gets the middle of the code.</summary>
	public Vector2 Center => (this.Corners[0] + this.Corners[1] + this.Corners[2] + this.Corners[3]) / 4;

	/// <summary>Returns a value indicating whether a point is in the code.</summary>
	/// <param name="point">The point.</param>
	/// <returns>Whether it is on the same side of all four edges.</returns>
	public bool Contains(Vector2 point)
	{
		bool left = false, right = false;
		for (int i = 0; i < 4; i++)
		{
			Vector2 edge = this.Corners[(i + 1) % 4] - this.Corners[i], to = point - this.Corners[i];
			float side = (edge.X * to.Y) - (edge.Y * to.X);
			left |= side < 0;
			right |= side > 0;
		}

		return !(left && right);
	}
}
