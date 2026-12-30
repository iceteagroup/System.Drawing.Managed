// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Gpu;
using System.Drawing.Imaging;

namespace System.Drawing;

/// <summary>
/// Runs large image operations of System.Drawing.Managed on the GPU: Gaussian blurs, drop shadows, and
/// images that are scaled, rotated or skewed.
/// </summary>
/// <remarks>
/// <para>
/// Set <see cref="Mode"/> to <see cref="GpuMode.Auto"/> once, or call
/// <see cref="GpuGraphicsExtensions.SetGpuMode"/> for a single <see cref="Graphics"/>. Nothing else changes: the same
/// calls draw the same pictures, with a difference of at most 1 of 255 levels per channel.
/// </para>
/// <para>
/// The first setting of <see cref="GpuMode.Auto"/> starts the GPU in the background, once in the process, and does not
/// wait for it. The package then measures how fast this computer's CPU and GPU do each kind of operation, and keeps
/// comparing them while the application runs: an operation goes to the GPU only where that is faster, the copies there
/// and back included. The measurement is saved for each user in the folder of the font index, so later processes skip it;
/// it is renewed after a week and when the GPU, its driver, the runtime or the package changes.
/// </para>
/// <para>
/// An operation also runs on the CPU while the GPU starts or works for another thread, and when there is no usable GPU.
/// Nothing throws because of the GPU: <see cref="Status"/> says what happened. All members are thread-safe.
/// </para>
/// <para>
/// <see cref="GpuMode.Full"/> draws whole pictures on the GPU. A <see cref="Bitmap"/> over memory of the caller is then
/// complete after <see cref="Graphics.Flush()"/> and <see cref="Graphics.Dispose()"/>; other bitmaps bring their pixels
/// back when something reads them. When the GPU fails, what it has drawn since then is lost.
/// </para>
/// </remarks>
public static class GpuAcceleration
{
	/// <summary>
	/// Gets or sets whether large operations of the process may run on the GPU. The initial value is
	/// <see cref="GpuMode.Default"/>: only where a <see cref="Graphics"/> or a call asks for it.
	/// </summary>
	/// <remarks>
	/// <see cref="GpuMode.Auto"/> starts the GPU in the background and returns at once; the CPU does the work until the GPU
	/// is ready.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
	public static GpuMode Mode
	{
		get => (GpuMode)GpuEngine.Instance.Mode;
		set => GpuEngine.Instance.Mode = GpuEngine.Register(value, nameof(value));
	}

	/// <summary>
	/// Gets one line of text for logs and diagnostics: the state of the GPU, its name, which operations it does faster than
	/// the CPU of this computer and from which size on, the number of operations that ran on it, and why the last one
	/// ran on the CPU. The wording can change between versions.
	/// </summary>
	public static string Status => GpuEngine.Instance.Status;

	/// <summary>
	/// Starts the GPU, compiles its shaders and measures its speed (unless that is saved) now, on the calling thread:
	/// up to a few seconds. Waits when a setting has begun the start already.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the GPU is ready; <see langword="false"/> when the CPU does all the work
	/// (<see cref="Status"/> says why).
	/// </returns>
	/// <remarks>It does not change <see cref="Mode"/>. With <see cref="GpuMode.Off"/> it does nothing.</remarks>
	public static bool WarmUp() => GpuEngine.Instance.WarmUp();

	/// <summary>
	/// Blurs like <see cref="ImageEffects.GaussianBlur(Bitmap, Rectangle, float, BlurEdgeMode)"/>, with a GPU setting for
	/// this call.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="area">The pixels to blur (clipped to the bitmap); the pixels outside are neither read nor changed.</param>
	/// <param name="radius">The standard deviation in pixels, as the CSS <c>blur()</c> radius; 0 changes nothing.</param>
	/// <param name="edgeMode">What the blur reads outside the area.</param>
	/// <param name="mode">Whether the GPU may do it.</param>
	/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="radius"/> is negative or not a number, or <paramref name="edgeMode"/> or <paramref name="mode"/> is
	/// not defined.
	/// </exception>
	public static void GaussianBlur(Bitmap bitmap, Rectangle area, float radius, BlurEdgeMode edgeMode, GpuMode mode)
		=> ImageEffects.GaussianBlur(bitmap, area, radius, edgeMode, GpuEngine.Register(mode, nameof(mode)));
}
