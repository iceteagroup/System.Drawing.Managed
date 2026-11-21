// Copyright (c) Ice Tea Group LLC.

namespace System.Runtime.CompilerServices;

/// <summary>
/// The <see cref="System.Runtime.CompilerServices.MethodImplOptions"/> the engine uses, under that name on .NET Framework
/// (see GlobalUsings.cs). .NET Framework has no AggressiveOptimization: it is no flag there.
/// </summary>
internal static class MethodImplOptionsPolyfill
{
	/// <summary>The method should be inlined if possible.</summary>
	public const System.Runtime.CompilerServices.MethodImplOptions AggressiveInlining = System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining;

	/// <summary>The method cannot be inlined.</summary>
	public const System.Runtime.CompilerServices.MethodImplOptions NoInlining = System.Runtime.CompilerServices.MethodImplOptions.NoInlining;

	/// <summary>Tiered compilation does not exist on .NET Framework: no flag.</summary>
	public const System.Runtime.CompilerServices.MethodImplOptions AggressiveOptimization = 0;
}
