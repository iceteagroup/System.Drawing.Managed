// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary><see cref="Graphics.BlurRadius"/> and <see cref="Graphics.AdditiveBlending"/> on the CPU.</summary>
public class GraphicsEffectsTests
{
	private const int Size = 160;

	private static readonly Dictionary<string, Action<Graphics, Brush>> Shapes = new()
	{
		["rectangle"] = (g, b) => g.FillRectangle(b, 40, 50, 70, 45),
		["ellipse"] = (g, b) => g.FillEllipse(b, 40, 45, 80, 60),
		["path"] = (g, b) => g.FillPolygon(b, new PointF[] { new(80, 30), new(130, 120), new(30, 100) }),
		["pie"] = (g, b) => g.FillPie(b, 30, 30, 90, 90, 20, 200),
		["line"] = (g, b) =>
		{
			using Pen pen = new(b, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			g.DrawLine(pen, 40, 40, 120, 110);
		},
		["curve"] = (g, b) =>
		{
			using Pen pen = new(b, 3);
			g.DrawBezier(pen, 30, 80, 60, 10, 100, 150, 130, 70);
		},
		["text"] = (g, b) =>
		{
			using Font font = new("Arial", 40, GraphicsUnit.Pixel);
			g.DrawString("Agf", font, b, 30, 50);
		},
	};

	public static IEnumerable<object[]> Names => Shapes.Keys.Select(k => new object[] { k });

	[Theory]
	[MemberData(nameof(Names))]
	public void ABlurredShapeIsTheBlurredPictureOfTheShape(string name)
	{
		foreach (float radius in new[] { 0.7F, 3F, 11F })
		{
			using Bitmap a = Draw(g =>
			{
				g.BlurRadius = radius;
				Shapes[name](g, Brushes.White);
			});
			using Bitmap b = Draw(g => Shapes[name](g, Brushes.White));
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, Size, Size), radius);
			AssertClose(b, a, 3);
		}
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void AddedShapesAddUp(string name)
	{
		foreach (PixelFormat format in new[] { PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb, PixelFormat.Format24bppRgb })
		{
			Color color = Color.FromArgb(100, 60, 20);
			using SolidBrush brush = new(color);
			using Bitmap once = Draw(g => Shapes[name](g, brush), format, Color.Black);
			using Bitmap twice = Draw(
				g =>
				{
					g.AdditiveBlending = true;
					for (int i = 0; i < 3; i++)
					{
						Shapes[name](g, brush);
					}
				},
				format,
				Color.FromArgb(0, 0, 40));
			for (int y = 0; y < Size; y++)
			{
				for (int x = 0; x < Size; x++)
				{
					Color c = once.GetPixel(x, y), t = twice.GetPixel(x, y);
					Assert.InRange(t.R, Math.Min(255, 3 * c.R) - 3, Math.Min(255, 3 * c.R) + 3);
					Assert.InRange(t.B, 40 + (3 * c.B) - 3, 40 + (3 * c.B) + 3);
					Assert.Equal(255, t.A);
				}
			}
		}
	}

	[Fact]
	public void GlowsOfTextAddUp()
	{
		using Bitmap glow = Draw(
			g =>
			{
				g.BlurRadius = 4;
				Shapes["text"](g, Brushes.DarkRed);
			},
			back: Color.Black);
		using Bitmap both = Draw(
			g =>
			{
				g.BlurRadius = 4;
				g.AdditiveBlending = true;
				Shapes["text"](g, Brushes.DarkRed);
				Shapes["text"](g, Brushes.DarkRed);
			},
			back: Color.Black);
		for (int i = 0; i < Size; i++)
		{
			Assert.InRange(both.GetPixel(i, 75).R - Math.Min(255, 2 * glow.GetPixel(i, 75).R), -2, 2);
		}
	}

	[Fact]
	public void AnImageIsAddedButNotBlurred()
	{
		using Bitmap image = new(20, 20, PixelFormat.Format32bppPArgb);
		using (Graphics g = Graphics.FromImage(image))
		{
			g.Clear(Color.FromArgb(128, 255, 0, 0));
		}

		using Bitmap b = Draw(
			g =>
			{
				g.AdditiveBlending = true;
				g.BlurRadius = 5;
				g.DrawImage(image, 30, 30);
			},
			back: Color.FromArgb(10, 20, 30));
		Assert.Equal(Color.FromArgb(138, 20, 30), b.GetPixel(40, 40));
		Assert.Equal(Color.FromArgb(138, 20, 30), b.GetPixel(30, 30));
		Assert.Equal(Color.FromArgb(10, 20, 30), b.GetPixel(29, 30));
	}

	[Fact]
	public void TheClipAppliesAfterTheBlur()
	{
		using Bitmap whole = Draw(g =>
		{
			g.BlurRadius = 6;
			g.FillEllipse(Brushes.White, 40, 40, 80, 80);
		});
		using Bitmap clipped = Draw(g =>
		{
			g.BlurRadius = 6;
			g.SetClip(new Rectangle(30, 60, 50, 30));
			g.FillEllipse(Brushes.White, 40, 40, 80, 80);
		});
		for (int y = 0; y < Size; y++)
		{
			for (int x = 0; x < Size; x++)
			{
				int expected = x is >= 30 and < 80 && y is >= 60 and < 90 ? whole.GetPixel(x, y).A : 0;
				Assert.InRange(clipped.GetPixel(x, y).A - expected, -1, 1);
			}
		}
	}

	[Fact]
	public void TheTransformationScalesTheBlur()
	{
		using Bitmap a = Draw(g =>
		{
			g.BlurRadius = 6;
			g.FillRectangle(Brushes.White, 40, 40, 60, 60);
		});
		using Bitmap b = Draw(g =>
		{
			g.ScaleTransform(2, 2);
			g.BlurRadius = 3;
			g.FillRectangle(Brushes.White, 20, 20, 30, 30);
		});
		AssertClose(a, b, 1);
	}

	[Fact]
	public void SavedAndRestored()
	{
		using Bitmap bitmap = new(20, 20);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.False(g.AdditiveBlending);
		Assert.Equal(0F, g.BlurRadius);
		g.AdditiveBlending = true;
		g.BlurRadius = 2.5F;
		GraphicsState state = g.Save();
		g.AdditiveBlending = false;
		g.BlurRadius = 0;
		g.Restore(state);
		Assert.True(g.AdditiveBlending);
		Assert.Equal(2.5F, g.BlurRadius);
		GraphicsContainer container = g.BeginContainer();
		g.BlurRadius = 9;
		g.EndContainer(container);
		Assert.Equal(2.5F, g.BlurRadius);
		Assert.Throws<ArgumentOutOfRangeException>(() => g.BlurRadius = -1);
		Assert.Throws<ArgumentOutOfRangeException>(() => g.BlurRadius = float.NaN);

		// Clear replaces every pixel.
		g.Clear(Color.FromArgb(50, 60, 70));
		g.Clear(Color.FromArgb(50, 60, 70));
		Assert.Equal(Color.FromArgb(50, 60, 70), bitmap.GetPixel(0, 0));
	}

	[Fact]
	public void WithoutEffectsNothingChanges()
	{
		foreach (Action<Graphics, Brush> shape in Shapes.Values)
		{
			using Bitmap a = Draw(g => shape(g, Brushes.Teal));
			using Bitmap b = Draw(g =>
			{
				g.BlurRadius = 5;
				g.AdditiveBlending = true;
				g.BlurRadius = 0;
				g.AdditiveBlending = false;
				shape(g, Brushes.Teal);
			});
			AssertClose(a, b, 0);
		}
	}

	private static Bitmap Draw(Action<Graphics> draw, PixelFormat format = PixelFormat.Format32bppPArgb, Color back = default)
	{
		Bitmap bitmap = new(Size, Size, format);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(back);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = Text.TextRenderingHint.AntiAlias;
		draw(g);
		return bitmap;
	}

	private static void AssertClose(Bitmap expected, Bitmap actual, int tolerance)
	{
		for (int y = 0; y < Size; y++)
		{
			for (int x = 0; x < Size; x++)
			{
				Color e = expected.GetPixel(x, y), a = actual.GetPixel(x, y);
				Assert.True(Math.Abs(e.A - a.A) <= tolerance && Math.Abs((e.R * e.A) - (a.R * a.A)) <= 255 * (tolerance + 1), $"({x}, {y}): {a}, expected {e}");
			}
		}
	}

	[Fact]
	public void EqualShapesHaveTheSameBlurEverywhere()
	{
		// The second one is the first in another place, the third is cut off by the edge, the last differs in one corner.
		Rectangle[] places = { new(30, 30, 20, 16), new(90, 40, 20, 16), new(-6, 90, 20, 16), new(60, 100, 20, 16) };
		Color[] colors = { Color.Red, Color.FromArgb(120, Color.Lime), Color.Blue, Color.Orange };
		foreach (bool additive in new[] { false, true })
		{
			void Add(Graphics g, int i)
			{
				using SolidBrush brush = new(colors[i]);
				g.AdditiveBlending = additive;
				g.BlurRadius = i == 3 ? 3 : 4;
				g.FillRectangle(brush, places[i]);
				g.BlurRadius = 4;
				Rectangle r = places[i];
				g.FillPolygon(brush, new PointF[] { new(r.X, r.Y), new(r.Right, r.Y), new(r.Right, r.Bottom), new(r.X + (i == 1 ? 5 : 0), r.Bottom) });
			}

			using Bitmap together = Draw(
				g =>
				{
					for (int i = 0; i < places.Length; i++)
					{
						Add(g, i);
					}
				},
				back: Color.Black);

			// A new Graphics for each knows no other shapes.
			using Bitmap apart = Draw(_ => { }, back: Color.Black);
			for (int i = 0; i < places.Length; i++)
			{
				using Graphics g = Graphics.FromImage(apart);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				Add(g, i);
			}

			AssertClose(apart, together, 0);
		}
	}
}
