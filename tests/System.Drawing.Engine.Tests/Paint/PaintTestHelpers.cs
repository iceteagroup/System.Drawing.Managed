// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using Xunit;

namespace System.Drawing.Engine.Tests.Paint;

/// <summary>Helpers shared by the brush tests.</summary>
internal static class PaintTestHelpers
{
	/// <summary>Gets the premultiplied colour of one device pixel.</summary>
	public static uint Pixel(IPaintSource paint, int x, int y)
	{
		Span<uint> one = stackalloc uint[1];
		paint.GetSpan(x, y, one);
		return one[0];
	}

	/// <summary>Gets a span of device pixels.</summary>
	public static uint[] Span(IPaintSource paint, int x, int y, int length)
	{
		uint[] result = new uint[length];
		paint.GetSpan(x, y, result);
		return result;
	}

	/// <summary>Premultiplies straight channels given as doubles (the analytic expectation).</summary>
	public static uint Expected(double a, double r, double g, double b)
	{
		uint ia = (uint)Math.Round(Math.Clamp(a, 0, 255));
		uint Pm(double c) => (uint)Math.Round(Math.Clamp(Math.Round(Math.Clamp(c, 0, 255)) * ia / 255.0, 0, 255));
		return (ia << 24) | (Pm(r) << 16) | (Pm(g) << 8) | Pm(b);
	}

	/// <summary>Straight lerp of two ARGB colours, premultiplied (the analytic expectation).</summary>
	public static uint Lerp(uint c1, uint c2, double t)
	{
		double Ch(int shift) => (((c1 >> shift) & 0xFF) * (1 - t)) + (((c2 >> shift) & 0xFF) * t);
		return Expected(Ch(24), Ch(16), Ch(8), Ch(0));
	}

	/// <summary>Asserts that two premultiplied colours differ by at most <paramref name="tolerance"/> per channel.</summary>
	public static void Near(uint expected, uint actual, int tolerance = 1)
	{
		for (int shift = 0; shift < 32; shift += 8)
		{
			int e = (int)((expected >> shift) & 0xFF);
			int a = (int)((actual >> shift) & 0xFF);
			if (Math.Abs(e - a) > tolerance)
			{
				Assert.Fail($"Expected 0x{expected:X8}, got 0x{actual:X8} (tolerance {tolerance}).");
			}
		}
	}
}
