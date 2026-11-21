// Copyright (c) Ice Tea Group LLC.

using System.Reflection;
using System.Runtime.CompilerServices;

namespace System.Drawing;

/// <summary>
/// Checks that System.Drawing.Common can be loaded before SDM calls into it (device contexts, icon handles, the screen).
/// </summary>
/// <remarks>
/// <para>
/// The package does not flow System.Drawing.Common to the applications that use SDM: Windows Forms and WPF
/// applications get it from the Windows Desktop framework, other applications only when they reference the
/// System.Drawing.Common package. The methods that go through it call <see cref="Require"/> first, and keep the code
/// that names its types in separate methods that are not inlined: the JIT loads an assembly when it compiles a method
/// that names one of its types, before the method runs.
/// </para>
/// <para>
/// On .NET Framework System.Drawing.dll is part of the framework and is always present.
/// </para>
/// </remarks>
internal static class SystemDrawingCommon
{
#if NETFRAMEWORK
	/// <summary>Gets a value indicating whether System.Drawing.Common can be loaded: always on .NET Framework.</summary>
	internal static bool IsAvailable => true;
#else
	private static readonly Lazy<Exception?> LoadError = new(TryLoad);

	/// <summary>Gets a value indicating whether System.Drawing.Common can be loaded.</summary>
	internal static bool IsAvailable => LoadError.Value is null;
#endif

	/// <summary>
	/// Throws an <see cref="InvalidOperationException"/> that names <paramref name="operation"/> when
	/// System.Drawing.Common cannot be loaded.
	/// </summary>
	/// <param name="operation">What needs System.Drawing.Common, e.g. "device contexts (GetHdc)".</param>
	/// <exception cref="InvalidOperationException">System.Drawing.Common is not part of the application.</exception>
	internal static void Require(string operation)
	{
#if !NETFRAMEWORK
		if (LoadError.Value is { } error)
		{
			throw new InvalidOperationException(
				$"System.Drawing.Common is required for {operation}: add a reference to the System.Drawing.Common package, "
				+ "or use the Windows Desktop framework (UseWindowsForms or UseWPF).",
				error);
		}
#endif
	}

#if !NETFRAMEWORK
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Exception? TryLoad()
	{
		try
		{
			Assembly.Load(new AssemblyName("System.Drawing.Common"));
			return null;
		}
		catch (Exception e) when (e is IOException or BadImageFormatException)
		{
			return e;
		}
	}
#endif
}
