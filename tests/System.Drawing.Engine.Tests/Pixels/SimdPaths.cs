// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.Intrinsics;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>The tests that switch <see cref="SimdMath.Limit"/> (process-wide) run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SimdPathCollection
{
	/// <summary>The collection name.</summary>
	public const string Name = "SIMD paths";
}

/// <summary>
/// Runs code on each kernel path this machine has: native (x86 AVX2 etc.), 128-bit (the ARM64 code), basic (the
/// vector kernels Mono runs), scalar.
/// </summary>
internal static class SimdPaths
{
	/// <summary>Gets the levels to compare: the native one first, then the narrower ones.</summary>
	public static SimdLevel[] Levels { get; } = Vector128.IsHardwareAccelerated
		? new[] { SimdLevel.Native, SimdLevel.Vector128, SimdLevel.Basic, SimdLevel.Scalar }
		: new[] { SimdLevel.Native, SimdLevel.Scalar };

	/// <summary>Runs <paramref name="action"/> with the kernels limited to <paramref name="level"/>.</summary>
	public static T With<T>(SimdLevel level, Func<T> action)
	{
		SimdLevel saved = SimdMath.Limit;
		SimdMath.Limit = level;
		try
		{
			return action();
		}
		finally
		{
			SimdMath.Limit = saved;
		}
	}

	/// <summary>Runs <paramref name="action"/> on every path and asserts that all results equal the scalar one.</summary>
	public static void AssertSame<T>(Func<T[]> action, string what)
	{
		T[] reference = With(SimdLevel.Scalar, action);
		foreach (SimdLevel level in Levels)
		{
			if (level == SimdLevel.Scalar)
			{
				continue;
			}

			T[] result = With(level, action);
			Assert.True(reference.Length == result.Length, $"{what}: {level} length {result.Length}, scalar {reference.Length}");
			for (int i = 0; i < reference.Length; i++)
			{
				if (!EqualityComparer<T>.Default.Equals(reference[i], result[i]))
				{
					Assert.Fail($"{what}: {level} differs from scalar at {i}: {result[i]} vs {reference[i]}");
				}
			}
		}
	}

	/// <summary>Copies the pixel bytes of a buffer (rows only, without the stride padding).</summary>
	public static byte[] Bytes(PixelBuffer buffer)
	{
		int rowBytes = buffer.Row(0).Length;
		var result = new byte[rowBytes * buffer.Height];
		for (int y = 0; y < buffer.Height; y++)
		{
			buffer.Row(y).CopyTo(result.AsSpan(y * rowBytes));
		}

		return result;
	}
}
