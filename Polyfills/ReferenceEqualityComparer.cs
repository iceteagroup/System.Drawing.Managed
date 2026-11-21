// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Collections.Generic;

/// <summary>The <c>ReferenceEqualityComparer</c> of .NET for .NET Framework: compares object references.</summary>
internal sealed class ReferenceEqualityComparer : IEqualityComparer<object?>
{
	private ReferenceEqualityComparer()
	{
	}

	/// <summary>Gets the comparer.</summary>
	public static ReferenceEqualityComparer Instance { get; } = new();

	/// <inheritdoc/>
	public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

	/// <inheritdoc/>
	public int GetHashCode(object? obj) => RuntimeHelpers.GetHashCode(obj!);
}
