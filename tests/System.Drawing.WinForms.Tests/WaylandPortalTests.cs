// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Drawing.Interop.Screen;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The Wayland screen capture (<see cref="WaylandPortalCapture"/>): the crop of the portal's screenshot, and the whole
/// request against a mock Screenshot portal on a private D-Bus session bus (dbus-daemon), through the real GDBus calls.
/// </summary>
/// <remarks>
/// The mock portal tests need Linux, dbus-daemon and GIO; elsewhere they pass without checking anything, and say so in
/// the test output.
/// </remarks>
[Collection(nameof(ScreenCaptureCollection))]
public sealed class WaylandPortalTests : IDisposable
{
	private readonly ITestOutputHelper output;

	public WaylandPortalTests(ITestOutputHelper output) => this.output = output;

	public void Dispose()
	{
		ScreenCapture.BackendOverride = null;
		ScreenCoordinateConverter.Current = null;
	}

	[Fact]
	public void TheScreenshotIsCroppedAndBlackOutsideIt()
	{
		using Bitmap screen = Screenshot(10, 8);
		uint[] pixels = new uint[6 * 4];
		pixels.AsSpan().Fill(ScreenCapture.OpaqueBlack);

		// Two columns left of the image and one row below it.
		WaylandPortalCapture.Crop(screen, new Rectangle(-2, 5, 6, 4), pixels);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 6; x++)
			{
				int sx = x - 2, sy = 5 + y;
				uint expected = sx >= 0 && sy < 8 ? (uint)Pixel(sx, sy) : ScreenCapture.OpaqueBlack;
				Assert.Equal(expected, pixels[(y * 6) + x]);
			}
		}
	}

	[Fact]
	public void TheRequestPathFollowsThePortalRules()
		=> Assert.Equal("/org/freedesktop/portal/desktop/request/1_42/sdm_7", WaylandPortalCapture.RequestPath(":1.42", "sdm_7"));

	[Fact]
	public void TheScreenshotOfThePortalIsCopied()
	{
		using MockPortal? portal = this.StartPortal();
		if (portal is null)
		{
			return;
		}

		var capture = new WaylandPortalCapture(portal.Address);
		uint[] pixels = Capture(capture, new Rectangle(3, 2, 5, 4));
		for (int i = 0; i < pixels.Length; i++)
		{
			Assert.Equal((uint)Pixel(3 + (i % 5), 2 + (i / 5)), pixels[i]);
		}

		// Non-interactive, with the handle token on the predicted request path; the file is deleted after reading.
		MockPortal.Call call = Assert.Single(portal.Calls);
		Assert.False(call.Interactive);
		Assert.StartsWith("sdm_", call.Token, StringComparison.Ordinal);
		Assert.False(File.Exists(call.File));
	}

	[Fact]
	public void AnOldPortalThatIgnoresTheTokenWorksToo()
	{
		using MockPortal? portal = this.StartPortal(MockPortal.Mode.IgnoreToken);
		if (portal is null)
		{
			return;
		}

		uint[] pixels = Capture(new WaylandPortalCapture(portal.Address), new Rectangle(0, 0, 2, 2));
		Assert.Equal((uint)Pixel(1, 1), pixels[3]);
	}

	[Fact]
	public void CopyFromScreenUsesThePortalInAWaylandSession()
	{
		using MockPortal? portal = this.StartPortal();
		if (portal is null)
		{
			return;
		}

		string?[] saved = [Get("WAYLAND_DISPLAY"), Get("DBUS_SESSION_BUS_ADDRESS")];
		try
		{
			Set("WAYLAND_DISPLAY", "wayland-test");
			Set("DBUS_SESSION_BUS_ADDRESS", portal.Address);
			using Bitmap bitmap = new(8, 6, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.Red);
				g.CopyFromScreen(new Point(37, 27), new Point(2, 1), new Size(4, 4));
			}

			Assert.Equal(Pixel(37, 27), bitmap.GetPixel(2, 1).ToArgb());
			Assert.Equal(Pixel(39, 29), bitmap.GetPixel(4, 3).ToArgb());

			// The part of the block beyond the 40 x 30 screenshot is black; outside the block the bitmap is unchanged.
			Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(5, 1).ToArgb());
			Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(2, 4).ToArgb());
			Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		}
		finally
		{
			Set("WAYLAND_DISPLAY", saved[0]);
			Set("DBUS_SESSION_BUS_ADDRESS", saved[1]);
		}
	}

	[Fact]
	public void ADeniedRequestThrowsUnauthorizedAccessException()
	{
		using MockPortal? portal = this.StartPortal(MockPortal.Mode.Deny);
		if (portal is null)
		{
			return;
		}

		UnauthorizedAccessException e = Assert.Throws<UnauthorizedAccessException>(() => Capture(new WaylandPortalCapture(portal.Address), new Rectangle(0, 0, 2, 2)));
		Assert.Contains("not allowed", e.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AFailedRequestThrowsPlatformNotSupportedException()
	{
		using MockPortal? portal = this.StartPortal(MockPortal.Mode.Fail);
		if (portal is null)
		{
			return;
		}

		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => Capture(new WaylandPortalCapture(portal.Address), new Rectangle(0, 0, 2, 2)));
		Assert.Contains("response 2", e.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void APortalThatDoesNotAnswerTimesOut()
	{
		using MockPortal? portal = this.StartPortal(MockPortal.Mode.Silent);
		if (portal is null)
		{
			return;
		}

		var capture = new WaylandPortalCapture(portal.Address) { Timeout = TimeSpan.FromSeconds(1) };
		var watch = Stopwatch.StartNew();
		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => Capture(capture, new Rectangle(0, 0, 2, 2)));
		Assert.Contains("did not answer", e.Message, StringComparison.Ordinal);
		Assert.InRange(watch.Elapsed.TotalSeconds, 0.9, 20);
	}

	[Fact]
	public void ABusWithoutThePortalThrowsPlatformNotSupportedException()
	{
		using MockPortal? portal = this.StartPortal(MockPortal.Mode.NotOwned);
		if (portal is null)
		{
			return;
		}

		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => Capture(new WaylandPortalCapture(portal.Address), new Rectangle(0, 0, 2, 2)));
		Assert.Contains("xdg-desktop-portal", e.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ABusThatCannotBeReachedThrowsPlatformNotSupportedException()
	{
		if (!OperatingSystem.IsLinux() || Gio.Library is null)
		{
			this.output.WriteLine("Not Linux with GIO: skipped.");
			return;
		}

		PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(
			() => Capture(new WaylandPortalCapture("unix:path=/nonexistent/sdm-test-bus"), new Rectangle(0, 0, 2, 2)));
		Assert.Contains("D-Bus session bus", e.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void RequestsFromSeveralThreadsEachGetTheirScreenshot()
	{
		using MockPortal? portal = this.StartPortal();
		if (portal is null)
		{
			return;
		}

		var capture = new WaylandPortalCapture(portal.Address);
		Parallel.For(0, 6, i =>
		{
			uint[] pixels = Capture(capture, new Rectangle(i, i, 1, 1));
			Assert.Equal((uint)Pixel(i, i), pixels[0]);
		});
		Assert.Equal(6, portal.Calls.Count);
	}

	[Fact]
	public void LiveCaptureInAWaylandSessionIsOpaqueAndBlackOutsideTheDesktop()
	{
		if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Get("WAYLAND_DISPLAY")))
		{
			this.output.WriteLine("Not a Wayland session: skipped.");
			return;
		}

		using Bitmap bitmap = new(4, 2, PixelFormat.Format32bppArgb);
		try
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.Red);

			// Two pixels at the upper-left corner of the desktop, two left of it.
			g.CopyFromScreen(-2, 0, 0, 0, new Size(4, 2));
		}
		catch (Exception e) when (e is PlatformNotSupportedException or UnauthorizedAccessException)
		{
			this.output.WriteLine($"No capture in this Wayland session: {e.Message}");
			return;
		}

		Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Black.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
		Assert.Equal(255, bitmap.GetPixel(2, 0).A);
		Assert.NotEqual(Color.Red.ToArgb(), bitmap.GetPixel(3, 1).ToArgb());
		this.output.WriteLine($"Desktop pixel: {bitmap.GetPixel(2, 0)}");
	}

	/// <summary>The screenshot of the mock portal: every pixel different.</summary>
	internal static int Pixel(int x, int y) => unchecked((int)0xFF000000) | ((x * 6) << 16) | ((y * 8) << 8) | ((x + y) & 0xFF);

	internal static Bitmap Screenshot(int width, int height)
	{
		var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				bitmap.SetPixel(x, y, Color.FromArgb(Pixel(x, y)));
			}
		}

		return bitmap;
	}

	private static uint[] Capture(WaylandPortalCapture capture, Rectangle source)
	{
		uint[] pixels = new uint[source.Width * source.Height];
		pixels.AsSpan().Fill(ScreenCapture.OpaqueBlack);
		capture.Capture(source, pixels);
		return pixels;
	}

	private static string? Get(string name) => Environment.GetEnvironmentVariable(name);

	private static void Set(string name, string? value) => Environment.SetEnvironmentVariable(name, value);

	private MockPortal? StartPortal(MockPortal.Mode mode = MockPortal.Mode.Respond)
	{
		string? reason = MockPortal.Unavailable();
		if (reason is not null)
		{
			this.output.WriteLine($"No mock portal ({reason}): skipped.");
			return null;
		}

		return new MockPortal(mode);
	}
}

/// <summary>
/// A Screenshot portal on a private dbus-daemon: it owns <c>org.freedesktop.portal.Desktop</c>, answers
/// <c>Screenshot</c> with the request object path and emits <c>Response</c> with a new PNG file of a 40 x 30
/// screenshot, as xdg-desktop-portal does.
/// </summary>
internal sealed unsafe class MockPortal : IDisposable
{
	private const string Introspection = """
		<node>
		  <interface name="org.freedesktop.portal.Screenshot">
		    <method name="Screenshot">
		      <arg type="s" name="parent_window" direction="in"/>
		      <arg type="a{sv}" name="options" direction="in"/>
		      <arg type="o" name="handle" direction="out"/>
		    </method>
		  </interface>
		</node>
		""";

	private readonly Mode mode;
	private readonly string directory;
	private readonly Process daemon;
	private readonly Thread thread;
	private readonly ManualResetEventSlim ready = new();
	private readonly byte[] png;
	private volatile bool stop;
	private string? failure;
	private GCHandle self;

	public MockPortal(Mode mode)
	{
		this.mode = mode;
		this.directory = Directory.CreateTempSubdirectory("sdm-portal-").FullName;
		string socket = Path.Combine(this.directory, "bus");
		this.Address = "unix:path=" + socket;
		string config = Path.Combine(this.directory, "bus.conf");
		File.WriteAllText(config, $"""
			<busconfig>
			  <type>session</type>
			  <listen>{this.Address}</listen>
			  <auth>EXTERNAL</auth>
			  <policy context="default">
			    <allow send_destination="*" eavesdrop="true"/>
			    <allow eavesdrop="true"/>
			    <allow own="*"/>
			  </policy>
			</busconfig>
			""");
		this.daemon = Process.Start(new ProcessStartInfo("dbus-daemon", $"--config-file={config} --nofork --nopidfile")
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		})!;
		var watch = Stopwatch.StartNew();
		while (!File.Exists(socket))
		{
			if (watch.Elapsed > TimeSpan.FromSeconds(10) || this.daemon.HasExited)
			{
				throw new InvalidOperationException("dbus-daemon did not start: " + this.daemon.StandardError.ReadToEnd());
			}

			Thread.Sleep(10);
		}

		using (Bitmap screen = WaylandPortalTests.Screenshot(40, 30))
		using (var stream = new MemoryStream())
		{
			screen.Save(stream, ImageFormat.Png);
			this.png = stream.ToArray();
		}

		this.self = GCHandle.Alloc(this);
		this.thread = new Thread(this.Run) { IsBackground = true, Name = "mock portal" };
		this.thread.Start();
		if (!this.ready.Wait(TimeSpan.FromSeconds(10)) || this.failure is not null)
		{
			this.Dispose();
			throw new InvalidOperationException("The mock portal did not start: " + this.failure);
		}
	}

	public enum Mode
	{
		/// <summary>Answers with a screenshot on the request path of the token.</summary>
		Respond,

		/// <summary>Answers on a path of its own, as portals before 0.9.</summary>
		IgnoreToken,

		/// <summary>Answers with response 1 (denied or cancelled).</summary>
		Deny,

		/// <summary>Answers with response 2 (failed).</summary>
		Fail,

		/// <summary>Returns the request path and never answers.</summary>
		Silent,

		/// <summary>Does not own the portal's name.</summary>
		NotOwned,
	}

	public string Address { get; }

	public List<Call> Calls { get; } = [];

	/// <summary>Returns why there can be no mock portal here, or null.</summary>
	public static string? Unavailable()
	{
		if (!OperatingSystem.IsLinux())
		{
			return "not Linux";
		}

		if (Gio.Library is null || Extra.Value is null)
		{
			return "no GIO";
		}

		string? path = Environment.GetEnvironmentVariable("PATH")?.Split(':').Select(d => Path.Combine(d, "dbus-daemon")).FirstOrDefault(File.Exists);
		return path is null ? "no dbus-daemon" : null;
	}

	public void Dispose()
	{
		this.stop = true;
		this.thread?.Join(TimeSpan.FromSeconds(10));
		try
		{
			this.daemon.Kill();
			this.daemon.WaitForExit(5000);
		}
		catch (InvalidOperationException)
		{
		}

		this.daemon.Dispose();
		if (this.self.IsAllocated)
		{
			this.self.Free();
		}

		try
		{
			Directory.Delete(this.directory, true);
		}
		catch (IOException)
		{
		}
	}

	private static readonly Lazy<Functions?> Extra = new(Functions.Load);

	[UnmanagedCallersOnly]
	private static void OnMethodCall(IntPtr connection, byte* sender, byte* path, byte* iface, byte* method, IntPtr parameters, IntPtr invocation, IntPtr userData)
	{
		try
		{
			((MockPortal)GCHandle.FromIntPtr(userData).Target!).Handle(connection, Gio.String(sender)!, parameters, invocation);
		}
		catch (Exception ex)
		{
			((MockPortal)GCHandle.FromIntPtr(userData).Target!).failure = ex.ToString();
		}
	}

	private void Handle(IntPtr connection, string sender, IntPtr parameters, IntPtr invocation)
	{
		Gio g = Gio.Library!;
		Functions f = Extra.Value!;

		// (sa{sv}): the parent window and the options.
		IntPtr options = g.VariantGetChildValue(parameters, 1);
		string token = this.Lookup(options, "handle_token", "s", v => Gio.String(g.VariantGetString(v, null))!) ?? string.Empty;
		bool interactive = this.Lookup(options, "interactive", "b", v => f.VariantGetBoolean(v) != 0);
		g.VariantUnref(options);

		string requestPath = this.mode == Mode.IgnoreToken
			? $"/org/freedesktop/portal/desktop/request/legacy/{this.Calls.Count}"
			: WaylandPortalCapture.RequestPath(sender, token);
		string file = Path.Combine(this.directory, $"Screenshot {this.Calls.Count}.png");
		File.WriteAllBytes(file, this.png);
		lock (this.Calls)
		{
			this.Calls.Add(new Call(token, interactive, file));
		}

		IntPtr reply = g.Parse("(o)", $"(objectpath {Gio.Quote(requestPath)},)");
		f.ReturnValue(invocation, reply);
		g.VariantUnref(reply);
		if (this.mode == Mode.Silent)
		{
			return;
		}

		string response = this.mode switch
		{
			Mode.Deny => "(uint32 1, @a{sv} {})",
			Mode.Fail => "(uint32 2, @a{sv} {})",
			_ => $"(uint32 0, {{'uri': <{Gio.Quote(new Uri(file).AbsoluteUri)}>}})",
		};
		IntPtr signal = g.Parse("(ua{sv})", response);
		Gio.GError* error = null;
		fixed (byte* destination = Gio.Utf8(sender), p = Gio.Utf8(requestPath), i = Gio.Utf8("org.freedesktop.portal.Request"), n = Gio.Utf8("Response"))
		{
			f.EmitSignal(connection, destination, p, i, n, signal, &error);
		}

		g.VariantUnref(signal);
		if (g.TakeError(error) is { } message)
		{
			this.failure = message;
		}
	}

	private T? Lookup<T>(IntPtr dictionary, string key, string type, Func<IntPtr, T> read)
	{
		Gio g = Gio.Library!;
		IntPtr value;
		fixed (byte* k = Gio.Utf8(key), t = Gio.Utf8(type))
		{
			IntPtr variantType = g.VariantTypeNew(t);
			value = g.VariantLookupValue(dictionary, k, variantType);
			g.VariantTypeFree(variantType);
		}

		if (value == IntPtr.Zero)
		{
			return default;
		}

		T result = read(value);
		g.VariantUnref(value);
		return result;
	}

	private void Run()
	{
		Gio g = Gio.Library!;
		Functions f = Extra.Value!;
		IntPtr context = g.MainContextNew();
		g.MainContextPushThreadDefault(context);
		IntPtr connection = IntPtr.Zero;
		IntPtr vtable = IntPtr.Zero;
		try
		{
			Gio.GError* error = null;
			fixed (byte* a = Gio.Utf8(this.Address))
			{
				connection = g.ConnectionNewForAddressSync(a, Gio.BusClientFlags, IntPtr.Zero, IntPtr.Zero, &error);
			}

			if (connection == IntPtr.Zero)
			{
				throw new InvalidOperationException(g.TakeError(error));
			}

			IntPtr node;
			fixed (byte* xml = Gio.Utf8(Introspection))
			{
				node = f.NodeInfoNewForXml(xml, &error);
			}

			IntPtr info;
			fixed (byte* name = Gio.Utf8("org.freedesktop.portal.Screenshot"))
			{
				info = f.NodeInfoLookupInterface(node, name);
			}

			// GDBusInterfaceVTable: method_call, get_property, set_property and 8 padding pointers.
			vtable = Marshal.AllocHGlobal(IntPtr.Size * 11);
			new Span<byte>((void*)vtable, IntPtr.Size * 11).Clear();
			*(IntPtr*)vtable = (IntPtr)(delegate* unmanaged<IntPtr, byte*, byte*, byte*, byte*, IntPtr, IntPtr, IntPtr, void>)&OnMethodCall;
			fixed (byte* path = Gio.Utf8("/org/freedesktop/portal/desktop"))
			{
				if (f.RegisterObject(connection, path, info, vtable, GCHandle.ToIntPtr(this.self), IntPtr.Zero, &error) == 0)
				{
					throw new InvalidOperationException(g.TakeError(error));
				}
			}

			if (this.mode != Mode.NotOwned)
			{
				IntPtr parameters = g.Parse("(su)", "('org.freedesktop.portal.Desktop', uint32 4)");
				IntPtr reply;
				fixed (byte* bus = Gio.Utf8("org.freedesktop.DBus"), busPath = Gio.Utf8("/org/freedesktop/DBus"), method = Gio.Utf8("RequestName"))
				{
					reply = g.ConnectionCallSync(connection, bus, busPath, bus, method, parameters, IntPtr.Zero, 0, 5000, IntPtr.Zero, &error);
				}

				g.VariantUnref(parameters);
				if (reply == IntPtr.Zero)
				{
					throw new InvalidOperationException(g.TakeError(error));
				}

				g.VariantUnref(reply);
			}
		}
		catch (Exception ex)
		{
			this.failure = ex.Message;
		}
		finally
		{
			this.ready.Set();
		}

		while (!this.stop && this.failure is null)
		{
			if (g.MainContextIteration(context, 0) == 0)
			{
				Thread.Sleep(2);
			}
		}

		if (connection != IntPtr.Zero)
		{
			g.ConnectionCloseSync(connection, IntPtr.Zero, null);
			g.ObjectUnref(connection);
		}

		while (g.MainContextIteration(context, 0) != 0)
		{
		}

		g.MainContextPopThreadDefault(context);
		g.MainContextUnref(context);
	}

	public sealed record Call(string Token, bool Interactive, string File);

	/// <summary>The GDBus functions of the service side, which the capture does not use.</summary>
	private sealed class Functions
	{
		private Functions(IntPtr glib, IntPtr gio)
		{
			this.VariantGetBoolean = (delegate* unmanaged<IntPtr, int>)NativeLibrary.GetExport(glib, "g_variant_get_boolean");
			this.NodeInfoNewForXml = (delegate* unmanaged<byte*, Gio.GError**, IntPtr>)NativeLibrary.GetExport(gio, "g_dbus_node_info_new_for_xml");
			this.NodeInfoLookupInterface = (delegate* unmanaged<IntPtr, byte*, IntPtr>)NativeLibrary.GetExport(gio, "g_dbus_node_info_lookup_interface");
			this.RegisterObject = (delegate* unmanaged<IntPtr, byte*, IntPtr, IntPtr, IntPtr, IntPtr, Gio.GError**, uint>)NativeLibrary.GetExport(gio, "g_dbus_connection_register_object");
			this.ReturnValue = (delegate* unmanaged<IntPtr, IntPtr, void>)NativeLibrary.GetExport(gio, "g_dbus_method_invocation_return_value");
			this.EmitSignal = (delegate* unmanaged<IntPtr, byte*, byte*, byte*, byte*, IntPtr, Gio.GError**, int>)NativeLibrary.GetExport(gio, "g_dbus_connection_emit_signal");
		}

		public delegate* unmanaged<IntPtr, int> VariantGetBoolean { get; }

		public delegate* unmanaged<byte*, Gio.GError**, IntPtr> NodeInfoNewForXml { get; }

		public delegate* unmanaged<IntPtr, byte*, IntPtr> NodeInfoLookupInterface { get; }

		public delegate* unmanaged<IntPtr, byte*, IntPtr, IntPtr, IntPtr, IntPtr, Gio.GError**, uint> RegisterObject { get; }

		public delegate* unmanaged<IntPtr, IntPtr, void> ReturnValue { get; }

		public delegate* unmanaged<IntPtr, byte*, byte*, byte*, byte*, IntPtr, Gio.GError**, int> EmitSignal { get; }

		public static Functions? Load()
			=> NativeLibrary.TryLoad("libglib-2.0.so.0", out IntPtr glib) && NativeLibrary.TryLoad("libgio-2.0.so.0", out IntPtr gio)
				? new Functions(glib, gio)
				: null;
	}
}
