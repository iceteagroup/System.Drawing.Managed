// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.CompilerServices;
using EngineCompositingMode = System.Drawing.Engine.Raster.CompositingMode;
using EngineCompositingQuality = System.Drawing.Engine.Raster.CompositingQuality;
using EnginePixelOffsetMode = System.Drawing.Engine.Raster.PixelOffsetMode;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The drawing core: every fill and stroke is flattened in device space, rasterized by the engine
/// <see cref="Rasterizer"/> and blended by one <see cref="Compositor"/> per <see cref="Graphics"/> straight into the
/// pixel buffer of the image, through the clip converted to device scans. Solid colours, the flattening and stroking
/// buffers and the clip scans are reused, so a solid fill or stroke allocates nothing in the steady state.
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>The flattening tolerance of curves, in device pixels (GDI+ flatness).</summary>
	private const float FlatteningTolerance = 0.1F;

	// GDI+ parity: text coverage is sampled at pixel centers (x + 0.5), whatever the PixelOffsetMode, which is what
	// the golden glyph positions show.
	private const float TextPixelCenter = 0.5F;

	private GeometryScratch? geometryScratch;
	private TexturePaint? texturePaint;
	private PenDescription? penDescriptionField;
	private CopyPaint? copyPaint;
	private Compositor? compositor;
	private RasterClip? rasterClip;
	private ScanRegion? rasterClipScans;

	// The flattening and stroking buffers: taken on first use (a graphics that only fills rectangles and draws text or
	// images needs none) from those a disposed graphics of this thread left behind.
	private GeometryScratch Scratch => this.geometryScratch ??= GeometryScratch.Rent();

	/// <summary>Gets the paint object the texture fills of this graphics reuse (see <see cref="TexturePaint.Set"/>).</summary>
	internal TexturePaint ScratchTexturePaint => this.texturePaint ??= new TexturePaint();

	private Polylines DeviceFigures => this.Scratch.DeviceFigures;

	private Polylines HairlineBands => this.Scratch.HairlineBands;

	private Polylines StrokeHairlines => this.Scratch.StrokeHairlines;

	private PathGeometry ScratchGeometry => this.Scratch.Geometry;

	private PenDescription PenDescription => this.penDescriptionField ??= new PenDescription();

	/// <summary>
	/// Gets the pixel centre offset of fills (0: pixel centres at integers, 0.5: at +0.5).
	/// </summary>
	/// <remarks>
	/// With <see cref="StrictPixelOffset"/> the <see cref="PixelOffsetMode"/> decides, as in GDI+. Otherwise fills,
	/// brushes, clips and images put the pixel centres at +0.5 (the conventions of earlier versions).
	/// </remarks>
	internal float FillPixelCenter => this.StrictPixelOffset ? RasterSettings.PixelCenter((EnginePixelOffsetMode)this.PixelOffsetMode) : 0.5F;

	/// <summary>
	/// Gets the pixel centre offset of strokes: like <see cref="FillPixelCenter"/> with
	/// <see cref="StrictPixelOffset"/>; otherwise 0 (pixel centres at integers, so a one pixel wide line at an integer
	/// coordinate covers exactly one row or column of pixels).
	/// </summary>
	internal float StrokePixelCenter => this.StrictPixelOffset ? RasterSettings.PixelCenter((EnginePixelOffsetMode)this.PixelOffsetMode) : 0F;

	/// <summary>
	/// Gets or sets the pixel-centre convention of DrawImage (saved and restored with the state). The default is
	/// <see cref="ImagePixelConvention.GdiPlus"/>, whatever <see cref="StrictPixelOffset"/>; the SVG renderer selects
	/// <see cref="ImagePixelConvention.Legacy"/> around its own drawing. The test-only AppContext switch
	/// <c>System.Drawing.Managed.Test.LegacyImagePixelConvention</c> makes Legacy the default of new graphics.
	/// </summary>
	internal ImagePixelConvention ImagePixelConvention { get; set; } = DefaultImagePixelConvention;

	/// <summary>Gets the initial <see cref="ImagePixelConvention"/> of new graphics.</summary>
	private static ImagePixelConvention DefaultImagePixelConvention { get; } =
		AppContext.TryGetSwitch("System.Drawing.Managed.Test.LegacyImagePixelConvention", out bool legacy) && legacy
			? ImagePixelConvention.Legacy
			: ImagePixelConvention.GdiPlus;

	/// <summary>
	/// Gets or sets a value indicating whether antialiased shapes use the GDI+ 8 × 4 box filter (coverage in steps of
	/// 1/32, as GDI+ draws) rather than the exact area coverage (smoother edges, as browsers draw). Internal setting,
	/// saved and restored with the state; GDI+ by default. The SVG renderer can select the exact area coverage around
	/// its own drawing; the test-only AppContext switch <c>System.Drawing.Managed.Test.ExactAreaAntialias</c> makes it
	/// the default of new graphics.
	/// </summary>
	internal bool UseBoxFilter { get; set; } = DefaultUseBoxFilter;

	/// <summary>Gets a value indicating whether new graphics use the box filter (initial <see cref="UseBoxFilter"/>).</summary>
	private static bool DefaultUseBoxFilter { get; } =
		!(AppContext.TryGetSwitch("System.Drawing.Managed.Test.ExactAreaAntialias", out bool exact) && exact);

	/// <summary>Gets a value indicating whether shapes are antialiased (<see cref="SmoothingMode"/>).</summary>
	internal bool Antialias => RasterSettings.IsAntialiased((int)this.SmoothingMode);

	/// <summary>
	/// Fills flattened closed figures (non-zero winding) given in world coordinates. This is the single fill entry
	/// point of the text code (DrawString): the rasterizer behind it can change without touching the text code.
	/// </summary>
	/// <param name="brush">The brush; its coordinates are mapped by <paramref name="worldToDevice"/> too.</param>
	/// <param name="figures">The closed figures, in world coordinates.</param>
	/// <param name="worldToDevice">The transformation from world to device coordinates.</param>
	/// <param name="antialias">Whether the edges are antialiased.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	internal void FillFigures(Brush brush, Polylines figures, in Matrix3x2 worldToDevice, bool antialias)
	{
		if (figures.FigureCount == 0)
		{
			return;
		}

		Polylines device = this.DeviceFigures;
		device.Clear();
		bool identity = worldToDevice.IsIdentity;
		for (int f = 0; f < figures.FigureCount; f++)
		{
			ReadOnlySpan<PointF> figure = figures.GetFigure(f);
			if (figure.Length < 3)
			{
				continue;
			}

			device.BeginFigure();
			Span<PointF> points = device.Append(figure.Length);
			for (int i = 0; i < figure.Length; i++)
			{
				points[i] = identity ? figure[i] : GeometryMath.Transform(worldToDevice, figure[i]);
			}

			device.EndFigure(true);
		}

		this.FillDevice(brush, device, FillRule.NonZero, antialias, TextPixelCenter, worldToDevice);
	}

	/// <summary>
	/// Returns the transformation from world to device coordinates: the world transformation followed by the page
	/// transformation (<see cref="PageUnit"/> and <see cref="PageScale"/>).
	/// </summary>
	/// <returns>The transformation.</returns>
	internal Matrix3x2 GetWorldToDevice()
	{
		Matrix3x2 world = this.WorldToPage;
		Vector2 page = this.GetPageScale();
		return page.X == 1F && page.Y == 1F ? world : world * Matrix3x2.CreateScale(page.X, page.Y);
	}

	/// <summary>
	/// Returns the scale from page units to device pixels (<see cref="PageUnit"/> and <see cref="PageScale"/>).
	/// </summary>
	/// <returns>The horizontal and vertical scale.</returns>
	internal Vector2 GetPageScale()
	{
		// GDI+ goldens (transforms/pagescale): with the Display unit the page scale is ignored.
		if (this.PageUnit == GraphicsUnit.Display)
		{
			// On a page graphics (System.Drawing.Printing) Display is a hundredth of an inch, as on a GDI+ printer.
			return this.GraphicsType == GraphicsType.Print ? new Vector2(this.DpiX / 100F, this.DpiY / 100F) : Vector2.One;
		}

		float scale = this.PageScale > 0 && MathCompat.IsFinite(this.PageScale) ? this.PageScale : 1F;
		float sx = scale, sy = scale;
		if (this.PageUnit is not (GraphicsUnit.Pixel or GraphicsUnit.World))
		{
			sx *= GraphicsUnitConverter.Convert(this.PageUnit, GraphicsUnit.Pixel, 1F, this.DpiX, this.GraphicsType);
			sy *= GraphicsUnitConverter.Convert(this.PageUnit, GraphicsUnit.Pixel, 1F, this.DpiY, this.GraphicsType);
		}

		return new Vector2(sx, sy);
	}

	/// <summary>Fills <paramref name="path"/> (world coordinates) with <paramref name="brush"/>.</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="path">The path.</param>
	internal void FillPathCore(Brush brush, GraphicsPath path)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(path);
		path.CopyTo(this.ScratchGeometry);
		this.FillGeometry(brush, this.ScratchGeometry);
	}

	/// <summary>Strokes <paramref name="path"/> (world coordinates) with <paramref name="pen"/>.</summary>
	/// <param name="pen">The pen.</param>
	/// <param name="path">The path.</param>
	internal void DrawPathCore(Pen pen, GraphicsPath path)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(path);
		path.CopyTo(this.ScratchGeometry);
		this.StrokeGeometry(pen, this.ScratchGeometry);
	}

	/// <summary>
	/// Returns this graphics' scratch path, emptied, for the shape methods (DrawLine, FillRectangle, ...): reusing it
	/// avoids allocating a path per call.
	/// </summary>
	/// <returns>The empty scratch path.</returns>
	internal GraphicsPath RentPath()
	{
		GraphicsPath path = this.Scratch.Path;
		path.Reset();
		return path;
	}

	/// <summary>Fills engine geometry in world coordinates.</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="geometry">The geometry (its fill rule applies).</param>
	internal void FillGeometry(Brush brush, PathGeometry geometry)
	{
		this.ThrowIfDisposed();
		if (geometry.Count == 0)
		{
			return;
		}

		if (this.recorder is { } recorder)
		{
			recorder.FillPath(this, brush, geometry.Points, geometry.Types, geometry.FillRule == FillRule.NonZero);
			return;
		}

		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		Polylines device = this.DeviceFigures;
		device.Clear();
		if (geometry.Count >= KnownShapes.MinimumPoints && Engine.DrawingExtras.Used && Engine.PixelAccelerator.Current is not null)
		{
			Compositor compositor = this.GetCompositor(this.FillPixelCenter);
			if (compositor.HasShapes && (!this.SetSource(compositor, brush, worldToDevice)
				|| compositor.TryFillKnown(geometry, worldToDevice, FlatteningTolerance, device, this.Antialias, this.FillPixelCenter)))
			{
				return;
			}
		}

		PathFlattener.ToPolylines(geometry, worldToDevice, FlatteningTolerance, device);
		this.FillDevice(brush, device, geometry.FillRule, this.Antialias, this.FillPixelCenter, worldToDevice);
	}

	/// <summary>Strokes engine geometry in world coordinates.</summary>
	/// <param name="pen">The pen.</param>
	/// <param name="geometry">The geometry.</param>
	internal void StrokeGeometry(Pen pen, PathGeometry geometry)
	{
		this.ThrowIfDisposed();
		if (geometry.Count == 0)
		{
			return;
		}

		if (this.recorder is { } recorder)
		{
			recorder.DrawPath(this, pen, geometry.Points, geometry.Types, geometry.FillRule == FillRule.NonZero);
			return;
		}

		pen.FillDescription(this.PenDescription);
		this.StrokeGeometryCore(this.PenDescription, pen.StrokeBrush, geometry);
	}

	/// <summary>
	/// Strokes engine geometry in world coordinates with a pen description and a brush, without a <see cref="Pen"/>
	/// object (the SVG renderer strokes thousands of paths per document). Returns <see langword="false"/>, drawing
	/// nothing, when this graphics records a metafile: metafile records need a <see cref="Pen"/>, so the caller then
	/// strokes through <see cref="StrokeGeometry(Pen, PathGeometry)"/>.
	/// </summary>
	/// <param name="description">The pen geometry, as <see cref="Pen.FillDescription"/> fills it.</param>
	/// <param name="brush">The brush of the pen.</param>
	/// <param name="geometry">The geometry.</param>
	/// <returns><see langword="true"/> when the geometry was stroked (or is empty).</returns>
	internal bool TryStrokeGeometry(PenDescription description, Brush brush, PathGeometry geometry)
	{
		this.ThrowIfDisposed();
		if (this.recorder != null)
		{
			return false;
		}

		if (geometry.Count > 0)
		{
			this.StrokeGeometryCore(description, brush, geometry);
		}

		return true;
	}

	/// <summary>Strokes engine geometry in world coordinates (no recording).</summary>
	private void StrokeGeometryCore(PenDescription description, Brush brush, PathGeometry geometry)
	{
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		float center = this.StrokePixelCenter;
		Compositor compositor = this.GetCompositor(center);
		if (!this.SetSource(compositor, brush, worldToDevice))
		{
			return;
		}

		if (this.CanCalculateShapes && this.TryStrokeGeometry(description, geometry, compositor, worldToDevice))
		{
			return;
		}

		bool antialias = this.Antialias;
		if (geometry.Count >= KnownShapes.MinimumPoints && Engine.DrawingExtras.Used && Engine.PixelAccelerator.Current is not null)
		{
			if (!compositor.TryStrokeKnown(geometry, description, worldToDevice, antialias, center, out (ulong Key, KnownShapes.View View)? keep))
			{
				bool whole = this.Stroke(description, geometry, compositor, worldToDevice, antialias, center);
				if (keep is { } stroke)
				{
					compositor.EndStroke(geometry, stroke, whole);
				}
			}

			return;
		}

		this.Stroke(description, geometry, compositor, worldToDevice, antialias, center);
	}

	/// <summary>Strokes engine geometry with the source of the compositor.</summary>
	/// <returns>Whether that was at most one shape.</returns>
	private bool Stroke(PenDescription description, PathGeometry geometry, Compositor compositor, in Matrix3x2 worldToDevice, bool antialias, float center)
	{
		// The target bounds limit the work on long dashed lines that are mostly outside.
		RectangleF deviceClip = new(-1, -1, this.surfaceBounds.Width + 2, this.surfaceBounds.Height + 2);
		Polylines outline = this.Scratch.StrokeOutline;
		Polylines hairlines = this.StrokeHairlines;
		bool hairline = Stroker.Stroke(geometry, description, worldToDevice, FlatteningTolerance, deviceClip, outline, hairlines);
		if (hairline && antialias && compositor.BoxFilter)
		{
			// GDI+ draws antialiased hairlines as bands one device pixel wide (goldens: the coverage spreads over
			// the pixels a one pixel wide band touches, not one pixel per row or column).
			if (outline.FigureCount > 0)
			{
				compositor.FillFigures(outline, FillRule.NonZero, true, center);
			}

			if (hairlines.FigureCount > 0)
			{
				HairlineRasterizer.ToBands(hairlines, this.HairlineBands, 0.5);
				compositor.FillBands(this.HairlineBands, center);
			}

			return outline.FigureCount == 0 || hairlines.FigureCount == 0;
		}

		if (outline.FigureCount > 0)
		{
			compositor.FillFigures(outline, FillRule.NonZero, antialias, center);
		}

		if (hairline && hairlines.FigureCount > 0)
		{
			compositor.DrawHairlines(hairlines, antialias, center);
		}

		return outline.FigureCount == 0 || !hairline || hairlines.FigureCount == 0;
	}

	/// <summary>Fills the scans of a device region (aliased, like GDI+ FillRegion).</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="scans">The device scans.</param>
	internal void FillScans(Brush brush, ScanRegion scans)
	{
		Compositor compositor = this.GetCompositor(this.FillPixelCenter);
		if (!this.SetSource(compositor, brush, this.GetWorldToDevice()))
		{
			return;
		}

		bool held = this.HoldEffects(compositor);
		Rectangle target = compositor.Window;
		for (int band = 0; band < scans.BandCount; band++)
		{
			int top = Math.Max(scans.BandTop(band), target.Top);
			int bottom = Math.Min(scans.BandBottom(band), target.Bottom);
			if (top >= bottom)
			{
				continue;
			}

			ReadOnlySpan<int> intervals = scans.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				int left = Math.Max(intervals[i], target.Left);
				int right = Math.Min(intervals[i + 1], target.Right);
				if (left < right)
				{
					compositor.FillRectangle(Rectangle.FromLTRB(left, top, right, bottom));
				}
			}
		}

		this.ReleaseEffects(held);
	}

	/// <summary>Fills device-space figures with a brush.</summary>
	private void FillDevice(Brush brush, Polylines figures, FillRule fillRule, bool antialias, float pixelCenter, in Matrix3x2 worldToDevice)
	{
		if (figures.FigureCount == 0)
		{
			return;
		}

		Compositor compositor = this.GetCompositor(pixelCenter);
		if (this.SetSource(compositor, brush, worldToDevice))
		{
			compositor.FillFigures(figures, fillRule, antialias, pixelCenter);
		}
	}

	/// <summary>
	/// Sets the source of the compositor from a brush. Returns <see langword="false"/> when nothing would be drawn
	/// (a transparent solid colour blended over the destination).
	/// </summary>
	private bool SetSource(Compositor compositor, Brush brush, in Matrix3x2 worldToDevice)
	{
		Arguments.ThrowIfNull(brush);
		if (brush.IsDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		// Brushes are sampled at the pixel centres of the fills (legacy: +0.5).
		IPaintSource? paint = brush.GetPaint(this, worldToDevice, this.FillPixelCenter, out uint argb);
		if (paint == null)
		{
			if ((argb >> 24) == 0 && compositor.CompositingMode == EngineCompositingMode.SourceOver)
			{
				return false;
			}

			compositor.SetSource(argb);
		}
		else
		{
			compositor.SetSource(paint);
		}

		return true;
	}

	/// <summary>
	/// Returns the compositor bound to the image's pixels, with this graphics' compositing settings and the clip
	/// converted to scans with <paramref name="pixelCenter"/>.
	/// </summary>
	/// <param name="pixelCenter">The pixel centre offset.</param>
	/// <param name="effects">Which of <see cref="BlurRadius"/> and <see cref="AdditiveBlending"/> apply.</param>
	private Compositor GetCompositor(float pixelCenter, ShapeEffects effects = ShapeEffects.All)
	{
		this.ThrowIfDisposed();
		PixelBuffer buffer = this.image.GetDrawingBuffer();
		Compositor? compositor = this.compositor;
		if (compositor == null || !ReferenceEquals(compositor.Target, buffer))
		{
			if (!Compositor.SupportsLayout(buffer.Layout))
			{
				throw new ArgumentException("Parameter is not valid.");
			}

			compositor?.Return();
			compositor = this.compositor = this.CreateCompositor(buffer);
			this.rasterClip = null;
			this.rasterClipScans = null;
		}

		compositor.CompositingMode = (EngineCompositingMode)this.CompositingMode;
		compositor.CompositingQuality = (EngineCompositingQuality)this.CompositingQuality;
		compositor.BoxFilter = this.UseBoxFilter;
		compositor.Clip = this.GetRasterClip(pixelCenter, buffer);
		if (Engine.DrawingExtras.Used)
		{
			this.SetExtras(compositor, buffer, effects);
		}

		return compositor;
	}

	/// <summary>Sets the canvas of the GPU package and the effects.</summary>
	private void SetExtras(Compositor compositor, PixelBuffer buffer, ShapeEffects effects)
	{
		if (Engine.PixelAccelerator.Current is { } accelerator)
		{
			compositor.Canvas = this.OpenCanvas(accelerator, buffer, compositor.Clip);
		}

		if (this.additiveBlending || this.blurRadius > 0F || compositor.HasEffects)
		{
			this.SetEffects(compositor, effects);
		}
	}

	/// <summary>Returns the canvas of the GPU package that draws instead of the memory of the image, if any.</summary>
	private PictureCanvas? OpenCanvas(Engine.PixelAccelerator accelerator, PixelBuffer buffer, RasterClip? clip)
	{
		// Pixels that something keeps reading while they are drawn would be copied back and forth: they stay in memory.
		// Many drawings between the copies, or large ones, are worth them.
		const int MaxOpens = 4, ManyDrawings = 16, ManyTimes = 2;
		if (this.bandTop != 0 || this.canvasOpens > MaxOpens)
		{
			return null;
		}

		Rectangle area = new(0, 0, buffer.Width, buffer.Height);
		bool open = buffer.Remote is null;
		PictureCanvas? canvas = accelerator.TryOpen(buffer, clip is null ? area : Rectangle.Intersect(area, clip.Bounds), this.Acceleration);
		if (open && canvas is not null)
		{
			bool worth = this.canvasDrawings >= ManyDrawings || this.lastCanvas?.PaintedPixels >= ManyTimes * (long)buffer.Width * buffer.Height;
			this.canvasOpens = worth ? 1 : this.canvasOpens + 1;
			this.canvasDrawings = 0;
			this.lastCanvas = canvas;
		}

		this.canvasDrawings++;

		return canvas;
	}

	/// <summary>
	/// Completes the drawing of the GPU package on memory of the caller, who reads it without a call to this library.
	/// The pixels of other bitmaps, and of those that a window shows, come back when something reads them.
	/// </summary>
	private void FinishCanvas()
	{
		if (Engine.DrawingExtras.Used && this.compositor?.Target is { IsExternal: true, IsPresented: false, Remote: { } remote })
		{
			remote.Fetch();
		}
	}

	/// <summary>Gives the compositor back to the pool of this thread when this graphics is disposed.</summary>
	private void ReturnScratch()
	{
		Compositor? compositor = this.compositor;
		this.compositor = null;
		this.rasterClip = null;
		this.rasterClipScans = null;
		compositor?.Return();

		GeometryScratch? scratch = this.geometryScratch;
		this.geometryScratch = null;
		scratch?.Return();
	}

	/// <summary>The flattening and stroking buffers of a graphics, reused by the graphics of a thread.</summary>
	private sealed class GeometryScratch
	{
		private const int MaxPooledPoints = 1 << 14;

		[ThreadStatic]
		private static GeometryScratch? pooled;

		private GraphicsPath? path;
		private Polylines? hairlineBands;
		private Polylines? strokeHairlines;
		private Polylines? strokeOutline;

		public Polylines DeviceFigures { get; } = new();

		public PathGeometry Geometry { get; } = new();

		public Polylines HairlineBands => this.hairlineBands ??= new Polylines();

		public Polylines StrokeHairlines => this.strokeHairlines ??= new Polylines();

		public Polylines StrokeOutline => this.strokeOutline ??= new Polylines();

		public GraphicsPath Path => this.path ??= new GraphicsPath();

		public static GeometryScratch Rent()
		{
			GeometryScratch? scratch = pooled;
			pooled = null;
			return scratch ?? new GeometryScratch();
		}

		public void Return()
		{
			// Buffers that held a very large path are left to the garbage collector.
			if (this.DeviceFigures.Capacity + this.Geometry.Capacity + (this.hairlineBands?.Capacity ?? 0) + (this.strokeHairlines?.Capacity ?? 0) + (this.strokeOutline?.Capacity ?? 0) > MaxPooledPoints)
			{
				return;
			}

			this.DeviceFigures.Clear();
			this.Geometry.Reset();
			this.hairlineBands?.Clear();
			this.strokeHairlines?.Clear();
			this.strokeOutline?.Clear();
			this.path?.Reset();
			pooled = this;
		}
	}

	/// <summary>Returns the clip as device scans, or null when it does not clip the target.</summary>
	private RasterClip? GetRasterClip(float pixelCenter, PixelBuffer buffer)
	{
		Region clip = this.EffectiveClip;
		if (clip.IsInfiniteNode)
		{
			return null;
		}

		Rectangle bounds = new(0, 0, (int)this.surfaceBounds.Width, (int)this.surfaceBounds.Height);
		ScanRegion scans = clip.GetScans(pixelCenter, bounds);
		if (ReferenceEquals(scans, this.rasterClipScans))
		{
			return this.rasterClip;
		}

		this.rasterClipScans = scans;
		this.rasterClip = scans.IsRectangle && scans.GetBounds().Contains(bounds) ? null : new RasterClip(scans);
		return this.rasterClip;
	}
}
