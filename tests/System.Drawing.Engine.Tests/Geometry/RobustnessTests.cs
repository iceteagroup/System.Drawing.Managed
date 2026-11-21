// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Geometry;

public class RobustnessTests
{
	private static readonly float[] Extremes =
	{
		0, 1e-30f, -1e-30f, 1e-7f, 1e30f, -1e30f, float.MaxValue, float.MinValue, float.NaN, float.PositiveInfinity,
		float.NegativeInfinity, float.Epsilon, 16777217, -0.0f,
	};

	[Fact]
	public void RandomPathsAndPensNeverThrowOrExplode()
	{
		var random = new Random(3052);
		var watch = Stopwatch.StartNew();
		for (int iteration = 0; iteration < 800; iteration++)
		{
			PathGeometry path = RandomPath(random);
			PenDescription pen = RandomPen(random);
			Matrix3x2 world = random.Next(4) switch
			{
				0 => Matrix3x2.Identity,
				1 => Matrix3x2.CreateScale(Value(random)),
				2 => new Matrix3x2(Value(random), Value(random), Value(random), Value(random), Value(random), Value(random)),
				_ => Matrix3x2.CreateRotation((float)random.NextDouble() * 7) * Matrix3x2.CreateScale(0.01f + (float)random.NextDouble() * 50),
			};
			float tolerance = random.Next(5) == 0 ? Value(random) : 0.25f;

			RectangleF? clip = random.Next(4) == 0 ? null : new RectangleF(0, 0, 1000, 1000);
			StrokeResult result = Stroker.Stroke(path, pen, world, tolerance, clip);
			int points = 0;
			foreach (PointF[] contour in result.Polygon.Contours)
			{
				points += contour.Length;
			}

			Assert.True(points <= Stroker.MaxPoints + 100_000);
			Assert.True(result.Hairlines == null || result.Hairlines.PointCount <= Polylines.DefaultPointBudget + Stroker.MaxPoints);

			_ = PathFlattener.ToPolygon(path, world, tolerance);
			_ = path.GetBounds(world, pen);
			_ = path.IsVisible(new PointF(Value(random), Value(random)), world);
			_ = path.IsOutlineVisible(new PointF(Value(random), Value(random)), pen, world);

			PathGeometry copy = path.Clone();
			copy.Reverse();
			copy.Warp(
				new PointF[] { new(Value(random), Value(random)), new(Value(random), Value(random)), new(Value(random), Value(random)), new(Value(random), Value(random)) },
				new RectangleF(Value(random), Value(random), Value(random), Value(random)),
				Matrix3x2.Identity,
				(WarpKind)random.Next(2),
				tolerance);
			copy = path.Clone();
			copy.Widen(pen, world, tolerance);
			copy.Flatten(world, tolerance);
		}

		// Not a benchmark: just "never hangs". Generous for the shared CI machine.
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(90), $"{watch.Elapsed}");
	}

	[Fact]
	public void TinyDashPatternOnAHugePathFallsBackToSolid()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(1e7f, 0));
		var pen = new PenDescription { Width = 2, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 1e-6f, 1e-6f } };
		var watch = Stopwatch.StartNew();
		StrokeResult result = Stroker.Stroke(path, pen, Matrix3x2.Identity);
		Assert.Single(result.Polygon.Contours);
		Assert.True(watch.ElapsedMilliseconds < 2000);
	}

	[Fact]
	public void HugeRoundJoinsAreCapped()
	{
		var path = new PathGeometry();
		path.AddLines(new PointF[] { new(0, 0), new(1e6f, 0), new(0, 1e6f) });
		var pen = new PenDescription { Width = 1e9f, LineJoin = JoinStyle.Round, StartCap = CapStyle.Round, EndCap = CapStyle.Round };
		StrokeResult result = Stroker.Stroke(path, pen, Matrix3x2.Identity);
		int points = 0;
		foreach (PointF[] c in result.Polygon.Contours)
		{
			points += c.Length;
		}

		Assert.InRange(points, 3, 4 * Stroker.MaxArcSegments + 40);
	}

	private static PathGeometry RandomPath(Random random)
	{
		var path = new PathGeometry((FillRule)random.Next(2));
		int figures = random.Next(1, 5);
		for (int f = 0; f < figures; f++)
		{
			switch (random.Next(9))
			{
				case 0:
					path.AddEllipse(new RectangleF(Value(random), Value(random), Value(random), Value(random)));
					break;
				case 1:
					path.AddArc(new RectangleF(Value(random), Value(random), Value(random), Value(random)), Value(random), Value(random));
					break;
				case 2:
					path.AddCurve(Points(random, random.Next(1, 8)), Value(random));
					break;
				case 3:
					path.AddClosedCurve(Points(random, random.Next(1, 8)), Value(random));
					break;
				case 4:
					path.AddBeziers(Points(random, 1 + 3 * random.Next(1, 4)));
					break;
				case 5:
					path.AddPie(new RectangleF(Value(random), Value(random), Value(random), Value(random)), Value(random), Value(random));
					break;
				case 6:
					path.AddRoundedRectangle(new RectangleF(Value(random), Value(random), Value(random), Value(random)), new SizeF(Value(random), Value(random)));
					break;
				case 7:
				{
					// Raw, possibly malformed GDI+ data.
					int n = random.Next(0, 12);
					var pts = Points(random, n);
					var types = new byte[n];
					random.NextBytes(types);
					var raw = new PathGeometry(pts, types);
					path.AddPath(raw, random.Next(2) == 0);
					break;
				}

				default:
					path.AddLines(Points(random, random.Next(1, 12)));
					if (random.Next(2) == 0)
					{
						path.CloseFigure();
					}

					break;
			}
		}

		return path;
	}

	private static PenDescription RandomPen(Random random)
	{
		CapStyle[] caps =
		{
			CapStyle.Flat, CapStyle.Square, CapStyle.Round, CapStyle.Triangle, CapStyle.NoAnchor, CapStyle.SquareAnchor,
			CapStyle.RoundAnchor, CapStyle.DiamondAnchor, CapStyle.ArrowAnchor, CapStyle.Custom, (CapStyle)77,
		};
		var pen = new PenDescription
		{
			Width = random.Next(3) == 0 ? Value(random) : (float)random.NextDouble() * 20,
			LineJoin = (JoinStyle)random.Next(5),
			MiterLimit = random.Next(4) == 0 ? Value(random) : 10,
			StartCap = caps[random.Next(caps.Length)],
			EndCap = caps[random.Next(caps.Length)],
			DashCap = (DashCapStyle)random.Next(4),
			DashStyle = (DashPatternStyle)random.Next(7),
			DashOffset = random.Next(3) == 0 ? Value(random) : 0,
			Alignment = (PenAlign)random.Next(5),
			ZeroLengthCapsDrawDot = random.Next(2) == 0,
		};

		if (pen.DashStyle == DashPatternStyle.Custom)
		{
			pen.DashPattern = new float[random.Next(0, 6)];
			for (int i = 0; i < pen.DashPattern.Length; i++)
			{
				pen.DashPattern[i] = random.Next(3) == 0 ? Value(random) : (float)random.NextDouble() * 5;
			}
		}

		if (random.Next(4) == 0)
		{
			pen.CompoundArray = random.Next(2) == 0 ? new float[] { 0, 0.3f, 0.6f, 1 } : new float[] { Value(random), Value(random) };
		}

		if (random.Next(4) == 0)
		{
			pen.Transform = new Matrix3x2(Value(random), Value(random), Value(random), Value(random), 0, 0);
		}

		if (random.Next(3) == 0)
		{
			pen.CustomStartCap = CustomCapDescription.AdjustableArrow(Value(random), Value(random), random.Next(2) == 0, Value(random));
			pen.CustomEndCap = new CustomCapDescription
			{
				FillPath = RandomPath(random),
				StrokePath = random.Next(2) == 0 ? RandomPath(random) : null,
				BaseInset = Value(random),
				WidthScale = Value(random),
				BaseCap = caps[random.Next(caps.Length)],
			};
		}

		return pen;
	}

	private static PointF[] Points(Random random, int n)
	{
		var points = new PointF[n];
		for (int i = 0; i < n; i++)
		{
			points[i] = new PointF(Value(random), Value(random));
		}

		return points;
	}

	private static float Value(Random random)
	{
		return random.Next(6) switch
		{
			0 => Extremes[random.Next(Extremes.Length)],
			1 => (float)(random.NextDouble() * 2e6 - 1e6),
			2 => (float)(random.NextDouble() * 1e-3),
			_ => (float)(random.NextDouble() * 200 - 50),
		};
	}
}
