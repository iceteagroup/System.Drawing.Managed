// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Fills with a resampled image on several threads: the rows of a large <c>DrawImage</c> are independent.
/// </summary>
/// <remarks>
/// The shape is rasterized once, on the calling thread, into a list of coverage runs. Blocks of rows of that list are
/// then resampled and blended in parallel, each worker with a compositor and a sampler of its own. A worker makes the
/// same calls with the same spans as a fill on one thread, so the pixels are identical.
/// </remarks>
internal sealed partial class Compositor
{
	/// <summary>
	/// The work (nanoseconds on one core, see <see cref="ImageSampler.PixelCost"/>) from which an image is drawn on
	/// several threads. Small draws gain little and would keep the pool busy in a server.
	/// </summary>
	internal const long ParallelImageCost = 1_000_000;

	/// <summary>The number of blocks per core: enough to even out rows of different lengths (a rotated image).</summary>
	private const int BlocksPerCore = 4;

	// The large image draws in progress in the process, on one thread or several.
	private static int imageDraws;

	/// <summary>
	/// Fills a polygon with a resampled image: like <see cref="FillPolygon(Polygon, Paint.IPaintSource, bool, float)"/>,
	/// on several threads when the draw is large and the process is otherwise idle (<see cref="ParallelRows"/>).
	/// </summary>
	/// <param name="polygon">The polygon in device coordinates.</param>
	/// <param name="sampler">The image.</param>
	/// <param name="antialias">Whether to antialias.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <param name="acceleration">Whether a <see cref="PixelAccelerator"/> may resample the image.</param>
	public void FillPolygon(Polygon polygon, ImageSampler sampler, bool antialias, float pixelCenter, AcceleratorMode acceleration = AcceleratorMode.Default)
	{
		this.SetSource(sampler);
		if (this.Canvas != null)
		{
			this.Rasterize(polygon, antialias, pixelCenter);
			return;
		}

		Rectangle bounds = Rectangle.Intersect(this.DrawBounds(), DeviceBounds(polygon));
		int pixelCost = sampler.PixelCost;
		if (bounds.Width <= 0 || bounds.Height <= 0
			|| (long)bounds.Width * bounds.Height * pixelCost < ParallelImageCost)
		{
			this.Rasterize(polygon, antialias, pixelCenter);
			return;
		}

		if (PixelAccelerator.Current is { } accelerator && !sampler.ReadsFrom(this.target))
		{
			if ((this.target.Remote is not null || this.target.IsPresented) && accelerator.TryKeep(this.target, sampler, bounds, acceleration) is { } canvas)
			{
				this.Canvas = canvas;
				try
				{
					this.Rasterize(polygon, antialias, pixelCenter);
				}
				finally
				{
					this.Canvas = null;
				}

				return;
			}

			if (!this.TryFillAccelerated(accelerator, polygon, sampler, bounds, acceleration, antialias, pixelCenter, out AcceleratorTiming timing))
			{
				this.SetSource(sampler);
				this.FillImage(polygon, sampler, bounds, pixelCost, antialias, pixelCenter);
			}

			timing.Stop();
			return;
		}

		this.FillImage(polygon, sampler, bounds, pixelCost, antialias, pixelCenter);
	}

	/// <summary>Resamples and blends a large image (the current source) on the CPU.</summary>
	private void FillImage(Polygon polygon, ImageSampler sampler, Rectangle bounds, int pixelCost, bool antialias, float pixelCenter)
	{
		int others = Interlocked.Increment(ref imageDraws) - 1;
		try
		{
			// Concurrent draws (requests of a server) already use the cores, and splitting them only adds overhead and
			// uneven latency: a draw uses several threads only while the others occupy less than a quarter of the cores,
			// and leaves those cores to them.
			int cores = Environment.ProcessorCount;
			if ((others > 0 && others * 4 >= cores)
				|| !ParallelRows.WouldRunParallel(bounds.Height, (long)bounds.Width * pixelCost)
				|| sampler.ReadsFrom(this.target))
			{
				this.Rasterize(polygon, antialias, pixelCenter);
			}
			else
			{
				this.FillParallel(polygon, sampler, pixelCost, cores - others, antialias, pixelCenter);
			}
		}
		finally
		{
			Interlocked.Decrement(ref imageDraws);
		}
	}

	/// <summary>
	/// The parallel form of <see cref="FillPolygon(Polygon, ImageSampler, bool, float, AcceleratorMode)"/> (after
	/// <see cref="SetSource(Paint.IPaintSource)"/>): the same pixels. The sampler must not read the target's memory.
	/// </summary>
	internal void FillParallel(Polygon polygon, ImageSampler sampler, int pixelCost, int maxDegree, bool antialias, float pixelCenter)
	{
		using CoverageList coverage = new();
		var recorder = new CoverageRecorder(coverage);
		this.Rasterize(polygon, antialias, pixelCenter, ref recorder);
		if (coverage.Count == 0)
		{
			return;
		}

		int top = coverage.Top, rows = coverage.Bottom - top;
		int blockRows = Math.Max(1, Math.Max(rows / (Environment.ProcessorCount * BlocksPerCore), 4 * sampler.RowOverlap));
		int blocks = ((rows - 1) / blockRows) + 1;
		using ImageWorkers workers = new(this, sampler);
		ParallelRows.For(0, blocks, coverage.Pixels * pixelCost / blocks, maxDegree, workers.Rent, (block, compositor) =>
		{
			int y = top + (block * blockRows);
			coverage.Replay(compositor, coverage.Find(y), coverage.Find(y + blockRows));
		});
	}

	/// <summary>Returns the whole pixels a polygon can touch.</summary>
	private static Rectangle DeviceBounds(Polygon polygon)
	{
		float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
		foreach (PointF[] contour in polygon.Contours)
		{
			foreach (PointF p in contour)
			{
				left = Math.Min(left, p.X);
				top = Math.Min(top, p.Y);
				right = Math.Max(right, p.X);
				bottom = Math.Max(bottom, p.Y);
			}
		}

		const float Limit = 1 << 28;
		return Rectangle.FromLTRB(
			(int)MathCompat.Clamp(left, -Limit, Limit) - 1,
			(int)MathCompat.Clamp(top, -Limit, Limit) - 1,
			(int)MathCompat.Clamp(right, -Limit, Limit) + 2,
			(int)MathCompat.Clamp(bottom, -Limit, Limit) + 2);
	}

	/// <summary>Records the coverage of a rasterizer.</summary>
	private readonly struct CoverageRecorder : ICoverageSink
	{
		private readonly CoverageList list;

		public CoverageRecorder(CoverageList list)
		{
			this.list = list;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.list.Add(y, x, coverage);

		public void Run(int y, int x, int length, byte coverage) => this.list.Add(y, x, length, coverage);
	}

	/// <summary>The compositors and samplers of the workers of one draw, given back when it ends.</summary>
	private sealed class ImageWorkers : IDisposable
	{
		private readonly Compositor owner;
		private readonly ImageSampler sampler;
		private readonly List<(Compositor Compositor, ImageSampler Sampler)> workers = new();

		public ImageWorkers(Compositor owner, ImageSampler sampler)
		{
			this.owner = owner;
			this.sampler = sampler;
		}

		/// <summary>Returns a compositor with the settings of the draw and a sampler of its own.</summary>
		public Compositor Rent()
		{
			ImageSampler fork = this.sampler.Fork();
			Compositor worker = Compositor.Rent(this.owner.target, this.owner.originY);
			lock (this.workers)
			{
				this.workers.Add((worker, fork));
			}

			worker.CompositingMode = this.owner.CompositingMode;
			worker.CompositingQuality = this.owner.CompositingQuality;
			worker.Clip = this.owner.Clip;
			worker.SetSource(fork);
			return worker;
		}

		public void Dispose()
		{
			foreach ((Compositor worker, ImageSampler fork) in this.workers)
			{
				worker.Return();
				fork.Dispose();
			}

			this.workers.Clear();
		}
	}

	/// <summary>The coverage runs of a shape, in the order of the rasterizer (increasing rows).</summary>
	private sealed class CoverageList : IDisposable
	{
		private readonly List<(int Y, int X, int Length, int Offset, byte Coverage)> runs = new();
		private byte[] bytes = Array.Empty<byte>();
		private int used;

		public int Count => this.runs.Count;

		public int Top => this.runs[0].Y;

		public int Bottom => this.runs[this.runs.Count - 1].Y + 1;

		/// <summary>Gets the number of covered pixels.</summary>
		public long Pixels { get; private set; }

		public void Add(int y, int x, int length, byte coverage)
		{
			this.runs.Add((y, x, length, -1, coverage));
			this.Pixels += length;
		}

		public void Add(int y, int x, ReadOnlySpan<byte> coverage)
		{
			if (this.bytes.Length - this.used < coverage.Length)
			{
				byte[] larger = ArrayBuffers<byte>.Rent(Math.Max(checked(this.used + coverage.Length), Math.Max(4096, (int)Math.Min(this.bytes.Length * 2L, int.MaxValue / 2))));
				this.bytes.AsSpan(0, this.used).CopyTo(larger);
				this.Dispose();
				this.bytes = larger;
			}

			coverage.CopyTo(this.bytes.AsSpan(this.used));
			this.runs.Add((y, x, coverage.Length, this.used, 0));
			this.used += coverage.Length;
			this.Pixels += coverage.Length;
		}

		/// <summary>Returns the index of the first run at or below row <paramref name="y"/>.</summary>
		public int Find(int y)
		{
			int lo = 0, hi = this.runs.Count;
			while (lo < hi)
			{
				int mid = (lo + hi) >> 1;
				if (this.runs[mid].Y < y)
				{
					lo = mid + 1;
				}
				else
				{
					hi = mid;
				}
			}

			return lo;
		}

		/// <summary>Blends the source of <paramref name="compositor"/> through runs of the list.</summary>
		public void Replay(Compositor compositor, int start, int end)
		{
			for (int i = start; i < end; i++)
			{
				(int y, int x, int length, int offset, byte coverage) = this.runs[i];
				if (offset < 0)
				{
					compositor.ClipRun(y, x, length, coverage);
				}
				else
				{
					compositor.ClipSpan(y, x, this.bytes.AsSpan(offset, length));
				}
			}
		}

		public void Dispose()
		{
			if (this.bytes.Length != 0)
			{
				ArrayBuffers<byte>.Return(this.bytes);
				this.bytes = Array.Empty<byte>();
			}
		}
	}
}
