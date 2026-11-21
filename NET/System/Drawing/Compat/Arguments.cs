// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System.Drawing;

/// <summary>
/// The argument checks of .NET (<c>ArgumentNullException.ThrowIfNull</c>, <c>ArgumentOutOfRangeException.ThrowIf...</c>
/// and <c>ObjectDisposedException.ThrowIf</c>) on every target: .NET Framework has no throw helpers.
/// </summary>
internal static class Arguments
{
	/// <summary>Throws an <see cref="ArgumentNullException"/> if <paramref name="argument"/> is null.</summary>
	/// <param name="argument">The argument.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfNull([NotNull] object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
	{
#if NET
		ArgumentNullException.ThrowIfNull(argument, paramName);
#else
		if (argument is null)
		{
			ThrowNull(paramName);
		}
#endif
	}

	/// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> if <paramref name="value"/> is negative.</summary>
	/// <param name="value">The argument.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
	{
#if NET
		ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
#else
		if (value < 0)
		{
			ThrowOutOfRange(paramName, value, $"{paramName} ('{value}') must be a non-negative value.");
		}
#endif
	}

	/// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> if <paramref name="value"/> is negative.</summary>
	/// <param name="value">The argument.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfNegative(long value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
	{
#if NET
		ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
#else
		if (value < 0)
		{
			ThrowOutOfRange(paramName, value, $"{paramName} ('{value}') must be a non-negative value.");
		}
#endif
	}

	/// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> if <paramref name="value"/> is negative or zero.</summary>
	/// <param name="value">The argument.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfNegativeOrZero(long value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
	{
#if NET
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);
#else
		if (value <= 0)
		{
			ThrowOutOfRange(paramName, value, $"{paramName} ('{value}') must be a non-negative and non-zero value.");
		}
#endif
	}

	/// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> if <paramref name="value"/> is greater than <paramref name="other"/>.</summary>
	/// <typeparam name="T">The type of the values.</typeparam>
	/// <param name="value">The argument.</param>
	/// <param name="other">The largest valid value.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfGreaterThan<T>(T value, T other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
		where T : IComparable<T>
	{
#if NET
		ArgumentOutOfRangeException.ThrowIfGreaterThan(value, other, paramName);
#else
		if (value.CompareTo(other) > 0)
		{
			ThrowOutOfRange(paramName, value, $"{paramName} ('{value}') must be less than or equal to '{other}'.");
		}
#endif
	}

	/// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> if <paramref name="value"/> is greater than or equal to <paramref name="other"/>.</summary>
	/// <typeparam name="T">The type of the values.</typeparam>
	/// <param name="value">The argument.</param>
	/// <param name="other">The smallest invalid value.</param>
	/// <param name="paramName">The name of the parameter.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfGreaterThanOrEqual<T>(T value, T other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
		where T : IComparable<T>
	{
#if NET
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, other, paramName);
#else
		if (value.CompareTo(other) >= 0)
		{
			ThrowOutOfRange(paramName, value, $"{paramName} ('{value}') must be less than '{other}'.");
		}
#endif
	}

	/// <summary>Throws an <see cref="ObjectDisposedException"/> if <paramref name="condition"/> is true.</summary>
	/// <param name="condition">Whether the object is disposed.</param>
	/// <param name="instance">The object.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ThrowIfDisposed([DoesNotReturnIf(true)] bool condition, object instance)
	{
#if NET
		ObjectDisposedException.ThrowIf(condition, instance);
#else
		if (condition)
		{
			ThrowDisposed(instance);
		}
#endif
	}

#if !NET
	[DoesNotReturn]
	private static void ThrowNull(string? paramName) => throw new ArgumentNullException(paramName);

	[DoesNotReturn]
	private static void ThrowOutOfRange(string? paramName, object value, string message) => throw new ArgumentOutOfRangeException(paramName, value, message);

	[DoesNotReturn]
	private static void ThrowDisposed(object instance) => throw new ObjectDisposedException(instance.GetType().FullName);
#endif
}
