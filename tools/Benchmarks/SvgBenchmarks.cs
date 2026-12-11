// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Load and render of a small inline SVG document through the public SVG API.</summary>
[MemoryDiagnoser]
public class SvgBenchmarks
{
	private const string Document = """
		<svg xmlns="http://www.w3.org/2000/svg" width="400" height="300" viewBox="0 0 400 300">
		  <defs>
		    <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
		      <stop offset="0" stop-color="#1e3c8c"/>
		      <stop offset="1" stop-color="#f0b43c"/>
		    </linearGradient>
		    <radialGradient id="sun" cx="0.5" cy="0.5" r="0.5">
		      <stop offset="0" stop-color="#ffffff"/>
		      <stop offset="1" stop-color="#ffcc33" stop-opacity="0"/>
		    </radialGradient>
		  </defs>
		  <rect width="400" height="300" fill="url(#sky)"/>
		  <circle cx="300" cy="80" r="60" fill="url(#sun)"/>
		  <path d="M0 260 Q 60 180 120 240 T 240 230 T 400 250 V300 H0 Z" fill="#224422" stroke="#112211" stroke-width="3"/>
		  <g stroke="#ffffff" stroke-width="2" fill="none" stroke-linejoin="round">
		    <polyline points="20,40 60,20 100,50 140,25 180,55"/>
		    <ellipse cx="90" cy="130" rx="50" ry="22" stroke-dasharray="6 4"/>
		  </g>
		  <text x="20" y="285" font-family="sans-serif" font-size="18" fill="#ffffff">Hello, SVG</text>
		</svg>
		""";

	private SvgDocument document = null!;
	private SvgImage image = null!;
	private Bitmap target = null!;
	private Graphics graphics = null!;

	[GlobalSetup]
	public void Setup()
	{
		this.document = SvgDocument.Parse(Document);
		this.image = new SvgImage(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Document)));
		this.target = new Bitmap(800, 600, PixelFormat.Format32bppPArgb);
		this.graphics = Graphics.FromImage(this.target);
		this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		this.graphics.Dispose();
		this.target.Dispose();
		this.image.Dispose();
	}

	[Benchmark]
	public SvgDocument Parse() => SvgDocument.Parse(Document);

	[Benchmark]
	public int ToBitmap400x300()
	{
		using Bitmap bitmap = this.document.ToBitmap(400, 300);
		return bitmap.Width;
	}

	[Benchmark]
	public int ToBitmap1600x1200()
	{
		using Bitmap bitmap = this.document.ToBitmap(1600, 1200);
		return bitmap.Width;
	}

	[Benchmark]
	public SvgRenderResult RenderIntoGraphics() => this.document.Render(this.graphics, new RectangleF(0, 0, 800, 600));

	[Benchmark]
	public void DrawSvgImage() => this.graphics.DrawImage(this.image, new Rectangle(0, 0, 800, 600));
}
