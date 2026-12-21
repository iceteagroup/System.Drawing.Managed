// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Text;
using System.Text;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>
/// The data of the EMF+ comment before a text drawn with <see cref="TextLayoutMode.Css"/>: EMF+ has no record for the
/// CSS layout, and other players, which skip comments, draw the text with their own.
/// </summary>
internal static class CssTextRecord
{
	private const int EnumCount = 9;
	private const int FixedSize = Signature + 2 + EnumCount + 1 + (3 * sizeof(float));
	private const int Signature = 8;
	private const int MaxSettings = 4096;

	private static ReadOnlySpan<byte> SignatureBytes => "SDM:text"u8;

	/// <summary>Writes the options.</summary>
	/// <param name="options">The options, or null for the defaults of a graphics. The palette of color fonts is not kept.</param>
	/// <param name="unitsPerPixel">The world units per CSS pixel: a font of a metafile is in world units, which are its CSS pixels.</param>
	/// <returns>The data of the comment.</returns>
	public static byte[] Write(CssTextOptions? options, float unitsPerPixel)
	{
		string features = Limit(options?.FontFeatureSettings), variations = Limit(options?.FontVariationSettings);
		byte[] data = new byte[FixedSize + (options is null ? 0 : 4 + ((features.Length + variations.Length) * 2))];
		SignatureBytes.CopyTo(data);
		data[Signature] = 1;
		if (options is null)
		{
			return data;
		}

		data[Signature + 1] = 1;
		Span<byte> rest = data.AsSpan(Signature + 2);
		ReadOnlySpan<int> values =
		[
			(int)options.WhiteSpace,
			(int)options.OverflowWrap,
			(int)options.WordBreak,
			options.Hyphens is { } hyphens ? (int)hyphens + 1 : 0,
			(int)options.TextAlign,
			(int)options.TextJustify,
			(int)options.TextDecorationSkipInk,
			(int)options.Platform,
			(int)options.Browser,
		];
		for (int i = 0; i < EnumCount; i++)
		{
			rest[i] = (byte)values[i];
		}

		rest = rest[EnumCount..];
		rest[0] = (byte)(options.LineHeight.IsNormal ? 0 : options.LineHeight.IsNumber ? 1 : 2);
		WriteSingle(rest[1..], options.LineHeight.Value * (options.LineHeight.IsPixels ? unitsPerPixel : 1F));
		WriteSingle(rest[5..], options.LetterSpacing * unitsPerPixel);
		WriteSingle(rest[9..], options.WordSpacing * unitsPerPixel);
		rest = rest[13..];
		foreach (string text in (string[])[features, variations])
		{
			BinaryPrimitives.WriteUInt16LittleEndian(rest, (ushort)text.Length);
			byte[] bytes = Encoding.Unicode.GetBytes(text);
			bytes.CopyTo(rest[2..]);
			rest = rest[(2 + bytes.Length)..];
		}

		return data;
	}

	/// <summary>Reads the options, if the comment holds them.</summary>
	/// <param name="data">The data of the comment.</param>
	/// <param name="options">The options, or null for the defaults of a graphics.</param>
	/// <returns><see langword="true"/> when the next text has the CSS layout.</returns>
	public static bool TryRead(ReadOnlySpan<byte> data, out CssTextOptions? options)
	{
		options = null;
		if (data.Length < FixedSize || !data[..Signature].SequenceEqual(SignatureBytes) || data[Signature] != 1)
		{
			return false;
		}

		if (data[Signature + 1] == 0)
		{
			return true;
		}

		ReadOnlySpan<byte> rest = data[(Signature + 2)..];
		float lineHeight = ReadSingle(rest[(EnumCount + 1)..]);
		var result = new CssTextOptions
		{
			WhiteSpace = (CssWhiteSpace)Math.Min(rest[0], (byte)CssWhiteSpace.PreLine),
			OverflowWrap = (CssOverflowWrap)Math.Min(rest[1], (byte)CssOverflowWrap.Anywhere),
			WordBreak = (CssWordBreak)Math.Min(rest[2], (byte)CssWordBreak.KeepAll),
			Hyphens = rest[3] == 0 ? null : (CssHyphens)Math.Min(rest[3] - 1, (int)CssHyphens.Manual),
			TextAlign = (CssTextAlign)Math.Min(rest[4], (byte)CssTextAlign.Justify),
			TextJustify = (CssTextJustify)Math.Min(rest[5], (byte)CssTextJustify.None),
			TextDecorationSkipInk = (CssTextDecorationSkipInk)Math.Min(rest[6], (byte)CssTextDecorationSkipInk.Auto),
			Platform = (CssTextPlatform)Math.Min(rest[7], (byte)CssTextPlatform.Linux),
			Browser = (CssBrowser)Math.Min(rest[8], (byte)CssBrowser.Firefox),
			LineHeight = rest[EnumCount] switch
			{
				1 when lineHeight >= 0F => CssLineHeight.FromNumber(lineHeight),
				2 when lineHeight >= 0F => CssLineHeight.FromPixels(lineHeight),
				_ => CssLineHeight.Normal,
			},
			LetterSpacing = ReadSingle(rest[(EnumCount + 5)..]),
			WordSpacing = ReadSingle(rest[(EnumCount + 9)..]),
		};
		rest = rest[(EnumCount + 13)..];
		try
		{
			result.FontFeatureSettings = ReadText(ref rest);
			result.FontVariationSettings = ReadText(ref rest);
		}
		catch (ArgumentException)
		{
			// Not what we write: the text is drawn without them.
		}

		options = result;
		return true;
	}

	private static string Limit(string? text) => text is { Length: <= MaxSettings } ? text : string.Empty;

	private static string? ReadText(ref ReadOnlySpan<byte> rest)
	{
		if (rest.Length < 2)
		{
			return null;
		}

		int size = BinaryPrimitives.ReadUInt16LittleEndian(rest) * 2;
		rest = rest[2..];
		if (size == 0 || size > rest.Length)
		{
			return null;
		}

		string text = Encoding.Unicode.GetString(rest[..size].ToArray());
		rest = rest[size..];
		return text;
	}

	private static void WriteSingle(Span<byte> target, float value) => BinaryPrimitives.WriteInt32LittleEndian(target, MathCompat.SingleToInt32Bits(value));

	private static float ReadSingle(ReadOnlySpan<byte> source)
	{
		float value = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(source));
		return MathCompat.IsFinite(value) ? value : 0F;
	}
}
