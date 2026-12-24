// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary><see cref="ImageConverter"/> and <see cref="ImageFormatConverter"/> convert what System.Drawing.Common's do.</summary>
public sealed class ImageConverterTests
{
	[Fact]
	public void ConvertsFromIcon()
	{
		ImageConverter converter = new();
		Assert.True(converter.CanConvertFrom(typeof(Icon)));
		using Bitmap image = Assert.IsType<Bitmap>(converter.ConvertFrom(SystemIcons.Warning));
		using Bitmap expected = SystemIcons.Warning.ToBitmap();
		Assert.Equal(expected.Size, image.Size);
		Assert.Equal(expected.GetPixel(image.Width / 2, image.Height / 2), image.GetPixel(image.Width / 2, image.Height / 2));
	}

	[Fact]
	public void ConvertsFromAccessOleObject()
	{
		using Image image = (Image)new ImageConverter().ConvertFrom(OleObject("PBrush\0", Bmp()))!;
		Assert.Equal(new Size(3, 2), image.Size);
		Assert.Equal(Color.Red.ToArgb(), ((Bitmap)image).GetPixel(1, 1).ToArgb());
	}

	[Fact]
	public void OtherOrTruncatedOleObjectsAreNotImages()
	{
		ImageConverter converter = new();
		Assert.ThrowsAny<Exception>(() => converter.ConvertFrom(OleObject("Word.D\0", Bmp())));
		byte[] ole = OleObject("PBrush\0", Bmp());
		for (int length = 1; length < ole.Length - 8; length++)
		{
			byte[] part = ole.AsSpan(0, length).ToArray();
			Exception e = Assert.ThrowsAny<Exception>(() => converter.ConvertFrom(part));
			Assert.False(e is IndexOutOfRangeException or ArgumentOutOfRangeException, e.ToString());
		}
	}

	[Fact]
	public void PlainFilesStillConvert()
	{
		using Image image = (Image)new ImageConverter().ConvertFrom(Bmp())!;
		Assert.Equal(new Size(3, 2), image.Size);
	}

	[Fact]
	public void ImageFormatNamesConvertBothWays()
	{
		TypeConverter converter = new ImageFormatConverter();
		foreach (ImageFormat format in converter.GetStandardValues()!)
		{
			string text = converter.ConvertToString(format)!;
			Assert.Equal(format, converter.ConvertFromString(text));
			Assert.Equal(format, converter.ConvertFromString(text.ToLowerInvariant()));
		}

		Assert.Contains(ImageFormat.Heif, converter.GetStandardValues()!.Cast<ImageFormat>());
		Assert.Equal(ImageFormat.Webp, converter.ConvertFromString("Webp"));
		Assert.Throws<FormatException>(() => converter.ConvertFromString("Nothing"));
	}

	private static byte[] Bmp()
	{
		using Bitmap bitmap = new(3, 2, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.Red);
		}

		using MemoryStream stream = new();
		bitmap.Save(stream, ImageFormat.Bmp);
		return stream.ToArray();
	}

	private static byte[] OleObject(string className, byte[] data)
	{
		byte[] name = Encoding.ASCII.GetBytes("Bitmap Image\0"), type = Encoding.ASCII.GetBytes("Paint.Picture\0"), ole = Encoding.ASCII.GetBytes(className);
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		writer.Write((ushort)0x1C15);
		writer.Write((ushort)(20 + name.Length + type.Length));
		writer.Write(2);
		writer.Write((ushort)name.Length);
		writer.Write((ushort)type.Length);
		writer.Write((ushort)20);
		writer.Write((ushort)(20 + name.Length));
		writer.Write(-1);
		writer.Write(name);
		writer.Write(type);
		writer.Write(0x0501);
		writer.Write(2);
		writer.Write(ole.Length);
		writer.Write(ole);
		writer.Write(0);
		writer.Write(0);
		writer.Write(data.Length);
		writer.Write(data);
		writer.Write(new byte[8]); // the presentation and checksum that follow
		return stream.ToArray();
	}
}
