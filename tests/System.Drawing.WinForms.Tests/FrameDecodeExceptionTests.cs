// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// A file whose first frame is valid loads, and its other frames are decoded when they are used. A later frame that is
/// damaged reports the exception GDI+ reports for a frame it cannot read (<see cref="ExternalException"/>), with the
/// decoder's exception as the cause, and never the decoder's exception itself.
/// </summary>
public class FrameDecodeExceptionTests
{
	/// <summary>A two-page TIFF file whose second page says that it is 0 pixels wide.</summary>
	private static byte[] CreateTiffWithDamagedSecondPage()
	{
		ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
		using Bitmap first = new(8, 8, PixelFormat.Format32bppArgb);
		using Bitmap second = new(8, 8, PixelFormat.Format32bppArgb);
		first.SetPixel(0, 0, Color.Red);
		using MemoryStream stream = new();
		using (EncoderParameters start = new(1))
		{
			start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			first.Save(stream, codec, start);
		}

		using (EncoderParameters next = new(1))
		{
			next.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			first.SaveAdd(second, next);
		}

		using (EncoderParameters flush = new(1))
		{
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			first.SaveAdd(flush);
		}

		// TIFF 6.0, section 2: the header holds the offset of the first image file directory; a directory is a count of
		// 12-byte entries (tag, type, count, value) followed by the offset of the next directory.
		byte[] file = stream.ToArray();
		bool little = file[0] == (byte)'I';
		ushort U16(int at) => little ? BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at)) : BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at));
		int U32(int at) => (int)(little ? BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at)) : BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at)));
		int firstDirectory = U32(4);
		int secondDirectory = U32(firstDirectory + 2 + (U16(firstDirectory) * 12));
		Assert.NotEqual(0, secondDirectory);
		for (int i = 0, entry = secondDirectory + 2; i < U16(secondDirectory); i++, entry += 12)
		{
			if (U16(entry) == 256)
			{
				// ImageWidth: the value is in the entry itself.
				file.AsSpan(entry + 8, 4).Clear();
				return file;
			}
		}

		throw new InvalidOperationException("The second page has no ImageWidth.");
	}

	[Fact]
	public void SelectingADamagedTiffPageThrowsExternalException()
	{
		using MemoryStream stream = new(CreateTiffWithDamagedSecondPage());
		using Image image = Image.FromStream(stream);
		Assert.Equal(2, image.GetFrameCount(FrameDimension.Page));

		ExternalException thrown = Assert.ThrowsAny<ExternalException>(() => image.SelectActiveFrame(FrameDimension.Page, 1));
		Assert.IsType<InvalidDataException>(thrown.InnerException);
	}

	[Fact]
	public void TheImageStaysOnItsFrameAfterADamagedOne()
	{
		using MemoryStream stream = new(CreateTiffWithDamagedSecondPage());
		using Bitmap bitmap = new(stream);
		Assert.ThrowsAny<ExternalException>(() => bitmap.SelectActiveFrame(FrameDimension.Page, 1));

		// The first page is still the active one, and can be read, selected again and saved.
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(0, bitmap.SelectActiveFrame(FrameDimension.Page, 0));
		using MemoryStream png = new();
		bitmap.Save(png, ImageFormat.Png);
		Assert.NotEqual(0, png.Length);
	}

	[Fact]
	public void SavingEveryPageOfAFileWithADamagedPageThrowsExternalException()
	{
		using MemoryStream stream = new(CreateTiffWithDamagedSecondPage());
		using Image image = Image.FromStream(stream);
		using MemoryStream pdf = new();

		// Saving as PDF writes one page per frame, so it decodes the damaged one.
		ExternalException thrown = Assert.ThrowsAny<ExternalException>(() => image.Save(pdf, ImageFormat.Pdf));
		Assert.IsType<InvalidDataException>(thrown.InnerException);
	}
}
