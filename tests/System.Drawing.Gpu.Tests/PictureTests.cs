// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Whole pictures drawn on the GPU (<see cref="GpuMode.Full"/>) are those of the CPU.</summary>
public class PictureTests : GpuTest
{
	private const int Width = 400;
	private const int Height = 300;

	public static TheoryData<string> Names()
	{
		TheoryData<string> data = new();
		foreach (string name in Drawings.Keys)
		{
			data.Add(name);
		}

		return data;
	}

	private static readonly Dictionary<string, Action<Graphics>> Drawings = new()
	{
		["clear"] = g => g.Clear(Color.FromArgb(90, 200, 100, 50)),
		["shapes"] = g =>
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush translucent = new(Color.FromArgb(120, 30, 90, 200));
			using Pen pen = new(Color.FromArgb(200, 180, 20, 40), 3.3F);
			g.FillEllipse(translucent, 20, 30, 250, 200);
			g.DrawEllipse(pen, 100, 50, 260.5F, 200);
			g.DrawLine(pen, 3, 290, 390, 7);
			g.FillRectangle(translucent, 10.3F, 11.6F, 100.2F, 80.7F);
			g.SmoothingMode = SmoothingMode.None;
			g.FillEllipse(translucent, 200, 130, 150, 160);
			g.DrawRectangle(Pens.Black, 5, 5, 380, 280);
		},
		["hairlines"] = g =>
		{
			g.SmoothingMode = SmoothingMode.HighQuality;
			for (int i = 0; i < 40; i++)
			{
				g.DrawLine(Pens.DarkGreen, i * 10, 0, 400 - (i * 7), 300);
			}
		},
		["soft clip"] = g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using GraphicsPath path = new();
			path.AddEllipse(40, 30, 300, 240);
			g.SetClip(path);
			g.FillRectangle(Brushes.Orange, 0, 0, 200, 300);
			using SolidBrush brush = new(Color.FromArgb(140, 0, 0, 255));
			g.FillEllipse(brush, 100, 0, 300, 300);
			using Font font = new("DejaVu Sans", 30);
			g.DrawString("clipped text", font, Brushes.Black, 30, 100);
		},
		["region clip"] = g =>
		{
			using Region region = new(new Rectangle(20, 20, 200, 100));
			region.Union(new Rectangle(150, 80, 230, 200));
			region.Exclude(new Rectangle(100, 60, 90, 90));
			g.Clip = region;
			g.Clear(Color.Beige);
			g.FillEllipse(Brushes.Navy, 30, 30, 340, 240);
			using Font font = new("DejaVu Sans", 30);
			g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
			g.DrawString("clipped text", font, Brushes.Red, 30, 60);
		},
		["gradients"] = g =>
		{
			using LinearGradientBrush across = new(new Rectangle(0, 0, 130, 90), Color.Red, Color.FromArgb(60, 0, 0, 255), 33F);
			g.FillRectangle(across, 0, 0, 400, 200);
			using LinearGradientBrush down = new(new Rectangle(0, 100, 400, 200), Color.White, Color.Black, 90F);
			g.FillEllipse(down, 50, 100, 300, 190);
			using GraphicsPath path = new();
			path.AddEllipse(200, 20, 150, 150);
			using PathGradientBrush radial = new(path) { CenterColor = Color.Yellow, SurroundColors = new[] { Color.FromArgb(0, 255, 0, 0) } };
			g.FillPath(radial, path);
		},
		["full gradient"] = g =>
		{
			g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			using LinearGradientBrush all = new(new Rectangle(0, 0, 400, 300), Color.Teal, Color.Tomato, 45F);
			g.FillRectangle(all, 0, 0, 400, 300);
		},
		["hatch"] = g =>
		{
			using HatchBrush hatch = new(HatchStyle.DiagonalBrick, Color.Black, Color.FromArgb(100, 255, 255, 0));
			g.FillEllipse(hatch, 10, 10, 380, 280);
			using Pen pen = new(hatch, 7);
			g.DrawLine(pen, 0, 0, 400, 300);
		},
		["texture"] = g =>
		{
			using Bitmap tile = Picture(37, 29);
			using TextureBrush brush = new(tile);
			brush.RotateTransform(20);
			g.FillEllipse(brush, 10, 10, 380, 280);
		},
		["source copy"] = g =>
		{
			g.Clear(Color.CornflowerBlue);
			g.CompositingMode = CompositingMode.SourceCopy;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(100, 200, 40, 0));
			g.FillEllipse(brush, 20, 20, 250, 250);
			g.FillRectangle(brush, 200, 100, 180, 150);
			g.FillEllipse(Brushes.Transparent, 80, 80, 100, 100);
		},
		["gamma"] = g =>
		{
			g.Clear(Color.FromArgb(200, 30, 200, 90));
			g.CompositingQuality = CompositingQuality.GammaCorrected;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(150, 250, 40, 0));
			g.FillEllipse(brush, 20, 20, 250, 250);
			g.FillEllipse(Brushes.Blue, 120, 20, 250, 250);
			g.CompositingMode = CompositingMode.SourceCopy;
			g.FillEllipse(brush, 220, 20, 150, 250);
		},
		["gray text"] = g => Text(g, TextRenderingHint.AntiAlias, Color.White, Color.Black),
		["ClearType"] = g => Text(g, TextRenderingHint.ClearTypeGridFit, Color.White, Color.DarkRed),
		["light ClearType"] = g => Text(g, TextRenderingHint.ClearTypeGridFit, Color.FromArgb(20, 30, 60), Color.FromArgb(180, 250, 250, 200)),
		["ClearType without a background"] = g => Text(g, TextRenderingHint.ClearTypeGridFit, Color.FromArgb(0, 0, 0, 0), Color.DarkRed),
		["tight ClearType"] = g =>
		{
			g.Clear(Color.White);
			g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
			g.TextGamma = 1.8F;
			using Font font = new("DejaVu Serif", 22, FontStyle.Italic | FontStyle.Bold);
			for (int i = 0; i < 30; i++)
			{
				g.DrawString("fjWAVE", font, i % 2 == 0 ? Brushes.Black : Brushes.Green, 5 + (i * 9), i * 8);
			}
		},
		["images"] = g =>
		{
			g.Clear(Color.Gray);
			using Bitmap picture = Picture(150, 120);
			using Bitmap opaque = Picture(150, 120, PixelFormat.Format24bppRgb);
			g.DrawImage(picture, 10, 10);
			g.DrawImage(opaque, new Rectangle(170, 5, 90, 200));
			g.RotateTransform(17);
			foreach (InterpolationMode mode in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.Bilinear, InterpolationMode.HighQualityBilinear, InterpolationMode.Bicubic, InterpolationMode.HighQualityBicubic })
			{
				g.InterpolationMode = mode;
				g.DrawImage(picture, new Rectangle(100, 60, 70, 140));
				g.TranslateTransform(40, -10);
			}
		},
		["image attributes"] = g =>
		{
			using Bitmap picture = Picture(60, 50);
			using ImageAttributes attributes = new();
			attributes.SetWrapMode(WrapMode.TileFlipXY);
			attributes.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5F, Matrix00 = 0.3F });
			g.DrawImage(picture, new Rectangle(0, 0, 390, 280), -20, -10, 200, 180, GraphicsUnit.Pixel, attributes);
		},
		["layers"] = g =>
		{
			g.Clear(Color.White);
			using Bitmap layer = new(200, 180, PixelFormat.Format32bppPArgb);
			using Graphics lg = Graphics.FromImage(layer);
			lg.SmoothingMode = SmoothingMode.AntiAlias;
			for (int i = 0; i < 4; i++)
			{
				using SolidBrush brush = new(Color.FromArgb(150, 60 * i, 200 - (40 * i), 90));
				lg.Clear(i == 3 ? Color.Transparent : Color.FromArgb(40, 255, 0, 0));
				lg.FillEllipse(brush, 10 + (10 * i), 10, 130, 150);
				g.DrawImage(layer, 45 * i, 30 * i);
				lg.FillEllipse(Brushes.Black, 60, 60, 20, 20);
				g.InterpolationMode = i == 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
				g.DrawImage(layer, new Rectangle(200, 40 * i, 90 + (30 * i), 110));
			}
		},
		["blurred layer"] = g =>
		{
			g.Clear(Color.White);
			using Bitmap layer = new(300, 280, PixelFormat.Format32bppPArgb);
			using (Graphics lg = Graphics.FromImage(layer))
			{
				lg.FillEllipse(Brushes.Purple, 60, 60, 150, 100);
			}

			ImageEffects.GaussianBlur(layer, new Rectangle(20, 10, 250, 240), 9, BlurEdgeMode.Duplicate);
			g.DrawImage(layer, 20, 10);
			using GraphicsPath path = new();
			path.AddRectangle(new Rectangle(200, 100, 120, 90));
			ImageEffects.DropShadow(g, path, Color.FromArgb(130, 0, 0, 0), 8, new PointF(5, 7));
			g.FillPath(Brushes.LightBlue, path);
		},
	};

	private static void Text(Graphics g, TextRenderingHint hint, Color back, Color fore)
	{
		g.Clear(back);
		g.TextRenderingHint = hint;
		g.TextGamma = 1.2F;
		g.TextEnhancedContrast = 1;
		using Font font = new("DejaVu Sans", 11);
		using Font large = new("DejaVu Serif", 31, FontStyle.Italic);
		using SolidBrush brush = new(fore);
		for (int i = 0; i < 12; i++)
		{
			using SolidBrush row = new(Color.FromArgb(255, 255 - (i * 9), 240, 250));
			if (i % 3 == 1)
			{
				g.FillRectangle(row, 0, i * 20, 300, 20);
			}

			g.DrawString("The quick brown fox jumps over the lazy dog " + i, font, brush, 3, i * 20);
		}

		g.DrawString("Waffles, fjord", large, brush, 50, 180);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void Drawing(string name) => ComparePictures(PixelFormat.Format32bppPArgb, Drawings[name], 2);

	[Theory]
	[MemberData(nameof(Names))]
	public void DrawingOverPixels(string name) => ComparePictures(PixelFormat.Format32bppPArgb, Drawings[name], 2, () => Picture(Width, Height));

	[Theory]
	[InlineData(PixelFormat.Format32bppRgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	public void Formats(PixelFormat format)
	{
		foreach (Action<Graphics> draw in Drawings.Values)
		{
			ComparePictures(format, draw, 3);
		}
	}

	[Fact]
	public void PixelsNothingDrawsStay()
	{
		Start();
		using Bitmap b = Picture(Width, Height, PixelFormat.Format32bppArgb);
		using Bitmap before = (Bitmap)b.Clone();
		GpuAcceleration.Mode = GpuMode.Full;
		using (Graphics g = Graphics.FromImage(b))
		{
			g.DrawLine(Pens.Red, 0, 0, Width, Height);
		}

		Assert.NotNull(b.Raster.Remote);
		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
			{
				Color c = b.GetPixel(x, y);
				if (c.ToArgb() != Color.Red.ToArgb())
				{
					Assert.Equal(before.GetPixel(x, y), c);
				}
			}
		}
	}

	[Fact]
	public void MemoryOfTheCallerIsCompleteAfterFlushAndDispose()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		int[] memory = new int[Width * Height];
		GCHandle handle = GCHandle.Alloc(memory, GCHandleType.Pinned);
		try
		{
			using Bitmap b = new(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, handle.AddrOfPinnedObject());
			using (Graphics g = Graphics.FromImage(b))
			{
				g.Clear(Color.Red);
				Assert.NotNull(b.Raster.Remote);
				g.Flush();
				Assert.Equal(Color.Red.ToArgb(), memory[^1]);
				g.FillRectangle(Brushes.Blue, 0, 0, 10, 10);
			}

			Assert.Equal(Color.Blue.ToArgb(), memory[0]);
			Assert.Equal(Color.Red.ToArgb(), memory[^1]);
		}
		finally
		{
			handle.Free();
		}
	}

	[Fact]
	public void ABitmapDrawnIntoItself() => ComparePictures(
		PixelFormat.Format32bppPArgb,
		(b, g) =>
		{
			// From one half to the other: the CPU reads pixels it has drawn already where they overlap.
			g.FillEllipse(Brushes.Red, 10, 10, 170, 150);
			g.DrawImage(b, new Rectangle(205, 40, 180, 200), new Rectangle(0, 0, 180, 200), GraphicsUnit.Pixel);
			g.FillEllipse(Brushes.Blue, 90, 90, 90, 150);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.DrawImage(b, new Rectangle(220, 60, 111, 190), new Rectangle(0, 0, 180, 200), GraphicsUnit.Pixel);
			g.FillEllipse(Brushes.Green, 30, 30, 90, 150);
		},
		3);

	[Fact]
	public void SmallAreasStayOnTheCpu()
	{
		Start();
		GpuEngine.ForceForTests = false;
		GpuAcceleration.Mode = GpuMode.Full;
		Assert.True(GpuAcceleration.WarmUp());
		using Bitmap b = new(Width, Height);
		using Graphics g = Graphics.FromImage(b);
		g.SetClip(new Rectangle(0, 0, 100, 100));
		g.Clear(Color.Red);
		Assert.Null(b.Raster.Remote);
		g.ResetClip();
		g.Clear(Color.Red);
		Assert.NotNull(b.Raster.Remote);
	}

	[Fact]
	public void OnlyFullTakesPictures()
	{
		Start();
		using Bitmap b = new(Width, Height);
		using Graphics g = Graphics.FromImage(b);
		foreach (GpuMode mode in new[] { GpuMode.Default, GpuMode.Auto, GpuMode.Off })
		{
			GpuAcceleration.Mode = mode;
			g.Clear(Color.Red);
			Assert.Null(b.Raster.Remote);
		}

		GpuAcceleration.Mode = GpuMode.Default;
		g.SetGpuMode(GpuMode.Full);
		g.Clear(Color.Blue);
		Assert.NotNull(b.Raster.Remote);
		g.SetGpuMode(GpuMode.Off);
		g.FillRectangle(Brushes.Red, 0, 0, 5, 5);
		Assert.Null(b.Raster.Remote);
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(4, 4).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), b.GetPixel(5, 5).ToArgb());
	}

	[Fact]
	public void PixelsReadAgainAndAgainStayInMemory()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Width, Height);
		using Graphics g = Graphics.FromImage(b);
		for (int i = 0; i < 20; i++)
		{
			g.Clear(Color.FromArgb(255, i, 0, 0));
			Assert.Equal(i, b.GetPixel(3, 3).R);
		}

		g.Clear(Color.Red);
		Assert.Null(b.Raster.Remote);
	}

	[Fact]
	public void ALostDevice()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Width, Height);
		using Bitmap layer = new(Width, Height);
		using Graphics lg = Graphics.FromImage(layer);
		lg.Clear(Color.Green);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.Red);
		g.DrawImage(layer, 10, 10);
		GpuEngine.Instance.LoseDeviceForTests();
		g.DrawImage(layer, 0, 0);
		g.FillEllipse(Brushes.Blue, 0, 0, 300, 200);
		_ = b.GetPixel(0, 0);
		g.Clear(Color.Red);
		lg.Clear(Color.Yellow);
		g.DrawImage(layer, 100, 0);
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Yellow.ToArgb(), b.GetPixel(100, 0).ToArgb());
		Assert.StartsWith("Stopped", GpuAcceleration.Status, StringComparison.Ordinal);
	}

	[Fact]
	public void ManyThreads()
	{
		Start();
		Action<Graphics> draw = Drawings["shapes"] + Drawings["layers"];
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap shared = new(Width, Height, PixelFormat.Format32bppPArgb);
		using (Graphics g = Graphics.FromImage(shared))
		{
			draw(g);
		}

		uint[] expected = Pixels((Bitmap)shared.Clone());
		using (Graphics g = Graphics.FromImage(shared))
		{
			draw(g);
		}

		Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
		{
			using Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			if (i % 2 == 0)
			{
				g.DrawImage(shared, 0, 0);
			}
			else
			{
				draw(g);
			}

			Assert.Equal(expected, Pixels(b));
		});
	}

	private static void ComparePictures(PixelFormat format, Action<Graphics> draw, int tolerance, Func<Bitmap>? start = null)
		=> ComparePictures(format, (_, g) => draw(g), tolerance, start);

	private static void ComparePictures(PixelFormat format, Action<Bitmap, Graphics> draw, int tolerance, Func<Bitmap>? start = null)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap cpu = Draw();
		Assert.Null(cpu.Raster.Remote);
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap gpu = Draw();
		Assert.NotNull(gpu.Raster.Remote);
		uint[] a = Pixels(cpu), b = Pixels(gpu);
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);
		int worst = 0, where = 0, over = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int difference = 0;
			for (int shift = 0; shift < 32; shift += 8)
			{
				difference = Math.Max(difference, Math.Abs((int)((a[i] >> shift) & 255) - (int)((b[i] >> shift) & 255)));
			}

			over += difference > tolerance ? 1 : 0;
			(worst, where) = difference > worst ? (difference, i) : (worst, where);
		}

		if (worst > tolerance)
		{
			Assert.Fail($"{over} pixels differ, the most ({where % Width}, {where / Width}): CPU {a[where]:x8}, GPU {b[where]:x8}");
		}

		Bitmap Draw()
		{
			Bitmap b = start?.Invoke() ?? new Bitmap(Width, Height, format);
			using Graphics g = Graphics.FromImage(b);
			draw(b, g);
			return b;
		}
	}
}
