// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Graphics strokes (the public-API form of the stroker and rasterizer Stopwatch benchmarks) and regions.</summary>
[MemoryDiagnoser]
public class GraphicsStrokeBenchmarks
{
	private Bitmap bitmap = null!;
	private Graphics graphics = null!;
	private Pen thin = null!;
	private Pen round = null!;
	private Pen dashed = null!;
	private PointF[] randomLine = null!;
	private PointF[] curve = null!;
	private PointF[] beziers = null!;
	private Region regionA = null!;
	private Region regionB = null!;

	[GlobalSetup]
	public void Setup()
	{
		this.bitmap = new Bitmap(800, 600, PixelFormat.Format32bppPArgb);
		this.graphics = Graphics.FromImage(this.bitmap);
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		this.thin = new Pen(Color.Black, 2f);
		this.round = new Pen(Color.Black, 3f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
		this.dashed = new Pen(Color.Black, 2f) { DashStyle = DashStyle.Dash };
		this.randomLine = Scene.RandomPoints(10_001, 16, 800, 600);
		this.curve = Scene.Curve(10_001, 800, 600);

		var random = new Random(2);
		this.beziers = new PointF[1 + (3 * 2000)];
		for (int i = 0; i < this.beziers.Length; i++)
		{
			this.beziers[i] = new PointF((float)(random.NextDouble() * 800), (float)(random.NextDouble() * 600));
		}

		var rectsA = new Rectangle[300];
		var rectsB = new Rectangle[300];
		for (int i = 0; i < rectsA.Length; i++)
		{
			rectsA[i] = new Rectangle(random.Next(0, 1000), random.Next(0, 1000), random.Next(1, 100), random.Next(1, 100));
			rectsB[i] = new Rectangle(rectsA[i].X + 7, rectsA[i].Y + 13, rectsA[i].Width, rectsA[i].Height);
		}

		this.regionA = BuildRegion(rectsA);
		this.regionB = BuildRegion(rectsB);
	}

	private static Region BuildRegion(Rectangle[] rects)
	{
		var region = new Region(rects[0]);
		for (int i = 1; i < rects.Length; i++)
		{
			region.Union(rects[i]);
		}

		return region;
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		this.graphics.Dispose();
		this.bitmap.Dispose();
		this.thin.Dispose();
		this.round.Dispose();
		this.dashed.Dispose();
		this.regionA.Dispose();
		this.regionB.Dispose();
	}

	[Benchmark]
	public void Polyline10000RandomLongSegments() => this.graphics.DrawLines(this.thin, this.randomLine);

	[Benchmark]
	public void Polyline10000ShortSegments() => this.graphics.DrawLines(this.thin, this.curve);

	[Benchmark]
	public void Polyline10000RoundJoins() => this.graphics.DrawLines(this.round, this.randomLine);

	[Benchmark]
	public void DashedPolyline10000() => this.graphics.DrawLines(this.dashed, this.curve);

	[Benchmark]
	public void Ellipse() => this.graphics.DrawEllipse(this.round, 50, 50, 700, 500);

	[Benchmark]
	public void Beziers2000() => this.graphics.DrawBeziers(this.thin, this.beziers);

	[Benchmark]
	public void FillAndStrokePath()
	{
		using var path = new GraphicsPath();
		path.AddBeziers(this.beziers.AsSpan(0, 1 + (3 * 200)).ToArray());
		using var brush = new SolidBrush(Color.FromArgb(100, Color.CornflowerBlue));
		this.graphics.FillPath(brush, path);
		this.graphics.DrawPath(this.thin, path);
	}

	[Benchmark]
	public Region RegionXorOf300Rectangles()
	{
		Region copy = this.regionA.Clone();
		copy.Xor(this.regionB);
		return copy;
	}

	[Benchmark]
	public Region RegionUnionOf300Rectangles()
	{
		Region copy = this.regionA.Clone();
		copy.Union(this.regionB);
		return copy;
	}
}
