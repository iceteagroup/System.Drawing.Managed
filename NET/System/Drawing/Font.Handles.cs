// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.ComponentModel;
using System.Drawing.Interop;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// The GDI members of <see cref="Font"/>: <see cref="LOGFONT"/> structures and font handles.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LOGFONT"/> conversions are managed and work on every platform. A <see cref="LOGFONT"/> gives the em height
/// in device pixels (a negative <c>lfHeight</c>) or the cell height (a positive one); the font made from it has the
/// unit <see cref="GraphicsUnit.World"/> and that em height, as with GDI+.
/// </para>
/// <para>
/// Font handles (HFONT) are real GDI handles on Windows when System.Drawing.Common is part of the application; elsewhere
/// <see cref="ToHfont"/> returns a handle that only <see cref="FromHfont"/> understands (see the remarks of
/// <see cref="Bitmap.GetHbitmap()"/>).
/// </para>
/// </remarks>
public sealed partial class Font
{
	// GDI+ parity: unverified (the default height of lfHeight = 0, and the weight from which a LOGFONT is bold).
	private const int DefaultLogFontHeight = 12;
	private const int BoldWeight = 600;

	/// <summary>Creates a <see cref="Font"/> from the specified Windows handle to a font (HFONT).</summary>
	/// <param name="hfont">A handle from <see cref="ToHfont"/> or, on Windows, any GDI font handle.</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <exception cref="ArgumentException"><paramref name="hfont"/> is not a font handle.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Font FromHfont(IntPtr hfont)
	{
		if (StandInHandles.TryGet<LogFontHandle>(hfont, out var standIn))
		{
			return FromLogFont(standIn.LogFont, IntPtr.Zero);
		}

		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && !StandInHandles.IsStandIn(hfont) && SystemDrawingCommon.IsAvailable)
		{
			return FromHfontCore(hfont);
		}

		throw new ArgumentException("Parameter is not valid.", nameof(hfont));
	}

	/// <summary>Creates a <see cref="Font"/> from the font selected into a Windows device context.</summary>
	/// <param name="hdc">The handle to a device context.</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: device contexts exist only there.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Font FromHdc(IntPtr hdc)
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Device contexts (HDC) exist only on Windows.");
		}

		SystemDrawingCommon.Require("device contexts (Font.FromHdc)");
		return FromHdcCore(hdc);
	}

	/// <summary>Creates a <see cref="Font"/> from a boxed <see cref="LOGFONT"/>, or an object of the same layout.</summary>
	/// <param name="lf">The <see cref="LOGFONT"/>.</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public static Font FromLogFont(object lf) => FromLogFont(lf, IntPtr.Zero);

	/// <summary>
	/// Creates a <see cref="Font"/> from a boxed <see cref="LOGFONT"/>, or an object of the same layout, for a device
	/// context.
	/// </summary>
	/// <param name="lf">The <see cref="LOGFONT"/>.</param>
	/// <param name="hdc">The handle to a device context (not used: a <see cref="LOGFONT"/> height is in device pixels).</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static unsafe Font FromLogFont(object lf, IntPtr hdc)
	{
		Arguments.ThrowIfNull(lf);
		if (lf is LOGFONT logFont)
		{
			return FromLogFont(in logFont, hdc);
		}

		if (Marshal.SizeOf(lf.GetType()) != sizeof(LOGFONT))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(lf));
		}

		logFont = default;
		Marshal.StructureToPtr(lf, new IntPtr(&logFont), false);
		return FromLogFont(in logFont, hdc);
	}

	/// <summary>Copies the attributes of this <see cref="Font"/> into a <see cref="LOGFONT"/> or an object of the same layout.</summary>
	/// <param name="logFont">The boxed structure or object that receives them.</param>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public void ToLogFont(object logFont) => this.ToLogFont(logFont, ScreenDpi());

	/// <summary>
	/// Copies the attributes of this <see cref="Font"/>, in the device pixels of <paramref name="graphics"/>, into a
	/// <see cref="LOGFONT"/> or an object of the same layout.
	/// </summary>
	/// <param name="logFont">The boxed structure or object that receives them.</param>
	/// <param name="graphics">The <see cref="Graphics"/> whose vertical resolution gives the pixels.</param>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public void ToLogFont(object logFont, Graphics graphics)
	{
		Arguments.ThrowIfNull(graphics);
		this.ToLogFont(logFont, graphics.DpiY);
	}

	/// <summary>Returns a handle to a Windows font (HFONT) with the attributes of this <see cref="Font"/>.</summary>
	/// <returns>The handle. On Windows the caller frees it with the GDI <c>DeleteObject</c> function.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para><para>Without GDI (not Windows, or no System.Drawing.Common) the handle is one that <see
	/// cref="FromHfont"/> understands.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public IntPtr ToHfont()
	{
		this.ThrowIfDisposedForHandle();
		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && SystemDrawingCommon.IsAvailable)
		{
			return this.ToHfontCore();
		}

		this.ToLogFont(out LOGFONT lf, ScreenDpi());
		return StandInHandles.Add(new LogFontHandle(lf));
	}

#if NET
	/// <summary>Creates a <see cref="Font"/> from a <see cref="LOGFONT"/>.</summary>
	/// <param name="logFont">The <see cref="LOGFONT"/>.</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public static Font FromLogFont(in LOGFONT logFont) => FromLogFont(in logFont, IntPtr.Zero);

	/// <summary>Creates a <see cref="Font"/> from a <see cref="LOGFONT"/> for a device context.</summary>
	/// <param name="logFont">The <see cref="LOGFONT"/>.</param>
	/// <param name="hdc">The handle to a device context (not used: a <see cref="LOGFONT"/> height is in device pixels).</param>
	/// <returns>The <see cref="Font"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public static Font FromLogFont(in LOGFONT logFont, IntPtr hdc) => FromLogFontCore(in logFont);

	/// <summary>Copies the attributes of this <see cref="Font"/>, in screen pixels, into a <see cref="LOGFONT"/>.</summary>
	/// <param name="logFont">The structure that receives them.</param>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public void ToLogFont(out LOGFONT logFont) => this.ToLogFont(out logFont, ScreenDpi());

	/// <summary>Copies the attributes of this <see cref="Font"/>, in the device pixels of a graphics, into a <see cref="LOGFONT"/>.</summary>
	/// <param name="logFont">The structure that receives them.</param>
	/// <param name="graphics">The <see cref="Graphics"/> whose vertical resolution gives the pixels.</param>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common; it
	/// is managed and works on every platform.</para></remarks>
	public void ToLogFont(out LOGFONT logFont, Graphics graphics)
	{
		Arguments.ThrowIfNull(graphics);
		this.ToLogFont(out logFont, graphics.DpiY);
	}
#else
	private static Font FromLogFont(in LOGFONT logFont, IntPtr hdc) => FromLogFontCore(in logFont);
#endif

	/// <summary>The resolution of the screen: the system DPI on Windows with System.Drawing.Common, else 96.</summary>
	/// <returns>The vertical resolution.</returns>
	internal static float ScreenDpi()
		=> OperatingSystem.IsWindowsVersionAtLeast(6, 1) && SystemDrawingCommon.IsAvailable ? ScreenDpiCore() : GraphicsUnitConverter.SystemResolution;

	private static Font FromLogFontCore(in LOGFONT logFont)
	{
		string name = logFont.FaceName;
		bool vertical = name.StartsWith("@", StringComparison.Ordinal);
		if (vertical)
		{
			name = name.Substring(1);
		}

		FontStyle style = (logFont.lfWeight >= BoldWeight ? FontStyle.Bold : FontStyle.Regular)
			| (logFont.lfItalic != 0 ? FontStyle.Italic : FontStyle.Regular)
			| (logFont.lfUnderline != 0 ? FontStyle.Underline : FontStyle.Regular)
			| (logFont.lfStrikeOut != 0 ? FontStyle.Strikeout : FontStyle.Regular);

		using Font probe = new(name.Length == 0 ? "Microsoft Sans Serif" : name, 12F, style, GraphicsUnit.World, logFont.lfCharSet, vertical);
		float em;
		if (logFont.lfHeight < 0)
		{
			em = -(float)logFont.lfHeight;
		}
		else if (logFont.lfHeight > 0)
		{
			// The cell height (ascent + descent) in pixels.
			FontFamily family = probe.FontFamily;
			int cell = family.GetCellAscent(style) + family.GetCellDescent(style);
			em = cell > 0 ? logFont.lfHeight * (float)family.GetEmHeight(style) / cell : logFont.lfHeight;
		}
		else
		{
			em = DefaultLogFontHeight;
		}

		return new Font(probe.FontFamily, em, style, GraphicsUnit.World, logFont.lfCharSet, vertical);
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Font FromHfontCore(IntPtr hfont)
	{
		using Gdi.Font native = Gdi.Font.FromHfont(hfont);
		return FromNative(native);
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Font FromHdcCore(IntPtr hdc)
	{
		using Gdi.Font native = Gdi.Font.FromHdc(hdc);
		return FromNative(native);
	}

	[SupportedOSPlatform("windows6.1")]
	private static Font FromNative(Gdi.Font native)
		=> new(native.Name, native.Size, (FontStyle)native.Style, (GraphicsUnit)native.Unit, native.GdiCharSet, native.GdiVerticalFont);

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float ScreenDpiCore()
	{
		using Gdi.Graphics graphics = Gdi.Graphics.FromHwnd(IntPtr.Zero);
		return graphics.DpiY;
	}

	private unsafe void ToLogFont(object logFont, float dpi)
	{
		Arguments.ThrowIfNull(logFont);
		Type type = logFont.GetType();
		if (Marshal.SizeOf(type) != sizeof(LOGFONT))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(logFont));
		}

		this.ToLogFont(out LOGFONT native, dpi);
		if (!type.IsValueType)
		{
			Marshal.PtrToStructure(new IntPtr(&native), logFont);
		}
		else
		{
			// A boxed structure: copied into the box, as System.Drawing.Common does.
			GCHandle handle = GCHandle.Alloc(logFont, GCHandleType.Pinned);
			try
			{
				Buffer.MemoryCopy(&native, (void*)handle.AddrOfPinnedObject(), sizeof(LOGFONT), sizeof(LOGFONT));
			}
			finally
			{
				handle.Free();
			}
		}
	}

	// GDI+ parity: unverified (lfQuality, lfOutPrecision and lfPitchAndFamily, which GDI+ fills from the font).
	private void ToLogFont(out LOGFONT logFont, float dpi)
	{
		this.ThrowIfDisposedForHandle();
		logFont = default;
		logFont.lfHeight = -(int)MathF.Round(this.GetSizeInPixels(dpi));
		logFont.lfWeight = this.Bold ? 700 : 400;
		logFont.lfItalic = this.Italic ? (byte)1 : (byte)0;
		logFont.lfUnderline = this.Underline ? (byte)1 : (byte)0;
		logFont.lfStrikeOut = this.Strikeout ? (byte)1 : (byte)0;
		logFont.lfCharSet = this.GdiCharSet;
		logFont.FaceName = (this.GdiVerticalFont ? "@" : string.Empty) + this.FontFamily.Name;
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private IntPtr ToHfontCore()
	{
		this.ToLogFont(out LOGFONT lf, ScreenDpiCore());
		using Gdi.Font native = new(this.FontFamily.Name, -lf.lfHeight, (Gdi.FontStyle)this.Style, Gdi.GraphicsUnit.Pixel, this.GdiCharSet, this.GdiVerticalFont);
		return native.ToHfont();
	}

	private void ThrowIfDisposedForHandle()
	{
		if (this.isDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}
	}

	/// <summary>The object of a stand-in font handle.</summary>
	private sealed class LogFontHandle(LOGFONT logFont)
	{
		public LOGFONT LogFont { get; } = logFont;
	}
}
