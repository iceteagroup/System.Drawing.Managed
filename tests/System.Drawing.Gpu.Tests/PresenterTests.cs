// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Pictures that stay on the GPU up to the screen (<see cref="WindowPresenter"/>).</summary>
public class PresenterTests : GpuTest
{
	private const int Width = 320;
	private const int Height = 240;

	[Fact]
	public void PixelsInMemoryAreNotShown()
	{
		using Bitmap bitmap = new(Width, Height);
		using WindowPresenter presenter = WindowPresenter.ForMetalLayer(1, opaque: true);
		Assert.False(WindowPresenter.CanPresent(bitmap));
		Assert.Equal(PresentResult.InMemory, presenter.TryPresent(bitmap));
		Assert.False(WindowPresenter.TryMovePixels(bitmap, new Rectangle(0, 0, 50, 50), 1, 1));
	}

	[Theory]
	[InlineData(0, 17)]
	[InlineData(0, -40)]
	[InlineData(23, 0)]
	[InlineData(-5, 9)]
	[InlineData(0, 500)]
	public void MovedPixelsAreThoseOfTheProcessor(int dx, int dy)
	{
		Rectangle area = new(20, 30, 200, 150);
		using Bitmap expected = Draw(GpuMode.Off);
		using Bitmap before = (Bitmap)expected.Clone();
		for (int y = area.Top; y < area.Bottom; y++)
		{
			for (int x = area.Left; x < area.Right; x++)
			{
				if (area.Contains(x - dx, y - dy))
				{
					expected.SetPixel(x, y, before.GetPixel(x - dx, y - dy));
				}
			}
		}

		Start();
		using Bitmap actual = Draw(GpuMode.Full);
		Assert.True(WindowPresenter.CanPresent(actual));
		Assert.True(WindowPresenter.TryMovePixels(actual, area, dx, dy));
		Assert.True(WindowPresenter.CanPresent(actual));
		Assert.Equal(Pixels(expected), Pixels(actual));
		Assert.False(WindowPresenter.CanPresent(actual));
	}

	[Fact]
	public void AWindowShowsAPartOfThePicture()
	{
		using Bitmap bitmap = new(Width, Height);
		using WindowPresenter presenter = WindowPresenter.ForWin32Window(1, opaque: false);
		Assert.Equal(PresentResult.InMemory, presenter.TryPresent(bitmap, new Rectangle(8, 0, Width - 16, Height - 8)));
		Assert.Throws<ArgumentOutOfRangeException>(() => presenter.TryPresent(bitmap, new Rectangle(8, 0, Width, Height)));
		Assert.Throws<ArgumentOutOfRangeException>(() => presenter.TryPresent(bitmap, Rectangle.Empty));
		this.ShowInWindow(new Rectangle(8, 3, Width - 16, Height - 8));
	}

	[Fact]
	public void MemoryOfTheCallerWaitsForTheLockOnceAWindowShowsTheBitmap()
	{
		Start();
		int[] memory = new int[Width * Height];
		GCHandle handle = GCHandle.Alloc(memory, GCHandleType.Pinned);
		try
		{
			using Bitmap bitmap = new(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, handle.AddrOfPinnedObject());
			Fill(bitmap, Color.Red);
			Assert.Equal(Color.Red.ToArgb(), memory[0]);
			Assert.False(WindowPresenter.CanPresent(bitmap));

			Fill(bitmap, Color.Lime);
			Assert.True(WindowPresenter.CanPresent(bitmap));
			Assert.Equal(Color.Red.ToArgb(), memory[0]);
			Assert.Equal(Color.Lime.ToArgb(), Pixels(bitmap, PixelFormat.Format32bppPArgb)[^1]);
			Assert.Equal(Color.Lime.ToArgb(), memory[0]);
		}
		finally
		{
			handle.Free();
		}

		static void Fill(Bitmap bitmap, Color color)
		{
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.SetGpuMode(GpuMode.Full);
			using SolidBrush brush = new(color);
			graphics.FillRectangle(brush, 0, 0, Width, Height);
		}
	}

	[Fact]
	public void AWindowShowsThePicture() => this.ShowInWindow(new Rectangle(0, 0, Width, Height));

	private void ShowInWindow(Rectangle area)
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || Environment.GetEnvironmentVariable("DISPLAY") is not { Length: > 0 })
		{
			return;
		}

		Start();
		nint display = XOpenDisplay(null);
		if (display == 0)
		{
			return;
		}

		nint window = XCreateSimpleWindow(display, XDefaultRootWindow(display), 0, 0, (uint)area.Width, (uint)area.Height, 0, 0, 0);
		XMapWindow(display, window);
		XSync(display, 0);
		try
		{
			using WindowPresenter presenter = WindowPresenter.ForX11Window(display, window, opaque: true);
			using Bitmap bitmap = Draw(GpuMode.Full);
			for (int frame = 0; frame < 5; frame++)
			{
				WindowPresenter.TryMovePixels(bitmap, new Rectangle(0, 0, Width, Height), 0, 7);
				Assert.Equal(PresentResult.Shown, presenter.TryPresent(bitmap, area));
				Assert.True(WindowPresenter.CanPresent(bitmap));
				Thread.Sleep(50);
			}

			int[] seen = Screen(display, window, area.Size);
			using Bitmap part = bitmap.Clone(area, PixelFormat.Format32bppArgb);
			Assert.Equal(Pixels(part).Select(p => p & 0xFFFFFF), seen.Select(p => p & 0xFFFFFF));
			Assert.Equal(PresentResult.InMemory, presenter.TryPresent(bitmap));
		}
		finally
		{
			XDestroyWindow(display, window);
			XCloseDisplay(display);
		}
	}

	[Fact]
	public void AutoLeavesABlurOnTheGpu()
	{
		using Bitmap expected = Draw(GpuMode.Off), actual = Draw(GpuMode.Off);
		ImageEffects.GaussianBlur(expected, new Rectangle(0, 0, Width, Height), 9);
		ImageEffects.GaussianBlur(expected, new Rectangle(0, 0, Width, Height), 4);
		Start();
		GpuAcceleration.Mode = GpuMode.Auto;
		ImageEffects.GaussianBlur(actual, new Rectangle(0, 0, Width, Height), 9);
		Assert.True(WindowPresenter.CanPresent(actual));
		ImageEffects.GaussianBlur(actual, new Rectangle(0, 0, Width, Height), 4);
		Assert.True(WindowPresenter.CanPresent(actual));
		AssertClose(expected, actual);
		Assert.False(WindowPresenter.CanPresent(actual));
	}

	[Fact]
	public void AutoLeavesAnImageOnTheGpuOnlyForAWindow()
	{
		using Bitmap photo = Picture(1000, 800);
		using Bitmap expected = Draw(GpuMode.Off), actual = Draw(GpuMode.Off);
		Zoom(expected);
		Start();
		GpuAcceleration.Mode = GpuMode.Auto;
		using (Bitmap other = Draw(GpuMode.Off))
		{
			GpuAcceleration.Mode = GpuMode.Auto;
			Zoom(other);
			Assert.False(WindowPresenter.CanPresent(other));
			AssertClose(expected, other);
		}

		Assert.False(WindowPresenter.CanPresent(actual));
		Zoom(actual);
		Assert.True(WindowPresenter.CanPresent(actual));
		AssertClose(expected, actual);

		void Zoom(Bitmap bitmap)
		{
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
			graphics.DrawImage(photo, new Rectangle(-30, -20, 370, 280));
		}
	}

	[Fact]
	public void AutoStopsKeepingWhatIsRead()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Auto;
		using Bitmap bitmap = Draw(GpuMode.Off);
		GpuAcceleration.Mode = GpuMode.Auto;
		int kept = 0;
		for (int i = 0; i < 20; i++)
		{
			ImageEffects.GaussianBlur(bitmap, new Rectangle(0, 0, Width, Height), 5);
			kept += WindowPresenter.CanPresent(bitmap) ? 1 : 0;
			bitmap.GetPixel(3, 3);
		}

		Assert.Equal(4, kept);
	}

	[Fact]
	public void OffChangesNothing()
	{
		Start();
		using Bitmap bitmap = Draw(GpuMode.Off);
		GpuAcceleration.Mode = GpuMode.Off;
		Assert.False(WindowPresenter.CanPresent(bitmap));
		ImageEffects.GaussianBlur(bitmap, new Rectangle(0, 0, Width, Height), 5);
		Assert.False(WindowPresenter.CanPresent(bitmap));
	}

	[Fact]
	public void LostPixelsAreReportedOnce()
	{
		Start();
		using Bitmap bitmap = Draw(GpuMode.Full);
		using WindowPresenter presenter = WindowPresenter.ForX11Window(1, 1, opaque: true);
		GpuEngine.Instance.LoseDeviceForTests();
		Assert.True(WindowPresenter.CanPresent(bitmap));
		Assert.Equal(PresentResult.PixelsLost, presenter.TryPresent(bitmap));
		Assert.Equal(PresentResult.InMemory, presenter.TryPresent(bitmap));
	}

	private static void AssertClose(Bitmap expected, Bitmap actual)
	{
		int[] a = Pixels(expected, PixelFormat.Format32bppPArgb), b = Pixels(actual, PixelFormat.Format32bppPArgb);
		for (int i = 0; i < a.Length; i++)
		{
			for (int shift = 0; shift < 32; shift += 8)
			{
				Assert.InRange(((a[i] >> shift) & 255) - ((b[i] >> shift) & 255), -2, 2);
			}
		}
	}

	private static Bitmap Draw(GpuMode mode)
	{
		Bitmap bitmap = new(Width, Height, PixelFormat.Format32bppArgb);
		GpuMode before = GpuAcceleration.Mode;
		GpuAcceleration.Mode = mode;
		try
		{
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.Clear(Color.White);
			for (int i = 0; i < 40; i++)
			{
				using SolidBrush brush = new(Color.FromArgb(255, i * 6, 255 - (i * 5), (i * 37) & 255));
				graphics.FillRectangle(brush, (i % 8) * 40, (i / 8) * 48, 33, 41);
			}
		}
		finally
		{
			GpuAcceleration.Mode = before;
		}

		return bitmap;
	}

	private static int[] Pixels(Bitmap bitmap, PixelFormat format = PixelFormat.Format32bppArgb)
	{
		int[] pixels = new int[bitmap.Width * bitmap.Height];
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, format);
		Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
		bitmap.UnlockBits(data);
		return pixels;
	}

	private static int[] Screen(nint display, nint window, Size size)
	{
		nint image = XGetImage(display, window, 0, 0, (uint)size.Width, (uint)size.Height, unchecked((nuint)(-1)), 2);
		int[] pixels = new int[size.Width * size.Height];
		for (int i = 0; i < pixels.Length; i++)
		{
			pixels[i] = (int)XGetPixel(image, i % size.Width, i / size.Width);
		}

		return pixels;
	}

	[DllImport("libX11.so.6")]
	private static extern nint XOpenDisplay(string? name);

	[DllImport("libX11.so.6")]
	private static extern nint XDefaultRootWindow(nint display);

	[DllImport("libX11.so.6")]
	private static extern nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColor, nuint background);

	[DllImport("libX11.so.6")]
	private static extern int XMapWindow(nint display, nint window);

	[DllImport("libX11.so.6")]
	private static extern int XSync(nint display, int discard);

	[DllImport("libX11.so.6")]
	private static extern nint XGetImage(nint display, nint drawable, int x, int y, uint width, uint height, nuint planes, int format);

	[DllImport("libX11.so.6")]
	private static extern nuint XGetPixel(nint image, int x, int y);

	[DllImport("libX11.so.6")]
	private static extern int XDestroyWindow(nint display, nint window);

	[DllImport("libX11.so.6")]
	private static extern int XCloseDisplay(nint display);
}
