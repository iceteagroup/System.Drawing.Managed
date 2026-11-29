// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Interop.Screen;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// <see cref="ScreenCaptureProvider"/>: a provider set by the host replaces the platform's screen capture on every
/// platform (Android, iOS and browsers have none of their own), and the choice of the platform backend without one.
/// </summary>
[Collection(nameof(ScreenCaptureCollection))]
public sealed class ScreenCaptureProviderTests : IDisposable
{
	public void Dispose()
	{
		ScreenCaptureProvider.Current = null;
		ScreenCapture.BackendOverride = null;
	}

	[Fact]
	public void TheProviderSuppliesThePixelsOnEveryPlatform()
	{
		var provider = new PatternProvider();
		ScreenCaptureProvider.Current = provider;
		using Bitmap bitmap = new(12, 10, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.Magenta);

			// Negative source coordinates reach the provider as they are; the block is clipped to the bitmap.
			g.CopyFromScreen(-3, 5, 2, 1, new Size(20, 4));
		}

		Assert.Equal([new Rectangle(-3, 5, 10, 4)], provider.Requests);
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				bool copied = x >= 2 && y >= 1 && y < 5;
				int expected = copied ? PatternProvider.Pixel(-3 + x - 2, 5 + y - 1) : Color.Magenta.ToArgb();
				Assert.Equal(expected, bitmap.GetPixel(x, y).ToArgb());
			}
		}
	}

	[Fact]
	public void TheCopiedPixelsAreOpaqueWhateverTheProviderWrites()
	{
		ScreenCaptureProvider.Current = new DelegateProvider((source, pixels) => pixels.Fill(0x00336699));
		using Bitmap bitmap = new(4, 4, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4));
		}

		Assert.Equal(unchecked((int)0xFF336699), bitmap.GetPixel(3, 3).ToArgb());
	}

	[Fact]
	public void PixelsTheProviderLeavesAreBlack()
	{
		ScreenCaptureProvider.Current = new DelegateProvider((source, pixels) => pixels[0] = Color.White.ToArgb());
		using Bitmap bitmap = new(3, 2, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.Red);
			g.CopyFromScreen(0, 0, 0, 0, new Size(3, 2));
		}

		Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(2, 1).ToArgb());
	}

	[Fact]
	public void WithAProviderOnlySourceCopyIsSupportedEverywhere()
	{
		ScreenCaptureProvider.Current = new PatternProvider();
		using Bitmap bitmap = new(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);

		// Windows included: the provider takes the managed path.
		Assert.Throws<NotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceInvert));
		g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4), CopyPixelOperation.SourceCopy);
	}

	[Fact]
	public void TheProvidersExceptionsReachTheCallerAndTheBitmapIsUnchanged()
	{
		ScreenCaptureProvider.Current = new DelegateProvider((source, pixels) =>
		{
			pixels.Fill(-1);
			throw new UnauthorizedAccessException("not allowed");
		});
		using Bitmap bitmap = new(4, 4, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.Red);
		UnauthorizedAccessException e = Assert.Throws<UnauthorizedAccessException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
		Assert.Equal("not allowed", e.Message);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
	}

	[Fact]
	public void TheProviderComesBeforeThePlatformAndUnsettingItRestoresThePlatform()
	{
		Func<string, string?> headless = _ => null;
		var provider = new PatternProvider();
		ScreenCaptureProvider.Current = provider;
		IScreenCaptureBackend backend = ScreenCapture.GetBackend(headless);
		Assert.Equal(nameof(PatternProvider), backend.Name);

		ScreenCaptureProvider.Current = null;
		if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
		{
			// No display and no provider: nothing to capture.
			Assert.Throws<PlatformNotSupportedException>(() => ScreenCapture.GetBackend(headless));
		}
	}

	[Fact]
	public void LinuxSessionsChooseTheirBackend()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD())
		{
			return;
		}

		Assert.IsType<X11ScreenCapture>(ScreenCapture.GetBackend(Env(("DISPLAY", ":0"))));

		// XWayland's DISPLAY does not count: a Wayland session goes to the portal.
		Assert.IsType<WaylandPortalCapture>(ScreenCapture.GetBackend(Env(("WAYLAND_DISPLAY", "wayland-0"), ("DISPLAY", ":0"))));
		Assert.IsType<WaylandPortalCapture>(ScreenCapture.GetBackend(Env(("XDG_SESSION_TYPE", "wayland"))));
		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => ScreenCapture.GetBackend(Env()));
		Assert.Contains("DISPLAY", e.Message, StringComparison.Ordinal);

		static Func<string, string?> Env(params (string Name, string Value)[] variables)
			=> name => Array.Find(variables, v => v.Name == name).Value;
	}

	private sealed class PatternProvider : ScreenCaptureProvider
	{
		public List<Rectangle> Requests { get; } = [];

		public static int Pixel(int x, int y) => unchecked((int)0xFF000000) | ((byte)x << 16) | ((byte)y << 8) | (byte)(x ^ y);

		public override void Capture(Rectangle source, Span<int> pixels)
		{
			this.Requests.Add(source);
			Assert.Equal(source.Width * source.Height, pixels.Length);
			for (int i = 0; i < pixels.Length; i++)
			{
				Assert.Equal(Color.Black.ToArgb(), pixels[i]);
				pixels[i] = Pixel(source.X + (i % source.Width), source.Y + (i / source.Width));
			}
		}
	}

	private delegate void CaptureAction(Rectangle source, Span<int> pixels);

	private sealed class DelegateProvider(CaptureAction capture) : ScreenCaptureProvider
	{
		public override void Capture(Rectangle source, Span<int> pixels) => capture(source, pixels);
	}
}
