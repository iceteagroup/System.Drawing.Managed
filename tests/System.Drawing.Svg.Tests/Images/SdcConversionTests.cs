// Copyright (c) Ice Tea Group LLC.

// The casts exist only in SDM's netX.0-windows builds (SDC_INTEROP): this project adds net10.0-windows on Windows.
#if WINDOWS
extern alias sdc;

using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Text;
using Xunit;
using Gdi = sdc::System.Drawing;

namespace System.Drawing.Svg.Tests.Images;

/// <summary>
/// Conversions between SDM and System.Drawing.Common images and fonts (the implicit operators). System.Drawing.Common
/// runs only on Windows, so these tests do nothing elsewhere; the Windows workflow runs them (net10.0-windows).
/// </summary>
public class SdcConversionTests
{
	private const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="40" height="20"><rect width="40" height="20" fill="#ff0000"/></svg>""";

	[Fact]
	public void SvgImageConvertsToGdiImage()
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		using Image svg = Image.FromStream(new MemoryStream(Encoding.UTF8.GetBytes(Svg)));
		Assert.IsType<SvgImage>(svg);

		Gdi.Image gdi = svg;
		Assert.Equal(40, gdi.Width);
		Assert.Equal(20, gdi.Height);
		Assert.Equal(Gdi.Imaging.ImageFormat.Png.Guid, gdi.RawFormat.Guid);
		using var bmp = new Gdi.Bitmap(gdi);
		Assert.Equal(unchecked((int)0xFFFF0000), bmp.GetPixel(20, 10).ToArgb());
	}

	[Fact]
	public void BitmapRoundTripsThroughGdiImage()
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		using var bitmap = new Bitmap(8, 4);
		bitmap.SetPixel(3, 2, Color.FromArgb(255, 10, 200, 30));
		Gdi.Image gdi = bitmap;
		Assert.Equal(8, gdi.Width);

		Image back = (Gdi.Image)new Gdi.Bitmap(gdi);
		using var copy = new Bitmap(back);
		Assert.Equal(Color.FromArgb(255, 10, 200, 30).ToArgb(), copy.GetPixel(3, 2).ToArgb());
	}

	[Fact]
	public void InMemoryGdiBitmapConvertsToImage()
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		// A System.Drawing.Common bitmap created in memory has the raw format MemoryBmp (no GDI+ encoder).
		using var gdi = new Gdi.Bitmap(6, 3);
		gdi.SetPixel(1, 1, Color.FromArgb(255, 1, 2, 3));
		Image image = gdi;
		using var copy = new Bitmap(image);
		Assert.Equal(6, copy.Width);
		Assert.Equal(Color.FromArgb(255, 1, 2, 3).ToArgb(), copy.GetPixel(1, 1).ToArgb());
	}

	[Fact]
	public void FontRoundTripsThroughGdiFont()
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		using var font = new Font("Arial", 12, FontStyle.Bold);
		Gdi.Font? gdi = font;
		Assert.NotNull(gdi);
		Assert.Equal(12, gdi!.Size);
		Assert.True(gdi.Bold);

		Font back = gdi;
		Assert.Equal(12, back.Size);
		Assert.Equal(FontStyle.Bold, back.Style);
	}
}
#endif
