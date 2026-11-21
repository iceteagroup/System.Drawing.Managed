// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Xml;
using Xunit;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;

namespace System.Drawing.Svg.Tests.Images;

/// <summary><see cref="SvgImage.TintColor"/>: drawing, persistence in the SVG bytes, copies and serialization.</summary>
public class SvgImageTintTests
{
	private const string Icon = """
		<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">
		  <rect x="2" y="2" width="16" height="16" fill="red"/>
		  <circle cx="10" cy="10" r="4" fill="blue" fill-opacity="0.5"/>
		</svg>
		""";

	private static readonly Color Tint = Color.FromArgb(255, 0x33, 0x66, 0xCC);
	private static readonly Color Other = Color.FromArgb(255, 0x10, 0xA0, 0x20);

	private static byte[] IconBytes => Encoding.UTF8.GetBytes(Icon);

	private static string Instruction(Color tint) => "\n<?sdm-tint #" + tint.ToArgb().ToString("X8") + "?>";

	[Fact]
	public void TintIsEmptyByDefaultAndSetByTheConstructors()
	{
		using SvgImage plain = new(new MemoryStream(IconBytes));
		Assert.Equal(Color.Empty, plain.TintColor);
		using SvgImage tinted = new(new MemoryStream(IconBytes), Tint);
		Assert.Equal(Tint, tinted.TintColor);

		string path = Path.Combine(Path.GetTempPath(), "sdm-svgtint-" + Guid.NewGuid().ToString("N") + ".svg");
		File.WriteAllBytes(path, IconBytes);
		try
		{
			using SvgImage fromFile = new(path, Tint);
			Assert.Equal(Tint, fromFile.TintColor);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void DrawImageUsesTheTintAndItsLatestValue()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes));
		using Bitmap plain = Draw(svg, null);
		svg.TintColor = Tint;
		using Bitmap first = Draw(svg, null);
		svg.TintColor = Other;
		using Bitmap second = Draw(svg, null);
		Api.SvgTintTests.AssertTintedPixels(plain, first, Tint);
		Api.SvgTintTests.AssertTintedPixels(plain, second, Other);
		svg.TintColor = Color.Empty;
		using Bitmap again = Draw(svg, null);
		Assert.Equal(Pixels(plain), Pixels(again));
	}

	[Fact]
	public void DrawImageWithAttributesUsesTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes));
		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix());
		using Bitmap plain = Draw(svg, attributes);
		svg.TintColor = Tint;
		using Bitmap tinted = Draw(svg, attributes);
		Api.SvgTintTests.AssertTintedPixels(plain, tinted, Tint);
		svg.TintColor = Other;
		using Bitmap other = Draw(svg, attributes);
		Api.SvgTintTests.AssertTintedPixels(plain, other, Other);
	}

	[Fact]
	public void TheRasterFollowsTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes));
		using Bitmap plain = new(svg);
		svg.TintColor = Tint;
		using Bitmap tinted = new(svg);
		Api.SvgTintTests.AssertTintedPixels(plain, tinted, Tint);
		using MemoryStream png = new();
		svg.Save(png, ImageFormat.Png);
		png.Position = 0;
		using Bitmap saved = new(png);
		Api.SvgTintTests.AssertTintedPixels(plain, saved, Tint);
		svg.TintColor = Other;
		using Bitmap other = new(svg);
		Api.SvgTintTests.AssertTintedPixels(plain, other, Other);
		using Bitmap scaled = new(svg, 40, 40);
		Assert.Equal(Other.ToArgb() & 0xFFFFFF, scaled.GetPixel(6, 6).ToArgb() & 0xFFFFFF);
		using Image thumbnail = svg.GetThumbnailImage(20, 20, null, IntPtr.Zero);
		Api.SvgTintTests.AssertTintedPixels(plain, (Bitmap)thumbnail, Other);
	}

	[Fact]
	public void MetafileRecordingUsesTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes));
		using Bitmap plain = Play(Record(svg));
		svg.TintColor = Tint;
		using Bitmap tinted = Play(Record(svg));
		Api.SvgTintTests.AssertTintedPixels(plain, tinted, Tint);

		static byte[] Record(SvgImage image)
		{
			using MemoryStream stream = new();
			using (Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly))
			using (Graphics g = Graphics.FromImage(metafile))
			{
				g.DrawImage(image, 0, 0, 20, 20);
			}

			return stream.ToArray();
		}

		static Bitmap Play(byte[] emf)
		{
			using Metafile metafile = new(new MemoryStream(emf));
			Bitmap target = Canvas(20, 20);
			using Graphics g = Graphics.FromImage(target);
			g.DrawImage(metafile, new Rectangle(0, 0, 20, 20));
			return target;
		}
	}

	[Fact]
	public void UntintedSaveWritesTheInputBytes()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes));
		Assert.Equal(IconBytes, SaveSvg(svg));
		using MemoryStream raw = new();
		svg.Save(raw);
		Assert.Equal(IconBytes, raw.ToArray());
	}

	[Fact]
	public void TintedSaveAppendsOneInstructionAndRoundTrips()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		byte[] saved = SaveSvg(svg);
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), saved);
		Assert.EndsWith("<?sdm-tint #FF3366CC?>", Encoding.UTF8.GetString(saved), StringComparison.Ordinal);

		// Valid XML: the processing instruction follows the root element.
		XmlDocument xml = new();
		xml.Load(new MemoryStream(saved));
		Assert.Equal("svg", xml.DocumentElement!.LocalName);
		XmlProcessingInstruction pi = Assert.IsType<XmlProcessingInstruction>(xml.LastChild);
		Assert.Equal("sdm-tint", pi.Target);
		Assert.Equal("#FF3366CC", pi.Data);

		using Image loaded = Load(saved);
		SvgImage reloaded = Assert.IsType<SvgImage>(loaded);
		Assert.Equal(Tint.ToArgb(), reloaded.TintColor.ToArgb());

		// The instruction is not rendered: the reloaded image draws like the original with the tint.
		using Bitmap a = new(svg);
		using Bitmap b = new(reloaded);
		Assert.Equal(Pixels(a), Pixels(b));

		// Saving the reloaded image again gives the same bytes.
		Assert.Equal(saved, SaveSvg(reloaded));
	}

	[Fact]
	public void AnExistingInstructionIsReplacedOrRemoved()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		byte[] saved = SaveSvg(svg);
		using SvgImage reloaded = new(new MemoryStream(saved));
		reloaded.TintColor = Other;
		byte[] replaced = SaveSvg(reloaded);
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Other))), replaced);
		Assert.Single(System.Text.RegularExpressions.Regex.Matches(Encoding.UTF8.GetString(replaced), "sdm-tint"));

		reloaded.TintColor = Color.Empty;
		Assert.Equal(IconBytes, SaveSvg(reloaded));

		// An instruction written by hand (CR LF, trailing white space) is replaced too.
		byte[] handWritten = Concat(IconBytes, Encoding.ASCII.GetBytes("\r\n<?sdm-tint  #FF102030 ?>\r\n"));
		using SvgImage hand = new(new MemoryStream(handWritten));
		Assert.Equal(Color.FromArgb(unchecked((int)0xFF102030)).ToArgb(), hand.TintColor.ToArgb());
		hand.TintColor = Tint;
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), SaveSvg(hand));
	}

	[Fact]
	public void ACodeValueSetAfterLoadingWins()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		byte[] saved = SaveSvg(svg);
		using SvgImage overridden = new(new MemoryStream(saved), Other);
		Assert.Equal(Other, overridden.TintColor);
		using Image loaded = Load(saved);
		((SvgImage)loaded).TintColor = Other;
		Assert.EndsWith(Instruction(Other), Encoding.UTF8.GetString(SaveSvg((SvgImage)loaded)), StringComparison.Ordinal);
	}

	[Fact]
	public void CompressedSvgIsDecompressedChangedAndRecompressed()
	{
		byte[] svgz = Gzip(IconBytes);
		using SvgImage plain = new(new MemoryStream(svgz));
		Assert.Equal(svgz, SaveSvg(plain));

		plain.TintColor = Tint;
		byte[] saved = SaveSvg(plain);
		Assert.Equal(0x1F, saved[0]);
		Assert.Equal(0x8B, saved[1]);
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), Gunzip(saved));
		using Image loaded = Load(saved);
		Assert.Equal(Tint.ToArgb(), Assert.IsType<SvgImage>(loaded).TintColor.ToArgb());

		((SvgImage)loaded).TintColor = Color.Empty;
		Assert.Equal(IconBytes, Gunzip(SaveSvg((SvgImage)loaded)));
	}

	[Fact]
	public void Utf16DocumentsGetAUtf16Instruction()
	{
		byte[] utf16 = Concat([0xFF, 0xFE], Encoding.Unicode.GetBytes(Icon));
		using SvgImage svg = new(new MemoryStream(utf16), Tint);
		byte[] saved = SaveSvg(svg);
		Assert.Equal(Concat(utf16, Encoding.Unicode.GetBytes(Instruction(Tint))), saved);
		XmlDocument xml = new();
		xml.Load(new MemoryStream(saved));
		using Image loaded = Load(saved);
		Assert.Equal(Tint.ToArgb(), Assert.IsType<SvgImage>(loaded).TintColor.ToArgb());
	}

	[Fact]
	public void SaveToFileWritesTheInstruction()
	{
		string path = Path.Combine(Path.GetTempPath(), "sdm-svgtint-" + Guid.NewGuid().ToString("N") + ".svg");
		try
		{
			using (SvgImage svg = new(new MemoryStream(IconBytes), Tint))
			{
				svg.Save(path);
			}

			Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), File.ReadAllBytes(path));
			using Image loaded = Image.FromFile(path);
			Assert.Equal(Tint.ToArgb(), Assert.IsType<SvgImage>(loaded).TintColor.ToArgb());

			// The Bitmap constructors render the stored tint, too.
			using Bitmap bitmap = new(path);
			Assert.Equal(Tint.ToArgb(), bitmap.GetPixel(4, 4).ToArgb());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void TheSnifferDetectsTintedData()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		Assert.True(SvgImageSniffer.IsSvg(SaveSvg(svg)));
		svg.TintColor = Other;
		Assert.True(SvgImageSniffer.IsSvg(Gzip(SaveSvg(svg))));
	}

	[Fact]
	public void CloneKeepsTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		using SvgImage clone = Assert.IsType<SvgImage>(svg.Clone());
		Assert.Equal(Tint, clone.TintColor);
		svg.TintColor = Other;
		Assert.Equal(Tint, clone.TintColor);

		// A clone of an image whose stored tint was cleared has no tint.
		using SvgImage reloaded = new(new MemoryStream(SaveSvg(clone)));
		reloaded.TintColor = Color.Empty;
		using SvgImage cleared = (SvgImage)reloaded.Clone();
		Assert.Equal(Color.Empty, cleared.TintColor);
	}

	[Fact]
	public void ImageConverterRoundTripKeepsTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		ImageConverter converter = new();
		byte[] bytes = Assert.IsType<byte[]>(converter.ConvertTo(svg, typeof(byte[])));
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), bytes);
		using Image back = Assert.IsAssignableFrom<Image>(converter.ConvertFrom(bytes));
		Assert.Equal(Tint.ToArgb(), Assert.IsType<SvgImage>(back).TintColor.ToArgb());
	}

	[Fact]
	public void SerializationKeepsTheTypeAndTheTint()
	{
		using SvgImage svg = new(new MemoryStream(IconBytes), Tint);
		SerializationInfo info = new(typeof(SvgImage), new FormatterConverter());
		((ISerializable)svg).GetObjectData(info, default);
		Assert.Equal(Concat(IconBytes, Encoding.ASCII.GetBytes(Instruction(Tint))), (byte[])info.GetValue("Data", typeof(byte[]))!);
		Assert.Equal(Tint.ToArgb(), info.GetInt32("TintColor"));
		Assert.True(typeof(SvgImage).IsSerializable);

		using SvgImage back = Deserialize(info);
		Assert.Equal(Tint.ToArgb(), back.TintColor.ToArgb());
		using Bitmap a = new(svg);
		using Bitmap b = new(back);
		Assert.Equal(Pixels(a), Pixels(b));

		// The TintColor value wins over the instruction in the data.
		SerializationInfo edited = new(typeof(SvgImage), new FormatterConverter());
		edited.AddValue("Data", info.GetValue("Data", typeof(byte[])), typeof(byte[]));
		edited.AddValue("TintColor", Other.ToArgb());
		using SvgImage overridden = Deserialize(edited);
		Assert.Equal(Other.ToArgb(), overridden.TintColor.ToArgb());

		// Without a tint: the original bytes and no TintColor value.
		using SvgImage plain = new(new MemoryStream(IconBytes));
		SerializationInfo plainInfo = new(typeof(SvgImage), new FormatterConverter());
		((ISerializable)plain).GetObjectData(plainInfo, default);
		Assert.Equal(IconBytes, (byte[])plainInfo.GetValue("Data", typeof(byte[]))!);
		SerializationInfoEnumerator entries = plainInfo.GetEnumerator();
		while (entries.MoveNext())
		{
			Assert.NotEqual("TintColor", entries.Name);
		}
	}

	[Fact]
	public void TheTypeConverterOfImageIsTheImageConverter()
		=> Assert.IsType<ImageConverter>(TypeDescriptor.GetConverter(typeof(SvgImage)));

	private static SvgImage Deserialize(SerializationInfo info)
	{
		ConstructorInfo constructor = typeof(SvgImage).GetConstructor(
			BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(SerializationInfo), typeof(StreamingContext)], null)!;
		Assert.NotNull(constructor);
		return (SvgImage)constructor.Invoke([info, default(StreamingContext)]);
	}

	private static Bitmap Draw(SvgImage svg, ImageAttributes? attributes)
	{
		Bitmap target = Canvas(40, 40);
		using Graphics g = Graphics.FromImage(target);
		if (attributes == null)
		{
			g.DrawImage(svg, new Rectangle(0, 0, 40, 40));
		}
		else
		{
			g.DrawImage(svg, new Rectangle(0, 0, 40, 40), 0, 0, svg.Width, svg.Height, GraphicsUnit.Pixel, attributes);
		}

		return target;
	}

	private static byte[] SaveSvg(SvgImage svg)
	{
		using MemoryStream stream = new();
		svg.Save(stream, ImageFormat.Svg);
		return stream.ToArray();
	}

	private static byte[] Gunzip(byte[] data)
	{
		using GZipStream gzip = new(new MemoryStream(data), CompressionMode.Decompress);
		using MemoryStream output = new();
		gzip.CopyTo(output);
		return output.ToArray();
	}

	private static byte[] Concat(byte[] a, byte[] b)
	{
		byte[] result = new byte[a.Length + b.Length];
		a.CopyTo(result, 0);
		b.CopyTo(result, a.Length);
		return result;
	}
}
