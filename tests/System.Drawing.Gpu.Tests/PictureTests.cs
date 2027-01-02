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

	[Fact]
	public void AFadedOrTintedLayerStaysOnTheGpu()
	{
		Start();
		using Bitmap bitmap = new(Width, Height, PixelFormat.Format32bppPArgb);
		using Bitmap layer = new(300, 280, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(bitmap), lg = Graphics.FromImage(layer);
		g.SetGpuMode(GpuMode.Full);
		lg.SetGpuMode(GpuMode.Full);
		lg.Clear(Color.Red);
		Assert.True(WindowPresenter.CanPresent(layer));
		DrawAdjusted(g, layer, 0, 0, new ColorMatrix { Matrix33 = 0.4F });
		DrawAdjusted(g, layer, 50, 0, Tint(Color.FromArgb(150, 200, 60, 20)));
		Assert.True(WindowPresenter.CanPresent(layer));
		Assert.True(WindowPresenter.CanPresent(bitmap));
	}

	private static void DrawAdjusted(Graphics g, Bitmap layer, int x, int y, ColorMatrix matrix)
	{
		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(matrix);
		g.DrawImage(layer, new Rectangle(x, y, layer.Width, layer.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel, attributes);
	}

	/// <summary>Replaces every colour by one, times the alpha of the pixel.</summary>
	private static ColorMatrix Tint(Color color) => new()
	{
		Matrix00 = 0,
		Matrix11 = 0,
		Matrix22 = 0,
		Matrix33 = color.A / 255F,
		Matrix40 = color.R / 255F,
		Matrix41 = color.G / 255F,
		Matrix42 = color.B / 255F,
	};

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
		["paths"] = g =>
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush translucent = new(Color.FromArgb(120, 30, 90, 200));
			using Pen pen = new(Color.FromArgb(200, 180, 20, 40), 3.3F);
			using GraphicsPath path = new();
			path.AddEllipse(20, 30, 250, 200);
			path.AddRectangle(new Rectangle(130, 60, 200, 200));
			g.FillPath(translucent, path);
			g.DrawPath(pen, path);
			using Pen thin = new(Color.FromArgb(250, 0, 0, 0));
			g.DrawPath(thin, path);
			pen.DashStyle = DashStyle.Dash;
			g.DrawLine(pen, 3, 290, 390, 7);
			g.FillPie(translucent, 200, 100, 180, 180, 30, 250);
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
		["covering gradients"] = g =>
		{
			// The first ends inside the picture, over its own outer colour, the second hides all pixels of its half, the third
			// is translucent.
			g.Clear(Color.FromArgb(10, 20, 60));
			foreach ((int reach, int alpha) in new[] { (170, 255), (300, 255), (280, 90) })
			{
				using GraphicsPath path = new();
				path.AddEllipse(200 - reach, 150 - reach, 2 * reach, 2 * reach);
				using PathGradientBrush radial = new(path)
				{
					InterpolationColors = new ColorBlend
					{
						Colors = new[] { Color.FromArgb(alpha, 10, 20, 60), Color.FromArgb(alpha, 200, 40, 90), Color.FromArgb(alpha, 250, 240, 200) },
						Positions = new[] { 0F, 0.4F, 1F },
					},
				};
				g.FillRectangle(radial, reach == 170 ? 0 : 200, 0, 400, 300);
			}
		},
		["upright lines"] = g =>
		{
			g.Clear(Color.White);
			using Pen pen = new(Color.FromArgb(90, 200, 30, 60));
			g.ExcludeClip(new Rectangle(0, 100, 400, 20));
			for (int i = 0; i < 20; i++)
			{
				g.DrawLine(pen, 10 + (i * 19), 5 + i, 10 + (i * 19), 280);
				g.DrawLine(pen, 5, 10 + (i * 14), 390 - i, 10 + (i * 14));
			}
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
		["faded and tinted layers"] = g =>
		{
			g.Clear(Color.White);
			using Bitmap layer = new(300, 280, PixelFormat.Format32bppPArgb);
			using (Graphics lg = Graphics.FromImage(layer))
			{
				lg.SmoothingMode = SmoothingMode.AntiAlias;
				using SolidBrush translucent = new(Color.FromArgb(120, 30, 190, 200));
				lg.FillClosedCurve(Brushes.Purple, new[] { new Point(60, 110), new Point(135, 60), new Point(210, 110), new Point(135, 160) });
				lg.FillClosedCurve(translucent, new[] { new Point(90, 120), new Point(180, 20), new Point(270, 120), new Point(180, 220) });
			}

			DrawAdjusted(g, layer, 10, 5, new ColorMatrix { Matrix33 = 0.4F });
			DrawAdjusted(g, layer, 90, 15, Tint(Color.FromArgb(150, 200, 60, 20)));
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
	public void Drawing(string name) => Compare(name, null);

	[Theory]
	[MemberData(nameof(Names))]
	public void DrawingOverPixels(string name) => Compare(name, () => Picture(Width, Height));

	// Antialiased ellipses and lines are calculated by the GPU.
	private static void Compare(string name, Func<Bitmap>? start)
	{
		if (name is "shapes" or "hairlines" or "soft clip" or "layers")
		{
			AssertClose(PixelFormat.Format32bppPArgb, (_, g) => Drawings[name](g), start);
			return;
		}

		// The GPU draws a shadow as a shape with a blur: as close as ShadowTests asks for.
		ComparePictures(PixelFormat.Format32bppPArgb, Drawings[name], name == "blurred layer" ? 3 : 2, start);
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppRgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	public void Formats(PixelFormat format)
	{
		foreach (Action<Graphics> draw in Drawings.Values)
		{
			AssertClose(format, (_, g) => draw(g), null);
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
	public void SyncWaitsAndLeavesThePixelsOnTheGpu()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Flush(FlushIntention.Sync);
		g.Clear(Color.Red);
		g.Flush(FlushIntention.Sync);
		GpuPicture picture = Assert.IsType<GpuPicture>(b.Raster.Remote);
		Assert.Equal(0, picture.Recorded);
		g.FillRectangle(Brushes.Blue, 0, 0, 10, 10);
		Assert.Equal(1, picture.Recorded);
		g.Flush(FlushIntention.Sync);
		g.Flush(FlushIntention.Sync);
		Assert.Equal(0, picture.Recorded);
		Assert.Same(picture, b.Raster.Remote);
		Assert.Equal(Color.Blue.ToArgb(), b.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(Width - 1, Height - 1).ToArgb());
		Assert.Null(b.Raster.Remote);
		g.Flush(FlushIntention.Sync);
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
	public void PixelsReadAfterEveryFrameStayOnTheGpu()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Width, Height);
		using Graphics g = Graphics.FromImage(b);
		for (int i = 0; i < 20; i++)
		{
			for (int k = 0; k < 20; k++)
			{
				g.FillRectangle(Brushes.Red, i, k, 5, 5);
			}

			Assert.NotNull(b.Raster.Remote);
			Assert.Equal(255, b.GetPixel(i, 10).R);
		}

		using SolidBrush glass = new(Color.FromArgb(40, 0, 0, 255));
		for (int i = 0; i < 20; i++)
		{
			for (int k = 0; k < 4; k++)
			{
				g.FillRectangle(glass, 0, 0, Width, Height);
			}

			Assert.NotNull(b.Raster.Remote);
			_ = b.GetPixel(0, 0);
		}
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

	private static readonly Dictionary<string, Action<Graphics>> Calculated = new()
	{
		["ellipses"] = g =>
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(180, 30, 90, 200));
			using Pen pen = new(Color.DarkRed, 5);
			g.FillEllipse(brush, 20.3F, 30.8F, 250, 200);
			g.FillEllipse(Brushes.Orange, 280, 20, 90, 90);
			g.DrawEllipse(pen, 40, 40, 320, 220);
			g.TranslateTransform(200, 150);
			g.RotateTransform(30);
			g.FillEllipse(brush, -120, -30, 240, 60);
			g.DrawEllipse(Pens.Black, -130, -40, 260, 80);
			g.ScaleTransform(3, 1);
			g.FillEllipse(brush, 10, 40, 20, 50);
		},
		["dots"] = g =>
		{
			g.Clear(Color.Black);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			for (int i = 0; i < 400; i++)
			{
				float r = 0.3F + ((i % 20) * 0.2F);
				g.FillEllipse(Brushes.White, 10 + ((i % 20) * 19.3F), 8 + ((i / 20) * 14.7F), r, r);
			}
		},
		["rounded rectangles"] = g =>
		{
			g.Clear(Color.Beige);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(180, 30, 90, 200));
			using Pen pen = new(Color.DarkRed, 4);
			g.FillRoundedRectangle(brush, new RectangleF(20.5F, 20, 200, 150), new SizeF(40, 40));
			g.DrawRoundedRectangle(pen, new RectangleF(240, 20, 120, 100), new SizeF(30, 50));
			g.DrawRectangle(pen, 40, 200, 100, 60);
			g.RotateTransform(-10);
			g.FillRectangle(brush, 100, 200, 200, 70);
			g.DrawRectangle(Pens.Black, 100, 200, 200, 70);
			pen.LineJoin = LineJoin.Round;
			g.DrawRectangle(pen, 120, 220, 160, 30);
		},
		["lines"] = g =>
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			LineCap[] caps = [LineCap.Flat, LineCap.Round, LineCap.Square];
			for (int i = 0; i < 24; i++)
			{
				using Pen pen = new(Color.FromArgb(200, i * 10, 40, 90), 0.5F + (i * 0.7F)) { StartCap = caps[i % 3], EndCap = caps[i % 3] };
				g.DrawLine(pen, 20 + (i * 15), 20, 390 - (i * 9), 280);
			}
		},
		["glows"] = g =>
		{
			g.Clear(Color.Black);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Pen pen = new(Color.Cyan, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			float[] radii = [1, 3, 5, 9, 17, 34];
			for (int i = 0; i < radii.Length; i++)
			{
				g.BlurRadius = radii[i];
				g.FillEllipse(Brushes.Orange, 10 + (i * 65), 10, 50, 50);
				g.FillRectangle(Brushes.LightGreen, 10 + (i * 65), 80, 50, 40);
				g.DrawLine(pen, 10 + (i * 65), 140, 60 + (i * 65), 170);
				g.FillRoundedRectangle(Brushes.Violet, new RectangleF(10 + (i * 65), 190, 50, 40), new SizeF(20, 20));
				g.DrawEllipse(pen, 10 + (i * 65), 245, 50, 40);
			}
		},
		["glowing boxes"] = g =>
		{
			g.Clear(Color.Black);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(200, Color.Violet));
			g.BlurRadius = 5;
			g.FillRoundedRectangle(brush, new RectangleF(20, 20, 150, 110), new SizeF(40, 30));
			g.FillRectangle(brush, 210, 20, 150, 110);
			g.BlurRadius = 12;
			g.FillRoundedRectangle(brush, new RectangleF(40, 170, 300, 100), new SizeF(30, 30));
		},
		["glowing paths"] = g =>
		{
			g.Clear(Color.Black);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Pen pen = new(Color.Cyan, 6);
			using Font font = new("DejaVu Sans", 30);
			float[] radii = [1, 3, 5, 9, 17, 34];
			for (int i = 0; i < radii.Length; i++)
			{
				g.BlurRadius = radii[i];
				g.DrawLines(pen, new PointF[] { new(-20, 20 + (i * 45)), new(80, 60 + (i * 45)), new(150, 20 + (i * 45)), new(210, 40 + (i * 45)) });
				g.DrawString("glow", font, Brushes.Orange, 250, 5 + (i * 45));
			}
		},
		["added glows"] = g =>
		{
			g.Clear(Color.FromArgb(10, 20, 60));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.AdditiveBlending = true;
			g.ScaleTransform(2, 2);
			using SolidBrush brush = new(Color.FromArgb(120, 255, 90, 30));
			using Pen pen = new(Color.FromArgb(160, 30, 200, 255), 3);
			using Font font = new("DejaVu Sans", 20);
			for (int i = 0; i < 8; i++)
			{
				g.BlurRadius = i % 3 * 4;
				g.FillEllipse(brush, 10 + (i * 17), 20 + (i * 6), 40, 40);
				g.DrawBezier(pen, 0, 10 * i, 60, 150, 120, -20, 200, 140 - (10 * i));
				g.DrawString("add", font, brush, 10 + (i * 15), 100);
			}
		},
		["sparks"] = g =>
		{
			// Programs take turns; added shapes are drawn by program, the others stay in order.
			g.Clear(Color.FromArgb(10, 20, 60));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new(Color.FromArgb(120, 255, 90, 30));
			using LinearGradientBrush linear = new(new Point(0, 0), new Point(400, 300), Color.FromArgb(90, Color.Teal), Color.FromArgb(40, Color.Yellow));
			using GraphicsPath circle = new();
			circle.AddEllipse(-40, -40, 80, 80);
			using PathGradientBrush radial = new(circle) { CenterColor = Color.FromArgb(150, Color.White), SurroundColors = new[] { Color.FromArgb(0, 0, 60, 255) } };
			for (int pass = 0; pass < 3; pass++)
			{
				g.AdditiveBlending = pass != 1;
				for (int i = 0; i < 9; i++)
				{
					g.BlurRadius = i % 3 * 3;
					g.ResetTransform();
					g.FillEllipse(brush, 10 + (i * 33), 20 + (i * 20) + (pass * 40), 50, 50);
					g.FillRoundedRectangle(linear, new RectangleF(300 - (i * 33), 10 + (i * 22), 90, 60), new SizeF(20, 20));
					g.BlurRadius = 0;
					g.FillRectangle(linear, 20 * i, 200 - (i * 10), 13, 17);
					g.TranslateTransform(50 + (i * 35), 60 + (pass * 70));
					g.FillEllipse(radial, -40, -40, 80, 80);
					g.FillRectangle(radial, -38, -38, 76, 76);
				}
			}
		},
		["clipped glows"] = g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Region region = new(new Rectangle(20, 20, 200, 100));
			region.Union(new Rectangle(150, 80, 230, 200));
			region.Exclude(new Rectangle(100, 60, 90, 90));
			g.Clip = region;
			g.BlurRadius = 12;
			g.FillEllipse(Brushes.Navy, 30, 30, 340, 240);
			g.FillPie(Brushes.Red, 60, -60, 200, 200, 20, 100);
			g.BlurRadius = 0;
			g.FillEllipse(Brushes.Gold, 130, 70, 100, 100);
		},
		["radial gradients"] = g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using GraphicsPath path = new();
			path.AddEllipse(-100, -100, 200, 200);
			using PathGradientBrush radial = new(path) { CenterColor = Color.Yellow, SurroundColors = new[] { Color.FromArgb(0, 255, 0, 0) } };
			g.TranslateTransform(120, 120);
			g.FillEllipse(radial, -100, -100, 200, 200);
			g.TranslateTransform(140, 40);
			g.RotateTransform(20);
			g.ScaleTransform(1, 0.5F);
			radial.InterpolationColors = new ColorBlend(3) { Colors = new[] { Color.FromArgb(0, 0, 0, 255), Color.Lime, Color.White }, Positions = new[] { 0, 0.4F, 1 } };
			g.FillRectangle(radial, -120, -120, 240, 240);
		},
		["sweep gradients"] = g =>
		{
			// The colour of a direction: the centre has no part in it.
			PointF[] points = new PointF[128];
			Color[] colors = new Color[128];
			for (int i = 0; i < points.Length; i++)
			{
				double angle = 2 * Math.PI * i / 128;
				points[i] = new PointF((float)(150 * Math.Cos(angle)), (float)(150 * Math.Sin(angle)));
				int step = Math.Min(i, 127 - i);
				colors[i] = Color.FromArgb(255 - step, 255 - (4 * step), 4 * step, 128);
			}

			using GraphicsPath path = new();
			path.AddPolygon(points);
			using PathGradientBrush sweep = new(path)
			{
				CenterPoint = default,
				SurroundColors = colors,
				Blend = new Blend(2) { Factors = new[] { 0F, 0F }, Positions = new[] { 0F, 1F } },
			};
			g.TranslateTransform(190, 150);
			g.RotateTransform(33);
			g.ScaleTransform(1, 0.8F);
			g.FillRectangle(sweep, -100, -100, 200, 200);
			sweep.CenterPoint = new PointF(40, 30);
			g.FillEllipse(sweep, -140, -140, 280, 280);
		},
		["polygons"] = static g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			PointF[] points = new PointF[] { new(70, 0), new(35, 60), new(-35, 60), new(-70, 0), new(-35, -60), new(35, -60) };
			g.TranslateTransform(90, 80);
			using (PathGradientBrush brush = new(points) { CenterColor = Color.White, SurroundColors = new[] { Color.Red, Color.Lime, Color.Blue, Color.FromArgb(90, 255, 255, 0), Color.Fuchsia, Color.Aqua } })
			{
				g.FillPolygon(brush, points);
				brush.Blend = new Blend(3) { Factors = new[] { 0F, 0.8F, 1F }, Positions = new[] { 0F, 0.3F, 1F } };
				brush.FocusScales = new PointF(0.3F, 0.3F);
				brush.CenterPoint = new PointF(20, 10);
				g.TranslateTransform(150, 20);
				g.RotateTransform(25);
				g.ScaleTransform(0.9F, 1.1F);
				g.FillPolygon(brush, points);
				brush.FocusScales = new PointF(1, 1);
				g.TranslateTransform(-130, 110);
				g.FillRectangle(brush, -50, -50, 100, 100);
			}

			// One colour at the corners, and a centre point on a side.
			using PathGradientBrush one = new(points) { CenterColor = Color.Navy, SurroundColors = new[] { Color.Gold }, CenterPoint = new PointF(0, 60) };
			g.TranslateTransform(170, 20);
			g.FillPolygon(one, points);
			one.CenterPoint = new PointF(-10, 5);
			g.ScaleTransform(-0.5F, 0.5F);
			g.FillPolygon(one, points);
		},
	};

	public static TheoryData<string> CalculatedNames()
	{
		TheoryData<string> data = new();
		foreach (string name in Calculated.Keys)
		{
			data.Add(name);
		}

		return data;
	}

	/// <summary>The edges are those of a formula, not of samples: they differ, but few and not by much.</summary>
	[Theory]
	[MemberData(nameof(CalculatedNames))]
	public void CalculatedShapesAreClose(string name)
	{
		foreach (PixelFormat format in new[] { PixelFormat.Format32bppPArgb, PixelFormat.Format32bppArgb, PixelFormat.Format32bppRgb })
		{
			AssertClose(format, (_, g) => Calculated[name](g), null);
		}
	}

	// Edges may differ: the CPU counts samples, the GPU calculates the area. "hairlines" consists of little else.
	private static void AssertClose(PixelFormat format, Action<Bitmap, Graphics> draw, Func<Bitmap>? start)
	{
		(uint[] a, uint[] b) = DrawBoth(format, draw, start);
		long sum = 0;
		int over = 0, worst = 0, where = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int difference = Difference(a[i], b[i]);
			sum += difference;
			over += difference > 24 ? 1 : 0;
			(worst, where) = difference > worst ? (difference, i) : (worst, where);
		}

		string report = $"{format}: mean {sum / (double)a.Length:0.000}, {over} pixels over 24, the most {worst} at ({where % Width}, {where / Width}): CPU {a[where]:x8}, GPU {b[where]:x8}";
		Assert.True(sum < 4 * a.Length && over < a.Length / 20 && worst < 90, report);
	}

	private static void ComparePictures(PixelFormat format, Action<Graphics> draw, int tolerance, Func<Bitmap>? start = null)
		=> ComparePictures(format, (_, g) => draw(g), tolerance, start);

	private static void ComparePictures(PixelFormat format, Action<Bitmap, Graphics> draw, int tolerance, Func<Bitmap>? start = null)
	{
		(uint[] a, uint[] b) = DrawBoth(format, draw, start);
		int worst = 0, where = 0, over = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int difference = Difference(a[i], b[i]);
			over += difference > tolerance ? 1 : 0;
			(worst, where) = difference > worst ? (difference, i) : (worst, where);
		}

		if (worst > tolerance)
		{
			Assert.Fail($"{over} pixels differ, the most ({where % Width}, {where / Width}): CPU {a[where]:x8}, GPU {b[where]:x8}");
		}
	}

	private static int Difference(uint a, uint b)
	{
		int difference = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			difference = Math.Max(difference, Math.Abs((int)((a >> shift) & 255) - (int)((b >> shift) & 255)));
		}

		return difference;
	}

	private static (uint[] Cpu, uint[] Gpu) DrawBoth(PixelFormat format, Action<Bitmap, Graphics> draw, Func<Bitmap>? start)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap cpu = Draw();
		Assert.Null(cpu.Raster.Remote);
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap gpu = Draw();
		Assert.NotNull(gpu.Raster.Remote);
		(uint[], uint[]) pixels = (Pixels(cpu), Pixels(gpu));
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);
		return pixels;

		Bitmap Draw()
		{
			Bitmap b = start?.Invoke() ?? new Bitmap(Width, Height, format);
			using Graphics g = Graphics.FromImage(b);
			draw(b, g);
			return b;
		}
	}
}
