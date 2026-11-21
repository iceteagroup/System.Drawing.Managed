// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;

namespace System.Drawing.Svg.Tests.Images;

/// <summary>
/// <see cref="Graphics.DrawImage(Image, RectangleF)"/> and the other overloads with an <see cref="SvgImage"/>:
/// vector rendering, pixel for pixel what <see cref="SvgDocument.Render"/> draws.
/// </summary>
public class SvgImageDrawTests
{
	private const int CanvasWidth = 160;
	private const int CanvasHeight = 120;

	/// <summary>The ways to draw the whole image into (10, 12, 120, 90).</summary>
	public static TheoryData<string> WholeImageOverloads => new()
	{
		"RectangleF", "Rectangle", "XYWH", "XYWHInt", "Points3", "PointsWithSource", "RectWithSource", "RectWithSourceInt",
		"RectWithSourceFloats", "RectWithSourceUnitInch",
	};

	[Theory]
	[MemberData(nameof(WholeImageOverloads))]
	public void DrawImageRendersLikeSvgDocumentRender(string overload)
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		RectangleF dest = new(10, 12, 120, 90);
		int[] expected = Render(g => image.Document.Render(g, dest));
		int[] actual = Render(g => Draw(g, image, overload, dest));
		Assert.True(CountPainted(expected) > 2000);
		Assert.Equal(0, CountDifferences(expected, actual));
	}

	[Fact]
	public void UnscaledOverloadsDrawAtTheSizeInPixels()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		int[] expected = Render(g => image.Document.Render(g, new RectangleF(7, 9, 40, 30)));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImage(image, 7, 9))));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImage(image, 7F, 9F))));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImage(image, new Point(7, 9)))));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImage(image, new PointF(7, 9)))));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImageUnscaled(image, 7, 9))));
		Assert.Equal(0, CountDifferences(expected, Render(g => g.DrawImageUnscaled(image, new Point(7, 9)))));
	}

	[Fact]
	public void WorldTransformAndClipApply()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		RectangleF dest = new(30, 10, 80, 60);

		void Setup(Graphics g)
		{
			g.TranslateTransform(20, 5);
			g.RotateTransform(25);
			g.ScaleTransform(1.2F, 0.9F);
			g.SetClip(new Rectangle(25, 15, 90, 70));
		}

		int[] expected = Render(g =>
		{
			Setup(g);
			image.Document.Render(g, dest);
		});
		int[] actual = Render(g =>
		{
			Setup(g);
			g.DrawImage(image, dest);
		});
		Assert.Equal(0, CountDifferences(expected, actual));

		// the state of the graphics is unchanged by the draw.
		using Bitmap target = Canvas(10, 10);
		using Graphics graphics = Graphics.FromImage(target);
		Setup(graphics);
		Matrix before = graphics.Transform;
		RectangleF clip = graphics.ClipBounds;
		graphics.DrawImage(image, dest);
		Assert.Equal(before.Elements, graphics.Transform.Elements);
		Assert.Equal(clip, graphics.ClipBounds);
		Assert.Equal(GraphicsUnit.Display, graphics.PageUnit);
	}

	[Fact]
	public void PageUnitIsFoldedIntoTheTransformation()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));

		// 1 inch is 96 device pixels on a 96 dpi bitmap.
		int[] expected = Render(g => image.Document.Render(g, new RectangleF(24, 12, 96, 72)));
		int[] actual = Render(g =>
		{
			g.PageUnit = GraphicsUnit.Inch;
			g.DrawImage(image, new RectangleF(0.25F, 0.125F, 1F, 0.75F));
		});
		AssertNearlyEqual(expected, actual);

		int[] container = Render(g =>
		{
			GraphicsContainer c = g.BeginContainer(new RectangleF(24, 12, 96, 72), new RectangleF(0, 0, 40, 30), GraphicsUnit.Pixel);
			g.DrawImage(image, 0, 0);
			g.EndContainer(c);
		});
		AssertNearlyEqual(expected, container);
	}

	[Fact]
	public void SourceRectangleSelectsPartOfTheDocument()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));

		// the right half of the image, scaled 4 times: the document drawn 4 times larger, shifted and clipped.
		RectangleF dest = new(10, 10, 80, 120);
		int[] expected = Render(g =>
		{
			g.SetClip(dest);
			image.Document.Render(g, new RectangleF(10 - 80, 10, 160, 120));
		});
		int[] actual = Render(g => g.DrawImage(image, dest, new RectangleF(20, 0, 20, 30), GraphicsUnit.Pixel));
		AssertNearlyEqual(expected, actual);
		int[] parallelogram = Render(g => g.DrawImage(image, [new PointF(10, 10), new PointF(90, 10), new PointF(10, 130)], new RectangleF(20, 0, 20, 30), GraphicsUnit.Pixel));
		Assert.Equal(0, CountDifferences(actual, parallelogram));
	}

	[Fact]
	public void ParallelogramAndFlipsRenderAsVectors()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		RectangleF all = new(0, 0, 40, 30);

		// a parallelogram: the same as the world transformation that maps the unit square onto it.
		PointF[] points = [new PointF(20, 10), new PointF(140, 30), new PointF(30, 100)];
		int[] expected = Render(g =>
		{
			g.Transform = new Matrix(all, points);
			image.Document.Render(g, all);
		});
		AssertNearlyEqual(expected, Render(g => g.DrawImage(image, points)));

		// a horizontal flip.
		int[] flipped = Render(g => g.DrawImage(image, [new PointF(130, 10), new PointF(10, 10), new PointF(130, 100)]));
		int[] mirrored = Render(g =>
		{
			g.Transform = new Matrix(-1, 0, 0, 1, 140, 0);
			image.Document.Render(g, new RectangleF(10, 10, 120, 90));
		});
		AssertNearlyEqual(mirrored, flipped);
	}

	[Fact]
	public void StaysSharpWhenScaled()
	{
		using SvgImage small = new(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
			"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><circle cx=\"5\" cy=\"5\" r=\"4\" fill=\"black\"/></svg>")));
		int[] vector = Render(g => g.DrawImage(small, new Rectangle(0, 0, 100, 100)));
		int[] expected = Render(g => small.Document.Render(g, new RectangleF(0, 0, 100, 100)));
		Assert.Equal(0, CountDifferences(expected, vector));

		// the raster of 10 x 10 pixels scaled 10 times is blurry: many pixels differ.
		using Bitmap raster = new(small);
		int[] blurry = Render(g => g.DrawImage(raster, new Rectangle(0, 0, 100, 100)));
		Assert.True(CountDifferences(vector, blurry) > 200);
	}

	[Fact]
	public void ImageAttributesApplyToARasterAtTheDestinationResolution()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		Rectangle dest = new(10, 10, 120, 90);
		using ImageAttributes identity = new();
		using Bitmap layer = image.Document.ToBitmap(120, 90);
		int[] expected = Render(g => g.DrawImage(layer, dest, 0, 0, 120, 90, GraphicsUnit.Pixel, identity));
		int[] actual = Render(g => g.DrawImage(image, dest, 0, 0, 40, 30, GraphicsUnit.Pixel, identity));
		Assert.Equal(0, CountDifferences(expected, actual));

		// the attributes apply: a matrix that removes the colour.
		using ImageAttributes gray = new();
		float[][] m =
		[
			[0.3F, 0.3F, 0.3F, 0, 0],
			[0.59F, 0.59F, 0.59F, 0, 0],
			[0.11F, 0.11F, 0.11F, 0, 0],
			[0, 0, 0, 1, 0],
			[0, 0, 0, 0, 1],
		];
		gray.SetColorMatrix(new ColorMatrix(m));
		using Bitmap transparent = Canvas(CanvasWidth, CanvasHeight);
		using (Graphics g = Graphics.FromImage(transparent))
		{
			g.DrawImage(image, dest, 0, 0, 40, 30, GraphicsUnit.Pixel, gray);
		}

		int[] grayed = Pixels(transparent);
		Assert.True(CountPainted(grayed) > 2000);
		foreach (int p in grayed)
		{
			Color c = Color.FromArgb(p);
			Assert.True(Math.Abs(c.R - c.G) <= 2 && Math.Abs(c.G - c.B) <= 2, c.ToString());
		}

		// a wrap mode that samples outside the image draws the raster of the image, as for a metafile.
		using ImageAttributes tile = new();
		tile.SetWrapMode(WrapMode.Tile);
		using Bitmap whole = new(image);
		int[] tiledRaster = Render(g => g.DrawImage(whole, dest, -40, 0, 80, 30, GraphicsUnit.Pixel, tile));
		int[] tiled = Render(g => g.DrawImage(image, dest, -40, 0, 80, 30, GraphicsUnit.Pixel, tile));
		Assert.Equal(0, CountDifferences(tiledRaster, tiled));
	}

	[Fact]
	public void DrawsIntoEveryCompositingSetting()
	{
		using SvgImage image = new(new MemoryStream(SceneBytes));
		RectangleF dest = new(10, 12, 120, 90);
		foreach (CompositingMode mode in new[] { CompositingMode.SourceOver, CompositingMode.SourceCopy })
		{
			int[] expected = Render(g =>
			{
				g.CompositingMode = mode;
				image.Document.Render(g, dest);
			});
			int[] actual = Render(g =>
			{
				g.CompositingMode = mode;
				g.DrawImage(image, dest);
			});
			Assert.Equal(0, CountDifferences(expected, actual));
		}
	}

	private static void Draw(Graphics g, Image image, string overload, RectangleF dest)
	{
		Rectangle destInt = Rectangle.Round(dest);
		switch (overload)
		{
			case "RectangleF": g.DrawImage(image, dest); break;
			case "Rectangle": g.DrawImage(image, destInt); break;
			case "XYWH": g.DrawImage(image, dest.X, dest.Y, dest.Width, dest.Height); break;
			case "XYWHInt": g.DrawImage(image, destInt.X, destInt.Y, destInt.Width, destInt.Height); break;
			case "Points3": g.DrawImage(image, [dest.Location, new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom)]); break;
			case "PointsWithSource": g.DrawImage(image, [dest.Location, new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom)], new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel); break;
			case "RectWithSource": g.DrawImage(image, dest, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel); break;
			case "RectWithSourceInt": g.DrawImage(image, destInt, new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel); break;
			case "RectWithSourceFloats": g.DrawImage(image, destInt, 0F, 0F, image.Width, image.Height, GraphicsUnit.Pixel); break;
			case "RectWithSourceUnitInch": g.DrawImage(image, destInt, 0F, 0F, image.Width / 96F, image.Height / 96F, GraphicsUnit.Inch); break;
			default: throw new ArgumentOutOfRangeException(nameof(overload));
		}
	}

	private static int[] Render(Action<Graphics> draw)
	{
		using Bitmap target = Canvas(CanvasWidth, CanvasHeight, Color.FromArgb(255, 250, 250, 240));
		using (Graphics g = Graphics.FromImage(target))
		{
			draw(g);
		}

		return Pixels(target);
	}

	/// <summary>
	/// Two renders by different routes (a viewport mapping or a transformation): coverage may differ by rounding
	/// along edges, by a few levels and on few pixels.
	/// </summary>
	private static void AssertNearlyEqual(int[] expected, int[] actual)
	{
		Assert.Equal(expected.Length, actual.Length);
		int differing = 0;
		for (int i = 0; i < expected.Length; i++)
		{
			Color a = Color.FromArgb(expected[i]);
			Color b = Color.FromArgb(actual[i]);
			int d = Math.Max(Math.Max(Math.Abs(a.A - b.A), Math.Abs(a.R - b.R)), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
			if (d > 0)
			{
				differing++;
				Assert.True(d <= 24, $"pixel {i % CanvasWidth},{i / CanvasWidth}: {a} vs {b}");
			}
		}

		Assert.True(differing <= expected.Length / 100, $"{differing} pixels differ");
	}
}
