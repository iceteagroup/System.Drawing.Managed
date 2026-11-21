// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using Xunit;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace System.Drawing.Svg.Tests.Images;

/// <summary>The <see cref="Image"/> semantics of <see cref="SvgImage"/> (sizes, drawing, saving, copies).</summary>
public class SvgImageTests
{
	[Theory]
	[InlineData("width=\"40\" height=\"30\"", 40, 30)]
	[InlineData("width=\"40px\" height=\"30px\" viewBox=\"0 0 4 3\"", 40, 30)]
	[InlineData("width=\"1in\" height=\"0.5in\"", 96, 48)]
	[InlineData("width=\"72pt\" height=\"25.4mm\"", 96, 96)]
	[InlineData("width=\"10.2\" height=\"10.0004\"", 11, 10)]
	[InlineData("viewBox=\"0 0 120 80\"", 120, 80)]
	[InlineData("viewBox=\"0 0 120.5 80.25\"", 121, 81)]
	[InlineData("width=\"60\" viewBox=\"0 0 120 80\"", 60, 40)]
	[InlineData("height=\"40\" viewBox=\"0 0 120 80\"", 60, 40)]
	[InlineData("", 300, 150)]
	[InlineData("width=\"auto\" height=\"auto\"", 300, 150)]
	[InlineData("width=\"50%\" height=\"50%\"", 150, 75)]
	[InlineData("width=\"0\" height=\"0\"", 1, 1)]
	public void SizeComesFromWidthHeightViewBoxOrDefault(string attributes, int width, int height)
	{
		using Image image = Load(Encoding.UTF8.GetBytes(SvgText(attributes)));
		Assert.Equal(new Size(width, height), image.Size);
		GraphicsUnit unit = GraphicsUnit.Display;
		Assert.Equal(new RectangleF(0, 0, width, height), image.GetBounds(ref unit));
		Assert.Equal(GraphicsUnit.Pixel, unit);
	}

	[Fact]
	public void ReportsTheImagePropertiesOfAMetafile()
	{
		using Image image = Load(SceneBytes);
		SvgImage svg = Assert.IsType<SvgImage>(image);
		Assert.Equal(new Size(40, 30), image.Size);
		Assert.Equal(96F, image.HorizontalResolution);
		Assert.Equal(96F, image.VerticalResolution);
		Assert.Equal(PixelFormat.Format32bppArgb, image.PixelFormat);
		Assert.Equal(ImageFormat.Svg, image.RawFormat);
		Assert.Equal("Svg", image.RawFormat.ToString());
		Assert.Equal("Svg", ImageFormat.Svg.ToString());
		Assert.Equal(new Guid("d296f5a2-9b16-4aa7-ac9c-20fab3163984"), ImageFormat.Svg.Guid);
		Assert.Equal((int)(ImageFlags.Scalable | ImageFlags.HasAlpha | ImageFlags.ReadOnly), image.Flags);
		Assert.Equal(1, image.GetFrameCount(FrameDimension.Page));
		Assert.Equal([FrameDimension.Page.Guid], image.FrameDimensionsList);
		Assert.Empty(image.PropertyItems);
		Assert.Empty(image.PropertyIdList);
		Assert.Equal(40 * 2540F / 96F, image.PhysicalDimension.Width, 3);
		Assert.Equal(30 * 2540F / 96F, image.PhysicalDimension.Height, 3);
		Assert.Equal(new SizeF(40, 30), svg.Document.Size);
		Assert.Throws<StatusOutOfMemoryException>(() => Graphics.FromImage(image));
		Assert.Throws<NotImplementedException>(() => image.RotateFlip(RotateFlipType.Rotate90FlipNone));
		Assert.Contains(ImageFormat.Svg, new ImageFormatConverter().GetStandardValues()!.Cast<ImageFormat>());
	}

	[Fact]
	public void ConstructorsLoadPathsAndStreams()
	{
		string path = Path.Combine(Path.GetTempPath(), "sdm-svgimage-" + Guid.NewGuid().ToString("N") + ".svgz");
		File.WriteAllBytes(path, Gzip(SceneBytes));
		try
		{
			using SvgImage fromPath = new(path);
			using SvgImage fromStream = new(new MemoryStream(SceneBytes));
			Assert.Equal(fromPath.Size, fromStream.Size);
			using Bitmap a = new(fromPath);
			using Bitmap b = new(fromStream);
			Assert.Equal(Pixels(a), Pixels(b));
			using Image file = Image.FromFile(path);
			Assert.IsType<SvgImage>(file);
		}
		finally
		{
			File.Delete(path);
		}

		Assert.Throws<FileNotFoundException>(() => new SvgImage(path));
		Assert.Throws<ArgumentNullException>(() => new SvgImage((Stream)null!));
	}

	[Fact]
	public void RasterOperationsMatchToBitmap()
	{
		using Image image = Load(SceneBytes);
		SvgImage svg = (SvgImage)image;
		using Bitmap expected = svg.Document.ToBitmap();
		Assert.True(CountPainted(Pixels(expected)) > 300);

		using Bitmap copy = new(image);
		Assert.Equal(Pixels(expected), Pixels(copy));
		Assert.Equal(ImageFormat.MemoryBmp, copy.RawFormat);

		using Bitmap scaled = new(image, 80, 60);
		using Bitmap expectedScaled = svg.Document.ToBitmap(80, 60);
		Assert.Equal(Pixels(expectedScaled), Pixels(scaled));

		// A thumbnail is 32bpp premultiplied ARGB, as GDI+ returns it.
		using Image thumbnail = image.GetThumbnailImage(20, 15, null, IntPtr.Zero);
		using Bitmap expectedRaster = svg.Document.ToBitmap(20, 15);
		using Bitmap expectedThumbnail = expectedRaster.Clone(new Rectangle(0, 0, 20, 15), PixelFormat.Format32bppPArgb);
		Assert.Equal(PixelFormat.Format32bppPArgb, thumbnail.PixelFormat);
		Assert.Equal(Pixels(expectedThumbnail), Pixels((Bitmap)thumbnail));

		// the Bitmap constructors rasterize an SVG file, as GDI+ does for a metafile.
		using Bitmap fromStream = new(new MemoryStream(SceneBytes));
		Assert.Equal(ImageFormat.MemoryBmp, fromStream.RawFormat);
		Assert.Equal(Pixels(expected), Pixels(fromStream));
	}

	[Fact]
	public void SaveWritesTheOriginalBytesOrARaster()
	{
		byte[] original = Gzip(SceneBytes);
		using Image image = Load(original);

		using (MemoryStream raw = new())
		{
			image.Save(raw, ImageFormat.Svg);
			Assert.Equal(original, raw.ToArray());
		}

		using (MemoryStream raw = new())
		{
			image.Save(raw);
			Assert.Equal(original, raw.ToArray());
			raw.Position = 0;
			using Image again = Image.FromStream(raw);
			Assert.IsType<SvgImage>(again);
		}

		using Bitmap expected = new(image);
		foreach (ImageFormat format in new[] { ImageFormat.Png, ImageFormat.Tiff })
		{
			using MemoryStream stream = new();
			image.Save(stream, format);
			stream.Position = 0;
			using Image decoded = Image.FromStream(stream);
			Assert.Equal(format, decoded.RawFormat);
			Assert.Equal(PixelFormat.Format32bppArgb, decoded.PixelFormat);
			Assert.Equal(Pixels(expected), Pixels((Bitmap)decoded));
		}

		string directory = Path.Combine(Path.GetTempPath(), "sdm-svgimage-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			string svgPath = Path.Combine(directory, "a.svgz");
			image.Save(svgPath);
			Assert.Equal(original, File.ReadAllBytes(svgPath));
			string pngPath = Path.Combine(directory, "a.png");
			image.Save(pngPath, ImageFormat.Png);
			using Image png = Image.FromFile(pngPath);
			Assert.Equal(ImageFormat.Png, png.RawFormat);
		}
		finally
		{
			Directory.Delete(directory, true);
		}

		// no other image can be saved as SVG: there is no encoder.
		using Bitmap bitmap = Canvas(2, 2);
		Assert.Throws<ArgumentNullException>(() => bitmap.Save(new MemoryStream(), ImageFormat.Svg));
	}

	[Fact]
	public void CloneOwnsItsDocument()
	{
		using Image image = Load(SceneBytes);
		using Image clone = (Image)image.Clone();
		SvgImage copy = Assert.IsType<SvgImage>(clone);
		Assert.NotSame(((SvgImage)image).Document, copy.Document);
		Assert.Equal(image.Size, clone.Size);
		using Bitmap a = new(image);
		using Bitmap b = new(clone);
		Assert.Equal(Pixels(a), Pixels(b));
		using MemoryStream raw = new();
		clone.Save(raw);
		Assert.Equal(SceneBytes, raw.ToArray());
	}

	[Fact]
	public void DisposedImageThrowsLikeGdiPlus()
	{
		Image image = Load(SceneBytes);
		_ = ((SvgImage)image).Palette; // creates the cached raster
		image.Dispose();
		image.Dispose();
		Assert.Throws<ArgumentException>(() => image.Width);
		Assert.Throws<ArgumentException>(() => image.RawFormat);
		Assert.Throws<ArgumentException>(() => ((SvgImage)image).Document);
		Assert.Throws<ArgumentException>(() => image.Save(new MemoryStream()));
		Assert.Throws<ArgumentException>(() => image.Clone());
		using Bitmap target = Canvas(10, 10);
		using Graphics g = Graphics.FromImage(target);
		Assert.Throws<ArgumentException>(() => g.DrawImage(image, 0, 0));
	}

	[Fact]
	public void TextureBrushUsesTheRaster()
	{
		using Image image = Load(SceneBytes);
		using TextureBrush brush = new(image);
		using Bitmap target = Canvas(40, 30);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.FillRectangle(brush, 0, 0, 40, 30);
		}

		using Bitmap expected = new(image);
		Assert.Equal(WithoutTransparentColor(Pixels(expected)), Pixels(target));
	}

#pragma warning disable SYSLIB0050 // the ISerializable implementation of Image is under test
	[Fact]
	public void SerializationRoundTripsToARaster()
	{
		using Image image = Load(SceneBytes);
		var info = new Runtime.Serialization.SerializationInfo(typeof(Bitmap), new Runtime.Serialization.FormatterConverter());
		((Runtime.Serialization.ISerializable)image).GetObjectData(info, default);
		Assert.Equal(SceneBytes, (byte[])info.GetValue("Data", typeof(byte[]))!);

		// deserialized as a bitmap of the rendered document.
		using Bitmap copy = (Bitmap)Activator.CreateInstance(
			typeof(Bitmap),
			Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic,
			null,
			[info, default(Runtime.Serialization.StreamingContext)],
			null)!;
		using Bitmap expected = new(image);
		Assert.Equal(Pixels(expected), Pixels(copy));
	}
#pragma warning restore SYSLIB0050

	[Fact]
	public void ExternalEntitiesAndResourcesAreNeverRead()
	{
		string secretPath = Path.Combine(Path.GetTempPath(), "sdm-svgimage-secret-" + Guid.NewGuid().ToString("N") + ".txt");
		File.WriteAllText(secretPath, "SECRET-MARKER");
		try
		{
			string uri = new Uri(secretPath).AbsoluteUri;
			string entity = $"<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"{uri}\">]><svg xmlns=\"http://www.w3.org/2000/svg\"><text>&x;</text></svg>";
			AssertNotRead(entity);

			string parameter = $"<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY % p SYSTEM \"{uri}\"> %p;]><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><text>a</text></svg>";
			AssertNotRead(parameter);

			string dtd = $"<?xml version=\"1.0\"?><!DOCTYPE svg SYSTEM \"{uri}\"><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"/>";
			using (Image image = Load(Encoding.UTF8.GetBytes(dtd)))
			{
				Assert.IsType<SvgImage>(image);
			}

			string href = $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"4\" height=\"4\"><image width=\"4\" height=\"4\" xlink:href=\"{uri}\"/><use xlink:href=\"{uri}#a\"/></svg>";
			using (Image image = Load(Encoding.UTF8.GetBytes(href)))
			{
				SvgImage svg = (SvgImage)image;
				Assert.Contains(svg.Document.Warnings, w => w.Message.Contains("no resource resolver", StringComparison.Ordinal));
			}
		}
		finally
		{
			File.Delete(secretPath);
		}
	}

	/// <summary>The document is rejected, or loads without the content of the external file.</summary>
	private static void AssertNotRead(string document)
	{
		try
		{
			using Image image = Load(Encoding.UTF8.GetBytes(document));
			string text = ((SvgImage)image).Document.Model.Root!.GetTextContent();
			Assert.DoesNotContain("SECRET-MARKER", text, StringComparison.Ordinal);
		}
		catch (ArgumentException e)
		{
			Assert.Equal("Parameter is not valid.", e.Message);
		}
	}

	[Fact]
	public void EntityExpansionBombIsRejectedQuickly()
	{
		StringBuilder bomb = new("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY a0 \"xxxxxxxxxx\">");
		for (int i = 1; i < 10; i++)
		{
			bomb.Append($"<!ENTITY a{i} \"&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};\">");
		}

		bomb.Append("]><svg xmlns=\"http://www.w3.org/2000/svg\"><text>&a9;</text></svg>");
		Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
		Assert.Throws<ArgumentException>(() => Load(Encoding.UTF8.GetBytes(bomb.ToString())));
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
	}

	[Fact]
	public void HugeDeclaredSizeLoadsButHasNoRaster()
	{
		using Image image = Load(Encoding.UTF8.GetBytes(SvgText("width=\"100000\" height=\"100000\"")));
		Assert.Equal(new Size(100000, 100000), image.Size);
		Assert.Throws<ArgumentException>(() => new Bitmap(image));

		// drawing renders vectors, so it needs no raster.
		using Bitmap target = Canvas(10, 10);
		using Graphics g = Graphics.FromImage(target);
		g.DrawImage(image, new Rectangle(0, 0, 10, 10));
	}
}
