// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Drawing into a <see cref="PictureCanvas"/>: the shapes are rasterized and clipped as for memory, and their coverage
/// goes to the canvas.
/// </summary>
internal sealed partial class Compositor
{
	private byte[] canvasScratch = Array.Empty<byte>();

	/// <summary>
	/// Gets or sets the canvas that draws instead of the memory of <see cref="Target"/>, or <see langword="null"/>.
	/// </summary>
	public IShapeCanvas? Canvas { get; set; }

	private void BeginCanvas(IShapeCanvas canvas)
	{
		bool blend = !this.additive;
		canvas.Begin(this.paint, this.solid, blend && this.opaque, blend && this.copy, blend && this.gamma, this.additive);
	}

	private void FillCanvas(IShapeCanvas canvas, Polylines figures, FillRule fillRule, Rectangle bounds, bool antialias, float pixelCenter)
	{
		if (!antialias && figures.FigureCount == 1 && this.TryFillCanvasBox(canvas, figures.GetFigure(0), pixelCenter))
		{
			return;
		}

		this.BeginCanvas(canvas);
		var sink = new CanvasSink(this, canvas);
		if (antialias && this.BoxFilter)
		{
			this.Supersampler().RasterizeApart(figures, fillRule, bounds, pixelCenter, ref sink);
		}
		else
		{
			this.rasterizer.Rasterize(figures, fillRule, bounds, antialias, pixelCenter, ref sink);
		}

		canvas.End();
	}

	/// <summary>The bands of <see cref="FillBands"/>.</summary>
	/// <returns><see langword="false"/> when they are not drawn: <see cref="FillFigures"/> can.</returns>
	private bool TryFillCanvasBands(IShapeCanvas canvas, Polylines bands, float pixelCenter)
	{
		SupersampleRasterizer sweep = this.Supersampler();
		if (!this.BoxFilter || sweep.EventSegments)
		{
			return false;
		}

		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return true;
		}

		this.BeginCanvas(canvas);
		var sink = new CanvasSink(this, canvas);
		bool drawn = (this.bandRasterizer ??= new BandRasterizer()).Rasterize(bands, bounds, pixelCenter, sweep, ref sink);
		canvas.End();
		return drawn;
	}

	/// <summary>
	/// Fills a large rectangle that is rotated or skewed without rows: the GPU finds its pixels, which are those of the
	/// rasterizer but for the few whose centres are as good as on a side.
	/// </summary>
	/// <returns><see langword="false"/> when nothing was drawn: the figure is another one, or has to be cut to the clip.</returns>
	private bool TryFillCanvasBox(IShapeCanvas canvas, ReadOnlySpan<PointF> figure, float pixelCenter)
	{
		const float MinimumArea = 1 << 16, MaximumCoordinate = 1 << 20;
		if (canvas is not PictureCanvas picture || (figure.Length != 4 && (figure.Length != 5 || figure[4] != figure[0])) || this.Clip?.Mask is not null)
		{
			return false;
		}

		PointF a = figure[0], b = figure[1], c = figure[2], d = figure[3];
		float left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
		float top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)), bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
		float area = Math.Abs(((b.X - a.X) * (d.Y - a.Y)) - ((b.Y - a.Y) * (d.X - a.X)));

		// The opposite sides have to be the same, to a part of a pixel: then no order of the corners crosses them.
		const float Same = 1F / 64;
		if (!(area >= MinimumArea) || !(left > -MaximumCoordinate) || !(top > -MaximumCoordinate) || !(right < MaximumCoordinate) || !(bottom < MaximumCoordinate)
			|| Math.Abs(a.X + c.X - b.X - d.X) > Same || Math.Abs(a.Y + c.Y - b.Y - d.Y) > Same)
		{
			return false;
		}

		Rectangle bounds = Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top), (int)Math.Ceiling(right) + 1, (int)Math.Ceiling(bottom) + 1);
		Rectangle visible = Rectangle.Intersect(bounds, canvas.Bounds);
		if (visible.Width <= 0 || visible.Height <= 0 || (this.Clip is not null && (!this.ClipIsBounds || !this.Clip.Bounds.Contains(visible))))
		{
			return false;
		}

		if ((a.X == b.X && c.X == d.X && a.Y == d.Y && b.Y == c.Y) || (a.Y == b.Y && c.Y == d.Y && a.X == d.X && b.X == c.X))
		{
			// An upright one is a rectangle of whole pixels, those whose centres are inside. It may hide all pixels before.
			visible.Intersect(Rectangle.FromLTRB(First(left), First(top), First(right), First(bottom)));
			this.FillCanvas(canvas, visible.X, visible.Y, visible.Width, visible.Height);
			return true;
		}

		float shift = 0.5F - pixelCenter;
		SizeF move = new(shift, shift);
		this.BeginCanvas(canvas);
		picture.Box(a + move, b + move, d + move, visible);
		canvas.End();
		return true;

		int First(float side) => (int)Math.Ceiling(side - (double)pixelCenter);
	}

	private void FillCanvas(IShapeCanvas canvas, int x, int y, int width, int height)
	{
		this.BeginCanvas(canvas);
		this.CanvasFill(canvas, x, y, width, height, 255);
		canvas.End();
	}

	private void FillCanvas(IShapeCanvas canvas, Polygon polygon, bool antialias, float pixelCenter)
	{
		if (!antialias && polygon.Contours.Count == 1 && this.TryFillCanvasBox(canvas, polygon.Contours[0], pixelCenter))
		{
			return;
		}

		this.BeginCanvas(canvas);
		var sink = new CanvasSink(this, canvas);
		this.Rasterize(polygon, antialias, pixelCenter, ref sink);
		canvas.End();
	}

	/// <summary>The rectangle of <see cref="FillBoxRectangle"/>: the products of its sample columns and rows.</summary>
	private void FillCanvasBox(IShapeCanvas canvas, int left, int right, int countLeft, int countRight, int fullFirst, int fullLast, long firstRow, long lastRow, double top, double bottom, float pixelCenter)
	{
		this.BeginCanvas(canvas);
		for (long row = firstRow; row <= lastRow; row++)
		{
			int height = 1;
			int rows = SupersampleRasterizer.SubRows;
			if (row == fullFirst && fullLast >= fullFirst)
			{
				height = fullLast - fullFirst + 1;
			}
			else
			{
				rows = SubRowsInside(row, top, bottom, pixelCenter);
			}

			if (rows > 0)
			{
				int y = (int)row, inner = left + 1, end = right;
				if (left == right || countLeft != SupersampleRasterizer.SubColumns)
				{
					this.CanvasFill(canvas, left, y, 1, height, BoxCoverage(rows * countLeft));
				}
				else
				{
					inner = left;
				}

				if (right > left)
				{
					if (countRight != SupersampleRasterizer.SubColumns)
					{
						this.CanvasFill(canvas, right, y, 1, height, BoxCoverage(rows * countRight));
					}
					else
					{
						end = right + 1;
					}

					this.CanvasFill(canvas, inner, y, end - inner, height, BoxCoverage(rows * SupersampleRasterizer.SubColumns));
				}
			}

			row += height - 1;
		}

		canvas.End();
	}

	/// <summary>Adds a rectangle inside the target through the clip.</summary>
	private void CanvasFill(IShapeCanvas canvas, int x, int y, int width, int height, byte coverage)
	{
		if (width <= 0 || height <= 0 || coverage == 0)
		{
			return;
		}

		if (this.Clip is not { } clip)
		{
			canvas.Fill(x, y, width, height, coverage);
			return;
		}

		if (clip.Mask != null)
		{
			for (int row = y; row < y + height; row++)
			{
				this.CanvasRun(canvas, row, x, width, coverage);
			}

			return;
		}

		ScanRegion region = clip.Region;
		int bottom = y + height;
		for (int band = 0; band < region.BandCount; band++)
		{
			int top = Math.Max(y, region.BandTop(band)), end = Math.Min(bottom, region.BandBottom(band));
			if (top >= end)
			{
				continue;
			}

			ReadOnlySpan<int> intervals = region.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				int a = Math.Max(x, intervals[i]), b = Math.Min(x + width, intervals[i + 1]);
				if (a < b)
				{
					canvas.Fill(a, top, b - a, end - top, coverage);
				}
			}
		}
	}

	/// <summary>Adds a run through the clip, as <see cref="ClipRun"/> blends it.</summary>
	private void CanvasRun(IShapeCanvas canvas, int y, int x, int length, byte coverage)
	{
		Rectangle bounds = canvas.Bounds;
		int x0 = Math.Max(x, bounds.X), x1 = (int)Math.Min((long)x + length, bounds.Right);
		if (coverage == 0 || y < bounds.Y || y >= bounds.Bottom || x0 >= x1)
		{
			return;
		}

		if (this.Clip is not { } clip)
		{
			canvas.Fill(x0, y, x1 - x0, 1, coverage);
			return;
		}

		int band = clip.Region.FindBand(y, ref this.bandHint);
		if (band < 0)
		{
			return;
		}

		ReadOnlySpan<int> intervals = clip.Region.Intervals(band);
		for (int i = 0; i < intervals.Length && intervals[i] < x1; i += 2)
		{
			int a = Math.Max(x0, intervals[i]), b = Math.Min(x1, intervals[i + 1]);
			if (a >= b)
			{
				continue;
			}

			if (clip.Mask == null)
			{
				canvas.Fill(a, y, b - a, 1, coverage);
				continue;
			}

			Span<byte> c = this.Coverage(b - a);
			ReadOnlySpan<byte> m = clip.Mask.Row(y, a, b - a);
			for (int k = 0; k < c.Length; k++)
			{
				c[k] = (byte)PixelMath.Mul255(coverage, m[k]);
			}

			canvas.Mask(a, y, b - a, 1, c, b - a);
		}
	}

	/// <summary>Adds a span through the clip, as <see cref="ClipSpan"/> blends it.</summary>
	private void CanvasSpan(IShapeCanvas canvas, int y, int x, ReadOnlySpan<byte> coverage)
	{
		Rectangle bounds = canvas.Bounds;
		int x0 = Math.Max(x, bounds.X), x1 = (int)Math.Min((long)x + coverage.Length, bounds.Right);
		if (y < bounds.Y || y >= bounds.Bottom || x0 >= x1)
		{
			return;
		}

		coverage = coverage.Slice(x0 - x, x1 - x0);
		if (this.Clip is not { } clip)
		{
			canvas.Mask(x0, y, x1 - x0, 1, coverage, coverage.Length);
			return;
		}

		int band = clip.Region.FindBand(y, ref this.bandHint);
		if (band < 0)
		{
			return;
		}

		ReadOnlySpan<int> intervals = clip.Region.Intervals(band);
		for (int i = 0; i < intervals.Length && intervals[i] < x1; i += 2)
		{
			int a = Math.Max(x0, intervals[i]), b = Math.Min(x1, intervals[i + 1]);
			if (a >= b)
			{
				continue;
			}

			ReadOnlySpan<byte> part = coverage.Slice(a - x0, b - a);
			if (clip.Mask != null)
			{
				Span<byte> c = this.Coverage(b - a);
				ReadOnlySpan<byte> m = clip.Mask.Row(y, a, b - a);
				for (int k = 0; k < c.Length; k++)
				{
					c[k] = (byte)PixelMath.Mul255(part[k], m[k]);
				}

				part = c;
			}

			canvas.Mask(a, y, b - a, 1, part, b - a);
		}
	}

	/// <summary>Adds a coverage mask through the clip, as <see cref="BlendMask"/> blends it.</summary>
	private void CanvasMask(IShapeCanvas canvas, int x, int y, ReadOnlySpan<byte> coverage, int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			return;
		}

		this.BeginCanvas(canvas);
		if (this.ClipIsBounds)
		{
			Rectangle area = Rectangle.Intersect(this.DrawBounds(), new Rectangle(x, y, width, height));
			if (area.Width > 0 && area.Height > 0)
			{
				canvas.Mask(area.X, area.Y, area.Width, area.Height, coverage.Slice(((area.Y - y) * width) + area.X - x), width);
			}
		}
		else
		{
			for (int row = 0; row < height; row++)
			{
				this.CanvasSpan(canvas, y + row, x, coverage.Slice(row * width, width));
			}
		}

		canvas.End();
	}

	/// <summary>Adds a glyph blended by channel through the clip, as <see cref="BlendTextMask"/> blends it.</summary>
	private void CanvasText(PictureCanvas canvas, int x, int y, ReadOnlySpan<byte> coverage, int channels, ReadOnlySpan<byte> gray, int width, int height, bool bgr, TextGammaTable? gamma, byte[]? contrast)
	{
		if (width <= 0 || height <= 0)
		{
			return;
		}

		if (this.Clip?.Mask is { } soft)
		{
			// The contrast applies before the soft clip: both are applied here.
			byte[] scratch = this.canvasScratch.Length < width * height * 4 ? this.canvasScratch = new byte[width * height * 4] : this.canvasScratch;
			Span<byte> cut = scratch.AsSpan(0, width * height * channels), cutGray = scratch.AsSpan(width * height * 3, width * height);
			cut.Clear();
			cutGray.Clear();
			Rectangle inside = Rectangle.Intersect(this.DrawBounds(), new Rectangle(x, y, width, height));
			for (int py = inside.Top; py < inside.Bottom; py++)
			{
				ReadOnlySpan<byte> m = soft.Row(py, inside.X, inside.Width);
				for (int px = 0; px < m.Length; px++)
				{
					int o = ((py - y) * width) + inside.X - x + px;
					for (int c = 0; c < channels; c++)
					{
						int v = coverage[(o * channels) + c];
						cut[(o * channels) + c] = (byte)Mul(contrast is null ? v : contrast[v], m[px]);
					}

					cutGray[o] = (byte)Mul(contrast is null ? gray[o] : contrast[gray[o]], m[px]);
				}
			}

			coverage = cut;
			gray = channels == 1 ? cut : cutGray;
			contrast = null;
		}

		this.BeginCanvas(canvas);
		if (this.ClipIsBounds)
		{
			this.CanvasText(canvas, Rectangle.Intersect(this.DrawBounds(), new Rectangle(x, y, width, height)), x, y, coverage, channels, gray, width, bgr, gamma, contrast);
		}
		else
		{
			ScanRegion region = this.Clip!.Region;
			for (int band = 0; band < region.BandCount; band++)
			{
				int top = Math.Max(Math.Max(y, 0), region.BandTop(band)), bottom = Math.Min(Math.Min(y + height, this.target.Height), region.BandBottom(band));
				if (top >= bottom)
				{
					continue;
				}

				ReadOnlySpan<int> intervals = region.Intervals(band);
				for (int i = 0; i < intervals.Length; i += 2)
				{
					int a = Math.Max(Math.Max(x, 0), intervals[i]), b = Math.Min(Math.Min(x + width, this.target.Width), intervals[i + 1]);
					if (a < b)
					{
						this.CanvasText(canvas, Rectangle.FromLTRB(a, top, b, bottom), x, y, coverage, channels, gray, width, bgr, gamma, contrast);
					}
				}
			}
		}

		canvas.End();
	}

	private void CanvasText(PictureCanvas canvas, Rectangle area, int x, int y, ReadOnlySpan<byte> coverage, int channels, ReadOnlySpan<byte> gray, int width, bool bgr, TextGammaTable? gamma, byte[]? contrast)
	{
		if (area.Width <= 0 || area.Height <= 0)
		{
			return;
		}

		int first = ((area.Y - y) * width) + area.X - x;
		canvas.Text(new TextMask
		{
			Area = area,
			Coverage = coverage.Slice(first * channels),
			Gray = gray.Slice(first),
			Stride = width,
			Channels = channels,
			Bgr = bgr,
			Gamma = gamma,
			Contrast = contrast,
			Color = this.solidStraight,
		});
	}

	private readonly struct CanvasSink : ICoverageSink
	{
		private readonly Compositor compositor;
		private readonly IShapeCanvas canvas;

		public CanvasSink(Compositor compositor, IShapeCanvas canvas)
		{
			this.compositor = compositor;
			this.canvas = canvas;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.compositor.CanvasSpan(this.canvas, y, x, coverage);

		public void Run(int y, int x, int length, byte coverage) => this.compositor.CanvasRun(this.canvas, y, x, length, coverage);
	}
}
