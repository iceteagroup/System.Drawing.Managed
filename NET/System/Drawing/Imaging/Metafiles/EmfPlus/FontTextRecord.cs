// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>
/// The data of the EMF+ comment before a text whose font has a weight, letter spacing or line height: the EMF+ font
/// object has no place for them, and other players, which skip comments, draw the text without them.
/// </summary>
/// <param name="Weight">The weight, or 0 when it is not set.</param>
/// <param name="LetterSpacing">The letter spacing per em, 0 for none.</param>
/// <param name="LineHeight">The line height as a multiple of the font size, or 0 when it is not set.</param>
internal readonly record struct FontTextRecord(int Weight, float LetterSpacing, float LineHeight)
{
	private const int Signature = 8;
	private const int Size = Signature + 1 + (3 * sizeof(int));

	private static ReadOnlySpan<byte> SignatureBytes => "SDM:font"u8;

	/// <summary>Returns the settings of a font.</summary>
	/// <param name="font">The font.</param>
	/// <returns>The settings, the default value when the font has none.</returns>
	public static FontTextRecord Of(Font font) => new(
		font.ShouldSerializeWeight() ? font.Weight : 0,
		font.LetterSpacing / font.Size,
		font.ShouldSerializeLineHeight() ? font.LineHeight : 0F);

	/// <summary>Reads the settings, if the comment holds them.</summary>
	/// <param name="data">The data of the comment.</param>
	/// <param name="record">The settings.</param>
	/// <returns><see langword="true"/> when the comment holds them.</returns>
	public static bool TryRead(ReadOnlySpan<byte> data, out FontTextRecord record)
	{
		record = default;
		if (data.Length < Size || !data[..Signature].SequenceEqual(SignatureBytes) || data[Signature] != 1)
		{
			return false;
		}

		ReadOnlySpan<byte> rest = data[(Signature + 1)..];
		int weight = BinaryPrimitives.ReadInt32LittleEndian(rest);
		float spacing = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(rest[4..]));
		float lineHeight = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(rest[8..]));
		record = new FontTextRecord(
			weight is >= 1 and <= 1000 ? weight : 0,
			spacing is >= -1000F and <= 1000F ? spacing : 0F,
			lineHeight is > 0F and <= 1000F ? lineHeight : 0F);
		return true;
	}

	/// <summary>Writes the settings.</summary>
	/// <returns>The data of the comment.</returns>
	public byte[] Write()
	{
		byte[] data = new byte[Size];
		SignatureBytes.CopyTo(data);
		data[Signature] = 1;
		Span<byte> rest = data.AsSpan(Signature + 1);
		BinaryPrimitives.WriteInt32LittleEndian(rest, this.Weight);
		BinaryPrimitives.WriteInt32LittleEndian(rest[4..], MathCompat.SingleToInt32Bits(this.LetterSpacing));
		BinaryPrimitives.WriteInt32LittleEndian(rest[8..], MathCompat.SingleToInt32Bits(this.LineHeight));
		return data;
	}

	/// <summary>Returns a font with these settings.</summary>
	/// <param name="family">The family.</param>
	/// <param name="emSize">The em size in pixels.</param>
	/// <param name="style">The style.</param>
	/// <returns>The font.</returns>
	public Font CreateFont(FontFamily family, float emSize, FontStyle style)
		=> Font.Create(family, emSize, style, GraphicsUnit.Pixel, this.Weight, this.LetterSpacing * emSize, this.LineHeight);
}
