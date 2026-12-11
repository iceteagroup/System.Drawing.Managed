// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.Layout;
using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Draws the paint graph of a <c>COLR</c> version 1 glyph (<see cref="ColorPaintTable"/>) into a premultiplied ARGB
/// image at a size, in software: glyph clips are rasterized with exact-area coverage, fills are evaluated at pixel
/// centers, and compositing is done in premultiplied floating point.
/// </summary>
/// <remarks>
/// <para>
/// Written from the OpenType specification (COLR version 1): solid fills, linear gradients (with the rotation point
/// p2), radial gradients (two circles, the larger t where the radius is not negative), sweep gradients (counter-clockwise
/// angles), the pad, repeat and reflect extends of their color lines, the transforms (affine, translate, scale, rotate,
/// skew, around a center), the variable versions of all of them, layers, glyph references and the 28 composite modes
/// (Porter-Duff and the W3C blend modes). Gradient colors are interpolated in sRGB with straight alpha, as
/// Chromium draws them.
/// </para>
/// <para>
/// The image covers the glyph's clip box, else the bounds of its glyph clips. A paint graph that nests deeper than
/// <see cref="ColorPaintTable.MaxDepth"/> or refers to itself draws nothing for the recursive part.
/// </para>
/// </remarks>
internal sealed class ColorPaintRenderer
{
	private const float Tolerance = 0.2F;
	private const float PixelCenter = 0.5F;

	private readonly OpenTypeFace face;
	private readonly ColorPaintTable table;
	private readonly uint foreground;
	private readonly Rasterizer rasterizer = new();
	private readonly TextGeometry.FlatteningSink sink = new();
	private readonly Polylines figures = new();
	private readonly HashSet<int> active = new();
	private readonly uint[] palette;
	private int width;
	private int height;

	private ColorPaintRenderer(OpenTypeFace face, ColorPaintTable table, uint foreground, uint[]? palette)
	{
		this.face = face;
		this.table = table;
		this.foreground = foreground;
		this.palette = palette ?? table.Palette;
	}

	/// <summary>
	/// Draws <paramref name="glyph"/> at <paramref name="pixelsPerEm"/>, or returns null when it has no paint graph or
	/// draws nothing.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="table">Its paint graphs.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size.</param>
	/// <param name="foreground">The straight ARGB text color.</param>
	/// <param name="maxSide">The largest width or height of the image: a larger glyph is drawn smaller.</param>
	/// <returns>The image, its size and its placement, or null.</returns>
	public static BitmapGlyph? Render(OpenTypeFace face, ColorPaintTable table, int glyph, float pixelsPerEm, uint foreground, int maxSide)
		=> Render(face, table, glyph, pixelsPerEm, foreground, maxSide, null);

	/// <summary>
	/// Draws <paramref name="glyph"/> at <paramref name="pixelsPerEm"/> with the colors of <paramref name="palette"/>,
	/// or returns null when it has no paint graph or draws nothing.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="table">Its paint graphs.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size.</param>
	/// <param name="foreground">The straight ARGB text color.</param>
	/// <param name="maxSide">The largest width or height of the image.</param>
	/// <param name="palette">The palette (straight ARGB), or null for the first CPAL palette.</param>
	/// <returns>The image, or null.</returns>
	public static BitmapGlyph? Render(OpenTypeFace face, ColorPaintTable table, int glyph, float pixelsPerEm, uint foreground, int maxSide, uint[]? palette)
	{
		if (!table.TryGetPaint(glyph, out int root) || !(pixelsPerEm > 0) || !MathCompat.IsFinite(pixelsPerEm))
		{
			return null;
		}

		var renderer = new ColorPaintRenderer(face, table, foreground, palette);
		float upem = face.UnitsPerEm;

		// The bounds in font units: the clip box, else the glyph clips of the graph, else the em box.
		RectangleF box;
		bool clipped = table.TryGetClipBox(glyph, face.Variation, out box);
		if (!clipped)
		{
			renderer.active.Clear();
			box = renderer.Bounds(root, Matrix3x2.Identity, 0) ?? new RectangleF(0, -upem * 0.25F, upem, upem * 1.25F);
		}

		if (!(box.Width > 0) || !(box.Height > 0))
		{
			return null;
		}

		float scale = pixelsPerEm / upem;
		float largest = Math.Max(box.Width, box.Height) * scale;
		if (largest + 2 > maxSide)
		{
			scale *= (maxSide - 2) / largest;
		}

		// Pixel space: y down, origin at the glyph origin.
		int left = (int)MathF.Floor(box.Left * scale), right = (int)MathF.Ceiling(box.Right * scale);
		int top = (int)MathF.Floor(-box.Bottom * scale), bottom = (int)MathF.Ceiling(-box.Top * scale);
		int w = Math.Max(1, right - left), h = Math.Max(1, bottom - top);
		if (w > maxSide || h > maxSide)
		{
			return null;
		}

		renderer.width = w;
		renderer.height = h;
		var canvas = new float[w * h * 4];
		Matrix3x2 fontToCanvas = new(scale, 0, 0, -scale, -left, -top);
		var clip = Clip.All(w, h);
		if (clipped)
		{
			// The clip box clips the graph.
			clip = renderer.RectangleClip(box, fontToCanvas);
		}

		renderer.active.Clear();
		renderer.Paint(root, fontToCanvas, clip, canvas, 0);

		var pixels = new uint[w * h];
		bool any = false;
		for (int i = 0; i < pixels.Length; i++)
		{
			uint p = Pack(canvas, i * 4);
			pixels[i] = p;
			any |= p != 0;
		}

		if (!any)
		{
			return null;
		}

		float drawnSize = scale * upem;
		var strike = new BitmapStrike(BitmapStrikeSource.Painted, 0, Math.Max(1, (int)MathF.Round(drawnSize)), Math.Max(1, (int)MathF.Round(drawnSize)), 32, 0);
		return new BitmapGlyph(strike, w, h, null, pixels)
		{
			BearingX = left,
			BearingY = -top,
			Advance = (int)MathF.Round(face.GetAdvanceWidth(glyph) * scale),
			PixelsPerEmX = drawnSize,
			PixelsPerEmY = drawnSize,
		};
	}

	private static uint Pack(float[] c, int i)
	{
		float a = Clamp01(c[i + 3]);
		if (a <= 0)
		{
			return 0;
		}

		uint alpha = (uint)((a * 255F) + 0.5F);
		uint red = (uint)((Math.Min(Clamp01(c[i]), a) * 255F) + 0.5F);
		uint green = (uint)((Math.Min(Clamp01(c[i + 1]), a) * 255F) + 0.5F);
		uint blue = (uint)((Math.Min(Clamp01(c[i + 2]), a) * 255F) + 0.5F);
		return (alpha << 24) | (red << 16) | (green << 8) | blue;
	}

	private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

	private static RectangleF TransformBounds(RectangleF r, in Matrix3x2 m)
	{
		Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), m);
		Vector2 b = Vector2.Transform(new Vector2(r.Right, r.Top), m);
		Vector2 c = Vector2.Transform(new Vector2(r.Right, r.Bottom), m);
		Vector2 d = Vector2.Transform(new Vector2(r.Left, r.Bottom), m);
		Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
		Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
		return RectangleF.FromLTRB(min.X, min.Y, max.X, max.Y);
	}

	private static RectangleF? Union(RectangleF? a, RectangleF? b)
		=> a is null ? b : b is null ? a : RectangleF.Union(a.Value, b.Value);

	/// <summary>Reads a variable F2DOT14 field.</summary>
	private float ReadF2(int at, int field, uint varBase)
		=> (BigEndian.I16(this.table.Data.Span, at) + this.table.Delta(varBase, field, this.face.Variation)) / 16384F;

	/// <summary>Reads a variable FWORD field.</summary>
	private float ReadFWord(int at, int field, uint varBase)
		=> BigEndian.I16(this.table.Data.Span, at) + this.table.Delta(varBase, field, this.face.Variation);

	/// <summary>The transform of a transform paint (formats 12-31), in the paint's space, or null for another format.</summary>
	private Matrix3x2? GetTransform(ReadOnlySpan<byte> d, int paint, int format)
	{
		bool variable = (format & 1) != 0;
		float F2(int at, int field, uint varBase) => this.ReadF2(at, field, varBase);
		float Fw(int at, int field, uint varBase) => this.ReadFWord(at, field, varBase);
		uint Base(int at) => variable ? BigEndian.U32(this.table.Data.Span, at) : 0xFFFFFFFF;
		static Matrix3x2 Around(Matrix3x2 m, float cx, float cy) => Matrix3x2.CreateTranslation(-cx, -cy) * m * Matrix3x2.CreateTranslation(cx, cy);
		static Matrix3x2 Rotation(float turns)
		{
			double a = turns * Math.PI;
			float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
			return new Matrix3x2(c, s, -s, c, 0, 0);
		}

		static Matrix3x2 Skew(float xTurns, float yTurns)
			=> new(1, (float)Math.Tan(yTurns * Math.PI), -(float)Math.Tan(xTurns * Math.PI), 1, 0, 0);

		switch (format)
		{
			case 12:
			case 13:
			{
				int t = this.table.Off24(d, paint, paint + 4);
				if (t < 0 || !BigEndian.InRange(d, t, variable ? 28 : 24))
				{
					return null;
				}

				uint b = variable ? BigEndian.U32(d, t + 24) : 0xFFFFFFFF;
				float Fx(int i) => (BigEndian.I32(this.table.Data.Span, t + (4 * i)) + this.table.Delta(b, i, this.face.Variation)) / 65536F;
				return new Matrix3x2(Fx(0), Fx(1), Fx(2), Fx(3), Fx(4), Fx(5));
			}

			case 14:
			case 15:
			{
				uint b = Base(paint + 8);
				return Matrix3x2.CreateTranslation(Fw(paint + 4, 0, b), Fw(paint + 6, 1, b));
			}

			case 16:
			case 17:
			{
				uint b = Base(paint + 8);
				return Matrix3x2.CreateScale(F2(paint + 4, 0, b), F2(paint + 6, 1, b));
			}

			case 18:
			case 19:
			{
				uint b = Base(paint + 12);
				return Around(Matrix3x2.CreateScale(F2(paint + 4, 0, b), F2(paint + 6, 1, b)), Fw(paint + 8, 2, b), Fw(paint + 10, 3, b));
			}

			case 20:
			case 21:
			{
				uint b = Base(paint + 6);
				float s = F2(paint + 4, 0, b);
				return Matrix3x2.CreateScale(s, s);
			}

			case 22:
			case 23:
			{
				uint b = Base(paint + 10);
				float s = F2(paint + 4, 0, b);
				return Around(Matrix3x2.CreateScale(s, s), Fw(paint + 6, 1, b), Fw(paint + 8, 2, b));
			}

			case 24:
			case 25:
				return Rotation(F2(paint + 4, 0, Base(paint + 6)));
			case 26:
			case 27:
			{
				uint b = Base(paint + 10);
				return Around(Rotation(F2(paint + 4, 0, b)), Fw(paint + 6, 1, b), Fw(paint + 8, 2, b));
			}

			case 28:
			case 29:
			{
				uint b = Base(paint + 8);
				return Skew(F2(paint + 4, 0, b), F2(paint + 6, 1, b));
			}

			case 30:
			case 31:
			{
				uint b = Base(paint + 12);
				return Around(Skew(F2(paint + 4, 0, b), F2(paint + 6, 1, b)), Fw(paint + 8, 2, b), Fw(paint + 10, 3, b));
			}

			default:
				return null;
		}
	}

	/// <summary>
	/// The bounds of a paint in font units (mapped by <paramref name="toFont"/>): its glyph clips; null when it is not
	/// bounded by one (a fill at the root, which the em box bounds).
	/// </summary>
	private RectangleF? Bounds(int paint, Matrix3x2 toFont, int depth)
	{
		ReadOnlySpan<byte> d = this.table.Data.Span;
		if (paint < 0 || paint >= d.Length || depth > ColorPaintTable.MaxDepth || !this.active.Add(paint))
		{
			return null;
		}

		try
		{
			int format = d[paint];
			switch (format)
			{
				case 1:
				{
					RectangleF? result = null;
					int n = d[paint + 1];
					uint first = BigEndian.U32(d, paint + 2);
					for (int i = 0; i < n; i++)
					{
						result = Union(result, this.Bounds(this.table.GetLayer(first + (long)i), toFont, depth + 1));
					}

					return result;
				}

				case 10:
				{
					GlyphOutline outline = this.face.GetGlyphOutline(BigEndian.U16(d, paint + 4));
					return outline.IsEmpty ? RectangleF.Empty : TransformBounds(outline.ControlBounds, toFont);
				}

				case 11:
				{
					int glyph = BigEndian.U16(d, paint + 1);
					if (this.table.TryGetClipBox(glyph, this.face.Variation, out RectangleF box))
					{
						return TransformBounds(box, toFont);
					}

					return this.table.TryGetPaint(glyph, out int other) ? this.Bounds(other, toFont, depth + 1) : null;
				}

				case 32:
					return Union(this.Bounds(this.table.Off24(d, paint, paint + 1), toFont, depth + 1), this.Bounds(this.table.Off24(d, paint, paint + 5), toFont, depth + 1));
				default:
					return this.GetTransform(d, paint, format) is { } m ? this.Bounds(this.table.Off24(d, paint, paint + 1), m * toFont, depth + 1) : null;
			}
		}
		finally
		{
			this.active.Remove(paint);
		}
	}

	/// <summary>Draws a paint into <paramref name="canvas"/> (source over) through <paramref name="clip"/>.</summary>
	private void Paint(int paint, Matrix3x2 toCanvas, Clip clip, float[] canvas, int depth)
	{
		ReadOnlySpan<byte> d = this.table.Data.Span;
		if (paint < 0 || paint >= d.Length || depth > ColorPaintTable.MaxDepth || clip.IsEmpty || !this.active.Add(paint))
		{
			return;
		}

		try
		{
			this.PaintCore(d, paint, toCanvas, clip, canvas, depth);
		}
		catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
		{
			// A malformed paint draws nothing.
		}
		finally
		{
			this.active.Remove(paint);
		}
	}

	private void PaintCore(ReadOnlySpan<byte> d, int paint, Matrix3x2 toCanvas, Clip clip, float[] canvas, int depth)
	{
		int format = d[paint];
		FontVariation? v = this.face.Variation;
		switch (format)
		{
			case 1:
			{
				int n = d[paint + 1];
				uint first = BigEndian.U32(d, paint + 2);
				for (int i = 0; i < n; i++)
				{
					this.Paint(this.table.GetLayer(first + (long)i), toCanvas, clip, canvas, depth + 1);
				}

				break;
			}

			case 2:
			case 3:
			{
				uint b = format == 3 ? BigEndian.U32(d, paint + 5) : 0xFFFFFFFF;
				float alpha = (BigEndian.I16(d, paint + 3) + this.table.Delta(b, 0, v)) / 16384F;
				Vector4 color = this.Color(BigEndian.U16(d, paint + 1), alpha);
				this.Fill(canvas, clip, color);
				break;
			}

			case 4:
			case 5:
			case 6:
			case 7:
			case 8:
			case 9:
				this.FillGradient(d, paint, format, toCanvas, clip, canvas);
				break;
			case 10:
			{
				Clip glyphClip = this.GlyphClip(BigEndian.U16(d, paint + 4), toCanvas, clip);
				this.Paint(this.table.Off24(d, paint, paint + 1), toCanvas, glyphClip, canvas, depth + 1);
				break;
			}

			case 11:
			{
				int glyph = BigEndian.U16(d, paint + 1);
				if (this.table.TryGetPaint(glyph, out int other))
				{
					Clip c = this.table.TryGetClipBox(glyph, v, out RectangleF box) ? clip.Intersect(this.RectangleClip(box, toCanvas)) : clip;
					this.Paint(other, toCanvas, c, canvas, depth + 1);
				}

				break;
			}

			case 32:
			{
				int source = this.table.Off24(d, paint, paint + 1);
				int mode = d[paint + 4];
				int backdrop = this.table.Off24(d, paint, paint + 5);
				var back = new float[canvas.Length];
				var front = new float[canvas.Length];
				this.Paint(backdrop, toCanvas, clip, back, depth + 1);
				this.Paint(source, toCanvas, clip, front, depth + 1);
				Composite(front, back, mode);
				for (int i = 0; i < canvas.Length; i += 4)
				{
					float a = back[i + 3];
					if (a != 0 || back[i] != 0 || back[i + 1] != 0 || back[i + 2] != 0)
					{
						float k = 1 - a;
						canvas[i] = back[i] + (canvas[i] * k);
						canvas[i + 1] = back[i + 1] + (canvas[i + 1] * k);
						canvas[i + 2] = back[i + 2] + (canvas[i + 2] * k);
						canvas[i + 3] = a + (canvas[i + 3] * k);
					}
				}

				break;
			}

			default:
				if (this.GetTransform(d, paint, format) is { } m)
				{
					this.Paint(this.table.Off24(d, paint, paint + 1), m * toCanvas, clip, canvas, depth + 1);
				}

				break;
		}
	}

	/// <summary>The straight (not premultiplied) color of a palette entry with an alpha (0xFFFF: the text color).</summary>
	private Vector4 StraightColor(int index, float alpha)
	{
		uint argb = index == ColorPaintTable.ForegroundIndex ? this.foreground
			: index < this.palette.Length ? this.palette[index]
			: 0u;
		return new Vector4(((argb >> 16) & 0xFF) / 255F, ((argb >> 8) & 0xFF) / 255F, (argb & 0xFF) / 255F, ((argb >> 24) / 255F) * Clamp01(alpha));
	}

	/// <summary>The premultiplied color of a palette entry with an alpha (0xFFFF: the text color).</summary>
	private Vector4 Color(int index, float alpha)
	{
		uint argb = index == ColorPaintTable.ForegroundIndex ? this.foreground
			: index < this.palette.Length ? this.palette[index]
			: 0u;
		float a = ((argb >> 24) / 255F) * Clamp01(alpha);
		return new Vector4(((argb >> 16) & 0xFF) / 255F * a, ((argb >> 8) & 0xFF) / 255F * a, (argb & 0xFF) / 255F * a, a);
	}

	private void Fill(float[] canvas, Clip clip, Vector4 color)
	{
		if (color.W <= 0)
		{
			return;
		}

		Rectangle r = clip.Bounds;
		for (int y = r.Top; y < r.Bottom; y++)
		{
			for (int x = r.Left; x < r.Right; x++)
			{
				int i = (y * this.width) + x;
				float k = clip.Coverage(i);
				if (k > 0)
				{
					Over(canvas, i * 4, color * k);
				}
			}
		}
	}

	private static void Over(float[] canvas, int i, Vector4 c)
	{
		float k = 1 - c.W;
		canvas[i] = c.X + (canvas[i] * k);
		canvas[i + 1] = c.Y + (canvas[i + 1] * k);
		canvas[i + 2] = c.Z + (canvas[i + 2] * k);
		canvas[i + 3] = c.W + (canvas[i + 3] * k);
	}

	private void FillGradient(ReadOnlySpan<byte> d, int paint, int format, Matrix3x2 toCanvas, Clip clip, float[] canvas)
	{
		bool variable = (format & 1) != 0;
		ColorLine? line = this.ReadColorLine(d, this.table.Off24(d, paint, paint + 1), variable);
		if (line is null || !Matrix3x2.Invert(toCanvas, out Matrix3x2 toPaint))
		{
			return;
		}

		int kind = format >> 1; // 2 linear, 3 radial, 4 sweep
		int baseAt = kind == 4 ? paint + 12 : paint + 16;
		uint b = variable ? BigEndian.U32(d, baseAt) : 0xFFFFFFFF;
		float Fw(int at, int field) => this.ReadFWord(at, field, b);
		float Uw(int at, int field) => BigEndian.U16(this.table.Data.Span, at) + this.table.Delta(b, field, this.face.Variation);
		float F2(int at, int field) => this.ReadF2(at, field, b);

		Func<Vector2, float> evaluate;
		if (kind == 2)
		{
			Vector2 p0 = new(Fw(paint + 4, 0), Fw(paint + 6, 1));
			Vector2 p1 = new(Fw(paint + 8, 2), Fw(paint + 10, 3));
			Vector2 p2 = new(Fw(paint + 12, 4), Fw(paint + 14, 5));

			// The gradient runs from p0 along the projection of p0p1 on the normal of p0p2.
			Vector2 n = new(-(p2.Y - p0.Y), p2.X - p0.X);
			float nn = Vector2.Dot(n, n);
			Vector2 end = nn > 0 ? p0 + (n * (Vector2.Dot(p1 - p0, n) / nn)) : p1;
			Vector2 axis = end - p0;
			float length = Vector2.Dot(axis, axis);
			if (!(length > 0))
			{
				return;
			}

			evaluate = p => Vector2.Dot(p - p0, axis) / length;
		}
		else if (kind == 3)
		{
			Vector2 c0 = new(Fw(paint + 4, 0), Fw(paint + 6, 1));
			float r0 = Uw(paint + 8, 2);
			Vector2 c1 = new(Fw(paint + 10, 3), Fw(paint + 12, 4));
			float r1 = Uw(paint + 14, 5);
			Vector2 cd = c1 - c0;
			float dr = r1 - r0;
			float a = Vector2.Dot(cd, cd) - (dr * dr);
			evaluate = p =>
			{
				// |p - c(t)| = r(t), c(t) = c0 + t cd, r(t) = r0 + t dr: the largest t with r(t) >= 0.
				Vector2 pd = p - c0;
				float bb = Vector2.Dot(pd, cd) + (r0 * dr);
				float cc = Vector2.Dot(pd, pd) - (r0 * r0);
				if (Math.Abs(a) < 1e-6F)
				{
					if (Math.Abs(bb) < 1e-9F)
					{
						return float.NaN;
					}

					float t = cc / (2 * bb);
					return r0 + (t * dr) >= 0 ? t : float.NaN;
				}

				float disc = (bb * bb) - (a * cc);
				if (disc < 0)
				{
					return float.NaN;
				}

				float sq = MathF.Sqrt(disc);
				float t1 = (bb + sq) / a, t2 = (bb - sq) / a;
				float hi = Math.Max(t1, t2), lo = Math.Min(t1, t2);
				return r0 + (hi * dr) >= 0 ? hi : r0 + (lo * dr) >= 0 ? lo : float.NaN;
			};
		}
		else
		{
			Vector2 center = new(Fw(paint + 4, 0), Fw(paint + 6, 1));

			// The angles are stored with a bias of 1.0 (180 degrees), so that 360 degrees can be encoded.
			float start = (F2(paint + 8, 2) + 1F) * 180F, endAngle = (F2(paint + 10, 3) + 1F) * 180F;
			float span = endAngle - start;
			if (span == 0)
			{
				return;
			}

			evaluate = p =>
			{
				float angle = MathF.Atan2(p.Y - center.Y, p.X - center.X) * (180F / MathF.PI);
				if (angle < 0)
				{
					angle += 360F;
				}

				return (angle - start) / span;
			};
		}

		Rectangle r = clip.Bounds;
		for (int y = r.Top; y < r.Bottom; y++)
		{
			for (int x = r.Left; x < r.Right; x++)
			{
				int i = (y * this.width) + x;
				float k = clip.Coverage(i);
				if (k <= 0)
				{
					continue;
				}

				Vector2 p = Vector2.Transform(new Vector2(x + PixelCenter, y + PixelCenter), toPaint);
				float t = evaluate(p);
				if (float.IsNaN(t))
				{
					continue;
				}

				Vector4 c = line.Evaluate(t);
				if (c.W > 0)
				{
					Over(canvas, i * 4, c * k);
				}
			}
		}
	}

	private ColorLine? ReadColorLine(ReadOnlySpan<byte> d, int line, bool variable)
	{
		if (line < 0 || !BigEndian.InRange(d, line, 3))
		{
			return null;
		}

		FontVariation? v = this.face.Variation;
		int extend = d[line];
		int count = BigEndian.U16(d, line + 1);
		int size = variable ? 10 : 6;
		var offsets = new float[count];
		var colors = new Vector4[count];
		int n = 0;
		for (int i = 0; i < count; i++)
		{
			int s = line + 3 + (size * i);
			if (!BigEndian.InRange(d, s, size))
			{
				break;
			}

			uint b = variable ? BigEndian.U32(d, s + 6) : 0xFFFFFFFF;
			offsets[n] = (BigEndian.I16(d, s) + this.table.Delta(b, 0, v)) / 16384F;
			float alpha = (BigEndian.I16(d, s + 4) + this.table.Delta(b, 1, v)) / 16384F;
			colors[n] = this.StraightColor(BigEndian.U16(d, s + 2), alpha);
			n++;
		}

		if (n == 0)
		{
			return null;
		}

		if (n < count)
		{
			Array.Resize(ref offsets, n);
			Array.Resize(ref colors, n);
		}

		SortStops(offsets, colors);
		return new ColorLine(offsets, colors, extend);
	}

	/// <summary>
	/// Sorts the stops by offset in place, stable: stops at the same offset keep their order (a hard color change).
	/// Stop lists are short and usually sorted already, so an insertion sort allocates nothing.
	/// </summary>
	private static void SortStops(float[] offsets, Vector4[] colors)
	{
		if (offsets.Length > 64)
		{
			// A pathological table: O(n log n) by (offset, original index), which makes the unstable Array.Sort stable.
			var order = new int[offsets.Length];
			for (int i = 0; i < order.Length; i++)
			{
				order[i] = i;
			}

			float[] keys = (float[])offsets.Clone();
			Array.Sort(order, (x, y) =>
			{
				int c = keys[x].CompareTo(keys[y]);
				return c != 0 ? c : x.CompareTo(y);
			});
			Vector4[] original = (Vector4[])colors.Clone();
			for (int i = 0; i < order.Length; i++)
			{
				offsets[i] = keys[order[i]];
				colors[i] = original[order[i]];
			}

			return;
		}

		for (int i = 1; i < offsets.Length; i++)
		{
			float o = offsets[i];
			Vector4 c = colors[i];
			int j = i - 1;
			while (j >= 0 && offsets[j].CompareTo(o) > 0)
			{
				offsets[j + 1] = offsets[j];
				colors[j + 1] = colors[j];
				j--;
			}

			offsets[j + 1] = o;
			colors[j + 1] = c;
		}
	}

	/// <summary>The coverage of a glyph outline (mapped by <paramref name="toCanvas"/>) within <paramref name="clip"/>.</summary>
	private Clip GlyphClip(int glyph, Matrix3x2 toCanvas, Clip clip)
	{
		GlyphOutline outline = this.face.GetGlyphOutline(glyph);
		if (outline.IsEmpty)
		{
			return Clip.Empty(this.width, this.height);
		}

		this.figures.Clear();
		this.sink.Reset(this.figures, Tolerance);
		outline.Replay(this.sink, toCanvas);
		this.sink.Finish();
		return clip.Intersect(this.Rasterize(this.figures));
	}

	private Clip RectangleClip(RectangleF box, Matrix3x2 toCanvas)
	{
		this.figures.Clear();
		this.figures.BeginFigure();
		foreach (Vector2 p in new[] { new Vector2(box.Left, box.Top), new Vector2(box.Right, box.Top), new Vector2(box.Right, box.Bottom), new Vector2(box.Left, box.Bottom) })
		{
			Vector2 q = Vector2.Transform(p, toCanvas);
			this.figures.Add(new PointF(q.X, q.Y));
		}

		this.figures.EndFigure(true);
		return this.Rasterize(this.figures);
	}

	private Clip Rasterize(Polylines lines)
	{
		var coverage = new byte[this.width * this.height];
		var target = new CoverageSink(coverage, this.width);
		this.rasterizer.Rasterize(lines, FillRule.NonZero, new Rectangle(0, 0, this.width, this.height), true, PixelCenter, ref target);
		return Clip.FromCoverage(coverage, this.width, this.height);
	}

	/// <summary>Composites <paramref name="source"/> onto <paramref name="backdrop"/> (premultiplied) with a COLR composite mode.</summary>
	private static void Composite(float[] source, float[] backdrop, int mode)
	{
		for (int i = 0; i < source.Length; i += 4)
		{
			var s = new Vector4(source[i], source[i + 1], source[i + 2], source[i + 3]);
			var b = new Vector4(backdrop[i], backdrop[i + 1], backdrop[i + 2], backdrop[i + 3]);
			Vector4 r = CompositeOne(s, b, mode);
			backdrop[i] = r.X;
			backdrop[i + 1] = r.Y;
			backdrop[i + 2] = r.Z;
			backdrop[i + 3] = r.W;
		}
	}

	private static Vector4 CompositeOne(Vector4 s, Vector4 b, int mode)
	{
		float sa = s.W, ba = b.W;
		switch (mode)
		{
			case 0: return Vector4.Zero;
			case 1: return s;
			case 2: return b;
			case 3: return s + (b * (1 - sa));
			case 4: return b + (s * (1 - ba));
			case 5: return s * ba;
			case 6: return b * sa;
			case 7: return s * (1 - ba);
			case 8: return b * (1 - sa);
			case 9: return new Vector4(Vector3Of(s * ba) + Vector3Of(b * (1 - sa)), ba);
			case 10: return new Vector4(Vector3Of(b * sa) + Vector3Of(s * (1 - ba)), sa);
			case 11: return (s * (1 - ba)) + (b * (1 - sa));
			case 12: return Vector4.Min(s + b, Vector4.One);
		}

		if (mode is < 13 or > 27)
		{
			// An unknown mode: source over.
			return s + (b * (1 - sa));
		}

		// The W3C blend modes: Cs' = (1 - ab) Cs + (1 - as) Cb + as ab B(Cb, Cs), on unpremultiplied colors.
		Vector3 cs = sa > 0 ? Vector3Of(s) / sa : Vector3.Zero;
		Vector3 cb = ba > 0 ? Vector3Of(b) / ba : Vector3.Zero;
		Vector3 blended = mode switch
		{
			24 => SetLum(SetSat(cs, Sat(cb)), Lum(cb)),
			25 => SetLum(SetSat(cb, Sat(cs)), Lum(cb)),
			26 => SetLum(cs, Lum(cb)),
			27 => SetLum(cb, Lum(cs)),
			_ => new Vector3(Separable(cb.X, cs.X, mode), Separable(cb.Y, cs.Y, mode), Separable(cb.Z, cs.Z, mode)),
		};

		Vector3 color = (Vector3Of(s) * (1 - ba)) + (Vector3Of(b) * (1 - sa)) + (blended * (sa * ba));
		return new Vector4(color, sa + ba - (sa * ba));
	}

	private static Vector3 Vector3Of(Vector4 v) => new(v.X, v.Y, v.Z);

	private static float Separable(float cb, float cs, int mode)
	{
		switch (mode)
		{
			case 13: return cb + cs - (cb * cs);
			case 14: return HardLight(cs, cb);
			case 15: return Math.Min(cb, cs);
			case 16: return Math.Max(cb, cs);
			case 17: return cb == 0 ? 0 : cs >= 1 ? 1 : Math.Min(1, cb / (1 - cs));
			case 18: return cb >= 1 ? 1 : cs <= 0 ? 0 : 1 - Math.Min(1, (1 - cb) / cs);
			case 19: return HardLight(cb, cs);
			case 20:
			{
				if (cs <= 0.5F)
				{
					return cb - ((1 - (2 * cs)) * cb * (1 - cb));
				}

				float dd = cb <= 0.25F ? ((((16 * cb) - 12) * cb) + 4) * cb : MathF.Sqrt(cb);
				return cb + (((2 * cs) - 1) * (dd - cb));
			}

			case 21: return Math.Abs(cb - cs);
			case 22: return cb + cs - (2 * cb * cs);
			case 23: return cb * cs;
			default: return cs;
		}

		// Overlay is hard light with the layers swapped.
		static float HardLight(float b, float s) => s <= 0.5F ? b * 2 * s : b + ((2 * s) - 1) - (b * ((2 * s) - 1));
	}

	private static float Lum(Vector3 c) => (0.3F * c.X) + (0.59F * c.Y) + (0.11F * c.Z);

	private static Vector3 ClipColor(Vector3 c)
	{
		float l = Lum(c);
		float n = Math.Min(c.X, Math.Min(c.Y, c.Z));
		float x = Math.Max(c.X, Math.Max(c.Y, c.Z));
		if (n < 0)
		{
			c = new Vector3(l) + ((c - new Vector3(l)) * l / (l - n));
		}

		if (x > 1)
		{
			c = new Vector3(l) + ((c - new Vector3(l)) * (1 - l) / (x - l));
		}

		return c;
	}

	private static Vector3 SetLum(Vector3 c, float l) => ClipColor(c + new Vector3(l - Lum(c)));

	private static float Sat(Vector3 c) => Math.Max(c.X, Math.Max(c.Y, c.Z)) - Math.Min(c.X, Math.Min(c.Y, c.Z));

	private static Vector3 SetSat(Vector3 c, float s)
	{
		float max = Math.Max(c.X, Math.Max(c.Y, c.Z));
		float min = Math.Min(c.X, Math.Min(c.Y, c.Z));
		if (max <= min)
		{
			return Vector3.Zero;
		}

		float Scale(float v) => v == max ? s : v == min ? 0 : (v - min) * s / (max - min);
		return new Vector3(Scale(c.X), Scale(c.Y), Scale(c.Z));
	}

	/// <summary>A clip: coverage per canvas pixel (null: all covered) and the bounds of the covered pixels.</summary>
	private readonly struct Clip
	{
		private readonly byte[]? coverage;

		private Clip(byte[]? coverage, Rectangle bounds)
		{
			this.coverage = coverage;
			this.Bounds = bounds;
		}

		public Rectangle Bounds { get; }

		public bool IsEmpty => this.Bounds.Width <= 0 || this.Bounds.Height <= 0;

		public static Clip All(int width, int height) => new(null, new Rectangle(0, 0, width, height));

		public static Clip Empty(int width, int height) => new(new byte[width * height], Rectangle.Empty);

		public static Clip FromCoverage(byte[] coverage, int width, int height)
		{
			int minX = width, minY = height, maxX = -1, maxY = -1;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					if (coverage[(y * width) + x] != 0)
					{
						minX = Math.Min(minX, x);
						maxX = Math.Max(maxX, x);
						minY = Math.Min(minY, y);
						maxY = Math.Max(maxY, y);
					}
				}
			}

			return maxX < 0 ? new Clip(coverage, Rectangle.Empty) : new Clip(coverage, Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1));
		}

		public float Coverage(int i) => this.coverage is null ? 1F : this.coverage[i] / 255F;

		public Clip Intersect(Clip other)
		{
			if (this.coverage is null)
			{
				return new Clip(other.coverage, Rectangle.Intersect(this.Bounds, other.Bounds));
			}

			if (other.coverage is null)
			{
				return new Clip(this.coverage, Rectangle.Intersect(this.Bounds, other.Bounds));
			}

			Rectangle r = Rectangle.Intersect(this.Bounds, other.Bounds);
			var result = new byte[this.coverage.Length];
			for (int i = 0; i < result.Length; i++)
			{
				result[i] = (byte)(((this.coverage[i] * other.coverage[i]) + 127) / 255);
			}

			return new Clip(result, r);
		}
	}

	private readonly struct CoverageSink : ICoverageSink
	{
		private readonly byte[] coverage;
		private readonly int width;

		public CoverageSink(byte[] coverage, int width)
		{
			this.coverage = coverage;
			this.width = width;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> values) => values.CopyTo(this.coverage.AsSpan((y * this.width) + x, values.Length));

		public void Run(int y, int x, int length, byte value) => this.coverage.AsSpan((y * this.width) + x, length).Fill(value);
	}

	/// <summary>
	/// A color line: stops sorted by offset and an extend mode. Colors are interpolated straight (not premultiplied) and
	/// premultiplied after, as Chromium (Skia) draws them: a transparent stop keeps its hue.
	/// </summary>
	private sealed class ColorLine
	{
		private readonly float[] offsets;
		private readonly Vector4[] colors;
		private readonly int extend;

		public ColorLine(float[] offsets, Vector4[] colors, int extend)
		{
			this.offsets = offsets;
			this.colors = colors;
			this.extend = extend;
		}

		public Vector4 Evaluate(float t)
		{
			float first = this.offsets[0], last = this.offsets[^1];
			float span = last - first;
			if (span > 0)
			{
				// Repeat and reflect over the range of the stops; pad clamps to it.
				float u = (t - first) / span;
				if (this.extend == 1)
				{
					u -= MathF.Floor(u);
				}
				else if (this.extend == 2)
				{
					u = Math.Abs(u) % 2F;
					if (u > 1)
					{
						u = 2 - u;
					}
				}

				t = first + (Math.Min(Math.Max(u, 0), 1) * span);
			}

			if (t <= first)
			{
				return Premultiply(this.colors[0]);
			}

			if (t >= last)
			{
				return Premultiply(this.colors[^1]);
			}

			int i = 1;
			while (i < this.offsets.Length - 1 && this.offsets[i] < t)
			{
				i++;
			}

			float a = this.offsets[i - 1], b = this.offsets[i];
			float k = b > a ? (t - a) / (b - a) : 1;
			return Premultiply(Vector4.Lerp(this.colors[i - 1], this.colors[i], k));
		}

		private static Vector4 Premultiply(Vector4 c) => new(c.X * c.W, c.Y * c.W, c.Z * c.W, c.W);
	}
}
