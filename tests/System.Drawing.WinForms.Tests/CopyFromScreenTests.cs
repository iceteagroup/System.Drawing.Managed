// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Interop.Screen;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The tests that replace the screen capture backend or change the process environment run one at a time.
/// </summary>
[CollectionDefinition(nameof(ScreenCaptureCollection), DisableParallelization = true)]
public sealed class ScreenCaptureCollection
{
}

/// <summary>
/// <c>Graphics.CopyFromScreen</c>: the four overloads, the validation, where the pixels land in the target, the
/// operations the managed backends reject, the choice of the backend (provider, X11, Wayland), unavailable capture (no
/// display), the X11 pixel formats, and a live capture on the platform the tests run on.
/// </summary>
/// <remarks>
/// A fake backend (<see cref="ScreenCapture.BackendOverride"/>) replaces the platform's, Windows included: those tests
/// run the managed path of Linux and macOS on every platform. The live tests read the real screen; they pass without
/// checking anything, and say so in the test output, where the session has no desktop to capture.
/// </remarks>
[Collection(nameof(ScreenCaptureCollection))]
public sealed class CopyFromScreenTests : IDisposable
{
	private const uint Untouched = 0xFF102030;

	private readonly ITestOutputHelper output;

	public CopyFromScreenTests(ITestOutputHelper output) => this.output = output;

	public static TheoryData<CopyPixelOperation> UnsupportedOperations()
	{
		var data = new TheoryData<CopyPixelOperation>();
		foreach (CopyPixelOperation operation in Enum.GetValues<CopyPixelOperation>())
		{
			if (operation != CopyPixelOperation.SourceCopy)
			{
				data.Add(operation);
			}
		}

		return data;
	}

	public void Dispose()
	{
		ScreenCapture.BackendOverride = null;
		ScreenCoordinateConverter.Current = null;
	}

	[Fact]
	public void TheOverloadsForwardTheCoordinatesAndTheOperation()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		var size = new Size(4, 3);

		Check(g => g.CopyFromScreen(new Point(-5, 7), new Point(2, 3), size));
		Check(g => g.CopyFromScreen(new Point(-5, 7), new Point(2, 3), size, CopyPixelOperation.SourceCopy));
		Check(g => g.CopyFromScreen(-5, 7, 2, 3, size));
		Check(g => g.CopyFromScreen(-5, 7, 2, 3, size, CopyPixelOperation.SourceCopy));

		// The overloads with an operation pass it on: the managed backends reject SourceInvert.
		using Bitmap bitmap = Filled(16, 16, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		backend.Requests.Clear();
		Assert.Throws<NotSupportedException>(() => graphics.CopyFromScreen(new Point(-5, 7), new Point(2, 3), size, CopyPixelOperation.SourceInvert));
		Assert.Throws<NotSupportedException>(() => graphics.CopyFromScreen(-5, 7, 2, 3, size, CopyPixelOperation.SourceInvert));
		Assert.Empty(backend.Requests);

		void Check(Action<Graphics> copy)
		{
			backend.Requests.Clear();
			using Bitmap bitmap = Filled(16, 16, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				copy(g);
			}

			Assert.Equal([new Rectangle(-5, 7, 4, 3)], backend.Requests);
			AssertBlock(bitmap, new Rectangle(2, 3, 4, 3), new Point(-5, 7));
		}
	}

	[Fact]
	public void ADisposedGraphicsThrowsArgumentException()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = new(8, 8);
		Graphics g = Graphics.FromImage(bitmap);
		g.Dispose();

		Assert.Throws<ArgumentException>(() => g.CopyFromScreen(Point.Empty, Point.Empty, new Size(4, 4)));
		Assert.Throws<ArgumentException>(() => g.CopyFromScreen(Point.Empty, Point.Empty, new Size(4, 4), CopyPixelOperation.SourceCopy));
		Assert.Throws<ArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
		Assert.Throws<ArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), (CopyPixelOperation)12345));
		Assert.Empty(backend.Requests);
	}

	[Theory]
	[InlineData(12345)]
	[InlineData(0)]
	[InlineData((int)CopyPixelOperation.SourceCopy | (int)CopyPixelOperation.CaptureBlt)]
	[InlineData((int)CopyPixelOperation.SourceCopy | unchecked((int)CopyPixelOperation.NoMirrorBitmap))]
	public void AnOperationThatIsNotAMemberThrowsInvalidEnumArgumentException(int value)
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);

		// Checked before anything else, like System.Drawing.Common: an empty block does not skip it.
		InvalidEnumArgumentException e = Assert.Throws<InvalidEnumArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, Size.Empty, (CopyPixelOperation)value));
		Assert.Equal("copyPixelOperation", e.ParamName);
		Assert.Throws<InvalidEnumArgumentException>(() => g.CopyFromScreen(Point.Empty, Point.Empty, new Size(4, 4), (CopyPixelOperation)value));
		Assert.Empty(backend.Requests);
	}

	[Fact]
	public void WindowsValidatesTheOperationLikeTheManagedBackends()
	{
		if (!OperatingSystem.IsWindows())
		{
			this.output.WriteLine("Not Windows: the System.Drawing.Common path is not available.");
			return;
		}

		// The Windows path (System.Drawing.Common) is unchanged: it throws the same exception for the same values.
		using Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);
		InvalidEnumArgumentException e = Assert.Throws<InvalidEnumArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), (CopyPixelOperation)12345));
		Assert.Equal("copyPixelOperation", e.ParamName);
		Assert.Throws<InvalidEnumArgumentException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceCopy | CopyPixelOperation.CaptureBlt));

		// And every operation, the ones the managed backends reject included.
		g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceInvert);
		g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.Whiteness);
		Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(1, 1).ToArgb() | unchecked((int)0xFF000000));
	}

	[Theory]
	[MemberData(nameof(UnsupportedOperations))]
	public void TheManagedBackendsRejectEveryOperationButSourceCopy(CopyPixelOperation operation)
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		NotSupportedException e = Assert.Throws<NotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), operation));
		Assert.IsNotType<PlatformNotSupportedException>(e);
		Assert.Contains($"CopyPixelOperation.{operation}", e.Message, StringComparison.Ordinal);
		Assert.Contains("SourceCopy", e.Message, StringComparison.Ordinal);
		Assert.Empty(backend.Requests);
		AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));
	}

	[Fact]
	public void TheBlockIsClippedToTheBitmapAndOnlyTheVisiblePartIsCaptured()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(10, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		// Over the upper-left corner: the 3 x 2 pixels left of and above the bitmap are not captured.
		g.CopyFromScreen(100, 200, -3, -2, new Size(5, 4));
		Assert.Equal([new Rectangle(103, 202, 2, 2)], backend.Requests);
		AssertBlock(bitmap, new Rectangle(0, 0, 2, 2), new Point(103, 202));

		// Over the lower-right corner, from negative screen coordinates.
		backend.Requests.Clear();
		g.CopyFromScreen(-40, -30, 7, 6, new Size(6, 6));
		Assert.Equal([new Rectangle(-40, -30, 3, 2)], backend.Requests);
		AssertBlock(bitmap, new Rectangle(7, 6, 3, 2), new Point(-40, -30));

		// The rest of the bitmap keeps its pixels.
		for (int y = 0; y < 8; y++)
		{
			for (int x = 0; x < 10; x++)
			{
				if (!(x < 2 && y < 2) && !(x >= 7 && y >= 6))
				{
					Assert.Equal(Untouched, (uint)bitmap.GetPixel(x, y).ToArgb());
				}
			}
		}

		// A huge block captures only what lands in the bitmap.
		backend.Requests.Clear();
		g.CopyFromScreen(0, 0, 0, 0, new Size(int.MaxValue, int.MaxValue));
		Assert.Equal([new Rectangle(0, 0, 10, 8)], backend.Requests);
		AssertBlock(bitmap, new Rectangle(0, 0, 10, 8), Point.Empty);
	}

	[Theory]
	[InlineData(0, 4)]
	[InlineData(4, 0)]
	[InlineData(-4, 4)]
	[InlineData(4, -4)]
	public void AnEmptyBlockCopiesNothing(int width, int height)
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		g.CopyFromScreen(0, 0, 2, 2, new Size(width, height));
		Assert.Empty(backend.Requests);
		AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));
	}

	[Theory]
	[InlineData(8, 0)]
	[InlineData(0, 8)]
	[InlineData(-4, 0)]
	[InlineData(int.MinValue, int.MinValue)]
	[InlineData(int.MaxValue, int.MaxValue)]
	public void ABlockOutsideTheBitmapCapturesNothing(int destinationX, int destinationY)
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		g.CopyFromScreen(0, 0, destinationX, destinationY, new Size(4, 4));
		Assert.Empty(backend.Requests);
		AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));
	}

	[Fact]
	public void ASourceBeyondTheRangeOfCoordinatesIsBlack()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		g.CopyFromScreen(int.MaxValue - 1, 0, 0, 0, new Size(4, 4));
		Assert.Empty(backend.Requests);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 4; x++)
			{
				Assert.Equal(0xFF000000, (uint)bitmap.GetPixel(x, y).ToArgb());
			}
		}
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format32bppRgb)]
	[InlineData(PixelFormat.Format24bppRgb)]
	[InlineData(PixelFormat.Format48bppRgb)]
	[InlineData(PixelFormat.Format64bppArgb)]
	[InlineData(PixelFormat.Format64bppPArgb)]
	public void ThePixelsAreConvertedToThePixelFormatOfTheBitmap(PixelFormat format)
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(12, 9, format);
		using Graphics g = Graphics.FromImage(bitmap);

		g.CopyFromScreen(30, 40, 3, 2, new Size(5, 4));
		Assert.Equal(format, bitmap.PixelFormat);
		AssertBlock(bitmap, new Rectangle(3, 2, 5, 4), new Point(30, 40));
		Assert.Equal(Untouched, (uint)bitmap.GetPixel(2, 2).ToArgb());
		Assert.Equal(Untouched, (uint)bitmap.GetPixel(8, 5).ToArgb());
	}

	[Fact]
	public void SixteenBitsPerPixelKeepsTheHighBitsOfEachChannel()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = new(4, 4, PixelFormat.Format16bppRgb565);
		using Graphics g = Graphics.FromImage(bitmap);

		g.CopyFromScreen(8, 16, 0, 0, new Size(4, 4));
		using Bitmap argb = bitmap.Clone(new Rectangle(0, 0, 4, 4), PixelFormat.Format32bppArgb);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 4; x++)
			{
				Color expected = Color.FromArgb((int)PatternBackend.Pixel(8 + x, 16 + y));
				Color actual = argb.GetPixel(x, y);
				Assert.Equal(255, actual.A);
				Assert.Equal(expected.R >> 3, actual.R >> 3);
				Assert.Equal(expected.G >> 2, actual.G >> 2);
				Assert.Equal(expected.B >> 3, actual.B >> 3);
			}
		}
	}

	[Fact]
	public void TheDestinationIsInDevicePixelsWithoutTransformationOrClip()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap bitmap = Filled(12, 12, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TranslateTransform(5, 5);
		g.ScaleTransform(2, 2);
		g.SetClip(new Rectangle(0, 0, 1, 1));
		g.PageUnit = GraphicsUnit.Millimeter;

		g.CopyFromScreen(0, 0, 1, 2, new Size(3, 3));
		Assert.Equal([new Rectangle(0, 0, 3, 3)], backend.Requests);
		AssertBlock(bitmap, new Rectangle(1, 2, 3, 3), Point.Empty);
	}

	[Fact]
	public void TheBandOfAPageReceivesItsRows()
	{
		var backend = new PatternBackend();
		ScreenCapture.BackendOverride = backend;
		using Bitmap band = Filled(8, 4, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromBand(band, 10, new Size(8, 40));

		// Device rows 9 to 12 of the page: rows 10 to 12 are the band's rows 0 to 2.
		g.CopyFromScreen(0, 0, 1, 9, new Size(2, 4));
		Assert.Equal([new Rectangle(0, 1, 2, 3)], backend.Requests);
		AssertBlock(band, new Rectangle(1, 0, 2, 3), new Point(0, 1));
	}

	[Fact]
	public void AFailedCaptureLeavesTheBitmapUnchanged()
	{
		ScreenCapture.BackendOverride = new FailingBackend(new PlatformNotSupportedException("no desktop"));
		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);

		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
		Assert.Equal("no desktop", e.Message);
		AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));

		ScreenCapture.BackendOverride = new FailingBackend(new UnauthorizedAccessException("Screen Recording"));
		Assert.Throws<UnauthorizedAccessException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
		AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));

		// The bitmap is not locked after the failure.
		g.FillRectangle(Brushes.Red, 0, 0, 1, 1);
	}

	[Fact]
	public void WaylandIsDetectedEvenWithXWayland()
	{
		X11Session session = X11Session.Detect(Environment(("WAYLAND_DISPLAY", "wayland-0"), ("DISPLAY", ":0"), ("XDG_SESSION_TYPE", "wayland")));
		Assert.Equal(X11SessionKind.Wayland, session.Kind);
		Assert.Contains("WAYLAND_DISPLAY=wayland-0", session.Message, StringComparison.Ordinal);
		Assert.Contains("portal", session.Message, StringComparison.Ordinal);

		// The login manager's session type alone is enough.
		session = X11Session.Detect(Environment(("DISPLAY", ":1"), ("XDG_SESSION_TYPE", "Wayland")));
		Assert.Equal(X11SessionKind.Wayland, session.Kind);
		Assert.Contains("XDG_SESSION_TYPE=wayland", session.Message, StringComparison.Ordinal);

		// A nested compositor sets WAYLAND_DISPLAY for its clients in an X11 session.
		session = X11Session.Detect(Environment(("WAYLAND_DISPLAY", "wayland-1"), ("DISPLAY", ":0"), ("XDG_SESSION_TYPE", "x11")));
		Assert.Equal(X11SessionKind.Wayland, session.Kind);
	}

	[Fact]
	public void ASessionWithoutDisplayIsHeadless()
	{
		X11Session session = X11Session.Detect(Environment());
		Assert.Equal(X11SessionKind.Headless, session.Kind);
		Assert.Contains("DISPLAY", session.Message, StringComparison.Ordinal);

		session = X11Session.Detect(Environment(("DISPLAY", string.Empty), ("XDG_SESSION_TYPE", "tty"), ("WAYLAND_DISPLAY", string.Empty)));
		Assert.Equal(X11SessionKind.Headless, session.Kind);
	}

	[Fact]
	public void AnX11SessionUsesItsDisplay()
	{
		X11Session session = X11Session.Detect(Environment(("DISPLAY", "localhost:10.0"), ("XDG_SESSION_TYPE", "x11")));
		Assert.Equal(X11SessionKind.X11, session.Kind);
		Assert.Equal("localhost:10.0", session.Display);

		session = X11Session.Detect(Environment(("DISPLAY", ":0")));
		Assert.Equal(X11SessionKind.X11, session.Kind);
	}

	[Fact]
	public void CaptureIsUnavailableWithoutADesktop()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD())
		{
			this.output.WriteLine("Not Linux or FreeBSD: the X11 session detection runs on its own in the other tests.");
			return;
		}

		using Bitmap bitmap = Filled(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		string?[] saved = [Get("WAYLAND_DISPLAY"), Get("XDG_SESSION_TYPE"), Get("DISPLAY"), Get("DBUS_SESSION_BUS_ADDRESS")];
		try
		{
			// Wayland goes to the desktop portal, over a session bus that does not exist here.
			Set("WAYLAND_DISPLAY", "wayland-test");
			Set("DISPLAY", ":0");
			Set("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent/sdm-test-bus");
			PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
			Assert.Matches("D-Bus|GIO", e.Message);

			Set("WAYLAND_DISPLAY", null);
			Set("XDG_SESSION_TYPE", null);
			Set("DISPLAY", null);
			e = Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(Point.Empty, Point.Empty, new Size(4, 4)));
			Assert.Contains("DISPLAY", e.Message, StringComparison.Ordinal);

			// A display no X server serves (or no libX11).
			Set("DISPLAY", ":987");
			e = Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
			Assert.Matches("':987'|libX11", e.Message);
			AssertUntouched(bitmap, new Rectangle(0, 0, 8, 8));
		}
		finally
		{
			Set("WAYLAND_DISPLAY", saved[0]);
			Set("XDG_SESSION_TYPE", saved[1]);
			Set("DISPLAY", saved[2]);
			Set("DBUS_SESSION_BUS_ADDRESS", saved[3]);
		}

		static string? Get(string name) => System.Environment.GetEnvironmentVariable(name);

		static void Set(string name, string? value) => System.Environment.SetEnvironmentVariable(name, value);
	}

	[Fact]
	public void X11ConvertsLittleEndian32BitsPerPixel()
	{
		// B, G, R, X in memory (the usual depth 24 visual of a little-endian server).
		byte[] data = [0x11, 0x22, 0x33, 0x00, 0xFF, 0x80, 0x00, 0xAB];
		uint[] result = Convert(new X11Pixels(32, false, 0xFF0000, 0x00FF00, 0x0000FF), data, 8, 2, 1);
		Assert.Equal([0xFF332211, 0xFF0080FF], result);
	}

	[Fact]
	public void X11ConvertsBigEndian32BitsPerPixel()
	{
		byte[] data = [0x00, 0x33, 0x22, 0x11];
		uint[] result = Convert(new X11Pixels(32, true, 0xFF0000, 0x00FF00, 0x0000FF), data, 4, 1, 1);
		Assert.Equal([0xFF332211], result);
	}

	[Fact]
	public void X11ConvertsPacked24BitsPerPixelWithPaddedRows()
	{
		// Two pixels of 3 bytes and 2 bytes of padding per row; the masks of a BGR visual.
		byte[] data =
		[
			0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0xEE, 0xEE,
			0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0xEE, 0xEE,
		];
		uint[] result = Convert(new X11Pixels(24, false, 0x0000FF, 0x00FF00, 0xFF0000), data, 8, 2, 2);
		Assert.Equal([0xFF010203, 0xFF040506, 0xFF070809, 0xFF0A0B0C], result);
	}

	[Fact]
	public void X11Expands16BitsPerPixelTo8BitsPerChannel()
	{
		ushort[] pixels = [0xF800, 0x07E0, 0x001F, 0x8410, 0x0000, 0xFFFF];
		byte[] data = MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
		uint[] result = Convert(new X11Pixels(16, false, 0xF800, 0x07E0, 0x001F), data, 12, 6, 1);
		Assert.Equal([0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFF848284, 0xFF000000, 0xFFFFFFFF], result);
	}

	[Theory]
	[InlineData(8, 0xE0UL, 0x1CUL, 0x03UL)]
	[InlineData(1, 1UL, 1UL, 1UL)]
	[InlineData(32, 0UL, 0UL, 0UL)]
	public void X11RejectsFormatsThatAreNotTrueColor(int bitsPerPixel, ulong red, ulong green, ulong blue)
	{
		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => new X11Pixels(bitsPerPixel, false, red, green, blue));
		Assert.Contains("TrueColor", e.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void LiveCaptureOnWindowsMatchesTheScreen()
	{
		if (!OperatingSystem.IsWindows())
		{
			this.output.WriteLine("Not Windows.");
			return;
		}

		// Every monitor's corners, and the corners of the virtual screen (negative left of or above the primary).
		List<Rectangle> monitors = Win32.Monitors();
		Rectangle virtualScreen = Win32.VirtualScreen();
		this.output.WriteLine($"Virtual screen {virtualScreen}, monitors: {string.Join(", ", monitors)}");
		var origins = new List<Point>();
		foreach (Rectangle r in monitors.Append(virtualScreen))
		{
			origins.Add(r.Location);
			origins.Add(new Point(r.Right - 16, r.Bottom - 16));
		}

		foreach (Point origin in origins.Distinct())
		{
			this.AssertMatchesScreen(origin, Win32.GetScreenPixel);
		}
	}

	[Fact]
	public void LiveCaptureOnX11IsOpaqueAndBlackOutsideTheRootWindow()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD())
		{
			this.output.WriteLine("Not Linux or FreeBSD.");
			return;
		}

		X11Session session = X11Session.Detect(System.Environment.GetEnvironmentVariable);
		if (session.Kind != X11SessionKind.X11)
		{
			this.output.WriteLine($"No X11 desktop: {session.Message}");
			return;
		}

		using Bitmap bitmap = Filled(64, 64, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		try
		{
			g.CopyFromScreen(-32, -32, 0, 0, new Size(64, 64));
		}
		catch (PlatformNotSupportedException e)
		{
			this.output.WriteLine($"The X11 display cannot be captured: {e.Message}");
			return;
		}

		// Root window coordinates are never negative: the upper-left quarter is black, the rest opaque.
		for (int y = 0; y < 64; y++)
		{
			for (int x = 0; x < 64; x++)
			{
				uint pixel = (uint)bitmap.GetPixel(x, y).ToArgb();
				Assert.Equal(0xFFu, pixel >> 24);
				if (x < 32 || y < 32)
				{
					Assert.Equal(0xFF000000, pixel);
				}
			}
		}
	}

	[Fact]
	public void LiveCaptureOnMacOSHasTheSizeOfTheBlock()
	{
		if (!OperatingSystem.IsMacOS())
		{
			this.output.WriteLine("Not macOS.");
			return;
		}

		using Bitmap bitmap = Filled(40, 30, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		try
		{
			// A block of points: one pixel per point whatever the scale factor of the display.
			g.CopyFromScreen(0, 0, 5, 5, new Size(30, 20));
		}
		catch (Exception e) when (e is UnauthorizedAccessException or PlatformNotSupportedException)
		{
			this.output.WriteLine($"No capture: {e.GetType().Name}: {e.Message}");
			return;
		}

		for (int y = 0; y < 30; y++)
		{
			for (int x = 0; x < 40; x++)
			{
				uint pixel = (uint)bitmap.GetPixel(x, y).ToArgb();
				bool inside = x >= 5 && x < 35 && y >= 5 && y < 25;
				Assert.Equal(inside ? 0xFFu : Untouched >> 24, pixel >> 24);
				if (!inside)
				{
					Assert.Equal(Untouched, pixel);
				}
			}
		}
	}

	internal static Bitmap Filled(int width, int height, PixelFormat format)
	{
		var bitmap = new Bitmap(width, height, format);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.FromArgb(unchecked((int)Untouched)));
		return bitmap;
	}

	private static void AssertBlock(Bitmap bitmap, Rectangle destination, Point source)
	{
		for (int y = 0; y < destination.Height; y++)
		{
			for (int x = 0; x < destination.Width; x++)
			{
				Assert.Equal(PatternBackend.Pixel(source.X + x, source.Y + y), (uint)bitmap.GetPixel(destination.X + x, destination.Y + y).ToArgb());
			}
		}
	}

	private static void AssertUntouched(Bitmap bitmap, Rectangle area)
	{
		for (int y = area.Top; y < area.Bottom; y++)
		{
			for (int x = area.Left; x < area.Right; x++)
			{
				Assert.Equal(Untouched, (uint)bitmap.GetPixel(x, y).ToArgb());
			}
		}
	}

	private static Func<string, string?> Environment(params (string Name, string Value)[] variables)
		=> name => Array.Find(variables, v => v.Name == name).Value;

	private static uint[] Convert(X11Pixels converter, byte[] data, int bytesPerLine, int width, int height)
	{
		uint[] result = new uint[width * height];
		converter.Convert(data, bytesPerLine, width, height, result, width);
		return result;
	}

	/// <summary>
	/// Captures 16 x 16 pixels at <paramref name="origin"/> and compares a grid of them with the screen, read before and
	/// after: the screen may change in between (a clock, an animation), so the comparison is retried until the two
	/// readings agree.
	/// </summary>
	private void AssertMatchesScreen(Point origin, Func<int, int, uint> screenPixel)
	{
		const int BlockSize = 16;
		for (int attempt = 0; ; attempt++)
		{
			uint[] before = Sample(origin, screenPixel);
			using Bitmap bitmap = Filled(BlockSize, BlockSize, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.CopyFromScreen(origin, Point.Empty, new Size(BlockSize, BlockSize));
			}

			uint[] after = Sample(origin, screenPixel);
			if (!before.AsSpan().SequenceEqual(after) && attempt < 5)
			{
				continue;
			}

			uint[] captured = new uint[before.Length];
			for (int i = 0; i < captured.Length; i++)
			{
				captured[i] = (uint)bitmap.GetPixel(i % 4 * 5, i / 4 * 5).ToArgb() & 0xFFFFFF;
			}

			this.output.WriteLine($"{origin}: {string.Join(" ", captured.Select(c => c.ToString("X6")))}");
			Assert.Equal(before, captured);
			return;
		}

		static uint[] Sample(Point origin, Func<int, int, uint> screenPixel)
		{
			uint[] pixels = new uint[16];
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = screenPixel(origin.X + (i % 4 * 5), origin.Y + (i / 4 * 5)) & 0xFFFFFF;
			}

			return pixels;
		}
	}

	/// <summary>A screen whose pixel at (x, y) is <see cref="Pixel"/>; it records the rectangles it is asked for.</summary>
	internal sealed class PatternBackend : IScreenCaptureBackend
	{
		public List<Rectangle> Requests { get; } = [];

		public string Name => "test";

		public static uint Pixel(int x, int y) => 0xFF000000 | ((uint)(byte)x << 16) | ((uint)(byte)y << 8) | (uint)(byte)(x ^ y ^ 0x5A);

		public void Capture(Rectangle source, Span<uint> pixels)
		{
			this.Requests.Add(source);
			Assert.Equal(source.Width * source.Height, pixels.Length);
			for (int y = 0; y < source.Height; y++)
			{
				for (int x = 0; x < source.Width; x++)
				{
					Assert.Equal(0xFF000000, pixels[(y * source.Width) + x]);
					pixels[(y * source.Width) + x] = Pixel(source.X + x, source.Y + y);
				}
			}
		}
	}

	private sealed class FailingBackend(Exception exception) : IScreenCaptureBackend
	{
		public string Name => "failing";

		public void Capture(Rectangle source, Span<uint> pixels)
		{
			pixels.Fill(0xFFFFFFFF);
			throw exception;
		}
	}

	/// <summary>The monitors and the screen pixels of Windows, for the live test.</summary>
	private static class Win32
	{
		private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);

		public static Rectangle VirtualScreen()
			=> new(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));

		public static List<Rectangle> Monitors()
		{
			var monitors = new List<Rectangle>();
			EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr hdc, ref RECT r, IntPtr d) =>
			{
				monitors.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
				return true;
			}, IntPtr.Zero);
			return monitors;
		}

		/// <summary>Returns the screen pixel as 0x00RRGGBB.</summary>
		public static uint GetScreenPixel(int x, int y)
		{
			IntPtr hdc = GetDC(IntPtr.Zero);
			try
			{
				uint bgr = GetPixel(hdc, x, y);

				// CLR_INVALID: no monitor covers the point (a corner of the virtual screen of monitors of different
				// sizes or offsets). BitBlt copies black there, as the X11 and macOS backends do.
				if (bgr == 0xFFFFFFFF)
				{
					return 0;
				}

				return ((bgr & 0xFF) << 16) | (bgr & 0xFF00) | ((bgr >> 16) & 0xFF);
			}
			finally
			{
				ReleaseDC(IntPtr.Zero, hdc);
			}
		}

		[DllImport("user32.dll")]
		private static extern int GetSystemMetrics(int index);

		[DllImport("user32.dll")]
		private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

		[DllImport("user32.dll")]
		private static extern IntPtr GetDC(IntPtr hwnd);

		[DllImport("user32.dll")]
		private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

		[DllImport("gdi32.dll")]
		private static extern uint GetPixel(IntPtr hdc, int x, int y);

		[StructLayout(LayoutKind.Sequential)]
		private struct RECT
		{
			public int Left;
			public int Top;
			public int Right;
			public int Bottom;
		}
	}
}
