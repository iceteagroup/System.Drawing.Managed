// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Pdf.Engine;
using System.Drawing.Pdf.Engine.Rendering;
using System.Numerics;
using PdfMatrix = System.Drawing.Pdf.Engine.Matrix;

namespace System.Drawing.Pdf;

/// <summary>
/// Plays a page of a <see cref="PdfImage"/> on a <see cref="Graphics"/> as vectors (phase 4 of docs/pdf/PLAN.md): the
/// renderer of the PDF engine hands its fills, strokes and clips to this target, which draws them with paths, pens,
/// brushes and clips, so a metafile or PDF recording receives vectors.
/// </summary>
/// <remarks>
/// Device space is the page at <c>scale</c> times 96 dpi; the graphics maps it to the destination. Solid paints are
/// brushes and pens; images are drawn as images; shadings and tiling patterns are rendered in device space into raster
/// islands clipped by the vector outline. Soft masks and blend modes are not applied (Normal, no mask).
/// </remarks>
internal sealed class PdfVectorPlayer : IVectorTarget
{
	/// <summary>The largest raster island, in pixels.</summary>
	private const long MaxIslandPixels = 4L * 1024 * 1024;

	private readonly Graphics graphics;
	private readonly Region baseClip;
	private readonly Dictionary<PaintBitmap, Bitmap> images = new(Engine.ReferenceEqualityComparer.Instance);
	private VectorClip? applied;

	private PdfVectorPlayer(Graphics graphics)
	{
		this.graphics = graphics;
		this.baseClip = graphics.Clip;
	}

	/// <summary>Plays the source rectangle of the active page of a PDF image into a destination parallelogram.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pdf">The PDF image.</param>
	/// <param name="sourceToWorld">Maps source pixels (the page at 96 dpi) to world coordinates.</param>
	/// <param name="source">The source rectangle, normalized, inside the page.</param>
	/// <param name="scale">The device units per source pixel (the resolution of raster islands).</param>
	public static void Play(Graphics graphics, PdfImage pdf, Matrix3x2 sourceToWorld, RectangleF source, float scale)
	{
		GraphicsState state = graphics.Save();
		PdfVectorPlayer? player = null;
		try
		{
			// device space -> world.
			Matrix3x2 deviceToWorld = Matrix3x2.CreateScale(1 / scale) * sourceToWorld;
			using (Drawing2D.Matrix m = new(deviceToWorld))
			{
				graphics.MultiplyTransform(m, MatrixOrder.Prepend);
			}

			RectangleF window = new(source.X * scale, source.Y * scale, source.Width * scale, source.Height * scale);
			graphics.IntersectClip(window);
			player = new PdfVectorPlayer(graphics);
			double toDevice = 96.0 / 72.0 * scale;
			pdf.Play(player, new PdfMatrix(toDevice, 0, 0, toDevice, 0, 0), new PdfRect(window.Left, window.Top, window.Right, window.Bottom));
		}
		finally
		{
			graphics.Restore(state);
			player?.Dispose();
		}
	}

	/// <inheritdoc/>
	public void Fill(RenderPath path, FillRule rule, Paint paint, double alpha, VectorClip? clip, ClipRegion window)
	{
		if (alpha <= 0)
		{
			return;
		}

		this.ApplyClip(clip);
		switch (paint)
		{
			case SolidPaint solid:
				{
					using GraphicsPath gp = ToPath(path, rule, PdfMatrix.Identity);
					using SolidBrush brush = new(ToColor(solid.Rgb, alpha));
					this.graphics.FillPath(brush, gp);
					break;
				}

			case ImagePaint image:
				this.DrawImage(image, alpha);
				break;

			default:
				this.FillRaster(path, rule, paint, alpha, window);
				break;
		}
	}

	/// <inheritdoc/>
	public void Stroke(RenderPath path, PdfMatrix ctm, StrokeStyle style, Paint paint, double alpha, VectorClip? clip, ClipRegion window)
	{
		if (alpha <= 0 || Math.Abs(ctm.Determinant) < 1e-12)
		{
			return;
		}

		this.ApplyClip(clip);
		using Pen pen = CreatePen(style, paint is SolidPaint solid ? ToColor(solid.Rgb, alpha) : Color.Black);
		using GraphicsPath user = ToPath(path, FillRule.NonZero, ctm.Invert());
		Matrix3x2 userToDevice = ToMatrix3x2(ctm);
		if (paint is SolidPaint)
		{
			// The pen is in user space, transformed by the CTM, as in PDF (8.5.3.1) and GDI+.
			GraphicsState state = this.graphics.Save();
			try
			{
				using (Drawing2D.Matrix m = new(userToDevice))
				{
					this.graphics.MultiplyTransform(m, MatrixOrder.Prepend);
				}

				this.graphics.DrawPath(pen, user);
			}
			finally
			{
				this.graphics.Restore(state);
			}

			return;
		}

		// Another paint: the outline of the stroke, in device space, is filled.
		using (Drawing2D.Matrix m = new(userToDevice))
		{
			user.Widen(pen, m);
		}

		RenderPath outline = new();
		FromPath(user, outline);

		this.FillRaster(outline, FillRule.NonZero, paint, alpha, window);
	}

	private static Pen CreatePen(StrokeStyle style, Color color)
	{
		// A zero width is the thinnest line the device can draw (8.4.3.2): a GDI+ pen of width 0 is one device pixel.
		float width = (float)Math.Max(0, style.Width);
		Pen pen = new(color, width)
		{
			LineJoin = style.Join switch { 1 => LineJoin.Round, 2 => LineJoin.Bevel, _ => LineJoin.MiterClipped },
			MiterLimit = (float)Math.Max(1, style.MiterLimit),
		};
		LineCap cap = style.Cap switch { 1 => LineCap.Round, 2 => LineCap.Square, _ => LineCap.Flat };
		pen.SetLineCap(cap, cap, style.Cap == 1 ? DashCap.Round : DashCap.Flat);

		double[]? dash = style.Dash;
		if (dash is { Length: > 0 } && width > 0 && dash.Any(d => d > 0))
		{
			// GDI+ dashes are in units of the pen width; an odd array repeats (8.4.3.6).
			IEnumerable<double> lengths = dash.Length % 2 == 1 ? dash.Concat(dash) : dash;
			pen.DashPattern = lengths.Select(d => (float)Math.Max(d / width, 0.001)).ToArray();
			pen.DashOffset = (float)(style.DashPhase / width);
		}

		return pen;
	}

	private static Color ToColor(int rgb, double alpha)
		=> Color.FromArgb((int)Math.Round(Math.Min(1, alpha) * 255), (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

	private static Matrix3x2 ToMatrix3x2(PdfMatrix m)
		=> new((float)m.A, (float)m.B, (float)m.C, (float)m.D, (float)m.E, (float)m.F);

	private static GraphicsPath ToPath(RenderPath path, FillRule rule, PdfMatrix matrix)
	{
		PathBuilder builder = new(rule == FillRule.EvenOdd ? FillMode.Alternate : FillMode.Winding);
		path.Walk(builder, matrix);
		return builder.Path;
	}

	private static void FromPath(GraphicsPath path, RenderPath target)
	{
		PointF[] points = path.PathPoints;
		byte[] types = path.PathTypes;
		for (int i = 0; i < points.Length; i++)
		{
			PathPointType type = (PathPointType)(types[i] & (byte)PathPointType.PathTypeMask);
			if (type == PathPointType.Start)
			{
				target.MoveTo(points[i].X, points[i].Y);
			}
			else if (type == PathPointType.Bezier && i + 2 < points.Length)
			{
				target.CurveTo(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y);
				i += 2;
			}
			else
			{
				target.LineTo(points[i].X, points[i].Y);
			}

			if ((types[i] & (byte)PathPointType.CloseSubpath) != 0)
			{
				target.Close();
			}
		}
	}

	/// <summary>Brings the clip of the graphics to the base clip intersected with the vector clipping paths.</summary>
	private void ApplyClip(VectorClip? clip)
	{
		if (ReferenceEquals(clip, this.applied))
		{
			return;
		}

		this.graphics.Clip = this.baseClip;
		Stack<VectorClip> chain = new();
		for (VectorClip? c = clip; c != null; c = c.Parent)
		{
			chain.Push(c);
		}

		foreach (VectorClip c in chain)
		{
			using GraphicsPath gp = ToPath(c.Path, c.Rule, PdfMatrix.Identity);
			this.graphics.SetClip(gp, CombineMode.Intersect);
		}

		this.applied = clip;
	}

	/// <summary>Draws the bitmap of an image paint into its parallelogram.</summary>
	private void DrawImage(ImagePaint paint, double alpha)
	{
		PaintBitmap source = paint.Bitmap;
		if (!this.images.TryGetValue(source, out Bitmap? bitmap))
		{
			// A JPEG image stays an undecoded JPEG bitmap, which a PDF page embeds as it is.
			bitmap = FromJpeg(source) ?? ToBitmap(source.Pixels, source.Width, source.Height);
			this.images[source] = bitmap;
		}

		PdfMatrix imageToDevice = paint.DeviceToImage.Invert();
		PdfPoint ul = imageToDevice.Transform(0, 0), ur = imageToDevice.Transform(source.Width, 0), ll = imageToDevice.Transform(0, source.Height);
		PointF[] destination = [new((float)ul.X, (float)ul.Y), new((float)ur.X, (float)ur.Y), new((float)ll.X, (float)ll.Y)];
		RectangleF all = new(0, 0, source.Width, source.Height);
		if (alpha >= 1)
		{
			this.graphics.DrawImage(bitmap, destination, all, GraphicsUnit.Pixel);
			return;
		}

		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)alpha });
		this.graphics.DrawImage(bitmap, destination, all, GraphicsUnit.Pixel, attributes);
	}

	/// <summary>
	/// Fills a path with a paint sampled in device space: a raster island over the visible bounds of the path, drawn
	/// clipped by the path.
	/// </summary>
	private void FillRaster(RenderPath path, FillRule rule, Paint paint, double alpha, ClipRegion window)
	{
		if (!path.GetBounds(out double x0, out double y0, out double x1, out double y1))
		{
			return;
		}

		int left = (int)Math.Floor(Math.Max(x0, window.X0)), top = (int)Math.Floor(Math.Max(y0, window.Y0));
		int right = (int)Math.Ceiling(Math.Min(x1, window.X1)), bottom = (int)Math.Ceiling(Math.Min(y1, window.Y1));
		if (right <= left || bottom <= top)
		{
			return;
		}

		// Large islands are sampled every step device units.
		long area = (long)(right - left) * (bottom - top);
		int step = area > MaxIslandPixels ? (int)Math.Ceiling(Math.Sqrt(area / (double)MaxIslandPixels)) : 1;
		int width = ((right - left) + step - 1) / step, height = ((bottom - top) + step - 1) / step;
		byte[] rgba = new byte[width * height * 4];
		byte[] span = new byte[(right - left) * 4];
		for (int j = 0; j < height; j++)
		{
			paint.Shade(top + (j * step), left, right, span);
			for (int i = 0; i < width; i++)
			{
				Buffer.BlockCopy(span, i * step * 4, rgba, ((j * width) + i) * 4, 4);
			}
		}

		using Bitmap island = ToBitmap(rgba, width, height);
		GraphicsState state = this.graphics.Save();
		try
		{
			using GraphicsPath gp = ToPath(path, rule, PdfMatrix.Identity);
			this.graphics.SetClip(gp, CombineMode.Intersect);
			RectangleF destination = new(left, top, width * step, height * step);
			if (alpha >= 1)
			{
				this.graphics.DrawImage(island, destination, new RectangleF(0, 0, width, height), GraphicsUnit.Pixel);
			}
			else
			{
				using ImageAttributes attributes = new();
				attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)alpha });
				this.graphics.DrawImage(island, Rectangle.Round(destination), 0, 0, width, height, GraphicsUnit.Pixel, attributes);
			}
		}
		finally
		{
			this.graphics.Restore(state);
		}
	}

	/// <summary>Converts premultiplied RGBA pixels to a 32-bit ARGB bitmap.</summary>
	private static Bitmap ToBitmap(byte[] rgba, int width, int height)
	{
		PixelBuffer buffer = new(width, height, PixelLayout.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			int s = y * width * 4;
			for (int x = 0; x < width * 4; x += 4)
			{
				int a = rgba[s + x + 3];
				if (a == 0)
				{
					row[x] = row[x + 1] = row[x + 2] = row[x + 3] = 0;
					continue;
				}

				row[x] = (byte)Math.Min(255, ((rgba[s + x + 2] * 255) + (a / 2)) / a);
				row[x + 1] = (byte)Math.Min(255, ((rgba[s + x + 1] * 255) + (a / 2)) / a);
				row[x + 2] = (byte)Math.Min(255, ((rgba[s + x] * 255) + (a / 2)) / a);
				row[x + 3] = (byte)a;
			}
		}

		return new Bitmap(buffer);
	}

	private static Bitmap? FromJpeg(PaintBitmap source)
	{
		if (source.Jpeg == null)
		{
			return null;
		}

		Bitmap? jpeg = null;
		try
		{
			jpeg = new Bitmap(new MemoryStream(source.Jpeg, writable: false));
			if (jpeg.RawFormat.Guid == ImageFormat.Jpeg.Guid && jpeg.Width == source.Width && jpeg.Height == source.Height)
			{
				return jpeg;
			}
		}
		catch (ArgumentException)
		{
		}

		jpeg?.Dispose();
		return null;
	}

	private void Dispose()
	{
		foreach (Bitmap bitmap in this.images.Values)
		{
			bitmap.Dispose();
		}

		this.images.Clear();
		this.baseClip.Dispose();
	}

	/// <summary>Builds a <see cref="GraphicsPath"/> from the segments of a path.</summary>
	private sealed class PathBuilder : IPathWalker
	{
		private PointF start;
		private PointF current;
		private bool open;

		public PathBuilder(FillMode mode) => this.Path = new GraphicsPath(mode);

		public GraphicsPath Path { get; }

		public void MoveTo(double x, double y)
		{
			this.Path.StartFigure();
			this.start = this.current = new PointF((float)x, (float)y);
			this.open = false;
		}

		public void LineTo(double x, double y)
		{
			PointF next = new((float)x, (float)y);
			this.Path.AddLine(this.current, next);
			this.current = next;
			this.open = true;
		}

		public void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
		{
			PointF end = new((float)x3, (float)y3);
			this.Path.AddBezier(this.current, new PointF((float)x1, (float)y1), new PointF((float)x2, (float)y2), end);
			this.current = end;
			this.open = true;
		}

		public void Close()
		{
			if (this.open)
			{
				this.Path.CloseFigure();
			}

			this.current = this.start;
			this.open = false;
		}
	}
}
