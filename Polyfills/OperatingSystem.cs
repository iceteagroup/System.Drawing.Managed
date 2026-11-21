// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// The platform checks of <c>System.OperatingSystem</c> on .NET, for .NET Framework, which runs on Windows. SDM's code
/// is in System.Drawing, so this class is the one it finds there (System.OperatingSystem has no such members on .NET
/// Framework).
/// </summary>
internal static class OperatingSystem
{
	/// <summary>Gets whether the process runs on Windows.</summary>
	/// <returns><see langword="true"/> on Windows.</returns>
	public static bool IsWindows() => Environment.OSVersion.Platform == PlatformID.Win32NT;

	/// <summary>Gets whether the process runs on Windows of at least the given version.</summary>
	/// <param name="major">The major version.</param>
	/// <param name="minor">The minor version.</param>
	/// <param name="build">The build number.</param>
	/// <param name="revision">The revision.</param>
	/// <returns><see langword="true"/> on such a Windows.</returns>
	public static bool IsWindowsVersionAtLeast(int major, int minor = 0, int build = 0, int revision = 0)
		=> IsWindows() && Environment.OSVersion.Version >= new Version(major, minor, build, revision);

	/// <summary>Gets whether the process runs on Linux (never, for SDM on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsLinux() => false;

	/// <summary>Gets whether the process runs on macOS (never, for SDM on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsMacOS() => false;

	/// <summary>Gets whether the process runs on FreeBSD (never, for SDM on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsFreeBSD() => false;

	/// <summary>Gets whether the process runs on Android (never on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsAndroid() => false;

	/// <summary>Gets whether the process runs on iOS (never on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsIOS() => false;

	/// <summary>Gets whether the process runs on tvOS (never on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsTvOS() => false;

	/// <summary>Gets whether the process runs on Mac Catalyst (never on .NET Framework).</summary>
	/// <returns><see langword="false"/>.</returns>
	public static bool IsMacCatalyst() => false;
}
