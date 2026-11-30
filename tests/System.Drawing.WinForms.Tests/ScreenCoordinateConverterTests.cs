// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Interop.Screen;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// <c>CopyFromScreen</c> with a <see cref="ScreenCoordinateConverter"/>: the source in the host's coordinates, mapped
/// to the platform's, captured there and resampled (nearest neighbour) to the size of the block. The fake screen is
/// <see cref="ScreenCapture.BackendOverride"/>, whose pixel at (x, y) is <c>PatternBackend.Pixel(x, y)</c>.
/// </summary>
[Collection(nameof(ScreenCaptureCollection))]
public sealed class ScreenCoordinateConverterTests : IDisposable
{
	private const uint Untouched = 0xFF102030;

	private readonly ITestOutputHelper output;

	public ScreenCoordinateConverterTests(ITestOutputHelper output) => this.output = output;

	public void Dispose()
	{
		ScreenCapture.BackendOverride = null;
		ScreenCoordinateConverter.Current = null;
	}

	[Fact]
	public void WithoutAConverterTheSourceIsThePlatforms()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = CopyFromScreenTests.Filled(16, 16, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.CopyFromScreen(new Point(30, 40), new Point(2, 3), new Size(5, 4));
		}

		Assert.Equal(new[] { new Rectangle(30, 40, 5, 4) }, backend.Requests);
		AssertPixels(bitmap, new Rectangle(2, 3, 5, 4), (x, y) => (30 + x, 40 + y));
	}

	[Fact]
	public void AConverterThatKeepsTheSizeMovesTheSource()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Offset(100, -50);
		using Bitmap bitmap = CopyFromScreenTests.Filled(16, 16, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.CopyFromScreen(10, 60, 0, 0, new Size(6, 6));
		}

		Assert.Equal(new[] { new Rectangle(110, 10, 6, 6) }, backend.Requests);
		AssertPixels(bitmap, new Rectangle(0, 0, 6, 6), (x, y) => (110 + x, 10 + y));
	}

	[Fact]
	public void TwiceTheScaleCapturesTheDoubledRectangleAndPicksExactPixels()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Scale(2);
		using Bitmap bitmap = CopyFromScreenTests.Filled(16, 16, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.CopyFromScreen(new Point(10, 20), new Point(1, 2), new Size(5, 4));
		}

		// The block is 5 x 4 pixels of the bitmap; the screen pixel under the center of pixel i is 2i + 1.
		Rectangle request = Assert.Single(backend.Requests);
		Assert.Equal(new Rectangle(21, 41, 9, 7), request);
		AssertPixels(bitmap, new Rectangle(1, 2, 5, 4), (x, y) => (20 + (2 * x) + 1, 40 + (2 * y) + 1));
		AssertUntouchedOutside(bitmap, new Rectangle(1, 2, 5, 4));
	}

	[Fact]
	public void OneAndAHalfTheScaleRoundsTheCornersAndKeepsTheBlockSize()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Scale(1.5);
		using Bitmap bitmap = CopyFromScreenTests.Filled(16, 16, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			// (1000, 600) at 150 % is (1500, 900); the corner (1007, 605) is (1510.5, 907.5), rounded to even: (1510, 908).
			g.CopyFromScreen(new Point(1000, 600), Point.Empty, new Size(7, 5));
		}

		Rectangle platform = Rectangle.FromLTRB(1500, 900, 1510, 908);
		Assert.Equal(platform, ScreenCoordinateConverter.Current!.ToPlatform(new Rectangle(1000, 600, 7, 5)));
		AssertPixels(bitmap, new Rectangle(0, 0, 7, 5), (x, y) => (1500 + Sample(x, 7, 10), 900 + Sample(y, 5, 8)));
		AssertUntouchedOutside(bitmap, new Rectangle(0, 0, 7, 5));

		static int Sample(int i, int n, int m) => (int)Math.Floor((i + 0.5) * m / n);
	}

	[Fact]
	public void TheCursorPickerReadsTheScreenPixelUnderTheCursor()
	{
		// At 150 % the cursor at logical (1000, 600) is physical (1500, 900): a 1 x 1 block reads a pixel of the
		// physical 2 x 2 (rounded 1.5 x 1.5) area of that logical pixel, never physical (1000, 600).
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Scale(1.5);
		using Bitmap bitmap = CopyFromScreenTests.Filled(1, 1, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.CopyFromScreen(new Point(1000, 600), Point.Empty, new Size(1, 1));
		}

		Rectangle request = Assert.Single(backend.Requests);
		Assert.InRange(request.X, 1500, 1501);
		Assert.InRange(request.Y, 900, 901);
		Assert.Equal(CopyFromScreenTests.PatternBackend.Pixel(request.X, request.Y), (uint)bitmap.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void NegativeCoordinatesMapThroughTheConverter()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Scale(2);
		using Bitmap bitmap = CopyFromScreenTests.Filled(8, 8, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			// A monitor left of and above the primary one.
			g.CopyFromScreen(new Point(-100, -20), Point.Empty, new Size(4, 4));
		}

		Rectangle request = Assert.Single(backend.Requests);
		Assert.Equal(new Rectangle(-199, -39, 7, 7), request);
		AssertPixels(bitmap, new Rectangle(0, 0, 4, 4), (x, y) => (-200 + (2 * x) + 1, -40 + (2 * y) + 1));
	}

	[Fact]
	public void OnlyThePartInTheBitmapIsCaptured()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Scale(2);
		using Bitmap bitmap = CopyFromScreenTests.Filled(10, 10, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			// The block of 8 x 8 at (6, -2): columns 6 to 9 and rows 0 to 5 of the bitmap.
			g.CopyFromScreen(new Point(0, 0), new Point(6, -2), new Size(8, 8));
		}

		Assert.Equal(new Rectangle(1, 5, 7, 11), Assert.Single(backend.Requests));
		AssertPixels(bitmap, new Rectangle(6, 0, 4, 6), (x, y) => ((2 * x) + 1, (2 * (y + 2)) + 1), 0xFFFFFF);
	}

	[Fact]
	public void AConverterThatThrowsLeavesTheBitmapUnchanged()
	{
		var backend = new CopyFromScreenTests.PatternBackend();
		ScreenCapture.BackendOverride = backend;
		ScreenCoordinateConverter.Current = new Throwing();
		using Bitmap bitmap = CopyFromScreenTests.Filled(8, 8, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
			Assert.Equal("no monitor", e.Message);
		}

		Assert.Empty(backend.Requests);
		AssertUntouchedOutside(bitmap, Rectangle.Empty);
	}

	[Fact]
	public void AScalingConverterAcceptsOnlySourceCopyAndABitmap()
	{
		ScreenCapture.BackendOverride = new CopyFromScreenTests.PatternBackend();
		ScreenCoordinateConverter.Current = new Scale(2);
		using Bitmap bitmap = CopyFromScreenTests.Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<NotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceInvert));
		Assert.Throws<ComponentModel.InvalidEnumArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), (CopyPixelOperation)12345));

		using var metafile = new Imaging.Metafile(new MemoryStream(), IntPtr.Zero, EmfType.EmfPlusDual);
		using Graphics recording = Graphics.FromImage(metafile);
		Assert.Throws<NotSupportedException>(() => recording.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
	}

	[Fact]
	public void OnWindowsTheIdentityKeepsEveryOperationAndScalingOnlySourceCopy()
	{
		if (!OperatingSystem.IsWindows())
		{
			this.output.WriteLine("Windows only (the GDI path).");
			return;
		}

		using Bitmap bitmap = CopyFromScreenTests.Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		ScreenCoordinateConverter.Current = new Offset(0, 0);
		foreach (CopyPixelOperation operation in Enum.GetValues<CopyPixelOperation>())
		{
			g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), operation);
		}

		ScreenCoordinateConverter.Current = new Scale(2);
		g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceCopy);
		foreach (CopyPixelOperation operation in Enum.GetValues<CopyPixelOperation>())
		{
			if (operation != CopyPixelOperation.SourceCopy)
			{
				Assert.Throws<NotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), operation));
			}
		}
	}

	[Fact]
	public void PlatformsWithoutCaptureSaySoWithoutAProvider()
	{
		string message = ScreenCapture.NoCaptureMessage();
		Assert.Contains("no access", message, StringComparison.Ordinal);
		Assert.DoesNotContain("Provider", message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void TheDefaultRectangleMappingMapsTheCorners()
	{
		var scale = new Scale(1.5);
		Assert.Equal(Rectangle.FromLTRB(15, 30, 45, 60), scale.ToPlatform(new Rectangle(10, 20, 20, 20)));
		Assert.Equal(new Rectangle(10, 20, 20, 20), scale.ToHost(Rectangle.FromLTRB(15, 30, 45, 60)));
	}

	private static void AssertPixels(Bitmap bitmap, Rectangle block, Func<int, int, (int X, int Y)> screen, uint mask = 0xFFFFFFFF)
	{
		for (int y = 0; y < block.Height; y++)
		{
			for (int x = 0; x < block.Width; x++)
			{
				(int sx, int sy) = screen(x, y);
				Assert.Equal(CopyFromScreenTests.PatternBackend.Pixel(sx, sy) & mask, (uint)bitmap.GetPixel(block.X + x, block.Y + y).ToArgb() & mask);
			}
		}
	}

	private static void AssertUntouchedOutside(Bitmap bitmap, Rectangle block)
	{
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (!block.Contains(x, y))
				{
					Assert.Equal(Untouched, (uint)bitmap.GetPixel(x, y).ToArgb());
				}
			}
		}
	}

	private sealed class Scale(double factor) : ScreenCoordinateConverter
	{
		public override Point ToPlatform(Point host) => new((int)Math.Round(host.X * factor), (int)Math.Round(host.Y * factor));

		public override Point ToHost(Point platform) => new((int)Math.Round(platform.X / factor), (int)Math.Round(platform.Y / factor));
	}

	private sealed class Offset(int dx, int dy) : ScreenCoordinateConverter
	{
		public override Point ToPlatform(Point host) => new(host.X + dx, host.Y + dy);

		public override Point ToHost(Point platform) => new(platform.X - dx, platform.Y - dy);
	}

	private sealed class Throwing : ScreenCoordinateConverter
	{
		public override Point ToPlatform(Point host) => throw new InvalidOperationException("no monitor");

		public override Point ToHost(Point platform) => throw new InvalidOperationException("no monitor");
	}
}
