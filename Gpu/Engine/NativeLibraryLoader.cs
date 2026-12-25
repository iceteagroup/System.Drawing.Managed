// Copyright (c) Ice Tea Group LLC.

#if NETFRAMEWORK
using System.IO;
using System.Runtime.InteropServices;
#endif

namespace System.Drawing.Gpu;

/// <summary>
/// Finds wgpu_native. .NET knows the runtimes folder of NuGet packages; on .NET Framework the package's build targets
/// copy the libraries to one folder per processor architecture next to the application.
/// </summary>
internal static class NativeLibraryLoader
{
	public static void Load()
	{
#if NETFRAMEWORK
		string folder = RuntimeInformation.ProcessArchitecture switch
		{
			Architecture.X64 => "win-x64",
			Architecture.X86 => "win-x86",
			Architecture.Arm64 => "win-arm64",
			_ => throw new PlatformNotSupportedException(),
		};
		string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wgpu", folder, Wgpu.Lib + ".dll");
		if (File.Exists(path) && LoadLibrary(path) == 0)
		{
			throw new DllNotFoundException($"{path}: error {Marshal.GetLastWin32Error()}.");
		}
#endif
	}

#if NETFRAMEWORK
	// Once loaded by its path, the library is found by its name.
	[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint LoadLibrary(string path);
#endif
}
