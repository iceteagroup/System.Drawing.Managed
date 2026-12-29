// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Text;

namespace System.Drawing.Barcodes;

/// <summary>
/// A QR Code, a Data Matrix or a linear barcode: its modules, and drawing them on any <see cref="Graphics"/>, as vectors on a
/// PDF page or a metafile.
/// </summary>
/// <example>
/// <code>
/// using Bitmap picture = Barcode.Create("https://systemdrawing-nt.org").ToBitmap(moduleSize: 8);
/// Barcode.Create("9501101530003", BarcodeFormat.Ean13).Draw(graphics, new RectangleF(20, 20, 200, 100));
/// </code>
/// </example>
public sealed class Barcode
{
	private readonly BarcodeSymbol symbol;

	private Barcode(BarcodeFormat format, string text, BarcodeSymbol symbol)
	{
		this.Format = format;
		this.Text = text;
		this.symbol = symbol;
	}

	/// <summary>Gets the format.</summary>
	public BarcodeFormat Format { get; }

	/// <summary>
	/// Gets the text that belongs under the code: the data, with the check digit that was added. It is empty for bytes.
	/// </summary>
	public string Text { get; }

	/// <summary>Gets the number of modules from left to right, without the quiet zone.</summary>
	public int Columns => this.symbol.Columns;

	/// <summary>Gets the number of modules from top to bottom, without the quiet zone: 1 for a linear code.</summary>
	public int Rows => this.symbol.Rows;

	/// <summary>Gets a value indicating whether this is a linear code: bars without a height of their own.</summary>
	public bool IsLinear => this.symbol.Rows == 1;

	/// <summary>
	/// Gets the error correction of a QR Code, which can be higher than the one asked for, or <see langword="null"/> for the
	/// other formats.
	/// </summary>
	public BarcodeErrorCorrection? ErrorCorrection => this.symbol.Level;

	/// <summary>Gets a value indicating whether a module is dark.</summary>
	/// <param name="column">The column, from 0.</param>
	/// <param name="row">The row, from 0.</param>
	/// <exception cref="ArgumentOutOfRangeException">There is no such module.</exception>
	public bool this[int column, int row]
	{
		get
		{
			if (column < 0 || column >= this.Columns)
			{
				throw new ArgumentOutOfRangeException(nameof(column), column, $"The column is a number from 0 to {this.Columns - 1}.");
			}

			if (row < 0 || row >= this.Rows)
			{
				throw new ArgumentOutOfRangeException(nameof(row), row, $"The row is a number from 0 to {this.Rows - 1}.");
			}

			return this.symbol.Dark[(row * this.Columns) + column];
		}
	}

	/// <summary>Makes a code for a text.</summary>
	/// <param name="text">The text. What each format takes is in <see cref="BarcodeFormat"/>.</param>
	/// <param name="format">The format.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <returns>The code, of the smallest size that the text fits.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The format cannot hold the text: it is empty or too long, it has other characters, or its check digit is wrong. The
	/// message says which.
	/// </exception>
	public static Barcode Create(string text, BarcodeFormat format = BarcodeFormat.QrCode, BarcodeOptions? options = null)
	{
		if (text is null)
		{
			throw new ArgumentNullException(nameof(text));
		}

		if (text.Length == 0)
		{
			throw new ArgumentException("A barcode needs a text.", nameof(text));
		}

		options ??= new BarcodeOptions();
		switch (format)
		{
			case BarcodeFormat.QrCode:
				byte[] data = GetBytes(text, 127, out bool utf8);
				return new Barcode(format, text, QrEncoder.Encode(data, utf8, false, GetLevel(options)));

			case BarcodeFormat.Gs1QrCode:
				return new Barcode(format, text, QrEncoder.Encode(Encoding.ASCII.GetBytes(Gs1Data.Parse(text)), false, true, GetLevel(options)));

			case BarcodeFormat.DataMatrix:
				data = GetBytes(text, 255, out utf8);
				return new Barcode(format, text, DataMatrixEncoder.Encode(data, utf8, false, options.PreferRectangle));

			case BarcodeFormat.Gs1DataMatrix:
				return new Barcode(format, text, DataMatrixEncoder.Encode(Encoding.ASCII.GetBytes(Gs1Data.Parse(text)), false, true, options.PreferRectangle));

			case BarcodeFormat.Code128:
				foreach (char c in text)
				{
					if (c > 127)
					{
						throw new ArgumentException($"Code 128 has ASCII characters, not '{c}' (U+{(int)c:X4}). A QR Code or Data Matrix can hold it.", nameof(text));
					}
				}

				CheckLength(text, "Code 128");
				return new Barcode(format, text, LinearEncoder.EncodeCode128(text, false));

			case BarcodeFormat.Gs1Code128:
				string elements = Gs1Data.Parse(text);
				if (elements.Length > 48)
				{
					throw new ArgumentException($"GS1-128 holds up to 48 characters, not {elements.Length}.", nameof(text));
				}

				return new Barcode(format, text, LinearEncoder.EncodeCode128(elements, true));

			case BarcodeFormat.Code39:
				foreach (char c in text)
				{
					if (LinearEncoder.Code39Value(c) < 0)
					{
						throw new ArgumentException($"Code 39 has digits, capital letters, spaces and -.$/+%, not '{c}' (U+{(int)c:X4}). Code 128 has all of ASCII.", nameof(text));
					}
				}

				CheckLength(text, "Code 39");
				text += options.AddCheckCharacter ? LinearEncoder.Code39Check(text).ToString() : string.Empty;
				return new Barcode(format, text, LinearEncoder.EncodeCode39(text));

			case BarcodeFormat.Ean13:
				text = CompleteDigits(text, 13, "An EAN-13");
				return new Barcode(format, text, LinearEncoder.EncodeEan13(text));

			case BarcodeFormat.Ean8:
				text = CompleteDigits(text, 8, "An EAN-8");
				return new Barcode(format, text, LinearEncoder.EncodeEan8(text));

			case BarcodeFormat.UpcA:
				text = CompleteDigits(text, 12, "A UPC-A");
				return new Barcode(format, text, LinearEncoder.EncodeEan13("0" + text));

			case BarcodeFormat.UpcE:
				text = CompleteUpcE(text);
				return new Barcode(format, text, LinearEncoder.EncodeUpcE(text));

			case BarcodeFormat.Interleaved2of5:
				if (!Gs1Data.IsDigits(text))
				{
					throw new ArgumentException($"Interleaved 2 of 5 has only digits, not '{text}'.", nameof(text));
				}

				CheckLength(text, "Interleaved 2 of 5");
				text += options.AddCheckCharacter ? Gs1Data.CheckDigit(text).ToString() : string.Empty;
				if (text.Length % 2 != 0)
				{
					throw new ArgumentException("Interleaved 2 of 5 needs an even number of digits, with the check digit if there is one: put a 0 in front.", nameof(text));
				}

				return new Barcode(format, text, LinearEncoder.EncodeInterleaved(text));

			case BarcodeFormat.Itf14:
				text = CompleteDigits(text, 14, "An ITF-14");
				return new Barcode(format, text, LinearEncoder.EncodeInterleaved(text));

			case BarcodeFormat.Codabar:
				text = text.ToUpperInvariant();
				if (text[0] is < 'A' or > 'D')
				{
					text = "A" + text + "A";
				}

				CheckLength(text, "Codabar");
				return new Barcode(format, text, LinearEncoder.EncodeCodabar(text));

			default:
				throw new ArgumentOutOfRangeException(nameof(format), format, "This is not a barcode format.");
		}
	}

	/// <summary>Makes a QR Code or Data Matrix for bytes, which readers return as they are.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="format"><see cref="BarcodeFormat.QrCode"/> or <see cref="BarcodeFormat.DataMatrix"/>.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <returns>The code, of the smallest size that the bytes fit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">There are no bytes or too many, or the format is another one.</exception>
	public static Barcode Create(byte[] data, BarcodeFormat format = BarcodeFormat.QrCode, BarcodeOptions? options = null)
	{
		if (data is null)
		{
			throw new ArgumentNullException(nameof(data));
		}

		if (data.Length == 0)
		{
			throw new ArgumentException("A barcode needs data.", nameof(data));
		}

		options ??= new BarcodeOptions();
		BarcodeSymbol symbol = format switch
		{
			BarcodeFormat.QrCode => QrEncoder.Encode(data, false, false, GetLevel(options)),
			BarcodeFormat.DataMatrix => DataMatrixEncoder.Encode(data, false, false, options.PreferRectangle),
			_ => throw new ArgumentException("Only a QR Code and a Data Matrix can hold bytes.", nameof(format)),
		};
		return new Barcode(format, string.Empty, symbol);
	}

	/// <summary>Draws the code as large as it fits into a rectangle, in the middle of it, with its quiet zone.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="bounds">
	/// The rectangle, in the units of the graphics. The bars of a linear code are as high as it, less the text.
	/// </param>
	/// <param name="style">How it is drawn, or <see langword="null"/> for the defaults.</param>
	/// <remarks>
	/// On a bitmap, a printer or a screen every module gets the same whole number of device pixels, so that all edges are
	/// sharp and no bar is wider than another: the code can then be a little smaller than the rectangle. That is not possible
	/// when a module would be smaller than a pixel, or under a rotation other than by 90 degrees.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The rectangle is empty, or the code has a logo and is no QR Code.</exception>
	/// <exception cref="InvalidOperationException">The logo hides too much of the code.</exception>
	public void Draw(Graphics graphics, RectangleF bounds, BarcodeStyle? style = null)
	{
		if (graphics is null)
		{
			throw new ArgumentNullException(nameof(graphics));
		}

		if (!(bounds.Width > 0 && bounds.Height > 0))
		{
			throw new ArgumentException("The rectangle of a barcode needs a width and a height.", nameof(bounds));
		}

		BarcodeRenderer.Draw(this, this.symbol, graphics, bounds, style ?? new BarcodeStyle());
	}

	/// <summary>Draws the code on a new bitmap, which has its size with the quiet zone.</summary>
	/// <param name="moduleSize">The width of a module in pixels, from 1 to 100.</param>
	/// <param name="style">How it is drawn, or <see langword="null"/> for the defaults.</param>
	/// <returns>The bitmap, with 32 bits per pixel.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="moduleSize"/> is less than 1 or greater than 100.</exception>
	/// <exception cref="ArgumentException">The code has a logo and is no QR Code.</exception>
	/// <exception cref="InvalidOperationException">The logo hides too much of the code.</exception>
	public Bitmap ToBitmap(int moduleSize = 4, BarcodeStyle? style = null)
	{
		if (moduleSize is < 1 or > 100)
		{
			throw new ArgumentOutOfRangeException(nameof(moduleSize), moduleSize, "The size of a module is a number of pixels from 1 to 100.");
		}

		style ??= new BarcodeStyle();
		Size size = BarcodeRenderer.GetSize(this, style, moduleSize);
		Bitmap bitmap = new(size.Width * moduleSize, size.Height * moduleSize);
		try
		{
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.PageUnit = GraphicsUnit.Pixel;
			graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
			this.Draw(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), style);
			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public override string ToString() => $"{this.Format} {this.Columns} x {this.Rows}: {this.Text}";

	private static BarcodeErrorCorrection GetLevel(BarcodeOptions options) =>
		options.ErrorCorrection is >= BarcodeErrorCorrection.Low and <= BarcodeErrorCorrection.High
			? options.ErrorCorrection
			: throw new ArgumentOutOfRangeException(nameof(options), options.ErrorCorrection, "This is not a level of error correction.");

	/// <summary>Returns a text as Latin-1 when all its characters are up to a last one, or else as UTF-8.</summary>
	private static byte[] GetBytes(string text, int last, out bool utf8)
	{
		byte[] data = new byte[text.Length];
		for (int i = 0; i < text.Length; i++)
		{
			if (text[i] > last)
			{
				utf8 = true;
				return Encoding.UTF8.GetBytes(text);
			}

			data[i] = (byte)text[i];
		}

		utf8 = false;
		return data;
	}

	/// <summary>Limits a linear code to what a reader could see, before memory is used for it.</summary>
	private static void CheckLength(string text, string name)
	{
		if (text.Length > 255)
		{
			throw new ArgumentException($"{name} is limited to 255 characters here, not {text.Length}. A QR Code can hold more.", nameof(text));
		}
	}

	private static string CompleteDigits(string text, int length, string name)
	{
		if (!Gs1Data.IsDigits(text) || (text.Length != length && text.Length != length - 1))
		{
			throw new ArgumentException($"{name} number has {length} digits, or {length - 1} without the check digit, not '{text}'.", nameof(text));
		}

		char check = Gs1Data.CheckDigit(text.Substring(0, length - 1));
		if (text.Length == length && text[length - 1] != check)
		{
			throw new ArgumentException($"The check digit of {text} must be {check}.", nameof(text));
		}

		return text.Substring(0, length - 1) + check;
	}

	private static string CompleteUpcE(string text)
	{
		if (Gs1Data.IsDigits(text) && text.Length == 12)
		{
			return ShortenUpcA(CompleteDigits(text, 12, "A UPC-A")) ?? throw new ArgumentException($"The UPC-A number {text} has no short form.", nameof(text));
		}

		string number = text.Length == 6 ? "0" + text : text;
		if (!Gs1Data.IsDigits(text) || number.Length is not (7 or 8) || number[0] > '1')
		{
			throw new ArgumentException($"A UPC-E number has 6 digits, 7 with a 0 or 1 in front, or 8 with the check digit too, not '{text}'.", nameof(text));
		}

		string full = LinearEncoder.ExpandUpcE(number.Substring(0, 7));
		full += Gs1Data.CheckDigit(full);
		if (number.Length == 8 && number[7] != full[11])
		{
			throw new ArgumentException($"The check digit of {text} must be {full[11]}.", nameof(text));
		}

		// Some digits would stand for a number that has another, regular short form.
		string regular = ShortenUpcA(full)!;
		if (!regular.StartsWith(number, StringComparison.Ordinal))
		{
			throw new ArgumentException($"{text} is not a regular UPC-E number. The one for the UPC-A number {full} is {regular}.", nameof(text));
		}

		return regular;
	}

	/// <summary>Returns the UPC-E number of a UPC-A number, or <see langword="null"/> when it has none.</summary>
	private static string? ShortenUpcA(string full)
	{
		foreach (string body in new[]
		{
			full.Substring(1, 2) + full.Substring(8, 3) + full[3],
			full.Substring(1, 3) + full.Substring(9, 2) + '3',
			full.Substring(1, 4) + full[10] + '4',
			full.Substring(1, 5) + full[10],
		})
		{
			string digits = full[0] + body;
			if (full[0] <= '1' && LinearEncoder.ExpandUpcE(digits) == full.Substring(0, 11))
			{
				return digits + full[11];
			}
		}

		return null;
	}
}
