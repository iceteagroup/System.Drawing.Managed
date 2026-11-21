// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Paint;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Svg.Tests.Paint;

public class PatternTests
{
	private static SvgElement Pattern(PaintTestHelpers h, string? id, params (string, string)[] attributes)
	{
		SvgElement p = h.Element("pattern", id, attributes);
		p.AppendChild(new SvgElement("rect", SvgNames.SvgNamespace, h.Model));
		return p;
	}

	private static void Red(SvgPixelBuffer b, int x, int y) => AssertPixel(b, x, y, 1, 0, 0);

	private static void Lime(SvgPixelBuffer b, int x, int y) => AssertPixel(b, x, y, 0, 1, 0);

	private static void Blue(SvgPixelBuffer b, int x, int y) => AssertPixel(b, x, y, 0, 0, 1);

	private static void White(SvgPixelBuffer b, int x, int y) => AssertPixel(b, x, y, 1, 1, 1);

	[Fact]
	public void UserSpaceTileIsAnchoredAtXY()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("x", "10"), ("y", "10"), ("width", "20"), ("height", "20"));
		Assert.True(SvgPaintServer.TryGetSolidColor(p, out Color solid, out bool nothing));
		Assert.True(solid.IsEmpty);
		Assert.False(nothing);

		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 60, 60), renderContent: tiles.Render))!;
		Assert.Single(tiles.Calls);
		Assert.Same(p, tiles.Calls[0].Element);
		Assert.Equal(new Size(20, 20), tiles.Calls[0].Size);
		Assert.Equal(Matrix3x2.Identity, tiles.Calls[0].Transform);

		Red(buffer, 12, 12);
		Lime(buffer, 22, 12);
		Blue(buffer, 12, 22);
		White(buffer, 22, 22);

		// Wrap-around in both directions.
		White(buffer, 2, 2);
		Red(buffer, 32, 52);
		Lime(buffer, 42, 32);
	}

	[Fact]
	public void PatternTransformRotate90()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"), ("patternTransform", "rotate(90)"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 40, 40), renderContent: tiles.Render))!;
		Assert.Equal(new Size(20, 20), tiles.Calls[0].Size);

		// Device (X, Y) → pattern (Y, −X).
		White(buffer, 5, 15);
		Blue(buffer, 5, 5);
		Red(buffer, 15, 5);
		Lime(buffer, 15, 15);
	}

	[Fact]
	public void PatternTransformRotate45Scale2()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"), ("patternTransform", "rotate(45) scale(2)"));
		Matrix3x2 toDevice = Matrix3x2.CreateTranslation(60, 60);
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(-60, -60, 120, 120), new Rectangle(0, 0, 120, 120), toDevice))!;
		Assert.Null(buffer);

		buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(-60, -60, 120, 120), new Rectangle(0, 0, 120, 120), toDevice, renderContent: tiles.Render))!;

		// The tile is rendered at the device scale (2×) once.
		Assert.Single(tiles.Calls);
		Assert.Equal(new Size(40, 40), tiles.Calls[0].Size);
		Assert.Equal(Matrix3x2.CreateScale(2f), tiles.Calls[0].Transform);

		Matrix3x2 patternToDevice = Matrix3x2.CreateScale(2f) * Matrix3x2.CreateRotation((float)(Math.PI / 4)) * toDevice;
		(float X, float Y, Action<SvgPixelBuffer, int, int> Check)[] samples =
		{
			(5, 5, Red), (15, 5, Lime), (5, 15, Blue), (15, 15, White),
			(25, 5, Red), (-5, -5, White), (-15, 5, Red), (-5, 25, Lime),
		};
		foreach ((float px, float py, Action<SvgPixelBuffer, int, int> check) in samples)
		{
			Vector2 d = Vector2.Transform(new Vector2(px, py), patternToDevice);
			check(buffer, (int)Math.Floor(d.X), (int)Math.Floor(d.Y));
		}
	}

	[Fact]
	public void ObjectBoundingBoxUnits()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("x", "0.1"), ("width", "0.5"), ("height", "50%"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(10, 20, 100, 50), renderContent: tiles.Render))!;
		Assert.Equal(new Size(50, 25), tiles.Calls[0].Size);

		// Tile origin (20, 20); buffer origin is the device bounds (10, 20).
		Red(buffer, 22 - 10, 22 - 20);
		Lime(buffer, 47 - 10, 22 - 20);
		Blue(buffer, 22 - 10, 40 - 20);
		White(buffer, 12 - 10, 39 - 20);
	}

	[Fact]
	public void ObjectBoundingBoxUnitsWithDegenerateBoxDoNotRender()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("width", "0.5"), ("height", "0.5"));
		Assert.Null(SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 10, 0), new Rectangle(0, 0, 10, 1), renderContent: tiles.Render)));
		Assert.Empty(tiles.Calls);

		SvgElement q = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "4"), ("height", "4"));
		Assert.NotNull(SvgPaintServer.Render(q, h.Context(new RectangleF(0, 0, 10, 0), new Rectangle(0, 0, 10, 1), renderContent: tiles.Render)));
	}

	[Fact]
	public void ContentObjectBoundingBox()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("patternContentUnits", "objectBoundingBox"), ("width", "50"), ("height", "50"));
		SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 200, 100), renderContent: tiles.Render));
		Assert.Equal(Matrix3x2.CreateScale(200f, 100f), tiles.Calls[0].Transform);
	}

	[Fact]
	public void ViewBoxOverridesContentUnits()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("patternContentUnits", "objectBoundingBox"), ("width", "100"), ("height", "100"), ("viewBox", "0 0 10 10"));
		SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 200, 100), renderContent: tiles.Render));
		Assert.Equal(new Size(100, 100), tiles.Calls[0].Size);
		Assert.Equal(Matrix3x2.CreateScale(10f), tiles.Calls[0].Transform);
	}

	[Theory]
	[InlineData(null, 5f, 0f, 25f, 0f)]
	[InlineData("xMinYMin", 5f, 0f, 0f, 0f)]
	[InlineData("xMaxYMax meet", 5f, 0f, 50f, 0f)]
	[InlineData("xMidYMid slice", 10f, 0f, 0f, -25f)]
	[InlineData("none", 10f, 5f, 0f, 0f)]
	public void ViewBoxPreserveAspectRatio(string? aspect, float sx, float sy, float tx, float ty)
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		var attributes = new List<(string, string)> { ("patternUnits", "userSpaceOnUse"), ("width", "100"), ("height", "50"), ("viewBox", "0 0 10 10") };
		if (aspect is not null)
		{
			attributes.Add(("preserveAspectRatio", aspect));
		}

		SvgElement p = Pattern(h, null, attributes.ToArray());
		SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 10, 10), renderContent: tiles.Render));
		Matrix3x2 m = tiles.Calls[0].Transform;
		Assert.Equal(sx, m.M11, 4);
		Assert.Equal(sy == 0f ? sx : sy, m.M22, 4);
		Assert.Equal(tx, m.M31, 4);
		Assert.Equal(ty, m.M32, 4);
	}

	[Fact]
	public void DeviceScaleRaisesTileResolution()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "10"), ("height", "10"), ("viewBox", "0 0 1 1"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 20, 20), new Rectangle(0, 0, 60, 60), Matrix3x2.CreateScale(3f), renderContent: tiles.Render))!;
		Assert.Equal(new Size(30, 30), tiles.Calls[0].Size);
		Assert.Equal(Matrix3x2.CreateScale(30f), tiles.Calls[0].Transform);
		Red(buffer, 1, 1);
		Lime(buffer, 20, 1);
		White(buffer, 50, 50);
	}

	[Fact]
	public void NonIntegerTileSizeKeepsThePeriod()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "10.4"), ("height", "10"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 200, 10), renderContent: tiles.Render))!;
		Assert.Equal(new Size(11, 10), tiles.Calls[0].Size);

		// The 10th tile starts at x = 93.6: its left half is red, its right half lime.
		Red(buffer, 95, 2);
		Lime(buffer, 101, 2);
	}

	[Theory]
	[InlineData("0", "10")]
	[InlineData("10", "0")]
	[InlineData("-5", "10")]
	[InlineData(null, "10")]
	[InlineData("10", null)]
	public void ZeroOrMissingSizeDisablesThePattern(string? width, string? height)
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		var attributes = new List<(string, string)> { ("patternUnits", "userSpaceOnUse") };
		if (width is not null)
		{
			attributes.Add(("width", width));
		}

		if (height is not null)
		{
			attributes.Add(("height", height));
		}

		SvgElement p = Pattern(h, null, attributes.ToArray());
		Assert.False(SvgPaintServer.TryGetSolidColor(p, out _, out bool nothing));
		Assert.False(nothing);
		Assert.Null(SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 10, 10), renderContent: tiles.Render)));
		Assert.Empty(tiles.Calls);
	}

	[Fact]
	public void EmptyPatternPaintsNothing()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = h.Element("pattern", null, ("width", "1"), ("height", "1"));
		Assert.False(SvgPaintServer.TryGetSolidColor(p, out _, out bool nothing));
		Assert.True(nothing);
		Assert.Null(SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 10, 10), renderContent: tiles.Render)));
	}

	[Fact]
	public void HrefInheritsAttributesAndChildren()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p1 = Pattern(h, "p1", ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"), ("patternTransform", "translate(5 0)"));
		SvgElement p2 = h.Element("pattern", "p2", ("xlink:href", "#p1"), ("y", "10"));

		SvgPixelBuffer buffer = SvgPaintServer.Render(p2, h.Context(new RectangleF(0, 0, 40, 40), renderContent: tiles.Render))!;
		Assert.Same(p1, tiles.Calls[0].Element);
		Assert.Equal(new Size(20, 20), tiles.Calls[0].Size);

		// Tile origin at pattern (0, 10) → device (5, 10).
		Red(buffer, 7, 12);
		Lime(buffer, 17, 12);
		White(buffer, 2, 2);
	}

	[Fact]
	public void OwnChildrenWin()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		Pattern(h, "p1", ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"));
		SvgElement p2 = Pattern(h, "p2", ("href", "#p1"));
		SvgPaintServer.Render(p2, h.Context(new RectangleF(0, 0, 4, 4), renderContent: tiles.Render));
		Assert.Same(p2, tiles.Calls[0].Element);
	}

	[Fact]
	public void HrefCycle()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		Pattern(h, "a", ("href", "#b"), ("patternUnits", "userSpaceOnUse"), ("width", "4"), ("height", "4"));
		SvgElement b = h.Element("pattern", "b", ("href", "#a"));
		Assert.NotNull(SvgPaintServer.Render(b, h.Context(new RectangleF(0, 0, 4, 4), renderContent: tiles.Render)));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.Cycle);
	}

	[Fact]
	public void PatternDoesNotFollowGradients()
	{
		var h = new PaintTestHelpers();
		h.Linear("g", ("width", "10"), ("height", "10"));
		SvgElement p = Pattern(h, null, ("href", "#g"));
		Assert.False(SvgPaintServer.TryGetSolidColor(p, out _, out _));
	}

	[Fact]
	public void OpacityIsApplied()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 20, 20), opacity: 0.25f, renderContent: tiles.Render))!;
		(float r, float g, float b, float a) = Premultiplied(buffer, 15, 15);
		Assert.Equal(0.25f, r, 4);
		Assert.Equal(0.25f, g, 4);
		Assert.Equal(0.25f, b, 4);
		Assert.Equal(0.25f, a, 4);
	}

	[Fact]
	public void HugeTilesAreCapped()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "100000"), ("height", "100"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 10, 10), renderContent: tiles.Render))!;
		Size size = tiles.Calls[0].Size;
		Assert.True(size.Width <= SvgPattern.MaxTileSide);
		Assert.True((long)size.Width * size.Height <= SvgPattern.MaxTilePixels);
		Assert.Equal(1f, Pixel(buffer, 5, 5).A, 4);
	}

	[Fact]
	public void NullTileDoesNotRender()
	{
		var h = new PaintTestHelpers();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"));
		Assert.Null(SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 20, 20))));
	}

	[Fact]
	public void SingularPatternTransformDoesNotRender()
	{
		var h = new PaintTestHelpers();
		var tiles = new QuadrantTileRenderer();
		SvgElement p = Pattern(h, null, ("patternUnits", "userSpaceOnUse"), ("width", "20"), ("height", "20"), ("patternTransform", "scale(0 1)"));
		Assert.Null(SvgPaintServer.Render(p, h.Context(new RectangleF(0, 0, 20, 20), renderContent: tiles.Render)));
	}
}
