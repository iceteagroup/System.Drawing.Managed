// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>Animated PNG and WebP, JPEG 2000, Photoshop and camera raw files through the public API.</summary>
public class ImageFormatsBeyondGdiPlusTests
{
	private const int FrameDelay = 0x5100;
	private const int LoopCount = 0x5101;

	[Fact]
	public void SaveAddWritesAnAnimatedPng()
	{
		byte[] file = CreateAnimation();
		using Bitmap image = new(new MemoryStream(file));
		Assert.Equal(ImageFormat.Png, image.RawFormat);
		Assert.Equal(FrameDimension.Time.Guid, Assert.Single(image.FrameDimensionsList));
		Assert.Equal(3, image.GetFrameCount(FrameDimension.Time));
		Assert.True(ImageAnimator.CanAnimate(image));
		Assert.Equal(new[] { 10, 20, 30 }, Delays(image));
		Assert.Equal(2, image.GetPropertyItem(LoopCount)!.Value![0]);
		Assert.Equal(Color.Red.ToArgb(), image.GetPixel(1, 1).ToArgb());
		image.SelectActiveFrame(FrameDimension.Time, 2);
		Assert.Equal(Color.Blue.ToArgb(), image.GetPixel(1, 1).ToArgb());
		image.SelectActiveFrame(FrameDimension.Time, 1);
		Assert.Equal(Color.Lime.ToArgb(), image.GetPixel(1, 1).ToArgb());
	}

	[Fact]
	public void SavingAnAnimatedPngKeepsItsFrames()
	{
		using Bitmap image = new(new MemoryStream(CreateAnimation()));
		using MemoryStream stream = new();
		image.Save(stream, ImageFormat.Png);
		using Bitmap again = new(new MemoryStream(stream.ToArray()));
		Assert.Equal(new[] { 10, 20, 30 }, Delays(again));
		again.SelectActiveFrame(FrameDimension.Time, 2);
		Assert.Equal(Color.Blue.ToArgb(), again.GetPixel(0, 0).ToArgb());

		// Another format takes the active frame.
		using MemoryStream bmp = new();
		again.Save(bmp, ImageFormat.Bmp);
		using Bitmap frame = new(new MemoryStream(bmp.ToArray()));
		Assert.Equal(Color.Blue.ToArgb(), frame.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void WithoutDelaysMultiFrameWritesAPngAtOnce()
	{
		using Bitmap bitmap = Solid(Color.Red);
		using MemoryStream stream = new();
		using EncoderParameters start = Flag(EncoderValue.MultiFrame);
		bitmap.Save(stream, PngCodec(), start);
		using Bitmap image = new(new MemoryStream(stream.ToArray()));
		Assert.Equal(1, image.GetFrameCount(FrameDimension.Page));
	}

	[Fact]
	public void AnAnimatedWebPPlaysAndKeepsItsDelays()
	{
		// 200, 33 and 3 ms, two plays.
		using Image image = Image.FromFile(Path.Combine(Path.GetDirectoryName(SourceFile())!, "..", "System.Drawing.Engine.Tests", "Codecs", "WebP", "animation.webp"));
		Assert.Equal(FrameDimension.Time.Guid, Assert.Single(image.FrameDimensionsList));
		Assert.Equal(3, image.GetFrameCount(FrameDimension.Time));
		Assert.True(ImageAnimator.CanAnimate(image));
		Assert.Equal(new[] { 20, 3, 1 }, Delays(image));
		Assert.Equal(2, image.GetPropertyItem(LoopCount)!.Value![0]);
		image.SelectActiveFrame(FrameDimension.Time, 1);
		Assert.Equal(Color.Lime.ToArgb(), ((Bitmap)image).GetPixel(3, 3).ToArgb());

		// Saved again, the delays are exact, except one that was changed.
		Assert.Equal(new[] { 200, 33, 3 }, SavedWebPDelays(image));
		image.SetPropertyItem(Property(FrameDelay, 4, new[] { 20, 50, 1 }.SelectMany(BitConverter.GetBytes).ToArray()));
		Assert.Equal(new[] { 200, 500, 3 }, SavedWebPDelays(image));
	}

	[Theory]
	[InlineData("lossy.jxl", PixelFormat.Format24bppRgb, 1)]
	[InlineData("lossless-alpha.jxl", PixelFormat.Format32bppArgb, 1)]
	[InlineData("animation.jxl", PixelFormat.Format24bppRgb, 4)]
	public void JpegXlLoads(string name, PixelFormat format, int frames)
	{
		using Image image = Image.FromFile(Path.Combine(Path.GetDirectoryName(SourceFile())!, "..", "System.Drawing.Engine.Tests", "Codecs", "Jxl", name));
		Assert.Equal(format, image.PixelFormat);
		Assert.Equal(ImageFormat.JpegXl, image.RawFormat);
		Assert.Equal("JpegXl", image.RawFormat.ToString());
		Assert.Equal(frames, image.GetFrameCount(frames > 1 ? FrameDimension.Time : FrameDimension.Page));
	}

	[Theory]
	[InlineData("alpha.jp2", PixelFormat.Format32bppArgb)]
	[InlineData("codestream.j2k", PixelFormat.Format24bppRgb)]
	public void Jpeg2000Loads(string name, PixelFormat format)
	{
		using Image image = Image.FromFile(Path.Combine(Path.GetDirectoryName(SourceFile())!, "..", "System.Drawing.Engine.Tests", "Codecs", "Jpeg2000", name));
		Assert.Equal((61, 47, format), (image.Width, image.Height, image.PixelFormat));
		Assert.Equal(ImageFormat.Jpeg2000, image.RawFormat);
		Assert.Equal("Jpeg2000", image.RawFormat.ToString());
	}

	[Fact]
	public void PhotoshopFilesLoad()
	{
		// 2 x 1 pixels, RGB, 8 bits, uncompressed: red and blue.
		byte[] file = Convert.FromHexString("384250530001" + "000000000000" + "0003" + "00000001" + "00000002" + "0008" + "0003" + "00000000" + "00000000" + "00000000" + "0000" + "FF00" + "0000" + "00FF");
		using Bitmap image = new(new MemoryStream(file));
		Assert.Equal(ImageFormat.Psd, image.RawFormat);
		Assert.Equal((Color.Red.ToArgb(), Color.Blue.ToArgb()), (image.GetPixel(0, 0).ToArgb(), image.GetPixel(1, 0).ToArgb()));
		Assert.ThrowsAny<Exception>(() => new Bitmap(new MemoryStream(file, 0, file.Length - 1)));
	}

	[Fact]
	public void ACameraRawFileShowsItsPreview()
	{
		using Bitmap photo = new(40, 24, PixelFormat.Format24bppRgb);
		using MemoryStream jpeg = new();
		photo.Save(jpeg, ImageFormat.Jpeg);

		// A DNG with one directory: compression JPEG, make, preview, orientation, size and DNGVersion.
		(ushort Tag, ushort Type, uint Count, uint Value)[] entries =
		{
			(259, 3, 1, 7), (271, 2, 4, 0x00676D49), (273, 4, 1, 86), (274, 3, 1, 6), (279, 4, 1, (uint)jpeg.Length), (0xC612, 1, 4, 0x00000401),
		};
		using MemoryStream raw = new();
		using BinaryWriter writer = new(raw);
		writer.Write(0x002A4949);
		writer.Write(8);
		writer.Write((ushort)entries.Length);
		foreach ((ushort tag, ushort type, uint count, uint value) in entries)
		{
			writer.Write(tag);
			writer.Write(type);
			writer.Write(count);
			writer.Write(value);
		}

		writer.Write(0);
		Assert.Equal(86, raw.Length);
		writer.Write(jpeg.ToArray());
		raw.Position = 0;
		using Image image = Image.FromStream(raw);
		Assert.Equal((40, 24), (image.Width, image.Height));
		Assert.Equal(ImageFormat.Jpeg, image.RawFormat);
		Assert.Equal(6, image.GetPropertyItem(274)!.Value![0]);
		Assert.Equal("Img\0"u8.ToArray(), image.GetPropertyItem(271)!.Value);
	}

	private static string SourceFile([CallerFilePath] string path = "") => path;

	private static byte[] CreateAnimation()
	{
		using Bitmap red = Solid(Color.Red), lime = Solid(Color.Lime), blue = Solid(Color.Blue);
		red.SetPropertyItem(Property(FrameDelay, 4, new[] { 10, 20, 30 }.SelectMany(BitConverter.GetBytes).ToArray()));
		red.SetPropertyItem(Property(LoopCount, 3, new byte[] { 2, 0 }));
		using MemoryStream stream = new();
		using (EncoderParameters start = Flag(EncoderValue.MultiFrame))
		{
			red.Save(stream, PngCodec(), start);
		}

		using (EncoderParameters next = Flag(EncoderValue.FrameDimensionTime))
		{
			red.SaveAdd(lime, next);
			red.SaveAdd(blue, next);
		}

		using (EncoderParameters flush = Flag(EncoderValue.Flush))
		{
			red.SaveAdd(flush);
		}

		return stream.ToArray();
	}

	private static Bitmap Solid(Color color)
	{
		Bitmap bitmap = new(6, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(color);
		return bitmap;
	}

	private static PropertyItem Property(int id, short type, byte[] value)
	{
		PropertyItem item = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
		(item.Id, item.Type, item.Len, item.Value) = (id, type, value.Length, value);
		return item;
	}

	/// <summary>Saves an animation as WebP and returns the durations of its ANMF chunks in milliseconds.</summary>
	private static int[] SavedWebPDelays(Image image)
	{
		using MemoryStream stream = new();
		image.Save(stream, ImageFormat.Webp);
		byte[] file = stream.ToArray();
		List<int> delays = new();
		for (int i = 12; i + 8 <= file.Length;)
		{
			int size = BitConverter.ToInt32(file, i + 4);
			if (file.AsSpan(i, 4).SequenceEqual("ANMF"u8))
			{
				delays.Add(file[i + 20] | (file[i + 21] << 8) | (file[i + 22] << 16));
			}

			i += 8 + size + (size & 1);
		}

		return delays.ToArray();
	}

	private static int[] Delays(Image image)
	{
		byte[] value = image.GetPropertyItem(FrameDelay)!.Value!;
		return Enumerable.Range(0, value.Length / 4).Select(i => BitConverter.ToInt32(value, i * 4)).ToArray();
	}

	private static ImageCodecInfo PngCodec() => ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Png.Guid);

	private static EncoderParameters Flag(EncoderValue value)
	{
		EncoderParameters parameters = new(1);
		parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)value);
		return parameters;
	}
}
