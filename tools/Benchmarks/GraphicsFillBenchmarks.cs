// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Graphics fills on an 800x600 bitmap (the public-API form of the Raster and Paint Stopwatch benchmarks).</summary>
[MemoryDiagnoser]
public class GraphicsFillBenchmarks
{
	private Bitmap bitmap = null!;
	private Graphics graphics = null!;
	private SolidBrush opaque = null!;
	private SolidBrush translucent = null!;
	private LinearGradientBrush gradient = null!;
	private PointF[][] polygons = null!;
	private Brush[] polygonBrushes = null!;
	private Rectangle[] dots = null!;

	[Params(PixelFormat.Format32bppPArgb, PixelFormat.Format32bppArgb, PixelFormat.Format24bppRgb)]
	public PixelFormat Format { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		this.bitmap = new Bitmap(800, 600, this.Format);
		this.graphics = Graphics.FromImage(this.bitmap);
		this.opaque = new SolidBrush(Color.FromArgb(255, 0x33, 0x66, 0x99));
		this.translucent = new SolidBrush(Color.FromArgb(128, 0x33, 0x66, 0x99));
		this.gradient = new LinearGradientBrush(new Rectangle(0, 0, 800, 600), Color.Red, Color.Blue, 30f);

		var random = new Random(15);
		this.polygons = new PointF[1500][];
		this.polygonBrushes = new Brush[1500];
		for (int i = 0; i < this.polygons.Length; i++)
		{
			int n = random.Next(3, 8);
			float r = (float)(3 + (random.NextDouble() * 11)), cx = random.Next(15, 785), cy = random.Next(15, 585);
			double phase = random.NextDouble() * Math.PI;
			var points = new PointF[n];
			for (int k = 0; k < n; k++)
			{
				double a = phase + (2 * Math.PI * k / n);
				points[k] = new PointF((float)(cx + (r * Math.Cos(a))), (float)(cy + (r * Math.Sin(a))));
			}

			this.polygons[i] = points;
			this.polygonBrushes[i] = new SolidBrush(Color.FromArgb(128, random.Next(256), random.Next(256), random.Next(256)));
		}

		var dotRandom = new Random(1);
		this.dots = new Rectangle[2000];
		for (int i = 0; i < this.dots.Length; i++)
		{
			this.dots[i] = new Rectangle(dotRandom.Next(5, 785), dotRandom.Next(5, 585), 11, 11);
		}
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		this.graphics.Dispose();
		this.bitmap.Dispose();
		this.opaque.Dispose();
		this.translucent.Dispose();
		this.gradient.Dispose();
		foreach (Brush brush in this.polygonBrushes)
		{
			brush.Dispose();
		}
	}

	[Benchmark]
	public void SolidRectangle800x600Aliased()
	{
		this.graphics.SmoothingMode = SmoothingMode.None;
		this.graphics.FillRectangle(this.opaque, 0, 0, 800, 600);
	}

	[Benchmark]
	public void SolidRectangle800x600AntiAliased()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		this.graphics.FillRectangle(this.opaque, 0.5f, 0.5f, 799, 599);
	}

	[Benchmark]
	public void TranslucentRectangle800x600()
	{
		this.graphics.SmoothingMode = SmoothingMode.None;
		this.graphics.FillRectangle(this.translucent, 0, 0, 800, 600);
	}

	[Benchmark]
	public void TranslucentRectangle800x600GammaCorrected()
	{
		this.graphics.SmoothingMode = SmoothingMode.None;
		this.graphics.CompositingQuality = CompositingQuality.GammaCorrected;
		try
		{
			this.graphics.FillRectangle(this.translucent, 0, 0, 800, 600);
		}
		finally
		{
			this.graphics.CompositingQuality = CompositingQuality.Default;
		}
	}

	[Benchmark]
	public void AntiAliasedCircleRadius250()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		this.graphics.FillEllipse(this.opaque, 50, 50, 500, 500);
	}

	[Benchmark]
	public void AntiAliasedCircleRadius250Translucent()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		this.graphics.FillEllipse(this.translucent, 50, 50, 500, 500);
	}

	[Benchmark]
	public void ManySmallDots2000()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		foreach (Rectangle dot in this.dots)
		{
			this.graphics.FillEllipse(this.opaque, dot);
		}
	}

	[Benchmark]
	public void SmallTranslucentPolygons1500()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		for (int i = 0; i < this.polygons.Length; i++)
		{
			this.graphics.FillPolygon(this.polygonBrushes[i], this.polygons[i]);
		}
	}

	[Benchmark]
	public void LinearGradientRectangle800x600()
	{
		this.graphics.SmoothingMode = SmoothingMode.None;
		this.graphics.FillRectangle(this.gradient, 0, 0, 800, 600);
	}

	[Benchmark]
	public void LinearGradientCircleAntiAliased()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		this.graphics.FillEllipse(this.gradient, 50, 50, 500, 500);
	}

	[Benchmark]
	public void RectangleClipCircles10()
	{
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		GraphicsState state = this.graphics.Save();
		this.graphics.SetClip(new Rectangle(10, 10, 780, 580));
		for (int i = 0; i < 10; i++)
		{
			this.graphics.FillEllipse(this.translucent, 150, 50, 500, 500);
		}

		this.graphics.Restore(state);
	}
}
