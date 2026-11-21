// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Defines methods for obtaining and releasing an existing handle to a Windows device context.
/// </summary>
/// <remarks>
/// <see cref="Graphics"/> implements it. On net8.0 to net11.0 a device context exists only on Windows: elsewhere
/// <see cref="GetHdc"/> throws <see cref="PlatformNotSupportedException"/>.
/// </remarks>
public interface IDeviceContext : IDisposable
{
	/// <summary>
	/// Returns the handle to a Windows device context.
	/// </summary>
	/// <returns>An <see cref="IntPtr"/> representing the handle of a device context.</returns>
	IntPtr GetHdc();

	/// <summary>
	/// Releases the handle of a Windows device context.
	/// </summary>
	void ReleaseHdc();
}
