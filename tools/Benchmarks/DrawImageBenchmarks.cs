// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>DrawImage with scaling, by interpolation mode.</summary>
[MemoryDiagnoser]
public class DrawImageBenchmarks
{
	private Bitmap source = null!;
	private Bitmap target = null!;
	private Graphics graphics = null!;

	[Params(InterpolationMode.NearestNeighbor, InterpolationMode.Bilinear, InterpolationMode.HighQualityBilinear, InterpolationMode.HighQualityBicubic)]
	public InterpolationMode Interpolation { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		this.source = Scene.CreateImage(1920, 1080);
		this.target = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb);
		this.graphics = Graphics.FromImage(this.target);
		this.graphics.InterpolationMode = this.Interpolation;
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		this.graphics.Dispose();
		this.target.Dispose();
		this.source.Dispose();
	}

	[Benchmark]
	public void Downscale1080pTo320x180() => this.graphics.DrawImage(this.source, new Rectangle(0, 0, 320, 180));

	[Benchmark]
	public void Downscale1080pToHalf() => this.graphics.DrawImage(this.source, new Rectangle(0, 0, 960, 540));

	[Benchmark]
	public void Upscale320x180To1080p()
	{
		// A small crop of the source scaled up to the whole target.
		this.graphics.DrawImage(this.source, new Rectangle(0, 0, 1920, 1080), 0, 0, 320, 180, GraphicsUnit.Pixel);
	}

	[Benchmark]
	public void Unscaled1080p() => this.graphics.DrawImageUnscaled(this.source, 0, 0);

	[Benchmark]
	public void Rotated()
	{
		GraphicsState state = this.graphics.Save();
		this.graphics.TranslateTransform(960, 540);
		this.graphics.RotateTransform(17);
		this.graphics.DrawImage(this.source, new Rectangle(-480, -270, 960, 540));
		this.graphics.Restore(state);
	}
}
