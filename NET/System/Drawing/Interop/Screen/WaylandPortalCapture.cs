// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The screen capture of a Wayland session: a screenshot of the whole desktop from the Screenshot portal
/// (<c>org.freedesktop.portal.Screenshot</c> of xdg-desktop-portal, over the D-Bus session bus, through GDBus), cropped
/// to the source rectangle.
/// </summary>
/// <remarks>
/// <para>
/// Wayland compositors give no client the pixels of the desktop directly; the portal asks the compositor (GNOME,
/// KDE, wlroots...) for a screenshot on the application's behalf, after the user allowed it. The request is
/// non-interactive: on the first request the desktop asks the user for permission (GNOME remembers the answer); a
/// denied or cancelled request throws an <see cref="UnauthorizedAccessException"/>.
/// </para>
/// <para>
/// The portal answers with the URI of a PNG file of the desktop: it is read, cropped and deleted. The coordinates are
/// those of that image: (0, 0) is its upper-left corner (the bounding box of the monitors), and the parts of the source
/// rectangle outside it are black. Each capture is a full screenshot, so it takes tens to hundreds of milliseconds.
/// </para>
/// <para>
/// The request follows the portal's Request protocol: the <c>Response</c> signal is subscribed on the request object
/// path predicted from the connection's unique name and a handle token before the call (so it cannot be missed), and
/// the path the call returns is accepted as well (portals older than 0.9 ignore the token). The signal is dispatched
/// by a main context of the calling thread, iterated until the response arrives or <see cref="Timeout"/> passes.
/// </para>
/// </remarks>
internal sealed unsafe class WaylandPortalCapture : IScreenCaptureBackend
{
	private const string PortalName = "org.freedesktop.portal.Desktop";
	private const string PortalPath = "/org/freedesktop/portal/desktop";
	private const string ScreenshotInterface = "org.freedesktop.portal.Screenshot";
	private const string RequestInterface = "org.freedesktop.portal.Request";

	private static readonly object CaptureLock = new();
	private static int tokenCounter;

	private readonly string? address;

	/// <summary>Initializes a new instance of the <see cref="WaylandPortalCapture"/> class.</summary>
	/// <param name="address">The D-Bus address of the session bus (<c>DBUS_SESSION_BUS_ADDRESS</c>), or null for
	/// GDBus's default (<c>$XDG_RUNTIME_DIR/bus</c>).</param>
	public WaylandPortalCapture(string? address) => this.address = string.IsNullOrEmpty(address) ? null : address;

	/// <inheritdoc/>
	public string Name => "Wayland (xdg-desktop-portal)";

	/// <summary>
	/// Gets or sets how long a request waits for the portal's answer: it includes the time the user takes to answer the
	/// permission dialog.
	/// </summary>
	internal TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);

	/// <inheritdoc/>
	public void Capture(Rectangle source, Span<uint> pixels)
	{
		string file;
		lock (CaptureLock)
		{
			file = this.RequestScreenshot();
		}

		try
		{
			byte[] png;
			try
			{
				png = File.ReadAllBytes(file);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				throw new PlatformNotSupportedException($"CopyFromScreen cannot read the screenshot of the Wayland portal ({file}): {ex.Message}", ex);
			}

			using var stream = new MemoryStream(png, writable: false);
			using var image = new Bitmap(stream);
			Crop(image, source, pixels);
		}
		finally
		{
			try
			{
				File.Delete(file);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// The portal's file stays: the capture succeeded.
			}
		}
	}

	/// <summary>Copies the part of <paramref name="image"/> under <paramref name="source"/> into the pixels.</summary>
	/// <param name="image">The screenshot.</param>
	/// <param name="source">The rectangle, in pixels of the screenshot.</param>
	/// <param name="pixels">The pixels, opaque black on entry, <c>source.Width</c> per row.</param>
	internal static void Crop(Bitmap image, Rectangle source, Span<uint> pixels)
	{
		Rectangle visible = Rectangle.Intersect(source, new Rectangle(0, 0, image.Width, image.Height));
		if (visible.Width <= 0 || visible.Height <= 0)
		{
			return;
		}

		BitmapData data = image.LockBits(visible, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int y = 0; y < visible.Height; y++)
			{
				var row = new ReadOnlySpan<uint>((byte*)data.Scan0 + ((long)y * data.Stride), visible.Width);
				Span<uint> target = pixels.Slice(((visible.Y - source.Y + y) * source.Width) + (visible.X - source.X), visible.Width);
				for (int x = 0; x < row.Length; x++)
				{
					target[x] = row[x] | ScreenCapture.OpaqueBlack;
				}
			}
		}
		finally
		{
			image.UnlockBits(data);
		}
	}

	/// <summary>Returns the request object path the portal uses for a sender and a handle token.</summary>
	/// <param name="uniqueName">The unique name of the connection (<c>:1.42</c>).</param>
	/// <param name="token">The handle token.</param>
	/// <returns>The object path.</returns>
	internal static string RequestPath(string uniqueName, string token)
		=> $"{PortalPath}/request/{uniqueName.TrimStart(':').Replace('.', '_')}/{token}";

	[UnmanagedCallersOnly]
	private static void OnResponse(IntPtr connection, byte* sender, byte* objectPath, byte* interfaceName, byte* signalName, IntPtr parameters, IntPtr userData)
	{
		try
		{
			if (GCHandle.FromIntPtr(userData).Target is Request request && Gio.Library is { } g)
			{
				request.Receive(g, Gio.String(objectPath), parameters);
			}
		}
		catch (Exception ex)
		{
			// Nothing may escape into GLib.
			if (GCHandle.FromIntPtr(userData).Target is Request request)
			{
				request.Fail(ex.Message);
			}
		}
	}

	/// <summary>Asks the portal for a screenshot and returns the path of its file.</summary>
	private string RequestScreenshot()
	{
		Gio g = Gio.Library ?? throw new PlatformNotSupportedException(
			"CopyFromScreen in a Wayland session needs GLib's GIO (libgio-2.0.so.0) to reach the desktop portal over D-Bus; it is not installed.");

		IntPtr context = g.MainContextNew();
		g.MainContextPushThreadDefault(context);
		IntPtr connection = IntPtr.Zero;
		uint subscription = 0;
		var request = new Request();
		GCHandle handle = GCHandle.Alloc(request);
		try
		{
			connection = this.Connect(g);
			string uniqueName = Gio.String(g.ConnectionGetUniqueName(connection)) ?? string.Empty;
			string token = $"sdm_{Environment.ProcessId}_{Interlocked.Increment(ref tokenCounter)}";
			request.Expected = RequestPath(uniqueName, token);

			// Subscribed before the call: the response may follow the reply at once.
			fixed (byte* iface = Gio.Utf8(RequestInterface), member = Gio.Utf8("Response"))
			{
				subscription = g.ConnectionSignalSubscribe(
					connection, null, iface, member, null, null, 0, (IntPtr)(delegate* unmanaged<IntPtr, byte*, byte*, byte*, byte*, IntPtr, IntPtr, void>)&OnResponse, GCHandle.ToIntPtr(handle), IntPtr.Zero);
			}

			request.Returned = this.Call(g, connection, token);

			DateTime deadline = DateTime.UtcNow + this.Timeout;
			while (!request.Done)
			{
				if (g.MainContextIteration(context, 0) == 0)
				{
					if (DateTime.UtcNow > deadline)
					{
						throw new PlatformNotSupportedException(
							$"CopyFromScreen: the Wayland desktop portal did not answer the screenshot request within {this.Timeout.TotalSeconds:0} seconds.");
					}

					Thread.Sleep(5);
				}
			}

			return request.Error is { } error ? throw new PlatformNotSupportedException(error)
				: request.Code switch
				{
					0 when request.Uri is { } uri => ToPath(uri),
					0 => throw new PlatformNotSupportedException("CopyFromScreen: the Wayland desktop portal answered without a screenshot."),
					1 => throw new UnauthorizedAccessException(
						"CopyFromScreen: the screenshot was not allowed (the request was denied or cancelled in the desktop's permission dialog)."),
					_ => throw new PlatformNotSupportedException(
						$"CopyFromScreen: the Wayland desktop portal could not take the screenshot (response {request.Code})."),
				};
		}
		finally
		{
			if (subscription != 0)
			{
				g.ConnectionSignalUnsubscribe(connection, subscription);
			}

			if (connection != IntPtr.Zero)
			{
				g.ConnectionCloseSync(connection, IntPtr.Zero, null);
				g.ObjectUnref(connection);
			}

			// Drains what the closed connection left (the unsubscription's notification), then the context goes.
			while (g.MainContextIteration(context, 0) != 0)
			{
			}

			g.MainContextPopThreadDefault(context);
			g.MainContextUnref(context);
			handle.Free();
		}
	}

	/// <summary>Opens a connection to the session bus.</summary>
	private IntPtr Connect(Gio g)
	{
		Gio.GError* error = null;
		string? busAddress = this.address;
		if (busAddress is null)
		{
			IntPtr found = g.AddressGetForBusSync(Gio.SessionBus, IntPtr.Zero, &error);
			string? message = g.TakeError(error);
			if (found == IntPtr.Zero)
			{
				throw new PlatformNotSupportedException($"CopyFromScreen in a Wayland session needs the D-Bus session bus: {message ?? "no address"}.");
			}

			busAddress = Gio.String((byte*)found);
			g.Free(found);
		}

		error = null;
		IntPtr connection;
		fixed (byte* a = Gio.Utf8(busAddress!))
		{
			connection = g.ConnectionNewForAddressSync(a, Gio.BusClientFlags, IntPtr.Zero, IntPtr.Zero, &error);
		}

		string? failure = g.TakeError(error);
		return connection != IntPtr.Zero ? connection
			: throw new PlatformNotSupportedException($"CopyFromScreen in a Wayland session cannot connect to the D-Bus session bus ({busAddress}): {failure}.");
	}

	/// <summary>Calls <c>Screenshot</c> and returns the request object path of the reply.</summary>
	private string? Call(Gio g, IntPtr connection, string token)
	{
		IntPtr parameters = g.Parse("(sa{sv})", $"('', {{'handle_token': <{Gio.Quote(token)}>, 'interactive': <false>, 'modal': <false>}})");
		IntPtr reply;
		Gio.GError* error = null;
		try
		{
			fixed (byte* name = Gio.Utf8(PortalName), path = Gio.Utf8(PortalPath), iface = Gio.Utf8(ScreenshotInterface), method = Gio.Utf8("Screenshot"))
			{
				reply = g.ConnectionCallSync(connection, name, path, iface, method, parameters, IntPtr.Zero, 0, 30_000, IntPtr.Zero, &error);
			}
		}
		finally
		{
			g.VariantUnref(parameters);
		}

		string? message = g.TakeError(error);
		if (reply == IntPtr.Zero)
		{
			throw new PlatformNotSupportedException(
				$"CopyFromScreen in a Wayland session needs xdg-desktop-portal with the Screenshot portal (GNOME, KDE and wlroots desktops have it): {message}");
		}

		try
		{
			IntPtr child = g.VariantGetChildValue(reply, 0);
			try
			{
				return Gio.String(g.VariantGetString(child, null));
			}
			finally
			{
				g.VariantUnref(child);
			}
		}
		finally
		{
			g.VariantUnref(reply);
		}
	}

	private static string ToPath(string uri)
		=> Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile ? parsed.LocalPath
			: throw new PlatformNotSupportedException($"CopyFromScreen: the Wayland desktop portal returned a screenshot that is not a file ({uri}).");

	/// <summary>The state of one request, shared with the signal callback.</summary>
	private sealed class Request
	{
		public string? Expected { get; set; }

		public string? Returned { get; set; }

		public bool Done { get; private set; }

		public uint Code { get; private set; }

		public string? Uri { get; private set; }

		public string? Error { get; private set; }

		public void Receive(Gio g, string? path, IntPtr parameters)
		{
			if (this.Done || path is null || (path != this.Expected && path != this.Returned))
			{
				return;
			}

			// (ua{sv}): the response code and the results.
			IntPtr code = g.VariantGetChildValue(parameters, 0);
			IntPtr results = g.VariantGetChildValue(parameters, 1);
			try
			{
				this.Code = g.VariantGetUInt32(code);
				IntPtr uri;
				fixed (byte* key = Gio.Utf8("uri"), s = Gio.Utf8("s"))
				{
					// Only a string value: another type would make g_variant_get_string fail.
					IntPtr stringType = g.VariantTypeNew(s);
					uri = g.VariantLookupValue(results, key, stringType);
					g.VariantTypeFree(stringType);
				}

				if (uri != IntPtr.Zero)
				{
					this.Uri = Gio.String(g.VariantGetString(uri, null));
					g.VariantUnref(uri);
				}
			}
			finally
			{
				g.VariantUnref(code);
				g.VariantUnref(results);
			}

			this.Done = true;
		}

		public void Fail(string message)
		{
			this.Error = message;
			this.Done = true;
		}
	}
}
