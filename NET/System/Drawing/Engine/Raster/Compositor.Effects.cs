// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Blurred shapes and shapes that are added to the pixels. Both take the coverage as a <see cref="PictureCanvas"/> does,
/// so drawing without them stays as it is.
/// </summary>
internal sealed partial class Compositor
{
	private bool additive;
	private bool hasEffects;
	private AdditiveCanvas? additiveCanvas;
	private SoftCanvas? softCanvas;

	/// <summary>Gets a value indicating whether the last call of <see cref="SetEffects"/> set any.</summary>
	public bool HasEffects => this.hasEffects;

	/// <summary>Gets a value indicating whether <see cref="TryFillShape"/> can draw.</summary>
	public bool HasShapes => (this.Canvas is SoftCanvas soft ? soft.Lower : this.Canvas) is PictureCanvas;

	/// <summary>Sets how the next shapes are drawn, after <see cref="Canvas"/> and <see cref="Clip"/> are set.</summary>
	/// <param name="additive">Whether their colours are added to the pixels.</param>
	/// <param name="deviation">The standard deviation of their blur in pixels, or 0.</param>
	/// <param name="hold">Whether the shapes of one colour, up to <see cref="ReleaseEffects"/>, are blurred together.</param>
	public void SetEffects(bool additive, float deviation, bool hold)
	{
		if (deviation == 0 || additive != this.additive)
		{
			this.softCanvas?.Flush();
		}

		IShapeCanvas? lower = this.Canvas as PictureCanvas;
		this.additive = additive;
		this.hasEffects = additive || deviation > 0;
		if (additive && lower is null)
		{
			lower = this.additiveCanvas ??= new AdditiveCanvas(this);
		}

		this.Canvas = lower;
		if (deviation > 0)
		{
			SoftCanvas soft = this.softCanvas ??= new SoftCanvas(this);
			soft.Open(lower, this.Clip, deviation, hold);
			this.Canvas = soft;
			this.Clip = null;
		}
	}

	/// <summary>Blurs the shapes up to <see cref="ReleaseEffects"/> together, when there is a blur.</summary>
	public void HoldEffects()
	{
		if (this.softCanvas is { } soft)
		{
			soft.Hold = true;
		}
	}

	/// <summary>Draws the shapes that <see cref="SetEffects"/> or <see cref="HoldEffects"/> held.</summary>
	public void ReleaseEffects()
	{
		if (this.softCanvas is { } soft)
		{
			soft.Flush();
			soft.Hold = false;
		}
	}

	/// <summary>Draws a shape that the GPU calculates the coverage of.</summary>
	/// <returns><see langword="false"/> when nothing was drawn: the shape has to be rasterized.</returns>
	public bool TryFillShape(in CanvasShape shape)
	{
		this.Prepare();
		var soft = this.Canvas as SoftCanvas;
		RasterClip? clip = soft is null ? this.Clip : soft.Clip;
		if ((soft is null ? this.Canvas : soft.Lower) is not PictureCanvas canvas || clip?.Mask != null
			|| (!this.additive && (this.gamma || (this.copy && !this.opaque))))
		{
			return false;
		}

		RasterClip? before = this.Clip;
		this.Clip = clip;
		try
		{
			Rectangle limit = clip is null ? canvas.Bounds : Rectangle.Intersect(canvas.Bounds, clip.Bounds);
			Rectangle bounds = shape.GetBounds(limit);
			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return true;
			}

			// Large areas inside need no calculation: the hole of an outline has no coverage, the middle of a filled box all.
			// A filled middle is worth a rectangle of its own only from a size on: between the edges of many shapes, each one
			// makes the GPU change its program twice.
			const int MinimumInside = 16, MinimumFilled = 1 << 15;
			Rectangle inside = Rectangle.Empty;
			if (shape.Line > 0)
			{
				float more = (3 * shape.Deviation) + 1 + shape.Line;
				inside = shape.GetInside((shape.HoleRadii * 0.3F) + new System.Numerics.Vector2(more), bounds);
			}
			else
			{
				inside = shape.GetInside((shape.Radii * 0.3F) + new System.Numerics.Vector2((3 * shape.Deviation) + 1), bounds);
			}

			if (inside.Width < MinimumInside || inside.Height < MinimumInside
				|| (shape.Line <= 0 && shape.Deviation <= 0 && (long)inside.Width * inside.Height < MinimumFilled))
			{
				inside = Rectangle.Empty;
			}

			this.BeginCanvas(canvas);
			canvas.BeginShape(shape);
			if (inside.IsEmpty)
			{
				this.CanvasFill(canvas, bounds.X, bounds.Y, bounds.Width, bounds.Height, 255);
			}
			else
			{
				this.CanvasFill(canvas, bounds.X, bounds.Y, bounds.Width, inside.Y - bounds.Y, 255);
				this.CanvasFill(canvas, bounds.X, inside.Y, inside.X - bounds.X, inside.Height, 255);
				this.CanvasFill(canvas, inside.Right, inside.Y, bounds.Right - inside.Right, inside.Height, 255);
				this.CanvasFill(canvas, bounds.X, inside.Bottom, bounds.Width, bounds.Bottom - inside.Bottom, 255);
				if (shape.Line <= 0)
				{
					canvas.EndShape();
					this.CanvasFill(canvas, inside.X, inside.Y, inside.Width, inside.Height, 255);
				}
			}

			canvas.EndShape();
			canvas.End();
			return true;
		}
		finally
		{
			this.Clip = before;
		}
	}

	/// <summary>Strokes lines whose coverage the GPU calculates.</summary>
	/// <param name="lines">The points, in device coordinates.</param>
	/// <param name="style">The pen.</param>
	/// <returns><see langword="false"/> when nothing was drawn: the stroke has to be rasterized.</returns>
	public bool TryStroke(Polylines lines, in CanvasStroke style)
	{
		this.Prepare();

		// Where a line crosses itself, its edge is blended twice: only an opaque colour stays the same.
		if (this.Canvas is not PictureCanvas canvas || this.Clip?.Mask != null || this.additive || this.gamma || this.copy || this.paint is not null || !this.opaque)
		{
			return false;
		}

		Rectangle limit = this.Clip is null ? canvas.Bounds : Rectangle.Intersect(canvas.Bounds, this.Clip.Bounds);
		if (limit.Width > 0 && limit.Height > 0)
		{
			this.BeginCanvas(canvas);
			canvas.Stroke(lines, style, limit);
			canvas.End();
		}

		return true;
	}

	/// <summary>Fills a path, or takes its coverage from <see cref="KnownShapes"/>.</summary>
	/// <param name="geometry">The path, in world coordinates.</param>
	/// <param name="toDevice">The transformation.</param>
	/// <param name="tolerance">How far a curve may be from its lines.</param>
	/// <param name="figures">Scratch memory.</param>
	/// <param name="antialias">Whether the edges are smooth.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <returns><see langword="false"/> when nothing was drawn: use <see cref="FillFigures"/>.</returns>
	public bool TryFillKnown(PathGeometry geometry, in Matrix3x2 toDevice, float tolerance, Polylines figures, bool antialias, float pixelCenter)
	{
		if (this.Canvas is SoftCanvas soft)
		{
			this.FillKnownSoft(soft, geometry, toDevice, tolerance, figures, antialias, pixelCenter);
			return true;
		}

		if (this.Canvas is not PictureCanvas canvas || this.paint is not null || this.additive || this.Clip?.Mask != null)
		{
			return false;
		}

		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return true;
		}

		var view = new KnownShapes.View(toDevice, geometry.FillRule, antialias, this.BoxFilter, pixelCenter, bounds, canvas.Bounds);
		if (KnownShapes.Find(geometry, view, out ulong key, out bool again) is { } known)
		{
			this.BeginCanvas(canvas);
			bool added = canvas.TryAddCoverage(known);
			canvas.End();
			if (added)
			{
				return true;
			}
		}

		if (again)
		{
			canvas.KeepCoverage();
		}

		PathFlattener.ToPolylines(geometry, toDevice, tolerance, figures);
		this.FillCanvas(canvas, figures, geometry.FillRule, bounds, antialias, pixelCenter);
		if (again && canvas.TakeCoverage(out long size) is { } coverage)
		{
			KnownShapes.Keep(key, geometry, view, coverage, size);
		}

		return true;
	}

	/// <summary>Strokes a path with the coverage of the last time.</summary>
	/// <param name="geometry">The path, in world coordinates.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="toDevice">The transformation.</param>
	/// <param name="antialias">Whether the edges are smooth.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <param name="keep">What <see cref="EndStroke"/> takes after the path is stroked, or <see langword="null"/>.</param>
	/// <returns><see langword="false"/> when nothing was drawn.</returns>
	public bool TryStrokeKnown(PathGeometry geometry, PenDescription pen, in Matrix3x2 toDevice, bool antialias, float pixelCenter, out (ulong Key, KnownShapes.View View)? keep)
	{
		keep = null;
		if (this.Canvas is not PictureCanvas canvas || this.paint is not null || this.additive || this.Clip?.Mask != null || KnownShapes.Pen.Of(pen) is not { } style)
		{
			return false;
		}

		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return true;
		}

		var view = new KnownShapes.View(toDevice, geometry.FillRule, antialias, this.BoxFilter, pixelCenter, bounds, canvas.Bounds, style);
		if (KnownShapes.Find(geometry, view, out ulong key, out bool again) is { } known)
		{
			this.BeginCanvas(canvas);
			bool added = canvas.TryAddCoverage(known);
			canvas.End();
			if (added)
			{
				return true;
			}
		}

		if (again)
		{
			canvas.KeepCoverage();
			keep = (key, view);
		}

		return false;
	}

	/// <summary>Keeps the coverage of a stroke after <see cref="TryStrokeKnown"/>.</summary>
	/// <param name="geometry">The path.</param>
	/// <param name="stroke">What <see cref="TryStrokeKnown"/> returned.</param>
	/// <param name="whole">Whether the stroke was one shape: only the first one is kept.</param>
	public void EndStroke(PathGeometry geometry, in (ulong Key, KnownShapes.View View) stroke, bool whole)
	{
		if (this.Canvas is PictureCanvas canvas && canvas.TakeCoverage(out long size) is { } coverage && whole)
		{
			KnownShapes.Keep(stroke.Key, geometry, stroke.View, coverage, size);
		}
	}

	// The same for a shape that is blurred: what is kept is its coverage before the blur, so that the colour, the blur
	// and the shapes it is held together with can change.
	private void FillKnownSoft(SoftCanvas soft, PathGeometry geometry, in Matrix3x2 toDevice, float tolerance, Polylines figures, bool antialias, float pixelCenter)
	{
		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		// No other shape has an empty rectangle for all pixels.
		var view = new KnownShapes.View(toDevice, geometry.FillRule, antialias, this.BoxFilter, pixelCenter, bounds, Rectangle.Empty);
		if (KnownShapes.Find(geometry, view, out ulong key, out bool again) is SoftCoverage known)
		{
			this.BeginCanvas(soft);
			soft.Mask(known.Area.X, known.Area.Y, known.Area.Width, known.Area.Height, known.Pixels, known.Area.Width);
			soft.End();
			return;
		}

		soft.Keep = again;
		PathFlattener.ToPolylines(geometry, toDevice, tolerance, figures);
		this.FillCanvas(soft, figures, geometry.FillRule, bounds, antialias, pixelCenter);
		if (soft.TakeKept() is { } coverage)
		{
			KnownShapes.Keep(key, geometry, view, coverage, coverage.Pixels.Length);
		}
	}

	private void DropEffects()
	{
		this.additive = false;
		this.hasEffects = false;
		this.softCanvas?.Drop();
	}

	/// <summary>Adds colours to the pixels in memory: every premultiplied channel is the sum, at most 255.</summary>
	private sealed class AdditiveCanvas(Compositor compositor) : IShapeCanvas
	{
		public Rectangle Bounds => compositor.Window;

		public void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma, bool additive)
		{
		}

		public void Fill(int x, int y, int width, int height, byte coverage)
		{
			for (int row = y; row < y + height; row++)
			{
				Span<uint> colors = this.Colors(x, row, width);
				if (coverage != 255)
				{
					PixelMath.ScaleInPlace(colors, coverage);
				}

				this.Add(x, row, colors);
			}
		}

		public void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride)
		{
			for (int row = 0; row < height; row++)
			{
				ReadOnlySpan<byte> line = coverage.Slice(row * stride, width);

				// Blurred shapes have wide empty borders.
				int first = 0, end = width;
				while (first < end && line[first] == 0)
				{
					first++;
				}

				while (end > first && line[end - 1] == 0)
				{
					end--;
				}

				if (first < end)
				{
					Span<uint> colors = this.Colors(x + first, y + row, end - first);
					PixelMath.ScaleByCoverage(colors, line.Slice(first, end - first));
					this.Add(x + first, y + row, colors);
				}
			}
		}

		public void End()
		{
		}

		private Span<uint> Colors(int x, int y, int length)
		{
			if (compositor.paint is not null)
			{
				return compositor.Fetch(x, y, length);
			}

			if (compositor.sourceScratch.Length < length)
			{
				compositor.sourceScratch = new uint[Math.Max(length, compositor.sourceScratch.Length * 2)];
			}

			Span<uint> colors = compositor.sourceScratch.AsSpan(0, length);
			colors.Fill(compositor.solid);
			return colors;
		}

		private void Add(int x, int y, Span<uint> colors)
		{
			Span<byte> row = compositor.TargetRow(y);
			PixelLayout layout = compositor.target.Layout;
			if (layout == PixelLayout.Format32bppPArgb)
			{
				PixelMath.AddSaturated(MemoryMarshal.Cast<byte, uint>(row).Slice(x, colors.Length), colors);
				return;
			}

			Span<uint> pixels = compositor.Load(row, layout, x, colors.Length);
			PixelMath.AddSaturated(pixels, colors);
			compositor.Store(row, layout, x, pixels);
		}
	}

	/// <summary>The coverage of a shape before it is blurred.</summary>
	private sealed class SoftCoverage(Rectangle area, byte[] pixels)
	{
		public Rectangle Area { get; } = area;

		public byte[] Pixels { get; } = pixels;
	}

	/// <summary>
	/// Collects the coverage of a shape, also outside the clip, blurs it and draws it: with the canvas of the GPU package,
	/// or as a coverage of its own.
	/// </summary>
	private sealed class SoftCanvas(Compositor compositor) : IShapeCanvas
	{
		// The last blurred shapes, to draw the same shape in another place or colour without blurring it again: a window
		// has many shadows of the same size. Only small ones, so that they take little memory.
		private const int KeptShapes = 16;
		private const int MaximumKeptPixels = 32768;
		private readonly KeptShape?[] kept = new KeptShape?[KeptShapes];
		private int nextKept;
		private float deviation;
		private int reach;
		private byte[]? mask;
		private Rectangle touched;
		private IPaintSource? paint;
		private uint solid;
		private uint solidStraight;
		private bool opaque;
		private SoftCoverage? coverage;

		public Rectangle Bounds { get; private set; }

		/// <summary>Gets or sets a value indicating whether the next shape leaves its coverage for <see cref="TakeKept"/>.</summary>
		public bool Keep { get; set; }

		/// <summary>Gets the canvas that draws the result, or <see langword="null"/> for the memory.</summary>
		public IShapeCanvas? Lower { get; private set; }

		public RasterClip? Clip { get; private set; }

		/// <summary>Gets or sets a value indicating whether shapes wait for more of the same colour.</summary>
		public bool Hold { get; set; }

		public void Open(IShapeCanvas? lower, RasterClip? clip, float deviation, bool hold)
		{
			if (deviation != this.deviation)
			{
				this.Flush();
				this.deviation = deviation;
				this.reach = BlurPlan.Create(deviation).Reach;
			}

			Rectangle visible = clip is null ? compositor.Window : Rectangle.Intersect(compositor.Window, clip.Bounds);
			Rectangle bounds = visible.Width > 0 && visible.Height > 0 ? Rectangle.Inflate(visible, this.reach, this.reach) : Rectangle.Empty;
			if (bounds != this.Bounds || !ReferenceEquals(clip, this.Clip))
			{
				this.Flush();
				if (this.mask != null && bounds.Width * (long)bounds.Height > this.mask.Length)
				{
					this.FreeMask();
				}

				this.Bounds = bounds;
			}

			this.Clip = clip;
			this.Lower = lower;
			this.Hold = hold;
		}

		public void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma, bool additive)
		{
			if (!this.touched.IsEmpty && (!ReferenceEquals(paint, this.paint) || solid != this.solid))
			{
				this.Flush();
			}

			this.paint = paint;
			this.solid = solid;
			this.solidStraight = compositor.solidStraight;
			this.opaque = compositor.opaque;

			// With another shape below it, its own coverage is not there any more.
			this.Keep &= this.touched.IsEmpty;
		}

		public void Fill(int x, int y, int width, int height, byte coverage)
		{
			bool alone = coverage == 255 || !this.touched.IntersectsWith(new Rectangle(x, y, width, height));
			this.Touch(x, y, width, height);
			for (int row = 0; row < height; row++)
			{
				Span<byte> to = this.Row(x, y + row, width);
				if (alone)
				{
					to.Fill(coverage);
					continue;
				}

				for (int i = 0; i < to.Length; i++)
				{
					to[i] = Union(to[i], coverage);
				}
			}
		}

		public void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride)
		{
			bool alone = !this.touched.IntersectsWith(new Rectangle(x, y, width, height));
			this.Touch(x, y, width, height);
			for (int row = 0; row < height; row++)
			{
				Span<byte> to = this.Row(x, y + row, width);
				ReadOnlySpan<byte> from = coverage.Slice(row * stride, width);
				if (alone)
				{
					from.CopyTo(to);
					continue;
				}

				for (int i = 0; i < to.Length; i++)
				{
					to[i] = Union(to[i], from[i]);
				}
			}
		}

		public void End()
		{
			if (this.Keep && !this.touched.IsEmpty)
			{
				Rectangle area = this.touched;
				byte[] pixels = new byte[area.Width * area.Height];
				for (int row = 0; row < area.Height; row++)
				{
					this.Row(area.X, area.Y + row, area.Width).CopyTo(pixels.AsSpan(row * area.Width));
				}

				this.coverage = new SoftCoverage(area, pixels);
			}

			if (!this.Hold)
			{
				this.Flush();
			}
		}

		/// <summary>Returns the coverage of the shape after <see cref="Keep"/> was set, if there is any.</summary>
		public SoftCoverage? TakeKept()
		{
			SoftCoverage? taken = this.coverage;
			this.coverage = null;
			this.Keep = false;
			return taken;
		}

		/// <summary>Draws the coverage collected so far.</summary>
		public void Flush()
		{
			Rectangle from = this.touched;
			if (from.IsEmpty)
			{
				return;
			}

			this.touched = Rectangle.Empty;
			(IShapeCanvas? canvas, RasterClip? clip, IPaintSource? nextPaint) = (compositor.Canvas, compositor.Clip, compositor.paint);
			(uint nextSolid, uint nextStraight, bool nextOpaque) = (compositor.solid, compositor.solidStraight, compositor.opaque);
			try
			{
				(compositor.Canvas, compositor.Clip, compositor.paint) = (this.Lower, this.Clip, this.paint);
				(compositor.solid, compositor.solidStraight, compositor.opaque) = (this.solid, this.solidStraight, this.opaque);
				compositor.Prepare();
				Rectangle area = Rectangle.Intersect(Rectangle.Inflate(from, this.reach, this.reach), this.Bounds);
				Rectangle visible = Rectangle.Intersect(area, compositor.DrawBounds());
				if (visible.Width > 0 && visible.Height > 0 && !this.TryDrawOnGpu(from, visible))
				{
					this.Draw(from, area);
				}
			}
			finally
			{
				(compositor.Canvas, compositor.Clip, compositor.paint) = (canvas, clip, nextPaint);
				(compositor.solid, compositor.solidStraight, compositor.opaque) = (nextSolid, nextStraight, nextOpaque);
				this.paint = null;
				for (int y = from.Top; y < from.Bottom; y++)
				{
					this.Row(from.X, y, from.Width).Clear();
				}
			}
		}

		/// <summary>Forgets everything.</summary>
		public void Drop()
		{
			this.touched = Rectangle.Empty;
			this.paint = null;
			this.Lower = null;
			this.Clip = null;
			this.Hold = false;
			this.Bounds = Rectangle.Empty;
			for (int i = 0; i < KeptShapes; i++)
			{
				this.Forget(i);
			}

			this.FreeMask();
		}

		// 1 - (1 - a) × (1 - b)
		private static byte Union(uint a, uint b) => (byte)(a + b - PixelMath.Mul255(a, b));

		private bool TryDrawOnGpu(Rectangle from, Rectangle visible)
		{
			if (this.Lower is not PictureCanvas canvas || this.Clip?.Mask != null
				|| (!compositor.additive && (compositor.gamma || (compositor.copy && !compositor.opaque))))
			{
				return false;
			}

			compositor.BeginCanvas(canvas);
			bool drawn = canvas.BeginBlur(from, this.mask.AsSpan(this.Offset(from.X, from.Y)), this.Bounds.Width, this.deviation);
			if (drawn)
			{
				compositor.CanvasFill(canvas, visible.X, visible.Y, visible.Width, visible.Height, 255);
				canvas.EndShape();
			}

			canvas.End();
			return drawn;
		}

		private void Draw(Rectangle from, Rectangle area)
		{
			// The blur of a shape next to the bounds is cut off there: it is not that of the same shape elsewhere.
			bool keep = area.Width * (long)area.Height <= MaximumKeptPixels && area == Rectangle.Inflate(from, this.reach, this.reach);
			if (keep && this.FindKept(from) is { } same)
			{
				this.Draw(area, same.Result);
				return;
			}

			byte[]? soft = ArrayBuffers<byte>.Rent(checked(area.Width * area.Height));
			try
			{
				Rectangle bounds = this.Bounds;
				GaussianBlur.BlurCoverage(this.mask.AsSpan(0, bounds.Width * bounds.Height), bounds.Width, new Rectangle(area.X - bounds.X, area.Y - bounds.Y, area.Width, area.Height), this.deviation, soft);
				this.Draw(area, soft);
				if (keep)
				{
					byte[] shape = ArrayBuffers<byte>.Rent(from.Width * from.Height);
					for (int y = 0; y < from.Height; y++)
					{
						this.Row(from.X, from.Y + y, from.Width).CopyTo(shape.AsSpan(y * from.Width));
					}

					this.Forget(this.nextKept);
					this.kept[this.nextKept] = new KeptShape(this.deviation, from.Size, shape, soft);
					this.nextKept = (this.nextKept + 1) % KeptShapes;
					soft = null;
				}
			}
			finally
			{
				if (soft is not null)
				{
					ArrayBuffers<byte>.Return(soft);
				}
			}
		}

		private void Forget(int index)
		{
			if (this.kept[index] is { } shape)
			{
				this.kept[index] = null;
				ArrayBuffers<byte>.Return(shape.Coverage);
				ArrayBuffers<byte>.Return(shape.Result);
			}
		}

		private void Draw(Rectangle area, byte[] soft)
		{
			if (this.Lower is { } canvas)
			{
				compositor.CanvasMask(canvas, area.X, area.Y, soft, area.Width, area.Height);
				return;
			}

			for (int y = 0; y < area.Height; y++)
			{
				compositor.ClipSpan(area.Y + y, area.X, soft.AsSpan(y * area.Width, area.Width));
			}
		}

		/// <summary>Finds the blur of the coverage in an area, if it is one of the last ones.</summary>
		private KeptShape? FindKept(Rectangle from)
		{
			foreach (KeptShape? shape in this.kept)
			{
				if (shape is null || shape.Size != from.Size || shape.Deviation != this.deviation)
				{
					continue;
				}

				int y = 0;
				while (y < from.Height && this.Row(from.X, from.Y + y, from.Width).SequenceEqual(shape.Coverage.AsSpan(y * from.Width, from.Width)))
				{
					y++;
				}

				if (y == from.Height)
				{
					return shape;
				}
			}

			return null;
		}

		private void Touch(int x, int y, int width, int height)
		{
			var area = new Rectangle(x, y, width, height);
			this.touched = this.touched.IsEmpty ? area : Rectangle.Union(this.touched, area);
			if (this.mask is null)
			{
				int size = checked(this.Bounds.Width * this.Bounds.Height);
				this.mask = ArrayBuffers<byte>.Rent(size);
				this.mask.AsSpan().Clear();
			}
		}

		private int Offset(int x, int y) => ((y - this.Bounds.Y) * this.Bounds.Width) + x - this.Bounds.X;

		private Span<byte> Row(int x, int y, int width) => this.mask.AsSpan(this.Offset(x, y), width);

		private void FreeMask()
		{
			if (this.mask is { } last)
			{
				this.mask = null;
				ArrayBuffers<byte>.Return(last);
			}
		}

		/// <summary>A coverage and its blur.</summary>
		private sealed class KeptShape(float deviation, Size size, byte[] coverage, byte[] result)
		{
			public float Deviation => deviation;

			public Size Size => size;

			public byte[] Coverage => coverage;

			public byte[] Result => result;
		}
	}
}
