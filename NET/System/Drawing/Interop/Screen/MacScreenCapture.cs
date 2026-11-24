// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The screen capture of macOS: ScreenCaptureKit (<c>SCScreenshotManager</c>) on macOS 14 and later, the CoreGraphics
/// window list (<c>CGWindowListCreateImage</c>, the supported API until macOS 14 deprecated it) before.
/// </summary>
/// <remarks>
/// <para>
/// The coordinates are points of the global display space of Quartz (<c>CGDisplayBounds</c>, <c>NSScreen</c> with the
/// y axis flipped): (0, 0) is the upper-left corner of the main display, y grows downwards, and the displays left of or
/// above the main one have negative coordinates. One point of the source becomes one pixel of the destination: a
/// display with a backing scale factor of 2 (Retina) has 2 x 2 physical pixels per point; it is captured at its
/// physical resolution and filtered down to one pixel per point, so a block of 100 x 100 is 100 x 100 points of the
/// screen (200 x 200 physical pixels on a Retina display) and fills 100 x 100 pixels of the destination. The parts of
/// the source that no display covers are black. The colors are converted to sRGB; the cursor is not captured.
/// </para>
/// <para>
/// The capture needs the Screen Recording permission (System Settings, Privacy &amp; Security). Without it the first
/// capture asks the system to show its permission prompt (<c>CGRequestScreenCaptureAccess</c>) and every capture
/// throws an <see cref="UnauthorizedAccessException"/> until the permission is granted and the application restarted.
/// </para>
/// </remarks>
internal sealed unsafe class MacScreenCapture : IScreenCaptureBackend
{
	private const int BlockHasCopyDispose = 1 << 25;
	private const int BlockHasSignature = 1 << 30;
	private const uint BitmapInfoBgrx = 0x2006; // kCGImageAlphaNoneSkipFirst | kCGBitmapByteOrder32Little
	private const int InterpolationHigh = 3; // kCGInterpolationHigh
	private const uint WindowListOptionOnScreenOnly = 1;
	private const uint PixelFormatBgra = 0x42475241; // kCVPixelFormatType_32BGRA, 'BGRA'
	private const long UserDeclinedError = -3801; // SCStreamErrorUserDeclined
	private const string ScreenCaptureKitErrorDomain = "com.apple.ScreenCaptureKit.SCStreamErrorDomain";
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

	private static readonly object LoadLock = new();
	private static MacScreenCapture? instance;
	private static string? loadError;

	// libobjc
	private readonly delegate* unmanaged<byte*, IntPtr> getClass;
	private readonly delegate* unmanaged<byte*, IntPtr> registerName;
	private readonly delegate* unmanaged<IntPtr> poolPush;
	private readonly delegate* unmanaged<IntPtr, void> poolPop;
	private readonly IntPtr msgSend;
	private readonly IntPtr stackBlock;

	// libSystem and CoreFoundation: the main thread runs its run loop while it waits for ScreenCaptureKit.
	private readonly delegate* unmanaged<int> isMainThread;
	private readonly delegate* unmanaged<IntPtr, double, byte, int> runLoopRunInMode;
	private readonly IntPtr defaultRunLoopMode;

	// CoreGraphics
	private readonly delegate* unmanaged<byte> preflightAccess;
	private readonly delegate* unmanaged<byte> requestAccess;
	private readonly delegate* unmanaged<uint, uint*, uint*, int> getActiveDisplayList;
	private readonly delegate* unmanaged<uint, CGRect> displayBounds;
	private readonly delegate* unmanaged<CGRect, uint, uint, uint, IntPtr> windowListCreateImage;
	private readonly delegate* unmanaged<IntPtr, IntPtr> imageRetain;
	private readonly delegate* unmanaged<IntPtr, void> imageRelease;
	private readonly delegate* unmanaged<IntPtr, IntPtr> colorSpaceCreateWithName;
	private readonly delegate* unmanaged<IntPtr, void> colorSpaceRelease;
	private readonly delegate* unmanaged<void*, nuint, nuint, nuint, nuint, IntPtr, uint, IntPtr> bitmapContextCreate;
	private readonly delegate* unmanaged<IntPtr, int, void> setInterpolationQuality;
	private readonly delegate* unmanaged<IntPtr, CGRect, IntPtr, void> drawImage;
	private readonly delegate* unmanaged<IntPtr, void> contextRelease;
	private readonly IntPtr srgbName;

	// ScreenCaptureKit (macOS 14 and later), or 0.
	private readonly IntPtr screenshotManager;
	private readonly IntPtr shareableContent;
	private readonly IntPtr contentFilter;
	private readonly IntPtr streamConfiguration;
	private readonly IntPtr nsArray;

	private readonly BlockDescriptor* contentDescriptor;
	private readonly BlockDescriptor* imageDescriptor;

	private MacScreenCapture(IntPtr objc, IntPtr system, IntPtr coreFoundation, IntPtr coreGraphics, IntPtr screenCaptureKit)
	{
		this.getClass = (delegate* unmanaged<byte*, IntPtr>)NativeLibrary.GetExport(objc, "objc_getClass");
		this.registerName = (delegate* unmanaged<byte*, IntPtr>)NativeLibrary.GetExport(objc, "sel_registerName");
		this.poolPush = (delegate* unmanaged<IntPtr>)NativeLibrary.GetExport(objc, "objc_autoreleasePoolPush");
		this.poolPop = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(objc, "objc_autoreleasePoolPop");
		this.msgSend = NativeLibrary.GetExport(objc, "objc_msgSend");
		this.stackBlock = NativeLibrary.GetExport(system, "_NSConcreteStackBlock");
		this.isMainThread = (delegate* unmanaged<int>)NativeLibrary.GetExport(system, "pthread_main_np");
		this.runLoopRunInMode = (delegate* unmanaged<IntPtr, double, byte, int>)NativeLibrary.GetExport(coreFoundation, "CFRunLoopRunInMode");
		this.defaultRunLoopMode = *(IntPtr*)NativeLibrary.GetExport(coreFoundation, "kCFRunLoopDefaultMode");

		this.preflightAccess = (delegate* unmanaged<byte>)NativeLibrary.GetExport(coreGraphics, "CGPreflightScreenCaptureAccess");
		this.requestAccess = (delegate* unmanaged<byte>)NativeLibrary.GetExport(coreGraphics, "CGRequestScreenCaptureAccess");
		this.getActiveDisplayList = (delegate* unmanaged<uint, uint*, uint*, int>)NativeLibrary.GetExport(coreGraphics, "CGGetActiveDisplayList");
		this.displayBounds = (delegate* unmanaged<uint, CGRect>)NativeLibrary.GetExport(coreGraphics, "CGDisplayBounds");
		this.imageRetain = (delegate* unmanaged<IntPtr, IntPtr>)NativeLibrary.GetExport(coreGraphics, "CGImageRetain");
		this.imageRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(coreGraphics, "CGImageRelease");
		this.colorSpaceCreateWithName = (delegate* unmanaged<IntPtr, IntPtr>)NativeLibrary.GetExport(coreGraphics, "CGColorSpaceCreateWithName");
		this.colorSpaceRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(coreGraphics, "CGColorSpaceRelease");
		this.bitmapContextCreate = (delegate* unmanaged<void*, nuint, nuint, nuint, nuint, IntPtr, uint, IntPtr>)NativeLibrary.GetExport(coreGraphics, "CGBitmapContextCreate");
		this.setInterpolationQuality = (delegate* unmanaged<IntPtr, int, void>)NativeLibrary.GetExport(coreGraphics, "CGContextSetInterpolationQuality");
		this.drawImage = (delegate* unmanaged<IntPtr, CGRect, IntPtr, void>)NativeLibrary.GetExport(coreGraphics, "CGContextDrawImage");
		this.contextRelease = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(coreGraphics, "CGContextRelease");
		this.srgbName = *(IntPtr*)NativeLibrary.GetExport(coreGraphics, "kCGColorSpaceSRGB");

		// Obsoleted by the macOS 15 SDK, still exported: the capture of macOS 12 and 13.
		if (NativeLibrary.TryGetExport(coreGraphics, "CGWindowListCreateImage", out IntPtr windowList))
		{
			this.windowListCreateImage = (delegate* unmanaged<CGRect, uint, uint, uint, IntPtr>)windowList;
		}

		if (screenCaptureKit != IntPtr.Zero && OperatingSystem.IsMacOSVersionAtLeast(14))
		{
			this.screenshotManager = this.Class("SCScreenshotManager");
			this.shareableContent = this.Class("SCShareableContent");
			this.contentFilter = this.Class("SCContentFilter");
			this.streamConfiguration = this.Class("SCStreamConfiguration");
			this.nsArray = this.Class("NSArray");
		}

		this.contentDescriptor = CreateDescriptor("v@?@@");
		this.imageDescriptor = CreateDescriptor("v@?^{CGImage=}@");
	}

	/// <summary>Gets the backend.</summary>
	/// <exception cref="PlatformNotSupportedException">The system libraries cannot be loaded.</exception>
	public static MacScreenCapture Instance
	{
		get
		{
			lock (LoadLock)
			{
				if (instance is null && loadError is null)
				{
					try
					{
						instance = Load();
					}
					catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
					{
						loadError = e.Message;
					}
				}

				return instance ?? throw new PlatformNotSupportedException(
					$"CopyFromScreen cannot load the macOS screen capture libraries (CoreGraphics, the Objective-C runtime): {loadError}");
			}
		}
	}

	/// <inheritdoc/>
	public string Name => "macOS";

	private bool UsesScreenCaptureKit => this.screenshotManager != IntPtr.Zero && this.shareableContent != IntPtr.Zero
		&& this.contentFilter != IntPtr.Zero && this.streamConfiguration != IntPtr.Zero && this.nsArray != IntPtr.Zero;

	/// <inheritdoc/>
	public void Capture(Rectangle source, Span<uint> pixels)
	{
		uint displays;
		if (this.getActiveDisplayList(0, null, &displays) != 0 || displays == 0)
		{
			throw new PlatformNotSupportedException(
				"CopyFromScreen needs a desktop: the process has no access to an active display (a session without the window server, such as SSH or a launch daemon).");
		}

		this.EnsureAccess();

		IntPtr pool = this.poolPush();
		try
		{
			// The context draws into the pixels: it is released before they are unpinned.
			fixed (uint* p = pixels)
			{
				IntPtr colorSpace = this.colorSpaceCreateWithName(this.srgbName);
				IntPtr context = IntPtr.Zero;
				try
				{
					context = this.bitmapContextCreate(p, (nuint)source.Width, (nuint)source.Height, 8, (nuint)source.Width * 4, colorSpace, BitmapInfoBgrx);
					if (context == IntPtr.Zero)
					{
						throw new OutOfMemoryException("CopyFromScreen cannot create the bitmap context of the capture.");
					}

					this.setInterpolationQuality(context, InterpolationHigh);
					if (this.UsesScreenCaptureKit)
					{
						this.CaptureWithScreenCaptureKit(source, context);
					}
					else
					{
						this.CaptureWithWindowList(source, context);
					}
				}
				finally
				{
					if (context != IntPtr.Zero)
					{
						this.contextRelease(context);
					}

					if (colorSpace != IntPtr.Zero)
					{
						this.colorSpaceRelease(colorSpace);
					}
				}
			}
		}
		finally
		{
			this.poolPop(pool);
		}

		// The skipped byte of the context is not alpha: make every pixel opaque.
		foreach (ref uint pixel in pixels)
		{
			pixel |= 0xFF000000;
		}
	}

	private static MacScreenCapture Load()
	{
		IntPtr objc = NativeLibrary.Load("/usr/lib/libobjc.A.dylib");
		IntPtr system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
		IntPtr coreFoundation = NativeLibrary.Load("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation");
		IntPtr coreGraphics = NativeLibrary.Load("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics");
		NativeLibrary.TryLoad("/System/Library/Frameworks/Foundation.framework/Foundation", out _);
		NativeLibrary.TryLoad("/System/Library/Frameworks/ScreenCaptureKit.framework/ScreenCaptureKit", out IntPtr screenCaptureKit);
		return new MacScreenCapture(objc, system, coreFoundation, coreGraphics, screenCaptureKit);
	}

	private static BlockDescriptor* CreateDescriptor(string signature)
	{
		// Allocated once and never freed: the block runtime may read them as long as a copy of a block lives.
		byte[] bytes = Encoding.ASCII.GetBytes(signature + "\0");
		byte* text = (byte*)Marshal.AllocHGlobal(bytes.Length);
		bytes.CopyTo(new Span<byte>(text, bytes.Length));

		var descriptor = (BlockDescriptor*)Marshal.AllocHGlobal(sizeof(BlockDescriptor));
		descriptor->Reserved = 0;
		descriptor->Size = (nuint)sizeof(BlockLiteral);
		descriptor->Copy = (IntPtr)(delegate* unmanaged<BlockLiteral*, BlockLiteral*, void>)&CopyBlock;
		descriptor->Dispose = (IntPtr)(delegate* unmanaged<BlockLiteral*, void>)&DisposeBlock;
		descriptor->Signature = text;
		return descriptor;
	}

	// Block_copy copies the literal to the heap and calls this: the copy gets its own handle to the completion.
	[UnmanagedCallersOnly]
	private static void CopyBlock(BlockLiteral* destination, BlockLiteral* source)
		=> destination->Context = GCHandle.ToIntPtr(GCHandle.Alloc(GCHandle.FromIntPtr(source->Context).Target));

	[UnmanagedCallersOnly]
	private static void DisposeBlock(BlockLiteral* block) => GCHandle.FromIntPtr(block->Context).Free();

	// completionHandler:^(SCShareableContent *content, NSError *error)
	[UnmanagedCallersOnly]
	private static void OnShareableContent(BlockLiteral* block, IntPtr content, IntPtr error)
		=> ((Completion)GCHandle.FromIntPtr(block->Context).Target!).Complete(content, error);

	// completionHandler:^(CGImageRef image, NSError *error)
	[UnmanagedCallersOnly]
	private static void OnImage(BlockLiteral* block, IntPtr image, IntPtr error)
		=> ((Completion)GCHandle.FromIntPtr(block->Context).Target!).Complete(image, error);

	private void EnsureAccess()
	{
		if (this.preflightAccess() != 0)
		{
			return;
		}

		// Shows the system prompt the first time; the permission applies after the application restarts.
		this.requestAccess();
		throw new UnauthorizedAccessException(
			"CopyFromScreen needs the Screen Recording permission, which this application does not have. Allow it in System "
			+ "Settings > Privacy & Security > Screen & System Audio Recording (Screen Recording before macOS 15) for the "
			+ "application, or for the terminal or IDE that started it, then restart the application.");
	}

	private bool IntersectsADisplay(CGRect rect)
	{
		uint count;
		if (this.getActiveDisplayList(0, null, &count) != 0 || count == 0)
		{
			return false;
		}

		uint* displays = stackalloc uint[(int)Math.Min(count, 64)];
		if (this.getActiveDisplayList(Math.Min(count, 64), displays, &count) != 0)
		{
			return false;
		}

		for (int i = 0; i < count; i++)
		{
			if (CGRect.Intersect(this.displayBounds(displays[i]), rect).Width > 0)
			{
				return true;
			}
		}

		return false;
	}

	private void CaptureWithWindowList(Rectangle source, IntPtr context)
	{
		if (this.windowListCreateImage == null)
		{
			throw new PlatformNotSupportedException("CopyFromScreen found neither ScreenCaptureKit nor CGWindowListCreateImage on this version of macOS.");
		}

		// CGWindowListCreateImage may fail for a rectangle no display covers: that rectangle stays black.
		if (!this.IntersectsADisplay(new CGRect(source.X, source.Y, source.Width, source.Height)))
		{
			return;
		}

		// One image of the rectangle, at the physical resolution of the displays; what no display covers is transparent.
		IntPtr image = this.windowListCreateImage(new CGRect(source.X, source.Y, source.Width, source.Height), WindowListOptionOnScreenOnly, 0, 0);
		if (image == IntPtr.Zero)
		{
			throw new PlatformNotSupportedException("CopyFromScreen cannot capture the screen (CGWindowListCreateImage failed).");
		}

		try
		{
			this.drawImage(context, new CGRect(0, 0, source.Width, source.Height), image);
		}
		finally
		{
			this.imageRelease(image);
		}
	}

	private void CaptureWithScreenCaptureKit(Rectangle source, IntPtr context)
	{
		IntPtr content = this.GetShareableContent();
		try
		{
			IntPtr displays = this.Send(content, "displays");
			nuint count = ((delegate* unmanaged<IntPtr, IntPtr, nuint>)this.msgSend)(displays, this.Selector("count"));
			if (count == 0)
			{
				throw new PlatformNotSupportedException("CopyFromScreen needs a desktop: ScreenCaptureKit reports no display.");
			}

			IntPtr objectAtIndex = this.Selector("objectAtIndex:");
			IntPtr displayId = this.Selector("displayID");
			for (nuint i = 0; i < count; i++)
			{
				IntPtr display = ((delegate* unmanaged<IntPtr, IntPtr, nuint, IntPtr>)this.msgSend)(displays, objectAtIndex, i);
				uint id = ((delegate* unmanaged<IntPtr, IntPtr, uint>)this.msgSend)(display, displayId);
				CGRect bounds = this.displayBounds(id);
				CGRect part = CGRect.Intersect(bounds, new CGRect(source.X, source.Y, source.Width, source.Height));
				if (part.Width > 0 && part.Height > 0)
				{
					this.CaptureDisplay(display, bounds, part, source, context);
				}
			}
		}
		finally
		{
			this.Send(content, "release");
		}
	}

	/// <summary>Captures the part of a display in the source rectangle and draws it at its place in the context.</summary>
	private void CaptureDisplay(IntPtr display, CGRect bounds, CGRect part, Rectangle source, IntPtr context)
	{
		IntPtr filter = IntPtr.Zero;
		IntPtr configuration = IntPtr.Zero;
		IntPtr image = IntPtr.Zero;
		try
		{
			IntPtr noWindows = this.Send(this.nsArray, "array");
			filter = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)this.msgSend)(
				this.Send(this.contentFilter, "alloc"), this.Selector("initWithDisplay:excludingWindows:"), display, noWindows);

			// Points to physical pixels of the display (2 on Retina displays).
			float scale = 1;
			if (this.RespondsTo(filter, "pointPixelScale"))
			{
				scale = ((delegate* unmanaged<IntPtr, IntPtr, float>)this.msgSend)(filter, this.Selector("pointPixelScale"));
				scale = scale > 0 ? scale : 1;
			}

			configuration = this.Send(this.Send(this.streamConfiguration, "alloc"), "init");
			var local = new CGRect(part.X - bounds.X, part.Y - bounds.Y, part.Width, part.Height);
			((delegate* unmanaged<IntPtr, IntPtr, CGRect, void>)this.msgSend)(configuration, this.Selector("setSourceRect:"), local);
			((delegate* unmanaged<IntPtr, IntPtr, nuint, void>)this.msgSend)(configuration, this.Selector("setWidth:"), (nuint)Math.Max(1, Math.Round(part.Width * scale)));
			((delegate* unmanaged<IntPtr, IntPtr, nuint, void>)this.msgSend)(configuration, this.Selector("setHeight:"), (nuint)Math.Max(1, Math.Round(part.Height * scale)));
			((delegate* unmanaged<IntPtr, IntPtr, byte, void>)this.msgSend)(configuration, this.Selector("setShowsCursor:"), 0);
			((delegate* unmanaged<IntPtr, IntPtr, uint, void>)this.msgSend)(configuration, this.Selector("setPixelFormat:"), PixelFormatBgra);

			var completion = new Completion(this, retainsImage: true);
			GCHandle handle = GCHandle.Alloc(completion);
			try
			{
				BlockLiteral block = this.CreateBlock(handle, (IntPtr)(delegate* unmanaged<BlockLiteral*, IntPtr, IntPtr, void>)&OnImage, this.imageDescriptor);
				((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, BlockLiteral*, void>)this.msgSend)(
					this.screenshotManager, this.Selector("captureImageWithFilter:configuration:completionHandler:"), filter, configuration, &block);
			}
			finally
			{
				handle.Free();
			}

			image = completion.Wait("SCScreenshotManager captureImageWithFilter");

			// CoreGraphics contexts have their origin at the bottom left.
			var destination = new CGRect(part.X - source.X, source.Height - (part.Y - source.Y) - part.Height, part.Width, part.Height);
			this.drawImage(context, destination, image);
		}
		finally
		{
			if (image != IntPtr.Zero)
			{
				this.imageRelease(image);
			}

			if (configuration != IntPtr.Zero)
			{
				this.Send(configuration, "release");
			}

			if (filter != IntPtr.Zero)
			{
				this.Send(filter, "release");
			}
		}
	}

	/// <summary>Returns the shareable content (the displays), retained.</summary>
	private IntPtr GetShareableContent()
	{
		var completion = new Completion(this, retainsImage: false);
		GCHandle handle = GCHandle.Alloc(completion);
		try
		{
			BlockLiteral block = this.CreateBlock(handle, (IntPtr)(delegate* unmanaged<BlockLiteral*, IntPtr, IntPtr, void>)&OnShareableContent, this.contentDescriptor);
			((delegate* unmanaged<IntPtr, IntPtr, BlockLiteral*, void>)this.msgSend)(
				this.shareableContent, this.Selector("getShareableContentWithCompletionHandler:"), &block);
		}
		finally
		{
			handle.Free();
		}

		return completion.Wait("SCShareableContent getShareableContent");
	}

	private BlockLiteral CreateBlock(GCHandle handle, IntPtr invoke, BlockDescriptor* descriptor) => new()
	{
		Isa = this.stackBlock,
		Flags = BlockHasCopyDispose | BlockHasSignature,
		Invoke = invoke,
		Descriptor = descriptor,
		Context = GCHandle.ToIntPtr(handle),
	};

	private IntPtr Class(string name)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(name + "\0");
		fixed (byte* p = bytes)
		{
			return this.getClass(p);
		}
	}

	private IntPtr Selector(string name)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(name + "\0");
		fixed (byte* p = bytes)
		{
			return this.registerName(p);
		}
	}

	private IntPtr Send(IntPtr receiver, string selector)
		=> ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)this.msgSend)(receiver, this.Selector(selector));

	private bool RespondsTo(IntPtr receiver, string selector)
		=> ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte>)this.msgSend)(receiver, this.Selector("respondsToSelector:"), this.Selector(selector)) != 0;

	private string ErrorMessage(IntPtr error, out long code, out string? domain)
	{
		code = ((delegate* unmanaged<IntPtr, IntPtr, nint>)this.msgSend)(error, this.Selector("code"));
		domain = this.String(this.Send(error, "domain"));
		string? text = this.String(this.Send(error, "localizedDescription"));
		return text is null ? $"{domain} error {code}" : $"{text} ({domain} error {code})";
	}

	private string? String(IntPtr nsString)
	{
		byte* text = nsString == IntPtr.Zero ? null : ((delegate* unmanaged<IntPtr, IntPtr, byte*>)this.msgSend)(nsString, this.Selector("UTF8String"));
		return text == null ? null : Marshal.PtrToStringUTF8((IntPtr)text);
	}

	/// <summary>
	/// Waits for a completion handler. On the main thread the run loop keeps running meanwhile, in case
	/// ScreenCaptureKit needs it (the main thread of a GUI application, or of a console application, is otherwise
	/// blocked); elsewhere the thread just waits.
	/// </summary>
	/// <returns><see langword="false"/> when the time ran out.</returns>
	private bool WaitPumping(ManualResetEventSlim done)
	{
		if (this.isMainThread() == 0)
		{
			return done.Wait(Timeout);
		}

		DateTime deadline = DateTime.UtcNow + Timeout;
		while (!done.IsSet)
		{
			if (DateTime.UtcNow >= deadline)
			{
				return false;
			}

			this.runLoopRunInMode(this.defaultRunLoopMode, 0.05, 1);
		}

		return true;
	}

	/// <summary>CGRect (CGFloat is double on 64-bit macOS).</summary>
	[StructLayout(LayoutKind.Sequential)]
	private readonly struct CGRect
	{
		public readonly double X;
		public readonly double Y;
		public readonly double Width;
		public readonly double Height;

		public CGRect(double x, double y, double width, double height)
		{
			this.X = x;
			this.Y = y;
			this.Width = width;
			this.Height = height;
		}

		public static CGRect Intersect(CGRect a, CGRect b)
		{
			double left = Math.Max(a.X, b.X);
			double top = Math.Max(a.Y, b.Y);
			double right = Math.Min(a.X + a.Width, b.X + b.Width);
			double bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
			return right > left && bottom > top ? new CGRect(left, top, right - left, bottom - top) : default;
		}
	}

	/// <summary>The literal of an Objective-C block (Block_private.h), with the handle of its completion.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct BlockLiteral
	{
		public IntPtr Isa;
		public int Flags;
		public int Reserved;
		public IntPtr Invoke;
		public BlockDescriptor* Descriptor;
		public IntPtr Context;
	}

	/// <summary>The descriptor of a block with copy and dispose helpers and a signature.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct BlockDescriptor
	{
		public nuint Reserved;
		public nuint Size;
		public IntPtr Copy;
		public IntPtr Dispose;
		public byte* Signature;
	}

	/// <summary>
	/// The result of a ScreenCaptureKit completion handler: the object (retained) or the error. A result that arrives
	/// after the wait timed out is released.
	/// </summary>
	private sealed class Completion
	{
		private readonly MacScreenCapture owner;
		private readonly bool retainsImage;
		private readonly ManualResetEventSlim done = new();
		private readonly object gate = new();
		private IntPtr result;
		private string? error;
		private long errorCode;
		private string? errorDomain;
		private bool completed;
		private bool abandoned;

		public Completion(MacScreenCapture owner, bool retainsImage)
		{
			this.owner = owner;
			this.retainsImage = retainsImage;
		}

		/// <summary>Called on a ScreenCaptureKit queue.</summary>
		public void Complete(IntPtr value, IntPtr nsError)
		{
			lock (this.gate)
			{
				if (this.abandoned)
				{
					return;
				}

				if (nsError != IntPtr.Zero)
				{
					this.error = this.owner.ErrorMessage(nsError, out this.errorCode, out this.errorDomain);
				}
				else if (value != IntPtr.Zero)
				{
					// The arguments live as long as the handler: keep them.
					this.result = this.retainsImage ? this.owner.imageRetain(value) : this.owner.Send(value, "retain");
				}

				this.completed = true;
			}

			this.done.Set();
		}

		public IntPtr Wait(string operation)
		{
			if (!this.owner.WaitPumping(this.done))
			{
				lock (this.gate)
				{
					if (!this.completed)
					{
						this.abandoned = true;
						throw new TimeoutException($"CopyFromScreen: {operation} did not complete within {Timeout.TotalSeconds} seconds.");
					}
				}
			}

			if (this.error is not null)
			{
				if (this.errorCode == UserDeclinedError && this.errorDomain == ScreenCaptureKitErrorDomain)
				{
					throw new UnauthorizedAccessException(
						$"CopyFromScreen: the user declined screen capture ({this.error}). Allow it in System Settings > Privacy & Security > Screen & System Audio Recording, then restart the application.");
				}

				throw new InvalidOperationException($"CopyFromScreen: {operation} failed: {this.error}.");
			}

			return this.result != IntPtr.Zero
				? this.result
				: throw new InvalidOperationException($"CopyFromScreen: {operation} returned nothing.");
		}
	}
}
