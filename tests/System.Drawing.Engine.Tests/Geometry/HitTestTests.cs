// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Geometry;

public class HitTestTests
{
	[Fact]
	public void RectangleEdgesAreHalfOpen()
	{
		var path = new PathGeometry();
		path.AddRectangle(new RectangleF(0, 0, 10, 10));
		Assert.True(path.IsVisible(new PointF(0, 5)));
		Assert.True(path.IsVisible(new PointF(5, 0)));
		Assert.False(path.IsVisible(new PointF(10, 5)));
		Assert.False(path.IsVisible(new PointF(5, 10)));
		Assert.True(path.IsVisible(new PointF(9.99f, 9.99f)));
		Assert.False(path.IsVisible(new PointF(-0.01f, 5)));
	}

	[Fact]
	public void FillRuleDecidesOverlaps()
	{
		var path = new PathGeometry(FillRule.EvenOdd);
		path.AddRectangle(new RectangleF(0, 0, 10, 10));
		path.AddRectangle(new RectangleF(2, 2, 6, 6));
		Assert.False(path.IsVisible(new PointF(5, 5)));
		Assert.True(path.IsVisible(new PointF(1, 5)));
		path.FillRule = FillRule.NonZero;
		Assert.True(path.IsVisible(new PointF(5, 5)));
	}

	[Fact]
	public void IsVisibleOnCurvesAndUnderTransforms()
	{
		var path = new PathGeometry();
		path.AddEllipse(new RectangleF(0, 0, 100, 100));
		Assert.True(path.IsVisible(new PointF(50 + 49.5f * 0.7071f, 50 + 49.5f * 0.7071f)));
		Assert.False(path.IsVisible(new PointF(50 + 50.5f * 0.7071f, 50 + 50.5f * 0.7071f)));
		Assert.True(path.IsVisible(new PointF(0.4f, 0.4f) + new SizeF(49.6f, 49.6f), Matrix3x2.CreateScale(0.01f)));
		Assert.False(new PathGeometry().IsVisible(new PointF(0, 0)));
	}

	[Fact]
	public void OutlineHitTestUsesTheCaps()
	{
		// Repro: Widen/IsOutlineVisible must use StartCap, EndCap and DashCap.
		var path = new PathGeometry();
		path.AddLine(new PointF(20, 50), new PointF(80, 50));

		var pen = new PenDescription { Width = 10, StartCap = CapStyle.Round, EndCap = CapStyle.Flat };
		Assert.True(path.IsOutlineVisible(new PointF(16, 50), pen));
		Assert.False(path.IsOutlineVisible(new PointF(84, 50), pen));

		pen.StartCap = CapStyle.Flat;
		pen.EndCap = CapStyle.Square;
		Assert.False(path.IsOutlineVisible(new PointF(16, 50), pen));
		Assert.True(path.IsOutlineVisible(new PointF(84, 50), pen));

		var dashed = new PenDescription { Width = 10, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 2, 2 }, DashCap = DashCapStyle.Round };
		Assert.True(path.IsOutlineVisible(new PointF(43, 50), dashed));
		dashed.DashCap = DashCapStyle.Triangle;
		Assert.True(path.IsOutlineVisible(new PointF(43, 50), dashed));
		Assert.False(path.IsOutlineVisible(new PointF(43, 46), dashed));
		dashed.DashCap = DashCapStyle.Flat;
		Assert.False(path.IsOutlineVisible(new PointF(43, 50), dashed));
	}

	[Fact]
	public void ThinPensAreHitTestedOneUnitWide()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(10, 0));
		Assert.True(path.IsOutlineVisible(new PointF(5, 0.4f), new PenDescription { Width = 0 }));
		Assert.False(path.IsOutlineVisible(new PointF(5, 0.6f), new PenDescription { Width = 0.1f }));
	}

	[Fact]
	public void WidenIncludesTheStartCap()
	{
		// Widen with a round start cap reaches x = 15.
		var path = new PathGeometry();
		path.AddLine(new PointF(20, 50), new PointF(80, 50));
		path.Widen(new PenDescription { Width = 10, StartCap = CapStyle.Round }, Matrix3x2.Identity);
		RectangleF b = path.GetBounds();
		Assert.Equal(15, b.X, 1);
		Assert.Equal(80, b.Right, 3);
		Assert.Equal(45, b.Y, 3);
		Assert.Equal(55, b.Bottom, 3);
		foreach (byte t in path.Types)
		{
			Assert.NotEqual(3, t & 7);
		}

		Assert.True((path.Types[^1] & 0x80) != 0);
	}

	[Fact]
	public void WidenAppliesTheMatrixFirst()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(10, 0));
		path.Widen(new PenDescription { Width = 2 }, Matrix3x2.CreateScale(10));
		Assert.Equal(RectangleF.FromLTRB(0, -1, 100, 1), path.GetBounds());
	}

	[Fact]
	public void WidenedPathFilledMatchesTheStroke()
	{
		var path = new PathGeometry();
		path.AddBezier(new PointF(10, 10), new PointF(80, 0), new PointF(0, 80), new PointF(90, 90));
		path.AddLine(new PointF(90, 90), new PointF(30, 95));
		var pen = new PenDescription { Width = 7, LineJoin = JoinStyle.Round, StartCap = CapStyle.Triangle, EndCap = CapStyle.Round, DashStyle = DashPatternStyle.DashDot };
		Polygon stroke = Stroker.Stroke(path, pen, Matrix3x2.Identity).Polygon;
		PathGeometry widened = path.Clone();
		widened.Widen(pen, Matrix3x2.Identity);
		widened.FillRule = FillRule.NonZero;
		for (float y = 0.5f; y < 100; y += 1.3f)
		{
			for (float x = 0.5f; x < 100; x += 1.3f)
			{
				Assert.Equal(PolygonHitTest.Contains(stroke, new PointF(x, y)), widened.IsVisible(new PointF(x, y)));
			}
		}
	}
}
