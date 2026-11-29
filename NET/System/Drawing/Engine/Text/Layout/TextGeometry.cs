// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Turns a <see cref="TextLayout"/> into geometry: flattened glyph contours for filling (DrawString) or glyph
/// outlines with curves (GraphicsPath.AddString), with the simulated bold and italic styles, the decorations and the
/// clip to the layout rectangle.
/// </summary>
/// <remarks>
/// A geometry object is reusable; <see cref="Rent"/> returns a per-thread instance so that drawing text does not
/// allocate its point buffers per call.
/// </remarks>
internal sealed partial class TextGeometry
{
	/// <summary>The device-space flattening tolerance of glyph outlines, in pixels.</summary>
	public const float DeviceTolerance = 0.2F;

	/// <summary>The most points per contour list the per-thread cache keeps (128 KB of points).</summary>
	private const int MaxCachedPoints = 1 << 14;

	[ThreadStatic]
	private static TextGeometry? cached;

	private readonly Polylines glyphs = new();
	private readonly Polylines decorations = new();
	private readonly Polylines scratch = new();
	private readonly FlatteningSink sink = new();
	private readonly List<ColorGlyph> colorGlyphs = new();
	private readonly Polylines colorArea = new();
	private readonly Polylines colorWork = new();
	private RectangleF? colorClip;
	private bool inUse;

	/// <summary>Gets the glyph contours of the last <see cref="BuildFill"/> (closed, non-zero winding, world space).</summary>
	public Polylines Glyphs => this.glyphs;

	/// <summary>Gets the decoration contours (underline, strikeout, hotkeys) of the last <see cref="BuildFill"/>.</summary>
	public Polylines Decorations => this.decorations;

	/// <summary>
	/// Gets the color bitmap glyphs of the last <see cref="BuildFill"/> or <see cref="BuildMaskedFill"/> that are drawn
	/// by resampling their strike image (glyphs without outline whose face has a color bitmap for them); the other color
	/// glyphs are color masks in <see cref="Placements"/>.
	/// </summary>
	public IReadOnlyList<ColorGlyph> ColorGlyphs => this.colorGlyphs;

	/// <summary>Returns the per-thread geometry object, or a new one when it is in use.</summary>
	/// <returns>A geometry object; give it back with <see cref="Return"/>.</returns>
	public static TextGeometry Rent()
	{
		TextGeometry? geometry = cached;
		if (geometry is null || geometry.inUse)
		{
			geometry = new TextGeometry();
			cached ??= geometry;
		}

		geometry.inUse = true;
		return geometry;
	}

	/// <summary>Gives back a geometry object obtained from <see cref="Rent"/>.</summary>
	/// <param name="geometry">The geometry.</param>
	public static void Return(TextGeometry geometry)
	{
		geometry.inUse = false;
		geometry.placements.Clear();
		geometry.colorGlyphs.Clear();
		geometry.colorLayers.Clear();
		geometry.Foreground = 0xFF000000u;
		geometry.PaintColorGlyphs = true;
		geometry.Palette = null;

		// The cache is per thread (a server can run hundreds): the contours of a long text are not kept.
		if (ReferenceEquals(cached, geometry)
			&& (geometry.glyphs.Capacity > MaxCachedPoints || geometry.decorations.Capacity > MaxCachedPoints || geometry.scratch.Capacity > MaxCachedPoints))
		{
			cached = null;
		}
	}

	/// <summary>
	/// Builds the flattened glyph and decoration contours of <paramref name="layout"/> in world space.
	/// </summary>
	/// <param name="layout">The layout.</param>
	/// <param name="deviceScale">
	/// The scale from world units to device pixels (used for the flattening tolerance and the glyph cache bucket).
	/// </param>
	/// <param name="clip">The clip rectangle in world space (infinite edges for unbounded axes), or null.</param>
	public void BuildFill(TextLayout layout, float deviceScale, RectangleF? clip)
	{
		Arguments.ThrowIfNull(layout);
		this.glyphs.Clear();
		this.decorations.Clear();
		this.colorGlyphs.Clear();
		this.colorLayers.Clear();
		this.colorClip = clip;
		if (!(deviceScale > 0) || !MathCompat.IsFinite(deviceScale))
		{
			deviceScale = 1;
		}

		float tolerance = DeviceTolerance / deviceScale;
		Matrix3x2 toWorld = layout.LayoutToWorld;
		float em = layout.EmSize;
		float pixelsPerEm = em * deviceScale;
		IReadOnlyList<LayoutFace> faces = layout.Faces;
		GridFitMode gridFit = layout.GridFitScale > 0 ? layout.GridFit : GridFitMode.None;
		foreach (PlacedGlyph g in layout.Glyphs)
		{
			LayoutFace face = faces[g.FaceIndex];
			HintingMode hinting = HintingPolicy.GetHintingMode(face.Face, pixelsPerEm, gridFit);
			Matrix3x2 toPixels = Matrix3x2.Identity;
			GlyphOutline outline = hinting != HintingMode.None
				? GlyphOutlineCache.Shared.GetGridFitted(face.Face, g.Glyph, HintingPolicy.GetHintedPixelsPerEm(pixelsPerEm), hinting)
				: GlyphOutlineCache.Shared.Get(face.Face, g.Glyph, pixelsPerEm, out toPixels);
			Matrix3x2 transform = toPixels * Matrix3x2.CreateScale(1F / deviceScale);
			if (face.SimulateItalic)
			{
				transform *= new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0);
			}

			transform *= Matrix3x2.CreateTranslation(g.X, g.Y) * toWorld;
			if (this.GetPaintedGlyph(face, g.Glyph, pixelsPerEm) is not null && this.TryAddColorGlyph(face, g, em, pixelsPerEm, toWorld))
			{
				// A painted color glyph (COLR version 1, SVG): its image, resampled.
				continue;
			}

			if (this.TryGetLayers(face, g.Glyph, out ReadOnlySpan<ColorLayer> layers))
			{
				// A layered color glyph: the contours of its layers, each with its color.
				this.AddLayerContours(face, layers, pixelsPerEm, hinting, transform, tolerance, em);
				continue;
			}

			if (outline.IsEmpty)
			{
				this.TryAddColorGlyph(face, g, em, pixelsPerEm, toWorld);
				continue;
			}
			if (face.SimulateBold)
			{
				this.scratch.Clear();
				this.sink.Reset(this.scratch, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
				Embolden(this.scratch, this.glyphs, SyntheticStyle.GetBoldOffset(em));
			}
			else
			{
				this.sink.Reset(this.glyphs, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
			}
		}

		foreach (RectangleF r in layout.Decorations)
		{
			AddRectangle(this.decorations, r, toWorld);
		}

		if (clip is RectangleF c)
		{
			ClipInPlace(this.glyphs, this.scratch, c);
			ClipInPlace(this.decorations, this.scratch, c);
			this.ClipColorLayers(c);
		}
	}

	/// <summary>
	/// Emits the glyph outlines (with curves) and decorations of <paramref name="layout"/> into
	/// <paramref name="target"/> in world space, for <c>GraphicsPath.AddString</c>.
	/// </summary>
	/// <param name="layout">The layout.</param>
	/// <param name="target">The receiving sink.</param>
	public void BuildOutlines(TextLayout layout, IPathSink target)
	{
		Arguments.ThrowIfNull(layout);
		Arguments.ThrowIfNull(target);
		Matrix3x2 toWorld = layout.LayoutToWorld;
		float em = layout.EmSize;
		IReadOnlyList<LayoutFace> faces = layout.Faces;
		foreach (PlacedGlyph g in layout.Glyphs)
		{
			LayoutFace face = faces[g.FaceIndex];
			GlyphOutline outline = GlyphOutlineCache.Shared.GetUnscaled(face.Face, g.Glyph);
			if (outline.IsEmpty)
			{
				continue;
			}

			Matrix3x2 transform = face.Face.GetScaleTransform(em, PointF.Empty);
			if (face.SimulateItalic)
			{
				transform *= new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0);
			}

			transform *= Matrix3x2.CreateTranslation(g.X, g.Y) * toWorld;
			if (face.SimulateBold)
			{
				// Emboldening works on the flattened outline: emit it as line segments.
				this.scratch.Clear();
				this.glyphs.Clear();
				this.sink.Reset(this.scratch, PathFlattener.DefaultTolerance * em / 64F);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
				Embolden(this.scratch, this.glyphs, SyntheticStyle.GetBoldOffset(em));
				EmitPolylines(this.glyphs, target);
			}
			else
			{
				outline.Replay(target, transform);
			}
		}

		this.decorations.Clear();
		foreach (RectangleF r in layout.Decorations)
		{
			AddRectangle(this.decorations, r, toWorld);
		}

		EmitPolylines(this.decorations, target);
	}

	/// <summary>
	/// Writes the area of color glyph <paramref name="index"/> of <see cref="ColorGlyphs"/> (its image rectangle clipped
	/// to the layout clip of the last build) to <paramref name="target"/> in device space.
	/// </summary>
	/// <param name="index">The index of the color glyph.</param>
	/// <param name="worldToDevice">The world-to-device transformation.</param>
	/// <param name="target">The receiving figures (cleared first).</param>
	public void GetColorGlyphArea(int index, in Matrix3x2 worldToDevice, Polylines target)
	{
		Arguments.ThrowIfNull(target);
		target.Clear();
		ColorGlyph glyph = this.colorGlyphs[index];
		Polylines area = this.colorArea;
		area.Clear();
		area.BeginFigure();
		Matrix3x2 m = glyph.ImageToWorld;
		area.Add(GeometryMath.Transform(m, new PointF(0, 0)));
		area.Add(GeometryMath.Transform(m, new PointF(glyph.Bitmap.Width, 0)));
		area.Add(GeometryMath.Transform(m, new PointF(glyph.Bitmap.Width, glyph.Bitmap.Height)));
		area.Add(GeometryMath.Transform(m, new PointF(0, glyph.Bitmap.Height)));
		area.EndFigure(true);
		if (this.colorClip is RectangleF clip)
		{
			ClipInPlace(area, this.colorWork, clip);
		}

		for (int f = 0; f < area.FigureCount; f++)
		{
			ReadOnlySpan<PointF> figure = area.GetFigure(f);
			if (figure.Length < 3)
			{
				continue;
			}

			target.BeginFigure();
			foreach (PointF p in figure)
			{
				target.Add(GeometryMath.Transform(worldToDevice, p));
			}

			target.EndFigure(true);
		}
	}

	/// <summary>
	/// Adds the color bitmap of <paramref name="g"/> to <see cref="ColorGlyphs"/> when its face has one (a glyph without
	/// outline): the strike nearest to <paramref name="pixelsPerEm"/>, scaled to the em, placed by its bearings.
	/// </summary>
	private bool TryAddColorGlyph(LayoutFace face, PlacedGlyph g, float em, float pixelsPerEm, in Matrix3x2 toWorld)
	{
		if (this.GetColorBitmap(face, g.Glyph, pixelsPerEm) is not { IsColor: true } bitmap || bitmap.Width == 0 || bitmap.Height == 0)
		{
			return false;
		}

		float kx = em / bitmap.PixelsPerEmX, ky = em / bitmap.PixelsPerEmY;
		Matrix3x2 m = new(kx, 0, 0, ky, bitmap.BearingX * kx, -bitmap.BearingY * ky);
		if (face.SimulateItalic)
		{
			m *= new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0);
		}

		m *= Matrix3x2.CreateTranslation(g.X, g.Y) * toWorld;
		this.colorGlyphs.Add(new ColorGlyph(bitmap, m));
		return true;
	}

	/// <summary>Returns the bounds of the points of <paramref name="lines"/>.</summary>
	/// <param name="lines">The polylines.</param>
	/// <returns>The bounds, or <see cref="RectangleF.Empty"/>.</returns>
	public static RectangleF GetBounds(Polylines lines)
	{
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		for (int f = 0; f < lines.FigureCount; f++)
		{
			foreach (PointF p in lines.GetFigure(f))
			{
				minX = MathF.Min(minX, p.X);
				maxX = MathF.Max(maxX, p.X);
				minY = MathF.Min(minY, p.Y);
				maxY = MathF.Max(maxY, p.Y);
			}
		}

		return minX <= maxX ? RectangleF.FromLTRB(minX, minY, maxX, maxY) : RectangleF.Empty;
	}

	private static void EmitPolylines(Polylines lines, IPathSink target)
	{
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(f);
			if (figure.Length < 2)
			{
				continue;
			}

			target.MoveTo(figure[0]);
			for (int i = 1; i < figure.Length; i++)
			{
				target.LineTo(figure[i]);
			}

			target.Close();
		}
	}

	private static void AddRectangle(Polylines output, RectangleF r, in Matrix3x2 m)
	{
		if (!(r.Width > 0) || !(r.Height > 0))
		{
			return;
		}

		output.BeginFigure();
		output.Add(GeometryMath.Transform(m, new PointF(r.Left, r.Top)));
		output.Add(GeometryMath.Transform(m, new PointF(r.Right, r.Top)));
		output.Add(GeometryMath.Transform(m, new PointF(r.Right, r.Bottom)));
		output.Add(GeometryMath.Transform(m, new PointF(r.Left, r.Bottom)));
		output.EndFigure(true);
	}

	/// <summary>
	/// Moves every vertex of the closed figures outwards by <paramref name="offset"/> (miter join, limited to twice
	/// the offset), widening the strokes by twice the offset; counters shrink accordingly. The orientation of the
	/// filled area is taken from the total signed area (outer contours dominate).
	/// </summary>
	private static void Embolden(Polylines input, Polylines output, float offset)
	{
		double area = 0;
		for (int f = 0; f < input.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = input.GetFigure(f);
			for (int i = 0; i < pts.Length; i++)
			{
				PointF p = pts[i];
				PointF q = pts[(i + 1) % pts.Length];
				area += ((double)p.X * q.Y) - ((double)q.X * p.Y);
			}
		}

		float side = area >= 0 ? 1F : -1F;
		for (int f = 0; f < input.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = input.GetFigure(f);
			int n = pts.Length;
			if (n > 1 && pts[0] == pts[n - 1])
			{
				n--;
			}

			if (n < 3)
			{
				continue;
			}

			Span<PointF> dst = output.Append(n);
			for (int i = 0; i < n; i++)
			{
				Vector2 current = new(pts[i].X, pts[i].Y);
				Vector2 previous = Neighbor(pts, n, i, -1, current);
				Vector2 next = Neighbor(pts, n, i, 1, current);
				Vector2 shift = Vector2.Zero;
				if (previous != current && next != current)
				{
					Vector2 inDirection = Vector2.Normalize(current - previous);
					Vector2 outDirection = Vector2.Normalize(next - current);
					Vector2 inNormal = side * new Vector2(inDirection.Y, -inDirection.X);
					Vector2 outNormal = side * new Vector2(outDirection.Y, -outDirection.X);
					Vector2 bisector = inNormal + outNormal;
					float denominator = 1F + Vector2.Dot(inNormal, outNormal);
					if (bisector.LengthSquared() < 1e-12F)
					{
						shift = inNormal * offset;
					}
					else if (denominator < 0.5F)
					{
						shift = Vector2.Normalize(bisector) * (offset * 2F);
					}
					else
					{
						shift = bisector * (offset / denominator);
					}

					if (!MathCompat.IsFinite(shift.X) || !MathCompat.IsFinite(shift.Y))
					{
						shift = Vector2.Zero;
					}
				}

				dst[i] = new PointF(current.X + shift.X, current.Y + shift.Y);
			}

			output.EndFigure(true);
		}

		static Vector2 Neighbor(ReadOnlySpan<PointF> pts, int n, int index, int step, Vector2 current)
		{
			for (int k = 1; k < n; k++)
			{
				PointF p = pts[(((index + (k * step)) % n) + n) % n];
				var v = new Vector2(p.X, p.Y);
				if (Vector2.DistanceSquared(v, current) > 1e-10F)
				{
					return v;
				}
			}

			return current;
		}
	}

	/// <summary>
	/// Clips every closed figure of <paramref name="lines"/> to <paramref name="clip"/> (Sutherland-Hodgman per
	/// figure, which keeps the winding numbers inside the rectangle). Does nothing when the figures are inside.
	/// </summary>
	private static void ClipInPlace(Polylines lines, Polylines work, RectangleF clip)
	{
		RectangleF bounds = GetBounds(lines);
		if (bounds.IsEmpty || (bounds.Left >= clip.Left && bounds.Top >= clip.Top && bounds.Right <= clip.Right && bounds.Bottom <= clip.Bottom))
		{
			return;
		}

		work.Clear();
		PointF[] a = new PointF[64];
		PointF[] b = new PointF[64];
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = lines.GetFigure(f);
			int n = pts.Length;
			if (a.Length < (n * 2) + 8)
			{
				a = new PointF[(n * 2) + 8];
				b = new PointF[(n * 2) + 8];
			}

			pts.CopyTo(a);
			n = ClipEdge(a, n, b, clip.Left, 0, true);
			n = ClipEdge(b, n, a, clip.Right, 0, false);
			n = ClipEdge(a, n, b, clip.Top, 1, true);
			n = ClipEdge(b, n, a, clip.Bottom, 1, false);
			if (n >= 3)
			{
				new ReadOnlySpan<PointF>(a, 0, n).CopyTo(work.Append(n));
				work.EndFigure(true);
			}
		}

		lines.Clear();
		for (int f = 0; f < work.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = work.GetFigure(f);
			pts.CopyTo(lines.Append(pts.Length));
			lines.EndFigure(true);
		}
	}

	/// <summary>Clips a closed polygon against one axis-aligned half plane.</summary>
	private static int ClipEdge(PointF[] input, int n, PointF[] output, float edge, int axis, bool keepGreater)
	{
		if (n == 0 || float.IsInfinity(edge))
		{
			Array.Copy(input, output, n);
			return n;
		}

		int count = 0;
		PointF prev = input[n - 1];
		bool prevIn = Inside(prev);
		for (int i = 0; i < n; i++)
		{
			PointF cur = input[i];
			bool curIn = Inside(cur);
			if (curIn != prevIn)
			{
				output[count++] = Intersect(prev, cur);
			}

			if (curIn)
			{
				output[count++] = cur;
			}

			prev = cur;
			prevIn = curIn;
		}

		return count;

		bool Inside(PointF p)
		{
			float v = axis == 0 ? p.X : p.Y;
			return keepGreater ? v >= edge : v <= edge;
		}

		PointF Intersect(PointF p, PointF q)
		{
			if (axis == 0)
			{
				float t = (edge - p.X) / (q.X - p.X);
				return new PointF(edge, p.Y + (t * (q.Y - p.Y)));
			}
			else
			{
				float t = (edge - p.Y) / (q.Y - p.Y);
				return new PointF(p.X + (t * (q.X - p.X)), edge);
			}
		}
	}

	/// <summary>An <see cref="IPathSink"/> that flattens into a caller-provided <see cref="Polylines"/>.</summary>
	internal sealed class FlatteningSink : IPathSink
	{
		private Polylines output = new();
		private double tolerance = PathFlattener.DefaultTolerance;
		private PointF start;
		private PointF current;
		private bool open;

		public void Reset(Polylines target, float flatness)
		{
			this.output = target;
			this.tolerance = BezierFlattener.ClampTolerance(flatness);
			this.open = false;
		}

		public void Finish()
		{
			if (this.open)
			{
				this.output.EndFigure(true);
				this.open = false;
			}
		}

		public void MoveTo(PointF point)
		{
			this.Finish();
			this.output.BeginFigure();
			this.output.Add(point);
			this.start = this.current = point;
			this.open = true;
		}

		public void LineTo(PointF point)
		{
			this.EnsureOpen();
			this.output.Add(point);
			this.current = point;
		}

		public void QuadraticTo(PointF control, PointF end)
		{
			this.EnsureOpen();
			PointF p0 = this.current;
			var c1 = new PointF(p0.X + (2f / 3f * (control.X - p0.X)), p0.Y + (2f / 3f * (control.Y - p0.Y)));
			var c2 = new PointF(end.X + (2f / 3f * (control.X - end.X)), end.Y + (2f / 3f * (control.Y - end.Y)));
			BezierFlattener.Flatten(p0, c1, c2, end, this.tolerance, this.output);
			this.current = end;
		}

		public void CubicTo(PointF control1, PointF control2, PointF end)
		{
			this.EnsureOpen();
			BezierFlattener.Flatten(this.current, control1, control2, end, this.tolerance, this.output);
			this.current = end;
		}

		public void Close()
		{
			if (this.open)
			{
				this.output.EndFigure(true);
				this.open = false;
				this.current = this.start;
			}
		}

		private void EnsureOpen()
		{
			if (!this.open)
			{
				this.output.BeginFigure();
				this.output.Add(this.current);
				this.start = this.current;
				this.open = true;
			}
		}
	}
}
