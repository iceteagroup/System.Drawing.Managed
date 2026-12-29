// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

public class CompositorTests
{
	[Fact]
	public void Mul255RoundsToNearestForAllInputs()
	{
		for (uint a = 0; a < 256; a++)
		{
			for (uint b = 0; b < 256; b++)
			{
				uint expected = (uint)Math.Round(a * b / 255.0, MidpointRounding.AwayFromZero);
				Assert.Equal(expected, PixelMath.Mul255(a, b));
			}
		}
	}

	[Fact]
	public void ScaleMatchesPerChannelMul255()
	{
		var random = new Random(7);
		for (int i = 0; i < 20000; i++)
		{
			uint p = (uint)random.NextInt64(0, 1L << 32);
			uint f = (uint)random.Next(256);
			uint expected = (PixelMath.Mul255(p >> 24, f) << 24) | (PixelMath.Mul255((p >> 16) & 255, f) << 16) | (PixelMath.Mul255((p >> 8) & 255, f) << 8) | PixelMath.Mul255(p & 255, f);
			Assert.Equal(expected, PixelMath.Scale(p, f));
		}
	}

	[Fact]
	public void PremultiplyRoundTripsOpaqueAndIsCloseOtherwise()
	{
		for (uint a = 0; a < 256; a++)
		{
			for (uint c = 0; c < 256; c += 5)
			{
				uint argb = (a << 24) | (c << 16) | ((255 - c) << 8) | (c / 2);
				uint p = PixelMath.Premultiply(argb);
				Assert.Equal(a, p >> 24);
				Assert.True(((p >> 16) & 255) <= a && ((p >> 8) & 255) <= a && (p & 255) <= a, "valid premultiplied");
				uint back = PixelMath.Unpremultiply(p);
				if (a == 255)
				{
					Assert.Equal(argb, back);
				}
				else if (a == 0)
				{
					Assert.Equal(0u, back);
				}
				else
				{
					// Quantization error of the premultiplied value, amplified by 255 / a.
					double tolerance = (127.5 / a) + 0.5;
					Assert.InRange(Math.Abs((int)((back >> 16) & 255) - (int)c), 0, tolerance);
				}
			}
		}
	}

	[Fact]
	public void SourceOverRoundingTable()
	{
		// d' = round(s·c/255) + round(d·(255 - round(sa·c/255))/255), checked against an exact real-number blend
		// within 1.5 levels (three roundings), and exactly against the documented integer formula.
		uint[] sources = { 0xFF000000, 0xFFFFFFFF, 0x80808080, 0x80402010, 0x01010101, 0xFE7F3F00, 0x40404040, 0x00000000 };
		uint[] dests = { 0xFF000000, 0xFFFFFFFF, 0x80808080, 0x00000000, 0xC0102030, 0xFF7F7F7F };
		foreach (uint s in sources)
		{
			foreach (uint d in dests)
			{
				for (uint c = 0; c < 256; c += 17)
				{
					var buffer = new PixelBuffer(1, 1, PixelLayout.Format32bppPArgb);
					MemoryMarshal.Cast<byte, uint>(buffer.Row(0))[0] = d;
					var compositor = new Compositor(buffer);
					compositor.SetSource(new ConstantPaint(s));
					compositor.BlendRun(0, 0, 1, (byte)c);
					uint actual = MemoryMarshal.Cast<byte, uint>(buffer.Row(0))[0];

					uint sa = PixelMath.Mul255(s >> 24, c);
					uint expected = 0;
					for (int shift = 0; shift < 32; shift += 8)
					{
						uint sc = PixelMath.Mul255((s >> shift) & 255, c);
						uint dc = PixelMath.Mul255((d >> shift) & 255, 255 - sa);
						expected |= (c == 0 ? (d >> shift) & 255 : sc + dc) << shift;

						double exact = ((((s >> shift) & 255) * c / 255.0) + (((d >> shift) & 255) * (1 - ((s >> 24) * c / 65025.0))));
						Assert.InRange(Math.Abs(((actual >> shift) & 255) - exact), 0, 1.5);
					}

					Assert.Equal(expected, actual);
				}
			}
		}
	}

	[Fact]
	public void SourceCopyRoundingTableLerpsByCoverage()
	{
		uint[] sources = { 0xFF000000, 0xFFFFFFFF, 0x80402010, 0x00000000, 0x7F7F0000 };
		uint[] dests = { 0xFF000000, 0xFFFFFFFF, 0x80808080, 0x00000000 };
		foreach (uint s in sources)
		{
			foreach (uint d in dests)
			{
				for (uint c = 0; c < 256; c += 15)
				{
					var buffer = new PixelBuffer(1, 1, PixelLayout.Format32bppPArgb);
					MemoryMarshal.Cast<byte, uint>(buffer.Row(0))[0] = d;
					var compositor = new Compositor(buffer) { CompositingMode = CompositingMode.SourceCopy };
					compositor.SetSource(new ConstantPaint(s));
					compositor.BlendSpan(0, 0, new[] { (byte)c });
					uint actual = MemoryMarshal.Cast<byte, uint>(buffer.Row(0))[0];
					uint expected = c == 0 ? d : c == 255 ? s : PixelMath.Lerp(d, s, c);
					Assert.Equal(expected, actual);
					for (int shift = 0; shift < 32; shift += 8)
					{
						double exact = ((((s >> shift) & 255) * c) + (((d >> shift) & 255) * (255 - c))) / 255.0;
						Assert.InRange(Math.Abs(((actual >> shift) & 255) - exact), 0, 1.0);
					}
				}
			}
		}
	}

	[Fact]
	public void VectorKernelsMatchScalarReference()
	{
		var random = new Random(99);
		for (int len = 0; len < 40; len++)
		{
			uint[] d = RandomPremultiplied(random, len), s = RandomPremultiplied(random, len);
			uint factor = (uint)random.Next(256), add = PixelMath.Scale(RandomPremultiplied(random, 1)[0], 255 - factor);

			uint[] a1 = (uint[])d.Clone();
			PixelMath.AddScaled(a1, add, factor);
			// The span form needs s + Scale(d, factor) <= 255 per channel (true for lerps): scale s by 255 - factor.
			uint[] s2 = s.Select(v => PixelMath.Scale(v, 255 - factor)).ToArray();
			uint[] a2 = (uint[])d.Clone();
			PixelMath.AddScaled(a2, s2, factor);
			uint[] a3 = (uint[])d.Clone();
			PixelMath.Over(a3, s);
			uint[] a4 = (uint[])s.Clone();
			PixelMath.ScaleInPlace(a4, factor);
			for (int i = 0; i < len; i++)
			{
				Assert.Equal(add + PixelMath.Scale(d[i], factor), a1[i]);
				Assert.Equal(s2[i] + PixelMath.Scale(d[i], factor), a2[i]);
				Assert.Equal(PixelMath.Over(d[i], s[i]), a3[i]);
				Assert.Equal(PixelMath.Scale(s[i], factor), a4[i]);
			}
		}
	}

	[Theory]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	public void OpaqueFillWritesExactColourInEveryLayout(int layoutValue)
	{
		var layout = (PixelLayout)layoutValue;
		var buffer = new PixelBuffer(7, 5, layout);
		var compositor = new Compositor(buffer);
		compositor.FillPolygon(Shapes.Of(FillRule.NonZero, Shapes.Rect(1, 1, 4, 3)), 0xFF336699, false, 0f);
		for (int y = 0; y < 5; y++)
		{
			for (int x = 0; x < 7; x++)
			{
				bool inside = x >= 1 && x < 5 && y >= 1 && y < 4;
				uint expected = inside ? 0xFF336699 : (layout == PixelLayout.Format32bppRgb || layout == PixelLayout.Format24bppRgb ? 0xFF000000 : 0);
				Assert.Equal(expected, ReadArgb(buffer, x, y));
			}
		}
	}

	[Theory]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	public void TranslucentOverMatchesPremultipliedReferenceInEveryLayout(int layoutValue)
	{
		var layout = (PixelLayout)layoutValue;
		var random = new Random(5);
		var buffer = new PixelBuffer(16, 4, layout);
		bool hasAlpha = layout is PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb;
		var raw = new uint[16 * 4];
		var premultiplied = new uint[16 * 4];
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 16; x++)
			{
				uint argb = (uint)random.NextInt64(0, 1L << 32);
				if (!hasAlpha)
				{
					argb |= 0xFF000000;
				}

				WriteArgb(buffer, x, y, argb);
				raw[(y * 16) + x] = ReadRaw(buffer, x, y);
				premultiplied[(y * 16) + x] = layout == PixelLayout.Format32bppPArgb ? ReadRaw(buffer, x, y) : PixelMath.Premultiply(argb);
			}
		}

		var compositor = new Compositor(buffer);
		uint color = 0x80C04020;
		var coverage = new byte[16];
		for (int i = 0; i < 16; i++)
		{
			coverage[i] = (byte)(i * 17);
		}

		compositor.SetSource(color);
		compositor.BlendSpan(1, 0, coverage);
		compositor.BlendRun(2, 3, 10, 200);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 16; x++)
			{
				uint c = y == 1 ? coverage[x] : y == 2 && x >= 3 && x < 13 ? 200u : 0u;
				uint before = premultiplied[(y * 16) + x];
				uint blended = c == 0 ? before : PixelMath.Over(before, PixelMath.Scale(PixelMath.Premultiply(color), c));
				uint expected = blended == before ? raw[(y * 16) + x] : layout switch
				{
					PixelLayout.Format32bppPArgb => blended,
					PixelLayout.Format24bppRgb => blended & 0xFFFFFF,
					_ => PixelMath.Unpremultiply(blended),
				};
				Assert.Equal(expected, ReadRaw(buffer, x, y));
			}
		}
	}

	internal static uint ReadRaw(PixelBuffer buffer, int x, int y)
	{
		Span<byte> row = buffer.Row(y);
		return buffer.Layout == PixelLayout.Format24bppRgb
			? ((uint)row[(x * 3) + 2] << 16) | ((uint)row[(x * 3) + 1] << 8) | row[x * 3]
			: MemoryMarshal.Cast<byte, uint>(row)[x];
	}

	[Fact]
	public void SourceCopyAntialiasedLeavesUncoveredPixelsUntouched()
	{
		var buffer = new PixelBuffer(20, 20, PixelLayout.Format32bppArgb);
		var compositor = new Compositor(buffer);
		compositor.Clear(0x7F123456);
		compositor.CompositingMode = CompositingMode.SourceCopy;
		compositor.FillPolygon(Shapes.Of(FillRule.NonZero, Shapes.Circle(10, 10, 6.3f, 40)), 0x40FF0000, true, 0.5f);
		Assert.Equal(0x7F123456u, ReadArgb(buffer, 0, 0));
		Assert.Equal(0x7F123456u, ReadArgb(buffer, 19, 10));
		Assert.Equal(0x40FF0000u, ReadArgb(buffer, 10, 10)); // full coverage: replaced exactly
		uint edge = ReadArgb(buffer, 4, 10);
		Assert.NotEqual(0x7F123456u, edge);
		Assert.InRange(edge >> 24, 0x40u, 0x7Fu); // lerped between the two alphas
	}

	[Fact]
	public void SourceCopyFullCoverageReplacesWithTransparent()
	{
		var buffer = new PixelBuffer(4, 1, PixelLayout.Format32bppPArgb);
		var compositor = new Compositor(buffer);
		compositor.FillRectangle(new Rectangle(0, 0, 4, 1), 0xFFFFFFFF);
		compositor.CompositingMode = CompositingMode.SourceCopy;
		compositor.FillRectangle(new Rectangle(1, 0, 2, 1), 0x00000000);
		Assert.Equal(new uint[] { 0xFFFFFFFF, 0, 0, 0xFFFFFFFF }, MemoryMarshal.Cast<byte, uint>(buffer.Row(0)).ToArray());
	}

	[Fact]
	public void PaintSourceMatchesSolidColour()
	{
		foreach (CompositingMode mode in new[] { CompositingMode.SourceOver, CompositingMode.SourceCopy })
		{
			foreach (uint color in new[] { 0xFF102030u, 0x80FF8040u })
			{
				var a = new PixelBuffer(40, 40, PixelLayout.Format32bppPArgb);
				var b = new PixelBuffer(40, 40, PixelLayout.Format32bppPArgb);
				Fill(a, 0x80406080);
				Fill(b, 0x80406080);
				Polygon star = Shapes.Of(FillRule.EvenOdd, Shapes.Pentagram(20, 20, 18));
				new Compositor(a) { CompositingMode = mode }.FillPolygon(star, color, true, 0.5f);
				new Compositor(b) { CompositingMode = mode }.FillPolygon(star, new ConstantPaint(PixelMath.Premultiply(color)), true, 0.5f);
				Assert.True(a.Span.SequenceEqual(b.Span));
			}
		}
	}

	[Fact]
	public void PaintSpansArePassedThePixelCoordinates()
	{
		var buffer = new PixelBuffer(8, 8, PixelLayout.Format32bppPArgb);
		var paint = new CoordinatePaint();
		new Compositor(buffer).FillPolygon(Shapes.Of(FillRule.NonZero, Shapes.Rect(2, 3, 4, 2)), paint, false, 0f);
		for (int y = 3; y < 5; y++)
		{
			for (int x = 2; x < 6; x++)
			{
				Assert.Equal(CoordinatePaint.ColorAt(x, y), MemoryMarshal.Cast<byte, uint>(buffer.Row(y))[x]);
			}
		}
	}

	[Fact]
	public void GammaCorrectedBlendsInLinearLight()
	{
		var linear = new PixelBuffer(1, 1, PixelLayout.Format32bppPArgb);
		var gamma = new PixelBuffer(1, 1, PixelLayout.Format32bppPArgb);
		Fill(linear, 0xFF000000);
		Fill(gamma, 0xFF000000);
		new Compositor(linear).FillRectangle(new Rectangle(0, 0, 1, 1), 0x80FFFFFF);
		new Compositor(gamma) { CompositingQuality = CompositingQuality.GammaCorrected }.FillRectangle(new Rectangle(0, 0, 1, 1), 0x80FFFFFF);
		uint l = MemoryMarshal.Cast<byte, uint>(linear.Row(0))[0], g = MemoryMarshal.Cast<byte, uint>(gamma.Row(0))[0];
		Assert.Equal(0xFF808080u, l);
		Assert.InRange((int)(g & 255), 186, 190); // sRGB encoding of ~50% linear
		Assert.Equal(0xFFu, g >> 24);

		// Opaque and transparent extremes are exact.
		for (int v = 0; v < 256; v++)
		{
			Assert.Equal((uint)v, GammaMath.Encode(GammaMath.Linear((byte)v)));
		}
	}

	[Fact]
	public void GammaCorrectionDoesNotChangeOpaqueSources()
	{
		// The blend itself returns an opaque source at full coverage, whatever it is drawn over.
		var random = new Random(11);
		for (int v = 0; v < 256; v++)
		{
			uint source = 0xFF000000u | ((uint)v << 16) | ((uint)(255 - v) << 8) | (uint)((v * 7) & 255);
			uint destination = PixelMath.Premultiply((uint)random.Next() * 2);
			Assert.Equal(source, GammaMath.Blend(destination, source, 255, false));
			Assert.Equal(source, GammaMath.Blend(destination, source, 255, true));
		}

		// So the fast paths fill the same pixels with and without gamma correction.
		foreach (PixelLayout layout in new[] { PixelLayout.Format32bppPArgb, PixelLayout.Format32bppArgb, PixelLayout.Format32bppRgb, PixelLayout.Format24bppRgb, PixelLayout.Format16bppRgb565 })
		{
			foreach (CompositingMode mode in new[] { CompositingMode.SourceOver, CompositingMode.SourceCopy })
			{
				var plain = new PixelBuffer(16, 9, layout);
				var gamma = new PixelBuffer(16, 9, layout);
				foreach ((PixelBuffer buffer, CompositingQuality quality) in new[] { (plain, CompositingQuality.Default), (gamma, CompositingQuality.GammaCorrected) })
				{
					new Compositor(buffer).FillRectangle(new Rectangle(0, 0, 16, 9), 0x50C83214);
					var compositor = new Compositor(buffer) { CompositingMode = mode, CompositingQuality = quality };
					compositor.FillRectangle(new Rectangle(1, 1, 9, 5), 0xFF32CD33);
					compositor.FillRectangle(new Rectangle(4, 3, 11, 5), new CoordinatePaint());
				}

				for (int y = 0; y < 9; y++)
				{
					Assert.True(plain.Row(y).SequenceEqual(gamma.Row(y)), $"{layout} {mode} row {y}");
				}
			}
		}
	}

	[Fact]
	public void RegionClipRestrictsEveryPixel()
	{
		var random = new Random(3);
		var rects = Enumerable.Range(0, 6).Select(_ => new Rectangle(random.Next(-5, 30), random.Next(-5, 30), random.Next(1, 15), random.Next(1, 15))).ToArray();
		ScanRegion region = ScanRegion.FromRectangles(rects);
		var buffer = new PixelBuffer(32, 32, PixelLayout.Format32bppArgb);
		var compositor = new Compositor(buffer) { Clip = new RasterClip(region) };
		compositor.FillPolygon(Shapes.Of(FillRule.NonZero, Shapes.Circle(16, 16, 14, 50)), 0xFF00FF00, false, 0.5f);
		var unclipped = new PixelBuffer(32, 32, PixelLayout.Format32bppArgb);
		new Compositor(unclipped).FillPolygon(Shapes.Of(FillRule.NonZero, Shapes.Circle(16, 16, 14, 50)), 0xFF00FF00, false, 0.5f);
		for (int y = 0; y < 32; y++)
		{
			for (int x = 0; x < 32; x++)
			{
				uint expected = region.IsVisible(x, y) ? ReadArgb(unclipped, x, y) : 0;
				Assert.Equal(expected, ReadArgb(buffer, x, y));
			}
		}
	}

	[Fact]
	public void MaskClipMultipliesCoverage()
	{
		var buffer = new PixelBuffer(16, 16, PixelLayout.Format32bppPArgb);
		Polygon clipShape = Shapes.Of(FillRule.NonZero, Shapes.Rect(4.5f, 4.5f, 6, 6));
		var clip = RasterClip.FromPolygon(clipShape, 0.5f, antialias: true, deviceBounds: new Rectangle(0, 0, 16, 16));
		var compositor = new Compositor(buffer) { Clip = clip };
		compositor.FillRectangle(new Rectangle(0, 0, 16, 16), 0xFFFFFFFF);
		uint Px(int x, int y) => MemoryMarshal.Cast<byte, uint>(buffer.Row(y))[x];
		Assert.Equal(0u, Px(3, 8));
		Assert.Equal(0x80808080u, Px(4, 8)); // half covered edge
		Assert.Equal(0x40404040u, Px(4, 4)); // quarter covered corner
		Assert.Equal(0xFFFFFFFFu, Px(7, 7));
		Assert.Equal(0u, Px(11, 8));

		// The default (GDI+) clip is aliased: no partial pixels.
		var hard = RasterClip.FromPolygon(clipShape, 0.5f);
		Assert.Null(hard.Mask);
		Assert.Equal(new Rectangle(4, 4, 6, 6), hard.Bounds); // centres x + 0.5 in [4.5, 10.5)
	}

	[Fact]
	public void ClearRespectsClipAndIgnoresCompositingMode()
	{
		var buffer = new PixelBuffer(4, 4, PixelLayout.Format32bppArgb);
		var compositor = new Compositor(buffer) { Clip = new RasterClip(ScanRegion.FromRectangle(new Rectangle(1, 1, 2, 2))) };
		compositor.Clear(0x20AABBCC);
		Assert.Equal(0x20AABBCCu, ReadArgb(buffer, 1, 1));
		Assert.Equal(0u, ReadArgb(buffer, 0, 0));
		Assert.Equal(CompositingMode.SourceOver, compositor.CompositingMode);
	}

	[Fact]
	public void UnsupportedLayoutsThrowNotSupported()
	{
		Assert.Throws<NotSupportedException>(() => new Compositor(new PixelBuffer(2, 2, PixelLayout.Format8bppIndexed)));
		Assert.False(Compositor.SupportsLayout(PixelLayout.Format16bppArgb1555));
		Assert.False(Compositor.SupportsLayout(PixelLayout.Format16bppGrayScale));
		Assert.True(Compositor.SupportsLayout(PixelLayout.Format64bppArgb));
	}

	[Fact]
	public void BlendCallsOutsideTheTargetAreIgnored()
	{
		var buffer = new PixelBuffer(4, 4, PixelLayout.Format24bppRgb);
		var compositor = new Compositor(buffer);
		compositor.SetSource(0xFFFFFFFF);
		compositor.BlendRun(-1, 0, 4, 255);
		compositor.BlendRun(4, 0, 4, 255);
		compositor.BlendRun(1, -10, 14, 255);
		compositor.BlendSpan(2, 2, new byte[] { 255, 255, 255, 255, 255 });
		compositor.BlendRun(3, int.MaxValue - 1, int.MaxValue, 255);
		Assert.Equal(0xFFFFFFFFu, ReadArgb(buffer, 0, 1));
		Assert.Equal(0xFFFFFFFFu, ReadArgb(buffer, 3, 1));
		Assert.Equal(0xFF000000u, ReadArgb(buffer, 1, 2));
		Assert.Equal(0xFFFFFFFFu, ReadArgb(buffer, 3, 2));
	}

	internal static uint ReadArgb(PixelBuffer buffer, int x, int y)
	{
		Span<byte> row = buffer.Row(y);
		switch (buffer.Layout)
		{
			case PixelLayout.Format24bppRgb:
				return 0xFF000000u | ((uint)row[(x * 3) + 2] << 16) | ((uint)row[(x * 3) + 1] << 8) | row[x * 3];
			case PixelLayout.Format32bppRgb:
				return MemoryMarshal.Cast<byte, uint>(row)[x] | 0xFF000000u;
			case PixelLayout.Format32bppPArgb:
				return PixelMath.Unpremultiply(MemoryMarshal.Cast<byte, uint>(row)[x]);
			default:
				return MemoryMarshal.Cast<byte, uint>(row)[x];
		}
	}

	internal static void WriteArgb(PixelBuffer buffer, int x, int y, uint argb)
	{
		Span<byte> row = buffer.Row(y);
		switch (buffer.Layout)
		{
			case PixelLayout.Format24bppRgb:
				row[x * 3] = (byte)argb;
				row[(x * 3) + 1] = (byte)(argb >> 8);
				row[(x * 3) + 2] = (byte)(argb >> 16);
				break;
			case PixelLayout.Format32bppPArgb:
				MemoryMarshal.Cast<byte, uint>(row)[x] = PixelMath.Premultiply(argb);
				break;
			default:
				MemoryMarshal.Cast<byte, uint>(row)[x] = argb;
				break;
		}
	}

	internal static void Fill(PixelBuffer buffer, uint raw)
	{
		MemoryMarshal.Cast<byte, uint>(buffer.Span).Fill(raw);
	}

	private static uint[] RandomPremultiplied(Random random, int n)
	{
		var result = new uint[n];
		for (int i = 0; i < n; i++)
		{
			result[i] = PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32));
		}

		return result;
	}

	/// <summary>A paint source returning one premultiplied colour.</summary>
	internal sealed class ConstantPaint : IPaintSource
	{
		private readonly uint color;

		public ConstantPaint(uint premultiplied)
		{
			this.color = premultiplied;
		}

		public bool IsOpaque => (this.color >> 24) == 255;

		public void GetSpan(int x, int y, Span<uint> destination) => destination.Fill(this.color);
	}

	/// <summary>An opaque paint source encoding the pixel coordinates.</summary>
	internal sealed class CoordinatePaint : IPaintSource
	{
		public bool IsOpaque => true;

		public static uint ColorAt(int x, int y) => 0xFF000000u | ((uint)(x & 255) << 8) | (uint)(y & 255);

		public void GetSpan(int x, int y, Span<uint> destination)
		{
			for (int i = 0; i < destination.Length; i++)
			{
				destination[i] = ColorAt(x + i, y);
			}
		}
	}
}
