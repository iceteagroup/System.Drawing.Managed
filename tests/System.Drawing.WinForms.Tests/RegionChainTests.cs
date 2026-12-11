// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Regions built by many operations in a row (their scans are combined pairwise, not in the order they were added)
/// and hit tests on a path that changes between them.
/// </summary>
public class RegionChainTests
{
	private const int Size = 64;

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	public void ChainsOfOperationsMatchBruteForce(int kind)
	{
		var random = new Random(900 + kind);
		for (int iteration = 0; iteration < 60; iteration++)
		{
			var grid = new bool[Size, Size];
			using Region region = iteration % 3 == 0 ? new Region() : new Region(new Rectangle(4, 6, 40, 30));
			if (iteration % 3 == 0)
			{
				region.MakeEmpty();
			}
			else
			{
				Apply(grid, new Rectangle(4, 6, 40, 30), (_, y) => y);
			}

			int count = random.Next(1, 40);
			for (int i = 0; i < count; i++)
			{
				var rect = new Rectangle(random.Next(-4, Size), random.Next(-4, Size), random.Next(0, 30), random.Next(0, 30));

				// One mode for the whole chain, or (kind 5) a mix with runs of the same mode.
				int mode = kind < 5 ? kind : (i / 3 + iteration) % 5;
				switch (mode)
				{
					case 0:
						region.Union(rect);
						Apply(grid, rect, (x, y) => x || y);
						break;
					case 1:
						region.Exclude(rect);
						Apply(grid, rect, (x, y) => x && !y);
						break;
					case 2:
						region.Xor(rect);
						Apply(grid, rect, (x, y) => x != y);
						break;
					case 3:
						rect.Inflate(20, 20);
						region.Intersect(rect);
						Apply(grid, rect, (x, y) => x && y);
						break;
					default:
						rect.Inflate(15, 15);
						region.Complement(rect);
						Apply(grid, rect, (x, y) => y && !x);
						break;
				}
			}

			var actual = new bool[Size, Size];
			using var identity = new Matrix();
			foreach (RectangleF scan in region.GetRegionScans(identity))
			{
				for (int y = Math.Max(0, (int)scan.Top); y < Math.Min(Size, (int)scan.Bottom); y++)
				{
					for (int x = Math.Max(0, (int)scan.Left); x < Math.Min(Size, (int)scan.Right); x++)
					{
						Assert.False(actual[x, y], "scans do not overlap");
						actual[x, y] = true;
					}
				}
			}

			for (int y = 0; y < Size; y++)
			{
				for (int x = 0; x < Size; x++)
				{
					Assert.True(grid[x, y] == actual[x, y], $"kind {kind}, iteration {iteration}, pixel ({x},{y}): expected {grid[x, y]}");
					Assert.Equal(grid[x, y], region.IsVisible(x, y));
				}
			}
		}
	}

	[Fact]
	public void IsVisibleFollowsEveryChangeOfThePath()
	{
		var random = new Random(31);
		using var path = new GraphicsPath();
		var probes = new PointF[40];
		for (int step = 0; step < 200; step++)
		{
			switch (random.Next(0, 9))
			{
				case 0:
					path.AddEllipse(random.Next(0, 80), random.Next(0, 80), random.Next(5, 60), random.Next(5, 60));
					break;
				case 1:
					path.AddRectangle(new Rectangle(random.Next(0, 80), random.Next(0, 80), random.Next(5, 60), random.Next(5, 60)));
					break;
				case 2:
					path.AddLine(random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120));
					break;
				case 3:
					path.CloseFigure();
					break;
				case 4:
					path.FillMode = path.FillMode == FillMode.Alternate ? FillMode.Winding : FillMode.Alternate;
					break;
				case 5:
					using (var matrix = new Matrix())
					{
						matrix.Translate(random.Next(-5, 6), random.Next(-5, 6));
						matrix.Rotate(random.Next(-20, 21));
						path.Transform(matrix);
					}

					break;
				case 6:
					path.Reverse();
					break;
				case 7:
					if (random.Next(0, 4) == 0)
					{
						path.Reset();
					}

					break;
				default:
					path.AddBezier(random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120), random.Next(0, 120));
					break;
			}

			for (int i = 0; i < probes.Length; i++)
			{
				probes[i] = new PointF(random.Next(-10, 130) + (random.Next(0, 4) * 0.25F), random.Next(-10, 130) + (random.Next(0, 4) * 0.25F));
			}

			// A path made from the points and types has never been hit-tested: it answers from them alone.
			using GraphicsPath fresh = path.PointCount == 0 ? new GraphicsPath(path.FillMode) : new GraphicsPath(path.PathPoints, path.PathTypes, path.FillMode);
			foreach (PointF probe in probes)
			{
				bool expected = fresh.IsVisible(probe);
				Assert.Equal(expected, path.IsVisible(probe));
				Assert.Equal(expected, path.IsVisible(probe));
			}
		}
	}

	private static void Apply(bool[,] grid, Rectangle rect, Func<bool, bool, bool> op)
	{
		for (int y = 0; y < Size; y++)
		{
			for (int x = 0; x < Size; x++)
			{
				bool inside = rect.Width > 0 && rect.Height > 0 && x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom;
				grid[x, y] = op(grid[x, y], inside);
			}
		}
	}
}
