// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Drawing;

/// <summary>
/// Supplies the pixels of the screen to <see cref="Graphics.CopyFromScreen(int, int, int, int, Size, CopyPixelOperation)"/>
/// in place of the platform's screen capture: an SDM extension (System.Drawing.Common has no equivalent).
/// </summary>
/// <remarks>
/// <para>
/// A host that draws its own windows sets <see cref="Current"/> where the operating system gives applications no
/// access to the screen: on Android, iOS and in browsers, WinForms-NT supplies the pixels of its windows, so
/// <c>CopyFromScreen</c> works with the coordinates the application sees. A provider also replaces the platform's
/// capture on Windows, Linux and macOS (tests, kiosks, remote sessions).
/// </para>
/// <para>
/// With a provider set, every platform takes the managed path of Linux and macOS: only
/// <see cref="CopyPixelOperation.SourceCopy"/> is supported, and the target must be a <see cref="Bitmap"/>. The
/// provider is called with the part of the source rectangle that lands in the bitmap; it may be called from any
/// thread, and from several threads at once.
/// </para>
/// </remarks>
public abstract class ScreenCaptureProvider
{
	private static ScreenCaptureProvider? current;

	/// <summary>
	/// Gets or sets the provider <c>CopyFromScreen</c> uses on every platform, or null (the default) for the
	/// platform's screen capture.
	/// </summary>
	public static ScreenCaptureProvider? Current
	{
		get => Volatile.Read(ref current);
		set => Volatile.Write(ref current, value);
	}

	/// <summary>Gets the name of the provider, for messages.</summary>
	public virtual string Name => this.GetType().Name;

	/// <summary>
	/// Reads the pixels of a rectangle of the screen, in the provider's screen coordinates, into
	/// <paramref name="pixels"/>.
	/// </summary>
	/// <param name="source">The rectangle, not empty; its coordinates may be negative.</param>
	/// <param name="pixels">
	/// <c>source.Width * source.Height</c> 32-bit ARGB values (<see cref="Color.ToArgb"/>,
	/// <see cref="PixelFormat.Format32bppArgb"/>), row by row from the upper-left corner, filled with opaque black on
	/// entry: the parts of the rectangle that no screen covers are left as they are. The alpha is ignored: the copied
	/// pixels are opaque.
	/// </param>
	/// <exception cref="PlatformNotSupportedException">The provider cannot capture the screen now; the message says
	/// why.</exception>
	/// <exception cref="UnauthorizedAccessException">The user did not allow screen capture.</exception>
	public abstract void Capture(Rectangle source, Span<int> pixels);

	/// <summary>The provider as a backend of the managed path.</summary>
	internal sealed class Backend : Interop.Screen.IScreenCaptureBackend
	{
		private readonly ScreenCaptureProvider provider;

		public Backend(ScreenCaptureProvider provider) => this.provider = provider;

		public string Name => this.provider.Name;

		public void Capture(Rectangle source, Span<uint> pixels)
		{
			this.provider.Capture(source, MemoryMarshal.Cast<uint, int>(pixels));
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] |= Interop.Screen.ScreenCapture.OpaqueBlack;
			}
		}
	}
}
