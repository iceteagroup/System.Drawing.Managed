// Copyright (c) Ice Tea Group LLC.

using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace System.Drawing.Barcodes.Tests;

/// <summary>
/// The modules of the codes, and what each format takes.
/// </summary>
public sealed class BarcodeTests
{
	/// <summary>Returns the modules as rows of # and dots.</summary>
	internal static string Modules(Barcode code)
	{
		StringBuilder text = new();
		for (int row = 0; row < code.Rows; row++)
		{
			for (int column = 0; column < code.Columns; column++)
			{
				text.Append(code[column, row] ? '#' : '.');
			}

			text.Append('\n');
		}

		return text.ToString();
	}

	/// <summary>Repeatable data: letters a to z need byte mode in a QR Code.</summary>
	internal static string Repeat(string pattern, int length)
	{
		StringBuilder text = new(length);
		for (int i = 0; i < length; i++)
		{
			text.Append(pattern[(i * i + (i / 7)) % pattern.Length]);
		}

		return text.ToString();
	}

	private static string Hash(string modules)
	{
		using SHA256 sha = SHA256.Create();
		return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(modules)), 0, 4).Replace("-", string.Empty);
	}

	[Theory]
	[MemberData(nameof(Recorded.QrCodes), MemberType = typeof(Recorded))]
	public void QrCodeOfEveryVersionAndLevel(int version, int level, int length, string hash)
	{
		Barcode code = Barcode.Create(Repeat("abcdefghijklmnopqrstuvwxyz", length), BarcodeFormat.QrCode, new() { ErrorCorrection = (BarcodeErrorCorrection)level });
		Assert.Equal((version * 4) + 17, code.Columns);
		Assert.Equal(code.Columns, code.Rows);
		Assert.Equal((BarcodeErrorCorrection)level, code.ErrorCorrection);
		Assert.Equal(hash, Hash(Modules(code)));
	}

	[Theory]
	[MemberData(nameof(Recorded.DataMatrixes), MemberType = typeof(Recorded))]
	public void DataMatrixOfEverySize(int columns, int rows, int length, string hash)
	{
		Barcode code = Barcode.Create(Repeat("0123456789", length), BarcodeFormat.DataMatrix, new() { PreferRectangle = columns != rows });
		Assert.Equal((columns, rows), (code.Columns, code.Rows));
		Assert.Null(code.ErrorCorrection);
		Assert.Equal(hash, Hash(Modules(code)));
	}

	[Theory]
	[MemberData(nameof(Recorded.Others), MemberType = typeof(Recorded))]
	public void OtherData(BarcodeFormat format, string text, string shown, int columns, string hash)
	{
		Barcode code = Barcode.Create(text, format);
		Assert.Equal(shown, code.Text);
		Assert.Equal(columns, code.Columns);
		Assert.Equal(hash, Hash(Modules(code)));
	}

	[Fact]
	public void QrCodeOfTheStandardsExample()
	{
		// ISO/IEC 18004, annex I: 01234567 in version 1. The level M becomes H, as that fits too.
		Barcode code = Barcode.Create("01234567");
		Assert.Equal(21, code.Columns);
		Assert.Equal(BarcodeErrorCorrection.High, code.ErrorCorrection);
		string[] rows = Modules(code).Split('\n');
		foreach (string row in new[] { rows[0], rows[6], rows[14], rows[20] })
		{
			Assert.Equal("#######", row.Substring(0, 7));
		}

		Assert.Equal("#######.#.#.#.#######", rows[6].Remove(7, 7).Insert(7, ".#.#.#."));
		Assert.Equal(".#.#.#.", rows[6].Substring(7, 7));
	}

	[Fact]
	public void Ean13HasTheModulesOfTheStandard()
	{
		// 4 in front: A B A A B B; then the number set C.
		Barcode code = Barcode.Create("400638133393", BarcodeFormat.Ean13);
		Assert.Equal("4006381333931", code.Text);
		Assert.True(code.IsLinear);
		Assert.Equal(
			"#.#" + "...##.#" + ".#..###" + ".#.####" + ".####.#" + "...#..#" + ".##..##" + ".#.#."
			+ "#....#." + "#....#." + "#....#." + "###.#.." + "#....#." + "##..##." + "#.#\n",
			Modules(code));
	}

	[Theory]
	[InlineData(BarcodeFormat.QrCode, "0123456789", 7089)]
	[InlineData(BarcodeFormat.QrCode, "ABCDEFGH $%*+-./:", 4296)]
	[InlineData(BarcodeFormat.QrCode, "abcdefgh#", 2953)]
	[InlineData(BarcodeFormat.DataMatrix, "0123456789", 3116)]
	[InlineData(BarcodeFormat.DataMatrix, "ABCDEFGH", 2334)]
	[InlineData(BarcodeFormat.DataMatrix, "abcdefgh", 2334)]
	public void HoldsAsMuchAsTheStandardSays(BarcodeFormat format, string pattern, int length)
	{
		BarcodeOptions options = new() { ErrorCorrection = BarcodeErrorCorrection.Low };
		Barcode code = Barcode.Create(Repeat(pattern, length), format, options);
		Assert.Equal(format == BarcodeFormat.QrCode ? 177 : 144, code.Columns);
		Assert.Contains("too long", Assert.Throws<ArgumentException>(() => Barcode.Create(Repeat(pattern, length + 3), format, options)).Message);
	}

	[Theory]
	[InlineData(BarcodeFormat.QrCode, 2953)]
	[InlineData(BarcodeFormat.DataMatrix, 1555)]
	public void HoldsBytes(BarcodeFormat format, int length)
	{
		BarcodeOptions options = new() { ErrorCorrection = BarcodeErrorCorrection.Low };
		byte[] data = new byte[length];
		new Random(1).NextBytes(data);
		Assert.Empty(Barcode.Create(data, format, options).Text);
		Assert.Throws<ArgumentException>(() => Barcode.Create(data.Concat(data.Take(1)).ToArray(), format, options));
		Assert.Throws<ArgumentException>(() => Barcode.Create(Array.Empty<byte>(), format));
		Assert.Throws<ArgumentException>(() => Barcode.Create(data, BarcodeFormat.Code128));
	}

	[Fact]
	public void MixedDataUseTheShortestSegments()
	{
		// Byte mode alone would need 8 bits for each of the 60 digits: version 6 in level M, against 4.
		Assert.Equal(33, Barcode.Create("id=" + Repeat("0123456789", 60) + ";" + Repeat("ABCDEF", 20)).Columns);

		// 20 digits are 10 characters of Code 128, with the start, the A, the change to code set C, the check and the stop character.
		Assert.Equal((11 * 14) + 13, Barcode.Create("A" + Repeat("0123456789", 20), BarcodeFormat.Code128).Columns);
	}

	[Theory]
	[InlineData(BarcodeFormat.Ean13, "950110153000", "9501101530003")]
	[InlineData(BarcodeFormat.Ean8, "9638507", "96385074")]
	[InlineData(BarcodeFormat.UpcA, "03600029145", "036000291452")]
	[InlineData(BarcodeFormat.UpcE, "123456", "01234565")]
	[InlineData(BarcodeFormat.UpcE, "1123456", "11234562")]
	[InlineData(BarcodeFormat.UpcE, "012345000065", "01234565")]
	[InlineData(BarcodeFormat.UpcE, "042100005264", "04252614")]
	[InlineData(BarcodeFormat.Itf14, "0950110153000", "09501101530003")]
	[InlineData(BarcodeFormat.Codabar, "a40156b", "A40156B")]
	[InlineData(BarcodeFormat.Codabar, "40156", "A40156A")]
	public void CompletesTheText(BarcodeFormat format, string text, string complete)
	{
		Barcode code = Barcode.Create(text, format);
		Assert.Equal(complete, code.Text);
		Assert.Equal(Modules(code), Modules(Barcode.Create(complete, format)));
	}

	[Fact]
	public void AddsOptionalCheckCharacters()
	{
		BarcodeOptions options = new() { AddCheckCharacter = true };
		Assert.Equal("CODE 39R", Barcode.Create("CODE 39", BarcodeFormat.Code39, options).Text);
		Assert.Equal("1236", Barcode.Create("123", BarcodeFormat.Interleaved2of5, options).Text);
	}

	[Theory]
	[InlineData(BarcodeFormat.QrCode, "", "needs a text")]
	[InlineData(BarcodeFormat.Ean13, "9501101530004", "must be 3")]
	[InlineData(BarcodeFormat.Ean13, "123", "13 digits")]
	[InlineData(BarcodeFormat.Ean8, "1234567x", "8 digits")]
	[InlineData(BarcodeFormat.UpcA, "036000291453", "must be 2")]
	[InlineData(BarcodeFormat.UpcE, "2123456", "0 or 1 in front")]
	[InlineData(BarcodeFormat.UpcE, "526805", "regular")]
	[InlineData(BarcodeFormat.UpcE, "036000291452", "no short form")]
	[InlineData(BarcodeFormat.Itf14, "09501101530004", "must be 3")]
	[InlineData(BarcodeFormat.Interleaved2of5, "123", "even number")]
	[InlineData(BarcodeFormat.Interleaved2of5, "12a4", "only digits")]
	[InlineData(BarcodeFormat.Code39, "abc", "capital letters")]
	[InlineData(BarcodeFormat.Code39, "A*B", "capital letters")]
	[InlineData(BarcodeFormat.Code128, "caf\u00E9", "ASCII")]
	[InlineData(BarcodeFormat.Codabar, "A12", "start and a stop")]
	[InlineData(BarcodeFormat.Codabar, "A", "start and a stop")]
	[InlineData(BarcodeFormat.Codabar, "1X2", "start and a stop")]
	[InlineData(BarcodeFormat.Gs1Code128, "0109501101530003", "in parentheses")]
	[InlineData(BarcodeFormat.Gs1Code128, "(01)09501101530004", "must be 3")]
	[InlineData(BarcodeFormat.Gs1Code128, "(01)123", "14 digits")]
	[InlineData(BarcodeFormat.Gs1Code128, "(17)281301", "YYMMDD")]
	[InlineData(BarcodeFormat.Gs1Code128, "(10)", "1 to 90")]
	[InlineData(BarcodeFormat.Gs1Code128, "(10)a b", "cannot have")]
	[InlineData(BarcodeFormat.Gs1Code128, "(10)A(10)A", "twice")]
	[InlineData(BarcodeFormat.Gs1Code128, "(310)123456", "4 digits")]
	[InlineData(BarcodeFormat.Gs1Code128, "(10)ABCDEFGHIJKLMNOPQRSTUVWXYZ(21)ABCDEFGHIJKLMNOPQRSTUVWXYZ", "48 characters")]
	public void SaysWhatIsWrong(BarcodeFormat format, string text, string message)
		=> Assert.Contains(message, Assert.ThrowsAny<ArgumentException>(() => Barcode.Create(text, format)).Message);

	[Fact]
	public void ChecksTheArguments()
	{
		Assert.Throws<ArgumentNullException>(() => Barcode.Create((string)null!));
		Assert.Throws<ArgumentNullException>(() => Barcode.Create((byte[])null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => Barcode.Create("1", (BarcodeFormat)99));
		Assert.Throws<ArgumentOutOfRangeException>(() => Barcode.Create("1", BarcodeFormat.QrCode, new() { ErrorCorrection = (BarcodeErrorCorrection)4 }));
		Barcode code = Barcode.Create("1");
		Assert.Throws<ArgumentOutOfRangeException>(() => code[21, 0]);
		Assert.Throws<ArgumentOutOfRangeException>(() => code[0, -1]);
		Assert.Throws<ArgumentOutOfRangeException>(() => code.ToBitmap(0));
		BarcodeStyle style = new();
		Assert.Throws<ArgumentOutOfRangeException>(() => style.QuietZone = -1);
		Assert.Throws<ArgumentOutOfRangeException>(() => style.BarHeight = 0);
		Assert.Throws<ArgumentOutOfRangeException>(() => style.LogoSize = 0.5F);
	}

	[Fact]
	public void Gs1SeparatorsAreNotNeededAfterFixedLengths()
	{
		// (17) has a predefined length and (10) has none: only the second order needs a separator, one character of 11 modules.
		int fixedFirst = Barcode.Create("(17)280101(10)AB", BarcodeFormat.Gs1Code128).Columns;
		int fixedLast = Barcode.Create("(10)AB(17)280101", BarcodeFormat.Gs1Code128).Columns;
		Assert.True(fixedLast > fixedFirst, $"{fixedLast} > {fixedFirst}");
	}

	[Fact]
	public void AnyTextIsEncodedOrRefused()
	{
		Random random = new(7);
		foreach (BarcodeFormat format in Enum.GetValues(typeof(BarcodeFormat)))
		{
			for (int i = 0; i < 400; i++)
			{
				char[] text = new char[random.Next(1, 40)];
				int limit = new[] { 10, 50, 100, 200, 65536 }[random.Next(5)];
				for (int j = 0; j < text.Length; j++)
				{
					text[j] = (char)((limit == 10 ? '0' : 0) + random.Next(limit));
				}

				try
				{
					Barcode code = Barcode.Create(new string(text), format, new() { PreferRectangle = i % 2 == 0, AddCheckCharacter = i % 3 == 0 });
					Assert.True(code[0, code.Rows - 1]);
				}
				catch (ArgumentException)
				{
					Assert.NotEqual(BarcodeFormat.QrCode, format);
					Assert.NotEqual(BarcodeFormat.DataMatrix, format);
				}
			}
		}
	}
}
