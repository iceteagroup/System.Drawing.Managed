// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Interop;
using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;

// The compatibility members under test are obsolete (SDM0002).
#pragma warning disable SDM0002

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The handle-based members compiled Windows Forms applications call (WinForms-NT docs/BINARY-COMPAT.md): window and
/// device context graphics, GDI bitmap, font and region handles, LOGFONT. Off Windows the handles are SDM's own.
/// </summary>
public class HandleTests
{
	[Fact]
	public void FromHwndZeroIsAGraphicsThatMeasures()
	{
		using Font font = new("Liberation Sans", 12F);
		using Bitmap bitmap = new(10, 10);
		using Graphics reference = Graphics.FromImage(bitmap);
		using Graphics g = Graphics.FromHwnd(IntPtr.Zero);
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(96F, g.DpiX);
			Assert.Equal(reference.MeasureString("Hello world", font), g.MeasureString("Hello world", font));
		}

		g.DrawLine(Pens.Black, 0, 0, 100, 100);
		using Graphics internalGraphics = Graphics.FromHwndInternal(IntPtr.Zero);
		Assert.Equal(g.DpiY, internalGraphics.DpiY);
	}

	[Fact]
	public void FromHdcNeedsWindows()
	{
		Assert.Throws<ArgumentNullException>(() => Graphics.FromHdc(IntPtr.Zero));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Throws<PlatformNotSupportedException>(() => Graphics.FromHdc(new IntPtr(1234)));
			Assert.Throws<PlatformNotSupportedException>(() => Graphics.FromHdcInternal(new IntPtr(1234)));
			Assert.Throws<PlatformNotSupportedException>(() => Font.FromHdc(new IntPtr(1234)));
		}
	}

	[Fact]
	public void HbitmapRoundTripBlendsOverTheBackground()
	{
		using Bitmap bitmap = new(3, 1, PixelFormat.Format32bppArgb);
		bitmap.SetPixel(0, 0, Color.FromArgb(255, 10, 20, 30));
		bitmap.SetPixel(1, 0, Color.FromArgb(0, 200, 200, 200));
		bitmap.SetPixel(2, 0, Color.FromArgb(128, 255, 0, 0));
		bitmap.SetResolution(120, 120);
		IntPtr hbitmap = bitmap.GetHbitmap(Color.Blue);
		Assert.NotEqual(IntPtr.Zero, hbitmap);

		using Bitmap copy = Image.FromHbitmap(hbitmap);
		Assert.Equal(PixelFormat.Format32bppRgb, copy.PixelFormat);
		Assert.Equal(new Size(3, 1), copy.Size);
		Assert.Equal(Color.FromArgb(255, 10, 20, 30).ToArgb(), copy.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), copy.GetPixel(1, 0).ToArgb());
		Color half = copy.GetPixel(2, 0);
		Assert.InRange(half.R, 126, 130);
		Assert.InRange(half.B, 125, 129);

		// Each call makes its own copy.
		using Bitmap again = Image.FromHbitmap(hbitmap, IntPtr.Zero);
		Assert.NotSame(copy, again);
	}

	[Fact]
	public void GetHbitmapDefaultsToLightGray()
	{
		using Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
		using Bitmap copy = Image.FromHbitmap(bitmap.GetHbitmap());
		Assert.Equal(Color.LightGray.ToArgb(), copy.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void UnknownHandlesAreRejected()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		Assert.Throws<ArgumentException>(() => Image.FromHbitmap(new IntPtr(0x1234)));
		Assert.Throws<ArgumentException>(() => Font.FromHfont(new IntPtr(0x1234)));
		Assert.Throws<ArgumentException>(() => Region.FromHrgn(new IntPtr(0x1234)));
	}

	[Fact]
	public void OnlyTheMostRecentHandlesStayValid()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		using Bitmap bitmap = new(1, 1);
		IntPtr first = bitmap.GetHbitmap();
		for (int i = 0; i < 300; i++)
		{
			bitmap.GetHbitmap();
		}

		Assert.Throws<ArgumentException>(() => Image.FromHbitmap(first));
		using Bitmap last = Image.FromHbitmap(bitmap.GetHbitmap());
	}

	[Fact]
	public void LogFontHasTheEmHeightInPixels()
	{
		using Font font = new(TestFamilies.Sans, 12F, FontStyle.Bold | FontStyle.Italic);
		font.ToLogFont(out LOGFONT lf);
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(-16, lf.lfHeight);
		}

		Assert.Equal(700, lf.lfWeight);
		Assert.Equal(1, lf.lfItalic);
		Assert.Equal(0, lf.lfUnderline);
		Assert.Equal(TestFamilies.Sans, new string(lf.lfFaceName).TrimEnd('\0'));

		using Bitmap bitmap = new(1, 1);
		bitmap.SetResolution(192, 192);
		using Graphics g = Graphics.FromImage(bitmap);
		font.ToLogFont(out LOGFONT hiDpi, g);
		Assert.Equal(-32, hiDpi.lfHeight);
	}

	[Fact]
	public void FontFromLogFontIsInWorldUnits()
	{
		LOGFONT lf = default;
		lf.lfHeight = -20;
		lf.lfWeight = 700;
		lf.lfUnderline = 1;
		TestFamilies.Sans.AsSpan().CopyTo(lf.lfFaceName);
		using Font font = Font.FromLogFont(in lf);
		Assert.Equal(GraphicsUnit.World, font.Unit);
		Assert.Equal(20F, font.Size);
		Assert.Equal(FontStyle.Bold | FontStyle.Underline, font.Style);
		Assert.Equal(TestFamilies.Sans, font.Name);

		// A positive height is the cell height (ascent + descent): the em is smaller.
		lf.lfHeight = 20;
		using Font cell = Font.FromLogFont(lf);
		Assert.InRange(cell.Size, 16F, 19.9F);

		// A vertical font is named with '@'.
		("@" + TestFamilies.Sans).AsSpan().CopyTo(lf.lfFaceName);
		using Font vertical = Font.FromLogFont((object)lf);
		Assert.True(vertical.GdiVerticalFont);
		Assert.Equal(TestFamilies.Sans, vertical.Name);
	}

	[Fact]
	public void LogFontObjectsOfTheSameLayoutAreAccepted()
	{
		using Font font = new(TestFamilies.Sans, 9F);
		LogFontClass copy = new();
		font.ToLogFont(copy);
		Assert.Equal(-12, copy.Height);
		Assert.Equal(TestFamilies.Sans, copy.FaceName);
		using Font back = Font.FromLogFont(copy);
		Assert.Equal(12F, back.Size);
		Assert.Throws<ArgumentException>(() => font.ToLogFont(new object()));
	}

	[Fact]
	public void HfontRoundTrip()
	{
		using Font font = new(TestFamilies.Sans, 15F, FontStyle.Italic, GraphicsUnit.Pixel);
		IntPtr hfont = font.ToHfont();
		Assert.NotEqual(IntPtr.Zero, hfont);
		using Font back = Font.FromHfont(hfont);
		Assert.Equal(TestFamilies.Sans, back.Name);
		Assert.Equal(FontStyle.Italic, back.Style);
		Assert.Equal(15F, back.Size);
	}

	[Fact]
	public void HrgnIsInTheDeviceCoordinatesOfTheGraphics()
	{
		using Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TranslateTransform(10, 5);
		using Region region = new(new Rectangle(0, 0, 20, 30));
		IntPtr hrgn = region.GetHrgn(g);
		Assert.NotEqual(IntPtr.Zero, hrgn);
		using (Region back = Region.FromHrgn(hrgn))
		{
			Assert.Equal(new RectangleF(10, 5, 20, 30), back.GetBounds(Graphics.FromImage(new Bitmap(1, 1))));
		}

		region.ReleaseHrgn(hrgn);
		if (!OperatingSystem.IsWindows())
		{
			Assert.Throws<ArgumentException>(() => Region.FromHrgn(hrgn));
		}

		Assert.Throws<ArgumentNullException>(() => region.ReleaseHrgn(IntPtr.Zero));
		using Region infinite = new();
		Assert.Equal(IntPtr.Zero, infinite.GetHrgn(g));
	}

	[Fact]
	public void HalftonePaletteIsAHandle()
		=> Assert.NotEqual(IntPtr.Zero, Graphics.GetHalftonePalette());

	[Fact]
	public void FromResourceNeedsWindows()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Throws<PlatformNotSupportedException>(() => Bitmap.FromResource(IntPtr.Zero, "Bitmap"));
		}
	}

	[Fact]
	public void DisposeHasTheSignaturesOfSystemDrawingCommon()
	{
		foreach (Type type in new[] { typeof(Brush), typeof(Image), typeof(SolidBrush) })
		{
			MethodInfo? dispose = type.GetMethod("Dispose", BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(bool)], null);
			Assert.NotNull(dispose);
			Assert.True(dispose.IsFamily && dispose.IsVirtual, type.Name);
			Assert.Equal(type, dispose.DeclaringType);
		}

		MethodInfo? setNativeBrush = typeof(Brush).GetMethod("SetNativeBrush", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(setNativeBrush);
		Assert.True(setNativeBrush.IsFamilyOrAssembly);
	}

	[Fact]
	public void DisposingThroughTheBaseClassDisposes()
	{
		Image image = new Bitmap(2, 2);
		image.Dispose();
		Assert.Throws<ArgumentException>(() => image.Width);
		Brush brush = new SolidBrush(Color.Red);
		brush.Dispose();
	}

	/// <summary>A class with the layout of LOGFONT, as applications declare it.</summary>
	[StructLayout(LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
	private sealed class LogFontClass
	{
		public int Height;
		public int Width;
		public int Escapement;
		public int Orientation;
		public int Weight;
		public byte Italic;
		public byte Underline;
		public byte StrikeOut;
		public byte CharacterSet;
		public byte OutPrecision;
		public byte ClipPrecision;
		public byte Quality;
		public byte PitchAndFamily;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string FaceName = string.Empty;
	}
}
