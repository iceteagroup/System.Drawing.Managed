// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Helpers of the <see cref="ReadOnlySpan{T}"/> overloads that System.Drawing.Common 9 added next to the array ones.
/// </summary>
internal static class SpanInterop
{
	/// <summary>
	/// Writes <paramref name="values"/> back into the memory of <paramref name="target"/>: the in-place
	/// <c>TransformPoints</c> overloads of System.Drawing.Common take a <see cref="ReadOnlySpan{T}"/> and overwrite it.
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="target">The span the caller passed.</param>
	/// <param name="values">The new values, as many as <paramref name="target"/> has.</param>
	public static unsafe void WriteBack<T>(ReadOnlySpan<T> target, T[] values)
		where T : unmanaged
	{
		if (target.IsEmpty)
		{
			return;
		}

		fixed (T* pointer = target)
		{
			values.AsSpan(0, target.Length).CopyTo(new Span<T>(pointer, target.Length));
		}
	}
}
