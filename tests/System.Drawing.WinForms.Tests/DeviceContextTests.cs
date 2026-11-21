// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class DeviceContextTests
{
	public static TheoryData<int> DrawableFormats() => new()
	{
		(int)PixelFormat.Format24bppRgb,
		(int)PixelFormat.Format32bppRgb,
		(int)PixelFormat.Format32bppArgb,
		(int)PixelFormat.Format32bppPArgb,
		(int)PixelFormat.Format48bppRgb,
		(int)PixelFormat.Format64bppArgb,
		(int)PixelFormat.Format64bppPArgb,
	};

	[Theory]
	[MemberData(nameof(DrawableFormats))]
	public void NearestColorIsTheColorItself(int format)
	{
		using Bitmap bitmap = new(4, 4, (PixelFormat)format);
		using Graphics g = Graphics.FromImage(bitmap);
		foreach (Color color in new[] { Color.Red, Color.FromArgb(12, 34, 56), Color.FromArgb(100, 200, 150, 50), Color.Transparent })
		{
			Color nearest = g.GetNearestColor(color);
			Assert.Equal(color.ToArgb(), nearest.ToArgb());
			Assert.False(nearest.IsNamedColor);
		}
	}

	// GDI+ goldens misc/get-nearest-color-16bpprgb555 and -565: quantized (high bits kept, not replicated) and opaque.
	[Theory]
	[InlineData((int)PixelFormat.Format16bppRgb555, unchecked((int)0xFFFF0000), unchecked((int)0xFFF80000))]
	[InlineData((int)PixelFormat.Format16bppRgb555, unchecked((int)0x64C89632), unchecked((int)0xFFC89030))]
	[InlineData((int)PixelFormat.Format16bppRgb555, 0x000A141E, unchecked((int)0xFF081018))]
	[InlineData((int)PixelFormat.Format16bppRgb555, unchecked((int)0xFF7B4DC9), unchecked((int)0xFF7848C8))]
	[InlineData((int)PixelFormat.Format16bppRgb565, unchecked((int)0xFFFF0000), unchecked((int)0xFFF80000))]
	[InlineData((int)PixelFormat.Format16bppRgb565, unchecked((int)0x64C89632), unchecked((int)0xFFC89430))]
	[InlineData((int)PixelFormat.Format16bppRgb565, 0x000A141E, unchecked((int)0xFF081418))]
	[InlineData((int)PixelFormat.Format16bppRgb565, unchecked((int)0xFF7B4DC9), unchecked((int)0xFF784CC8))]
	public void NearestColorOn16BppIsQuantizedAndOpaque(int format, int argb, int expected)
	{
		using Bitmap bitmap = new(4, 4, (PixelFormat)format);
		using Graphics g = Graphics.FromImage(bitmap);
		Color nearest = g.GetNearestColor(Color.FromArgb(argb));
		Assert.Equal(expected, nearest.ToArgb());
		Assert.False(nearest.IsNamedColor);
	}

	[Theory]
	[InlineData((int)PixelFormat.Format8bppIndexed)]
	[InlineData((int)PixelFormat.Format4bppIndexed)]
	[InlineData((int)PixelFormat.Format1bppIndexed)]
	public void IndexedTargetsHaveNoGraphics(int format)
	{
		using Bitmap bitmap = new(4, 4, (PixelFormat)format);
		Assert.Throws<ArgumentException>(() => Graphics.FromImage(bitmap));
	}

	[Fact]
	public void NearestColorOnADisposedGraphicsThrows()
	{
		using Bitmap bitmap = new(4, 4);
		Graphics g = Graphics.FromImage(bitmap);
		g.Dispose();
		Assert.Throws<ArgumentException>(() => g.GetNearestColor(Color.Red));
	}

	[Fact]
	public void GraphicsIsADeviceContext()
	{
		using Bitmap bitmap = new(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		IDeviceContext dc = g;
		Assert.True(typeof(IDisposable).IsAssignableFrom(typeof(IDeviceContext)));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Throws<PlatformNotSupportedException>(() => dc.GetHdc());
			Assert.Throws<PlatformNotSupportedException>(() => g.GetHdc());
		}

		// Nothing to release: no exception.
		dc.ReleaseHdc();
		g.ReleaseHdc(IntPtr.Zero);
		g.ReleaseHdcInternal(IntPtr.Zero);
		dc.Dispose();
		Assert.Throws<ArgumentException>(() => g.GetNearestColor(Color.Red));
	}
}
