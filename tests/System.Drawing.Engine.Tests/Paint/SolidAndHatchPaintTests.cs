// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using Xunit;
using static System.Drawing.Engine.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Engine.Tests.Paint;

public class SolidAndHatchPaintTests
{
	// The 53 patterns as pictures, top row first ('#' = foreground). They follow the HatchStyle pictures of the GDI+
	// documentation; the expected bits are SDM's existing tables (see HatchPatterns).
	private static readonly Dictionary<PaintHatchStyle, string> Pictures = new()
	{
		[PaintHatchStyle.Horizontal] = "########/......../......../......../......../......../......../........",
		[PaintHatchStyle.Vertical] = "#......./#......./#......./#......./#......./#......./#......./#.......",
		[PaintHatchStyle.ForwardDiagonal] = "#......./.#....../..#...../...#..../....#.../.....#../......#./.......#",
		[PaintHatchStyle.BackwardDiagonal] = ".......#/......#./.....#../....#.../...#..../..#...../.#....../#.......",
		[PaintHatchStyle.Cross] = "########/#......./#......./#......./#......./#......./#......./#.......",
		[PaintHatchStyle.DiagonalCross] = "#......#/.#....#./..#..#../...##.../...##.../..#..#../.#....#./#......#",
		[PaintHatchStyle.Percent05] = "#......./......../......../......../....#.../......../......../........",
		[PaintHatchStyle.Percent10] = "#......./......../....#.../......../#......./......../....#.../........",
		[PaintHatchStyle.Percent20] = "#...#.../......../..#...#./......../#...#.../......../..#...#./........",
		[PaintHatchStyle.Percent25] = "#...#.../..#...#./#...#.../..#...#./#...#.../..#...#./#...#.../..#...#.",
		[PaintHatchStyle.Percent30] = "#.#.#.#./.#...#../#.#.#.#./...#...#/#.#.#.#./.#...#../#.#.#.#./...#...#",
		[PaintHatchStyle.Percent40] = "#.#.#.#./.#.#.#.#/#.#.#.#./.#.#...#/#.#.#.#./.#.#.#.#/#.#.#.#./...#.#.#",
		[PaintHatchStyle.Percent50] = "#.#.#.#./.#.#.#.#/#.#.#.#./.#.#.#.#/#.#.#.#./.#.#.#.#/#.#.#.#./.#.#.#.#",
		[PaintHatchStyle.Percent60] = "###.###./.#.#.#.#/#.###.##/.#.#.#.#/###.###./.#.#.#.#/#.###.##/.#.#.#.#",
		[PaintHatchStyle.Percent70] = ".###.###/##.###.#/.###.###/##.###.#/.###.###/##.###.#/.###.###/##.###.#",
		[PaintHatchStyle.Percent75] = ".###.###/########/##.###.#/########/.###.###/########/##.###.#/########",
		[PaintHatchStyle.Percent80] = "###.####/########/#######./########/###.####/########/#######./########",
		[PaintHatchStyle.Percent90] = "########/########/########/####.###/########/########/########/.#######",
		[PaintHatchStyle.LightDownwardDiagonal] = "#...#.../.#...#../..#...#./...#...#/#...#.../.#...#../..#...#./...#...#",
		[PaintHatchStyle.LightUpwardDiagonal] = "...#...#/..#...#./.#...#../#...#.../...#...#/..#...#./.#...#../#...#...",
		[PaintHatchStyle.DarkDownwardDiagonal] = "##..##../.##..##./..##..##/#..##..#/##..##../.##..##./..##..##/#..##..#",
		[PaintHatchStyle.DarkUpwardDiagonal] = "..##..##/.##..##./##..##../#..##..#/..##..##/.##..##./##..##../#..##..#",
		[PaintHatchStyle.WideDownwardDiagonal] = "##.....#/###...../.###..../..###.../...###../....###./.....###/#.....##",
		[PaintHatchStyle.WideUpwardDiagonal] = "#.....##/.....###/....###./...###../..###.../.###..../###...../##.....#",
		[PaintHatchStyle.LightVertical] = "#...#.../#...#.../#...#.../#...#.../#...#.../#...#.../#...#.../#...#...",
		[PaintHatchStyle.LightHorizontal] = "########/......../......../......../########/......../......../........",
		[PaintHatchStyle.NarrowVertical] = ".#.#.#.#/.#.#.#.#/.#.#.#.#/.#.#.#.#/.#.#.#.#/.#.#.#.#/.#.#.#.#/.#.#.#.#",
		[PaintHatchStyle.NarrowHorizontal] = "########/......../########/......../########/......../########/........",
		[PaintHatchStyle.DarkVertical] = "##..##../##..##../##..##../##..##../##..##../##..##../##..##../##..##..",
		[PaintHatchStyle.DarkHorizontal] = "########/########/......../......../########/########/......../........",
		[PaintHatchStyle.DashedDownwardDiagonal] = "......../......../#...#.../.#...#../..#...#./...#...#/......../........",
		[PaintHatchStyle.DashedUpwardDiagonal] = "......../......../...#...#/..#...#./.#...#../#...#.../......../........",
		[PaintHatchStyle.DashedHorizontal] = "####..../......../......../......../....####/......../......../........",
		[PaintHatchStyle.DashedVertical] = "#......./#......./#......./#......./....#.../....#.../....#.../....#...",
		[PaintHatchStyle.SmallConfetti] = "#......./....#.../.#....../......#./...#..../.......#/..#...../.....#..",
		[PaintHatchStyle.LargeConfetti] = "#.##...#/..##..../......##/...##.##/##.##.../##....../....##../#...##.#",
		[PaintHatchStyle.ZigZag] = "#......#/.#....#./..#..#../...##.../#......#/.#....#./..#..#../...##...",
		[PaintHatchStyle.Wave] = "......../...##.../..#..#.#/##....../......../...##.../..#..#.#/##......",
		[PaintHatchStyle.DiagonalBrick] = ".......#/......#./.....#../....#.../...##.../..#..#../.#....#./#......#",
		[PaintHatchStyle.HorizontalBrick] = "########/#......./#......./#......./########/....#.../....#.../....#...",
		[PaintHatchStyle.Weave] = "#...#.../.#.#.#../..#...#./.#...#.#/#...#.../...#.#../..#...#./.#.#...#",
		[PaintHatchStyle.Plaid] = "#.#.#.#./.#.#.#.#/#.#.#.#./.#.#.#.#/####..../####..../####..../####....",
		[PaintHatchStyle.Divot] = "......../...#..../....#.../...#..../......../#......./.......#/#.......",
		[PaintHatchStyle.DottedGrid] = "#.#.#.#./......../#......./......../#......./......../#......./........",
		[PaintHatchStyle.DottedDiamond] = "#......./......../..#...#./......../....#.../......../..#...#./........",
		[PaintHatchStyle.Shingle] = "......##/#....#../.#..#.../..##..../....##../......#./.......#/.......#",
		[PaintHatchStyle.Trellis] = "########/.##..##./########/#..##..#/########/.##..##./########/#..##..#",
		[PaintHatchStyle.Sphere] = ".###.###/#...#..#/#...####/#...####/.###.###/#..##.../#####.../#####...",
		[PaintHatchStyle.SmallGrid] = "########/#...#.../#...#.../#...#.../########/#...#.../#...#.../#...#...",
		[PaintHatchStyle.SmallCheckerBoard] = "#..##..#/.##..##./.##..##./#..##..#/#..##..#/.##..##./.##..##./#..##..#",
		[PaintHatchStyle.LargeCheckerBoard] = "####..../####..../####..../####..../....####/....####/....####/....####",
		[PaintHatchStyle.OutlinedDiamond] = "#.....#./.#...#../..#.#.../...#..../..#.#.../.#...#../#.....#./.......#",
		[PaintHatchStyle.SolidDiamond] = "...#..../..###.../.#####../#######./.#####../..###.../...#..../........",
	};

	public static IEnumerable<object[]> AllStyles() => Enumerable.Range(0, 53).Select(i => new object[] { i });

	[Fact]
	public void SolidPremultipliesAndReportsOpacity()
	{
		SolidPaint opaque = new(0xFF336699);
		Assert.True(opaque.IsOpaque);
		Assert.All(Span(opaque, -5, 3, 37), c => Assert.Equal(0xFF336699u, c));

		SolidPaint half = new(0x80FF8000);
		Assert.False(half.IsOpaque);
		Assert.Equal(Expected(0x80, 0xFF, 0x80, 0), Pixel(half, 0, 0));
		Assert.Equal(0u, Pixel(new SolidPaint(0x00FFFFFF), 7, 7));
	}

	[Fact]
	public void EveryHatchStyleHasAPicture()
	{
		Assert.Equal(HatchPatterns.Count, Pictures.Count);
		Assert.Equal(53 * 8, HatchPatterns.Rows.Length);
		Assert.Equal(4, (int)PaintHatchStyle.Cross); // LargeGrid
	}

	[Theory]
	[MemberData(nameof(AllStyles))]
	public void HatchBitsMatchThePicture(int style)
	{
		const uint Fore = 0xFF000080;
		const uint Back = 0xFFFFFFC0;
		HatchPaint paint = new((PaintHatchStyle)style, Fore, Back);
		string[] rows = Pictures[(PaintHatchStyle)style].Split('/');

		// GDI+ goldens: the diagonal styles are antialiased (line pixels mostly foreground, their horizontal
		// neighbours a quarter of it); the others are exact.
		bool smooth = (PaintHatchStyle)style is PaintHatchStyle.ForwardDiagonal or PaintHatchStyle.BackwardDiagonal or PaintHatchStyle.DiagonalCross;
		for (int y = 0; y < 16; y++)
		{
			uint[] span = Span(paint, 0, y, 16);
			for (int x = 0; x < 16; x++)
			{
				bool set = rows[y & 7][x & 7] == '#';
				if (smooth)
				{
					uint blue = span[x] & 0xFF;
					Assert.True(set ? blue < 0x90 : blue > 0x90, $"style {(PaintHatchStyle)style} pixel ({x}, {y})");
					continue;
				}

				uint expected = set ? Fore : Back;
				Assert.True(expected == span[x], $"style {(PaintHatchStyle)style} pixel ({x}, {y})");
			}
		}
	}

	[Theory]
	[MemberData(nameof(AllStyles))]
	public void HatchIsAlignedToTheDeviceOriginWhateverTheSpanStart(int style)
	{
		HatchPaint paint = new((PaintHatchStyle)style, 0xFFFF0000, 0xFF00FF00);
		uint[] whole = Span(paint, -40, -13, 140);
		for (int start = -40; start < 60; start += 7)
		{
			for (int length = 1; length < 30; length += 6)
			{
				uint[] part = Span(paint, start, -13, length);
				Assert.Equal(whole.AsSpan(start + 40, length).ToArray(), part);
			}
		}

		// Negative coordinates continue the pattern: pixel (-8 + x, -8 + y) equals (x, y).
		for (int y = 0; y < 8; y++)
		{
			Assert.Equal(Span(paint, 0, y, 8), Span(paint, -8, y - 8, 8));
		}
	}

	[Fact]
	public void HatchFollowsTheRenderingOrigin()
	{
		HatchPaint origin = new(PaintHatchStyle.SolidDiamond, 0xFF000000, 0xFFFFFFFF);
		HatchPaint shifted = new(PaintHatchStyle.SolidDiamond, 0xFF000000, 0xFFFFFFFF, new Point(3, 5));
		for (int y = 0; y < 8; y++)
		{
			Assert.Equal(Span(origin, 0, y, 8), Span(shifted, 3, y + 5, 8));
		}
	}

	[Fact]
	public void HatchColoursArePremultipliedAndOpacityTracked()
	{
		HatchPaint paint = new(PaintHatchStyle.Vertical, 0x80FF0000, 0x00000000);
		Assert.False(paint.IsOpaque);
		uint[] row = Span(paint, 0, 0, 8);
		Assert.Equal(Expected(0x80, 0xFF, 0, 0), row[0]);
		Assert.Equal(0u, row[1]);
		Assert.True(new HatchPaint(PaintHatchStyle.Vertical, 0xFF123456, 0xFF654321).IsOpaque);
		Assert.False(new HatchPaint(PaintHatchStyle.Vertical, 0xFF123456, 0xFE654321).IsOpaque);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(53)]
	[InlineData(1000)]
	public void InvalidHatchStyleThrows(int style)
	{
		Assert.Throws<ArgumentException>(() => new HatchPaint((PaintHatchStyle)style, 0, 0));
	}

	[Fact]
	public void HatchEmptySpanIsANoOp()
	{
		new HatchPaint(PaintHatchStyle.Cross, 0, 0).GetSpan(0, 0, Span<uint>.Empty);
	}
}
