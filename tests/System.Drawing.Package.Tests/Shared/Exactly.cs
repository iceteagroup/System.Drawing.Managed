// Copyright (c) Ice Tea Group LLC.

namespace PackageScenarios;

/// <summary>Compile-time type assertions.</summary>
internal static class Exactly
{
	/// <summary>
	/// Compiles only when <paramref name="value"/> is declared exactly as <typeparamref name="T"/>: a ref argument
	/// allows no conversion, not even the implicit ones between SDM and System.Drawing.Common.
	/// </summary>
	/// <typeparam name="T">The expected type.</typeparam>
	/// <param name="value">A variable.</param>
	public static void Is<T>(ref T value)
	{
	}
}
