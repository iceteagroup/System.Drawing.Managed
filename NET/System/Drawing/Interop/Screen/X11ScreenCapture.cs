// Copyright (c) Ice Tea Group LLC.

// The structs keep the names of the Xlib headers.
#pragma warning disable SA1307, SA1310

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The screen capture of an X11 session (Linux, FreeBSD): <c>XGetImage</c> of the root window of the display, through
/// libX11 loaded at run time (libX11.so.6).
/// </summary>
/// <remarks>
/// <para>
/// The coordinates are those of the root window: (0, 0) is the upper-left corner of the bounding box of all the
/// monitors (RandR/Xinerama place them in one root window), they are never negative, and they are physical pixels (X11
/// has no logical scaling; a desktop scale factor is applied by the toolkits, not by the server). The parts of the
/// source rectangle outside the root window, negative coordinates included, are black.
/// </para>
/// <para>
/// Each capture opens its own connection to the display and closes it, success or failure. Xlib reports errors
/// through a process-wide handler whose default ends the process: the capture installs its own for the duration of
/// the request, under a lock, and restores the previous one.
/// </para>
/// </remarks>
internal sealed unsafe class X11ScreenCapture : IScreenCaptureBackend
{
	private const int ZPixmap = 2;
	private const int MSBFirst = 1;

	private static readonly object CaptureLock = new();
	private static Library? library;
	private static bool loaded;

	[ThreadStatic]
	private static int lastError;

	private readonly string display;

	/// <summary>Initializes a new instance of the <see cref="X11ScreenCapture"/> class.</summary>
	/// <param name="display">The display name (<c>DISPLAY</c>).</param>
	public X11ScreenCapture(string display) => this.display = display;

	/// <inheritdoc/>
	public string Name => "X11";

	/// <inheritdoc/>
	public void Capture(Rectangle source, Span<uint> pixels)
	{
		Library x = GetLibrary();
		lock (CaptureLock)
		{
			// XOpenDisplay gets the name: the process environment it would read may differ from Environment's.
			IntPtr dpy;
			byte[] name = Encoding.UTF8.GetBytes(this.display + "\0");
			fixed (byte* p = name)
			{
				dpy = x.OpenDisplay(p);
			}

			if (dpy == IntPtr.Zero)
			{
				throw new PlatformNotSupportedException(
					$"CopyFromScreen cannot open the X11 display '{this.display}': the X server is not running or does not accept this client (XAUTHORITY).");
			}

			try
			{
				this.CaptureCore(x, dpy, source, pixels);
			}
			finally
			{
				x.CloseDisplay(dpy);
			}
		}
	}

	private static Library GetLibrary()
	{
		if (!Volatile.Read(ref loaded))
		{
			lock (CaptureLock)
			{
				if (!loaded)
				{
					library = Library.Load();
					Volatile.Write(ref loaded, true);
				}
			}
		}

		return library ?? throw new PlatformNotSupportedException(
			"CopyFromScreen needs libX11 (libX11.so.6) to capture an X11 desktop, and it cannot be loaded.");
	}

	// The platform calling convention: cdecl on Linux and FreeBSD.
	[UnmanagedCallersOnly]
	private static int OnError(IntPtr display, XErrorEvent* error)
	{
		lastError = error->error_code;
		return 0;
	}

	private void CaptureCore(Library x, IntPtr dpy, Rectangle source, Span<uint> pixels)
	{
		nuint root = x.DefaultRootWindow(dpy);
		nuint rootReturn;
		int rx, ry;
		uint rootWidth, rootHeight, border, depth;
		if (x.GetGeometry(dpy, root, &rootReturn, &rx, &ry, &rootWidth, &rootHeight, &border, &depth) == 0)
		{
			throw new PlatformNotSupportedException($"CopyFromScreen cannot read the size of the root window of the X11 display '{this.display}'.");
		}

		// XGetImage fails (BadMatch) unless the rectangle is inside the window: read the part that is.
		Rectangle visible = Rectangle.Intersect(source, new Rectangle(0, 0, (int)Math.Min(rootWidth, int.MaxValue), (int)Math.Min(rootHeight, int.MaxValue)));
		if (visible.Width <= 0 || visible.Height <= 0)
		{
			return;
		}

		XImage* image;
		lastError = 0;
		IntPtr previous = x.SetErrorHandler((IntPtr)(delegate* unmanaged<IntPtr, XErrorEvent*, int>)&OnError);
		try
		{
			image = x.GetImage(dpy, root, visible.X, visible.Y, (uint)visible.Width, (uint)visible.Height, nuint.MaxValue, ZPixmap);
			x.Sync(dpy, 0);
		}
		finally
		{
			x.SetErrorHandler(previous);
		}

		if (image == null)
		{
			throw new PlatformNotSupportedException(
				$"CopyFromScreen cannot read the root window of the X11 display '{this.display}' (XGetImage failed, X error {lastError}).");
		}

		try
		{
			if (image->width < visible.Width || image->height < visible.Height || image->data == null)
			{
				throw new PlatformNotSupportedException($"CopyFromScreen received an incomplete image from the X11 display '{this.display}'.");
			}

			var converter = new X11Pixels(image->bits_per_pixel, image->byte_order == MSBFirst, image->red_mask, image->green_mask, image->blue_mask);
			var data = new ReadOnlySpan<byte>(image->data, checked(image->bytes_per_line * visible.Height));
			int offset = ((visible.Y - source.Y) * source.Width) + (visible.X - source.X);
			converter.Convert(data, image->bytes_per_line, visible.Width, visible.Height, pixels.Slice(offset), source.Width);
		}
		finally
		{
			// XDestroyImage is a macro of Xutil.h: the image's own destroy function frees the data and the image.
			((delegate* unmanaged[Cdecl]<XImage*, int>)image->destroy_image)(image);
		}
	}

	/// <summary>XErrorEvent (Xlib.h).</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct XErrorEvent
	{
		public int type;
		public IntPtr display;
		public nuint resourceid;
		public nuint serial;
		public byte error_code;
		public byte request_code;
		public byte minor_code;
	}

	/// <summary>XImage (Xlib.h), with the function table of the image (<c>f</c>) inline.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct XImage
	{
		public int width;
		public int height;
		public int xoffset;
		public int format;
		public byte* data;
		public int byte_order;
		public int bitmap_unit;
		public int bitmap_bit_order;
		public int bitmap_pad;
		public int depth;
		public int bytes_per_line;
		public int bits_per_pixel;
		public nuint red_mask;
		public nuint green_mask;
		public nuint blue_mask;
		public IntPtr obdata;
		public IntPtr create_image;
		public IntPtr destroy_image;
		public IntPtr get_pixel;
		public IntPtr put_pixel;
		public IntPtr sub_image;
		public IntPtr add_pixel;
	}

	/// <summary>The libX11 functions of the capture.</summary>
	private sealed class Library
	{
		private readonly delegate* unmanaged[Cdecl]<byte*, IntPtr> openDisplay;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, int> closeDisplay;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, nuint> defaultRootWindow;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, nuint, nuint*, int*, int*, uint*, uint*, uint*, uint*, int> getGeometry;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, nuint, int, int, uint, uint, nuint, int, XImage*> getImage;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, IntPtr> setErrorHandler;
		private readonly delegate* unmanaged[Cdecl]<IntPtr, int, int> sync;

		private Library(IntPtr handle)
		{
			this.openDisplay = (delegate* unmanaged[Cdecl]<byte*, IntPtr>)NativeLibrary.GetExport(handle, "XOpenDisplay");
			this.closeDisplay = (delegate* unmanaged[Cdecl]<IntPtr, int>)NativeLibrary.GetExport(handle, "XCloseDisplay");
			this.defaultRootWindow = (delegate* unmanaged[Cdecl]<IntPtr, nuint>)NativeLibrary.GetExport(handle, "XDefaultRootWindow");
			this.getGeometry = (delegate* unmanaged[Cdecl]<IntPtr, nuint, nuint*, int*, int*, uint*, uint*, uint*, uint*, int>)NativeLibrary.GetExport(handle, "XGetGeometry");
			this.getImage = (delegate* unmanaged[Cdecl]<IntPtr, nuint, int, int, uint, uint, nuint, int, XImage*>)NativeLibrary.GetExport(handle, "XGetImage");
			this.setErrorHandler = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(handle, "XSetErrorHandler");
			this.sync = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)NativeLibrary.GetExport(handle, "XSync");
		}

		public static Library? Load()
		{
			foreach (string name in new[] { "libX11.so.6", "libX11.so" })
			{
				if (NativeLibrary.TryLoad(name, out IntPtr handle))
				{
					try
					{
						return new Library(handle);
					}
					catch (EntryPointNotFoundException)
					{
						return null;
					}
				}
			}

			return null;
		}

		public IntPtr OpenDisplay(byte* name) => this.openDisplay(name);

		public int CloseDisplay(IntPtr dpy) => this.closeDisplay(dpy);

		public nuint DefaultRootWindow(IntPtr dpy) => this.defaultRootWindow(dpy);

		public int GetGeometry(IntPtr dpy, nuint drawable, nuint* root, int* x, int* y, uint* width, uint* height, uint* border, uint* depth)
			=> this.getGeometry(dpy, drawable, root, x, y, width, height, border, depth);

		public XImage* GetImage(IntPtr dpy, nuint drawable, int x, int y, uint width, uint height, nuint planes, int format)
			=> this.getImage(dpy, drawable, x, y, width, height, planes, format);

		public IntPtr SetErrorHandler(IntPtr handler) => this.setErrorHandler(handler);

		public int Sync(IntPtr dpy, int discard) => this.sync(dpy, discard);
	}
}
