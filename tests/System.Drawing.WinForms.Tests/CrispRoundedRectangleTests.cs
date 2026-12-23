// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// <see cref="Graphics.CrispRoundedRectangles"/> (issue 7, dotnet/winforms#14804): rounded rectangles with crisp straight
/// edges, drawn inside their bounds.
/// </summary>
public class CrispRoundedRectangleTests
{
	private static readonly Rectangle Bounds = new(10, 10, 40, 30);
	private static readonly Size Corner = new(14, 14);

	[Fact]
	public void OffByDefaultWithTheSoftEdgesOfGdiPlus()
	{
		Assert.False(Graphics.DefaultCrispRoundedRectangles);
		using Bitmap bitmap = Draw(g =>
		{
			Assert.False(g.CrispRoundedRectangles);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Pen pen = new(Color.Black, 2F);
			g.DrawRoundedRectangle(pen, Bounds, Corner);
		});
		Assert.InRange(bitmap.GetPixel(9, 25).A, 120, 135);
		Assert.Equal(255, bitmap.GetPixel(10, 25).A);
		Assert.InRange(bitmap.GetPixel(11, 25).A, 120, 135);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	public void EdgesAreCrispAndInsideTheBounds(int width)
	{
		using Bitmap bitmap = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			using Pen pen = new(Color.Black, width);
			g.DrawRoundedRectangle(pen, Bounds, Corner);
		});

		int line = Math.Max(width, 1);
		for (int x = 0; x < bitmap.Width; x++)
		{
			bool drawn = (x >= Bounds.Left && x < Bounds.Left + line) || (x >= Bounds.Right - line && x < Bounds.Right);
			Assert.Equal(drawn ? 255 : 0, bitmap.GetPixel(x, 25).A);
		}

		for (int y = 0; y < bitmap.Height; y++)
		{
			bool drawn = (y >= Bounds.Top && y < Bounds.Top + line) || (y >= Bounds.Bottom - line && y < Bounds.Bottom);
			Assert.Equal(drawn ? 255 : 0, bitmap.GetPixel(30, y).A);
		}

		// The corners are smooth although the smoothing mode is None.
		Assert.Contains(Alphas(bitmap), a => a is > 0 and < 255);
	}

	// The outer edge of the outline has the corners of the filled shape: a fill under a border does not show outside it.
	[Theory]
	[InlineData(2F)]
	[InlineData(4F)]
	[InlineData(6F)]
	public void OutlineCoversTheEdgeOfTheFill(float width)
	{
		using Bitmap fill = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			g.FillRoundedRectangle(Brushes.Black, Bounds, Corner);
		});
		using Bitmap outline = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			using Pen pen = new(Color.Black, width);
			g.DrawRoundedRectangle(pen, Bounds, Corner);
		});
		for (int i = 0; i < 7; i++)
		{
			// The first pixels of each row of the corner, from the outside: the same coverage up to the first full one, but
			// for an eighth of a pixel (a curve and the offset of a curve are flattened differently).
			int y = Bounds.Top + i;
			for (int x = 0; x < 30; x++)
			{
				int expected = fill.GetPixel(x, y).A;
				if (expected == 255)
				{
					break;
				}

				Assert.InRange(outline.GetPixel(x, y).A, expected - 32, expected + 32);
			}
		}
	}

	[Fact]
	public void LineWiderThanTheRectangleFillsItAndKeepsThePenUsable()
	{
		using Pen pen = new(Color.Black, 20F);
		using Bitmap outline = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			g.DrawRoundedRectangle(pen, Bounds, Corner);
			g.DrawRoundedRectangle(pen, Bounds, Corner);
		});
		using Bitmap fill = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			g.FillRoundedRectangle(Brushes.Black, Bounds, Corner);
			g.FillRoundedRectangle(Brushes.Black, Bounds, Corner);
		});
		Assert.Equal(RoundedRectangleTests.Pixels(fill), RoundedRectangleTests.Pixels(outline));
		Assert.Equal(Color.Black.ToArgb(), pen.Color.ToArgb());
	}

	[Fact]
	public void ScaledOutlineIsCrisp()
	{
		using Bitmap bitmap = Draw(g =>
		{
			g.CrispRoundedRectangles = true;
			g.ScaleTransform(2F, 2F);
			using Pen pen = new(Color.Black, 1F);
			g.DrawRoundedRectangle(pen, new Rectangle(5, 5, 20, 15), new Size(7, 7));
		});
		Assert.Equal(new[] { 0, 255, 255, 0 }, Enumerable.Range(9, 4).Select(x => (int)bitmap.GetPixel(x, 25).A));
		Assert.Equal(new[] { 0, 255, 255, 0 }, Enumerable.Range(47, 4).Select(x => (int)bitmap.GetPixel(x, 25).A));
	}

	[Fact]
	public void SettingsOfTheGraphicsAreKept()
	{
		using Bitmap bitmap = new(60, 50, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.CrispRoundedRectangles = true;
		g.SmoothingMode = SmoothingMode.HighSpeed;
		g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
		using Pen pen = new(Color.Black, 2F);
		g.DrawRoundedRectangle(pen, Bounds, Corner);
		g.FillRoundedRectangle(Brushes.Red, Bounds, Corner);
		Assert.Throws<ArgumentException>(() => g.FillRoundedRectangle(Brushes.Red, Bounds, Size.Empty));
		Assert.Throws<ArgumentException>(() => g.DrawRoundedRectangle(pen, Bounds, Size.Empty));
		Assert.Equal(SmoothingMode.None, g.SmoothingMode);
		Assert.Equal(PixelOffsetMode.HighSpeed, g.PixelOffsetMode);
		Assert.False(g.StrictPixelOffset);

		GraphicsState state = g.Save();
		g.CrispRoundedRectangles = false;
		g.Restore(state);
		Assert.True(g.CrispRoundedRectangles);
	}

	[Fact]
	public void RecordedOutlineIsInsideTheBounds()
	{
		using MemoryStream stream = new();
		using Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, 60, 50), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly);
		using (Graphics g = Graphics.FromImage(metafile))
		{
			g.CrispRoundedRectangles = true;
			using Pen pen = new(Color.Black, 4F);
			g.DrawRoundedRectangle(pen, Bounds, Corner);
		}

		using Bitmap played = Draw(g => g.DrawImage(metafile, new Rectangle(0, 0, 60, 50)));
		Assert.Equal(255, played.GetPixel(12, 25).A);
		Assert.Equal(0, played.GetPixel(8, 25).A);
		Assert.Equal(0, played.GetPixel(52, 25).A);
	}

	private static Bitmap Draw(Action<Graphics> draw)
	{
		Bitmap bitmap = new(60, 50, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		draw(g);
		return bitmap;
	}

	private static int[] Alphas(Bitmap bitmap)
		=> RoundedRectangleTests.Pixels(bitmap).Select(p => (int)((uint)p >> 24)).ToArray();
}
