// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>
/// The raster operation compositor shared by the metafile players. GDI+ has no ROP2 or ternary ROPs, so operations
/// that depend on the destination are emulated per pixel: the pattern (brush or pen) and the source are rendered into
/// temporary layers covering the affected device pixels, the destination pixels are read straight from the pixel
/// buffer the graphics draws into, the truth table combines them, and the changed pixels are drawn back (under the
/// current clip, blended by the coverage of the antialiased edges).
/// </summary>
/// <remarks>
/// Limits: the destination is always readable on the engine (a <see cref="Graphics"/> draws into the pixel buffer of
/// its image); the fallback to plain copies when it is not is kept for safety. Results are computed in 24-bit RGB as
/// in GDI; a pixel the operation leaves unchanged keeps its alpha (so mask-and-paint idioms keep a transparent
/// background transparent), a changed pixel becomes opaque.
/// </remarks>
internal sealed class MetafileCompositor
{
	private readonly Graphics graphics;
	private readonly Action<string> warn;

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileCompositor"/> class.
	/// </summary>
	/// <param name="graphics">The target graphics.</param>
	/// <param name="warn">Receives the warnings.</param>
	public MetafileCompositor(Graphics graphics, Action<string> warn)
	{
		this.graphics = graphics;
		this.warn = warn;
		this.Target = graphics.TargetBuffer;
	}

	/// <summary>Gets the pixels of the target, which can be read, or <c>null</c>.</summary>
	public PixelBuffer? Target { get; }

	/// <summary>Draws a path with a binary raster operation. Returns <c>false</c> when the destination is not readable.</summary>
	/// <param name="path">The path, in the coordinates of <paramref name="transform"/>.</param>
	/// <param name="brush">The brush that fills the path, or <c>null</c>.</param>
	/// <param name="pen">The pen that outlines the path when there is no brush.</param>
	/// <param name="rop2">The ROP2 code (1-16).</param>
	/// <param name="transform">The mapping of the path coordinates to device pixels.</param>
	/// <returns><c>false</c> when the operation needs the destination and it is not readable.</returns>
	public bool CompositeRop2(GraphicsPath path, Brush? brush, Pen? pen, int rop2, Matrix3x2 transform)
	{
		bool usesDestination = WmfRasterOps.Rop2UsesDestination(rop2);
		if (usesDestination && this.Target is null)
		{
			return false;
		}

		RectangleF bounds;
		using (Matrix matrix = new(transform))
		{
			bounds = path.GetBounds(matrix);
		}

		float scale = MathF.Max(new Vector2(transform.M11, transform.M12).Length(), new Vector2(transform.M21, transform.M22).Length());
		float margin = 2 + (pen is null ? 0 : pen.Width * scale);
		bounds.Inflate(margin, margin);
		if (!this.TryGetLayerRect(bounds, out Rectangle rect))
		{
			return true;
		}

		using Bitmap layer = this.CreateLayer(rect, transform, out Graphics layerGraphics);
		using (layerGraphics)
		{
			if (brush is not null)
			{
				layerGraphics.FillPath(brush, path);
			}
			else if (pen is not null)
			{
				layerGraphics.DrawPath(pen, path);
			}
		}

		int[] p = WmfRaster.ReadPixels(layer, new Rectangle(0, 0, rect.Width, rect.Height));
		int[]? d = usesDestination ? this.ReadTarget(rect) : null;
		for (int i = 0; i < p.Length; i++)
		{
			int coverage = (int)((uint)p[i] >> 24);
			if (coverage == 0)
			{
				continue;
			}

			int dst = d?[i] ?? 0;
			int result = WmfRasterOps.Binary(rop2, p[i], dst);
			p[i] = d is not null && result == (dst & 0xFFFFFF) ? 0 : (coverage << 24) | result;
		}

		this.WriteBack(rect, p);
		return true;
	}

	/// <summary>
	/// Draws a bitmap and/or a pattern brush into a parallelogram with a ternary raster operation.
	/// </summary>
	/// <param name="parallelogram">The upper-left, upper-right and lower-left corners, in the coordinates of <paramref name="transform"/>.</param>
	/// <param name="source">The source bitmap, or <c>null</c>.</param>
	/// <param name="sourceRect">The source rectangle in pixels of <paramref name="source"/>.</param>
	/// <param name="rop">The ternary truth table.</param>
	/// <param name="attributes">The attributes used to draw the source.</param>
	/// <param name="pattern">The pattern (the selected brush), or <c>null</c>; the caller owns it.</param>
	/// <param name="background">The background colour under the pattern.</param>
	/// <param name="transform">The mapping of the coordinates to device pixels.</param>
	/// <returns><c>false</c> when the destination is needed but not readable.</returns>
	public bool CompositeRop3(PointF[] parallelogram, Bitmap? source, RectangleF sourceRect, int rop, ImageAttributes? attributes, Brush? pattern, Color background, Matrix3x2 transform)
	{
		bool usesDestination = WmfRasterOps.UsesDestination(rop);
		bool usesPattern = WmfRasterOps.UsesPattern(rop);
		if (usesDestination && this.Target is null)
		{
			return false;
		}

		Vector2 a = Vector2.Transform(new Vector2(parallelogram[0].X, parallelogram[0].Y), transform);
		Vector2 b = Vector2.Transform(new Vector2(parallelogram[1].X, parallelogram[1].Y), transform);
		Vector2 c = Vector2.Transform(new Vector2(parallelogram[2].X, parallelogram[2].Y), transform);
		Vector2 e = b + c - a;
		RectangleF bounds = RectangleF.FromLTRB(
			MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, e.X)),
			MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, e.Y)),
			MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, e.X)),
			MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, e.Y)));
		bounds.Inflate(1, 1);
		if (!this.TryGetLayerRect(bounds, out Rectangle rect))
		{
			return true;
		}

		Rectangle whole = new(0, 0, rect.Width, rect.Height);
		PointF[] quad = Quad(parallelogram);

		// Coverage: the source (opaque except the skipped pixels of RLE bitmaps), or the parallelogram itself.
		int[] s;
		using (Bitmap layer = this.CreateLayer(rect, transform, out Graphics g))
		{
			using (g)
			{
				if (source is not null)
				{
					g.DrawImage(source, parallelogram, sourceRect, GraphicsUnit.Pixel, attributes);
				}
				else
				{
					using SolidBrush white = new(Color.White);
					g.FillPolygon(white, quad);
				}
			}

			s = WmfRaster.ReadPixels(layer, whole);
		}

		int[]? p = null;
		if (usesPattern)
		{
			using Bitmap layer = this.CreateLayer(rect, transform, out Graphics g);
			using (g)
			{
				using (SolidBrush back = new(background))
				{
					g.FillPolygon(back, quad);
				}

				if (pattern is not null)
				{
					g.FillPolygon(pattern, quad);
				}
			}

			p = WmfRaster.ReadPixels(layer, whole);
		}

		int[]? d = usesDestination ? this.ReadTarget(rect) : null;
		for (int i = 0; i < s.Length; i++)
		{
			int coverage = (int)((uint)s[i] >> 24);
			if (coverage == 0)
			{
				continue;
			}

			int dst = d?[i] ?? 0;
			int result = WmfRasterOps.Ternary(rop, p?[i] ?? 0, s[i], dst);
			s[i] = d is not null && result == (dst & 0xFFFFFF) ? 0 : (coverage << 24) | result;
		}

		this.WriteBack(rect, s);
		return true;
	}

	/// <summary>
	/// Flood fill (FLOODFILL, EXTFLOODFILL): fills with a brush, from a device pixel, the connected pixels that differ
	/// from a border colour (FLOODFILLBORDER) or that have a colour (FLOODFILLSURFACE). Needs the destination pixels.
	/// </summary>
	/// <param name="sx">The x coordinate of the start pixel.</param>
	/// <param name="sy">The y coordinate of the start pixel.</param>
	/// <param name="color">The RGB colour (0x00rrggbb).</param>
	/// <param name="surface"><c>true</c> to fill the pixels of the colour; <c>false</c> to fill up to the border colour.</param>
	/// <param name="brush">The brush, in the coordinates of <paramref name="transform"/>.</param>
	/// <param name="transform">The mapping of the brush coordinates to device pixels.</param>
	/// <returns><c>false</c> when the destination is not readable.</returns>
	public bool FloodFill(int sx, int sy, int color, bool surface, Brush brush, Matrix3x2 transform)
	{
		if (this.Target is null || this.graphics.BandTop != 0 || this.Target.Height != this.graphics.SurfaceSize.Height)
		{
			// A band of a page does not hold the pixels a flood fill can reach.
			return false;
		}

		int width = this.Target.Width, height = this.Target.Height;
		if (sx < 0 || sy < 0 || sx >= width || sy >= height || (long)width * height > WmfLimits.MaxCompositePixels)
		{
			return true;
		}

		int[] pixels = WmfRaster.ReadPixels(this.Target, new Rectangle(0, 0, width, height));
		bool[] filled = new bool[pixels.Length];
		bool Inside(int i) => !filled[i] && ((pixels[i] & 0xFFFFFF) == color) == surface;
		if (!Inside((sy * width) + sx))
		{
			return true;
		}

		// Scanline fill with an explicit stack.
		int minX = sx, maxX = sx, minY = sy, maxY = sy;
		Stack<(int X, int Y)> stack = new();
		stack.Push((sx, sy));
		while (stack.Count > 0)
		{
			(int x, int y) = stack.Pop();
			int row = y * width;
			if (!Inside(row + x))
			{
				continue;
			}

			int left = x, right = x;
			while (left > 0 && Inside(row + left - 1))
			{
				left--;
			}

			while (right < width - 1 && Inside(row + right + 1))
			{
				right++;
			}

			for (int i = left; i <= right; i++)
			{
				filled[row + i] = true;
			}

			minX = Math.Min(minX, left);
			maxX = Math.Max(maxX, right);
			minY = Math.Min(minY, y);
			maxY = Math.Max(maxY, y);
			foreach (int ny in new[] { y - 1, y + 1 })
			{
				if (ny < 0 || ny >= height)
				{
					continue;
				}

				bool run = false;
				for (int i = left; i <= right; i++)
				{
					bool inside = Inside((ny * width) + i);
					if (inside && !run)
					{
						stack.Push((i, ny));
					}

					run = inside;
				}
			}
		}

		// Paint the brush through the mask.
		Rectangle rect = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
		int[] result;
		using (Bitmap layer = this.CreateLayer(rect, transform, out Graphics g))
		{
			using (g)
			{
				g.SmoothingMode = SmoothingMode.None;
				if (Matrix3x2.Invert(transform, out Matrix3x2 inverse))
				{
					PointF[] corners = new PointF[4];
					Vector2[] device = { new(rect.Left - 1, rect.Top - 1), new(rect.Right + 1, rect.Top - 1), new(rect.Right + 1, rect.Bottom + 1), new(rect.Left - 1, rect.Bottom + 1) };
					for (int i = 0; i < 4; i++)
					{
						Vector2 v = Vector2.Transform(device[i], inverse);
						corners[i] = new PointF(v.X, v.Y);
					}

					g.FillPolygon(brush, corners);
				}
			}

			result = WmfRaster.ReadPixels(layer, new Rectangle(0, 0, rect.Width, rect.Height));
		}

		for (int y = 0; y < rect.Height; y++)
		{
			for (int x = 0; x < rect.Width; x++)
			{
				if (!filled[((y + rect.Y) * width) + x + rect.X])
				{
					result[(y * rect.Width) + x] = 0;
				}
			}
		}

		this.WriteBack(rect, result);
		return true;
	}

	/// <summary>
	/// Returns whether a dashed pen would produce an unreasonable number of dashes along a path (malformed or extreme
	/// coordinates): the path spans more than <paramref name="limit"/> device pixels. Callers then stroke it solid.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="transform">The mapping of the path coordinates to device pixels.</param>
	/// <param name="limit">The largest span, in device pixels, stroked with dashes.</param>
	/// <returns><c>true</c> when the dashes must be dropped.</returns>
	public static bool TooManyDashes(GraphicsPath path, Pen pen, Matrix3x2 transform, float limit = 100_000)
	{
		if (pen.DashStyle == DashStyle.Solid)
		{
			return false;
		}

		RectangleF bounds;
		using (Matrix matrix = new(transform))
		{
			bounds = path.GetBounds(matrix);
		}

		return !(MathCompat.IsFinite(bounds.Width) && MathCompat.IsFinite(bounds.Height)) || bounds.Width + bounds.Height > limit;
	}

	/// <summary>Returns the four corners of a parallelogram given by three.</summary>
	/// <param name="parallelogram">The upper-left, upper-right and lower-left corners.</param>
	/// <returns>The corners in order.</returns>
	public static PointF[] Quad(PointF[] parallelogram)
		=> new[] { parallelogram[0], parallelogram[1], new PointF(parallelogram[1].X + parallelogram[2].X - parallelogram[0].X, parallelogram[1].Y + parallelogram[2].Y - parallelogram[0].Y), parallelogram[2] };

	/// <summary>Clamps device bounds to the target surface; <c>false</c> when nothing is left or it is too large.</summary>
	/// <param name="deviceBounds">The bounds in device pixels.</param>
	/// <param name="rect">Receives the pixel rectangle.</param>
	/// <returns><c>false</c> when nothing is left.</returns>
	public bool TryGetLayerRect(RectangleF deviceBounds, out Rectangle rect)
	{
		Size size = this.graphics.SurfaceSize;
		RectangleF surface = new(0, 0, size.Width, size.Height);
		deviceBounds.Intersect(surface);
		rect = Rectangle.FromLTRB(
			(int)MathF.Floor(deviceBounds.Left),
			(int)MathF.Floor(deviceBounds.Top),
			(int)MathF.Ceiling(deviceBounds.Right),
			(int)MathF.Ceiling(deviceBounds.Bottom));
		rect.Intersect(new Rectangle(0, 0, size.Width, size.Height));
		if (this.Target is { } target)
		{
			// The rows of the image (a band of a page holds some rows of the device).
			rect.Intersect(new Rectangle(0, this.graphics.BandTop, size.Width, target.Height));
		}

		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return false;
		}

		if ((long)rect.Width * rect.Height > WmfLimits.MaxCompositePixels)
		{
			this.warn("Raster operation area too large; skipped.");
			return false;
		}

		return true;
	}

	/// <summary>Creates a transparent layer for a device rectangle, with a mapping translated onto it.</summary>
	/// <param name="rect">The device rectangle.</param>
	/// <param name="transform">The mapping of the drawing coordinates to device pixels.</param>
	/// <param name="layerGraphics">Receives the graphics of the layer; the caller disposes it.</param>
	/// <returns>The layer; the caller disposes it.</returns>
	public Bitmap CreateLayer(Rectangle rect, Matrix3x2 transform, out Graphics layerGraphics)
	{
		Bitmap layer = new(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
		layerGraphics = Graphics.FromImage(layer);
		layerGraphics.SmoothingMode = this.graphics.SmoothingMode;
		layerGraphics.InterpolationMode = this.graphics.InterpolationMode;
		layerGraphics.PixelOffsetMode = this.graphics.PixelOffsetMode;
		layerGraphics.RenderingOrigin = new Point(-rect.X, -rect.Y);
		layerGraphics.TransformElementsCore = transform * Matrix3x2.CreateTranslation(-rect.X, -rect.Y);
		return layer;
	}

	/// <summary>
	/// Draws pixels back onto the target, 1:1 in device pixels, under the current clip. The transform and the modes
	/// of the graphics are restored.
	/// </summary>
	/// <param name="rect">The device rectangle.</param>
	/// <param name="pixels">The ARGB pixels, <c>rect.Width</c> per row.</param>
	public void WriteBack(Rectangle rect, int[] pixels)
	{
		using Bitmap result = WmfRaster.CreateBitmap(rect.Width, rect.Height, pixels);
		CompositingMode compositing = this.graphics.CompositingMode;
		InterpolationMode interpolation = this.graphics.InterpolationMode;
		PixelOffsetMode pixelOffset = this.graphics.PixelOffsetMode;
		Matrix3x2 transform = this.graphics.TransformElementsCore;
		try
		{
			this.graphics.ResetTransform();
			this.graphics.CompositingMode = CompositingMode.SourceOver;
			this.graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
			this.graphics.PixelOffsetMode = PixelOffsetMode.None;
			this.graphics.DrawImage(result, rect, 0, 0, rect.Width, rect.Height, GraphicsUnit.Pixel);
		}
		finally
		{
			this.graphics.CompositingMode = compositing;
			this.graphics.InterpolationMode = interpolation;
			this.graphics.PixelOffsetMode = pixelOffset;
			this.graphics.TransformElementsCore = transform;
		}
	}

	/// <summary>Reads the pixels of a device rectangle of the target (inside the rows of the image).</summary>
	/// <param name="rect">The device rectangle.</param>
	/// <returns>The pixels, <c>rect.Width</c> per row.</returns>
	private int[] ReadTarget(Rectangle rect)
		=> WmfRaster.ReadPixels(this.Target!, new Rectangle(rect.X, rect.Y - this.graphics.BandTop, rect.Width, rect.Height));
}
