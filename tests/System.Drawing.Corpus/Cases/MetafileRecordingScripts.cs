// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Drawing scripts that cover the Graphics drawing, state and setting methods, written against the public
/// System.Drawing API only. They are recorded into metafiles and played back by the corpus (metafiles/record-* cases), the
/// metafile recording tests of System.Drawing.Managed and the Windows interop checker
/// (tests/System.Drawing.Metafile.Interop), which compare the playback with the same script drawn directly.
/// </summary>
/// <remarks>
/// The canvas is <see cref="Width"/> x <see cref="Height"/> pixels: multiples of 24, so that the frame of a recorded
/// metafile is a whole number of 0.01 mm at 96 dpi and maps exactly onto the canvas.
/// </remarks>
internal static class MetafileRecordingScripts
{
	/// <summary>The width of the canvas.</summary>
	public const int Width = 240;

	/// <summary>The height of the canvas.</summary>
	public const int Height = 168;

	/// <summary>
	/// Gets the scripts: a name and a drawing on a <see cref="Width"/> x <see cref="Height"/> canvas.
	/// </summary>
	public static IReadOnlyList<(string Name, Action<Graphics> Draw)> All { get; } = new (string, Action<Graphics>)[]
	{
		("fill-rects", FillRects),
		("draw-rects", DrawRects),
		("ellipses", Ellipses),
		("pies-arcs", PiesArcs),
		("lines", Lines),
		("polygons", Polygons),
		("beziers", Beziers),
		("curves", Curves),
		("paths", Paths),
		("regions", Regions),
		("clear", ClearCase),
		("hatch", Hatch),
		("linear-gradient", LinearGradients),
		("path-gradient", PathGradients),
		("texture", Textures),
		("pen-dashes", PenDashes),
		("pen-caps", PenCaps),
		("pen-custom-caps", PenCustomCaps),
		("pen-compound", PenCompound),
		("pen-brush", PenBrush),
		("transforms", Transforms),
		("page-units", PageUnits),
		("clip-rect", ClipRect),
		("clip-path-region", ClipPathRegion),
		("clip-translate", ClipTranslate),
		("save-restore", SaveRestore),
		("containers", Containers),
		("container-mapping", ContainerMapping),
		("antialias", Antialias),
		("compositing", Compositing),
		("text", Text),
		("text-formats", TextFormats),
		("text-rotated", TextRotated),
		("images", Images),
		("images-transformed", ImagesTransformed),
		("image-attributes", ImageWrap),
		("nested-metafile", NestedMetafile),
		("scene", Scene),
	};

	/// <summary>
	/// Gets or sets a reference device context the caller owns for every recording, or <see cref="IntPtr.Zero"/> (the
	/// default) for <see cref="ReferenceDevice.Acquire"/> to choose one per recording.
	/// </summary>
	public static IntPtr ReferenceHdc { get; set; }

	/// <summary>
	/// Records a script into a new EMF+ only metafile of the canvas size in a stream, and returns the stream positioned
	/// at the start of the metafile.
	/// </summary>
	/// <param name="draw">The script.</param>
	/// <returns>The stream.</returns>
	/// <remarks>
	/// The frame is in <see cref="MetafileFrameUnit.Pixel"/>: pixels of the reference device, so the size of the
	/// recorded picture in pixels does not depend on the resolution of that device.
	/// </remarks>
	public static MemoryStream Record(Action<Graphics> draw)
	{
		MemoryStream stream = new();
		using (ReferenceDevice reference = ReferenceDevice.Acquire())
		using (Metafile metafile = new(stream, reference.Hdc, new RectangleF(0, 0, Width, Height), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly, "SDM recording script"))
		{
			using Graphics g = Graphics.FromImage(metafile);
			draw(g);
		}

		stream.Position = 0;
		return stream;
	}

	/// <summary>
	/// The reference device context of one recording, released when disposed: <see cref="ReferenceHdc"/> when the
	/// caller set one; else, with GDI+ (<c>CORPUS_GDIPLUS</c>), the device context of the screen, which GDI+ requires
	/// (an invalid handle fails the Metafile constructor with ExternalException "A generic error occurred in GDI+.");
	/// else <see cref="IntPtr.Zero"/>, which System.Drawing.Managed accepts (its 96 dpi reference display).
	/// </summary>
	/// <remarks>
	/// The handle is taken for each recording and released after it, on the thread that records: a handle kept in a
	/// static field outlives the <see cref="Graphics"/> it came from, whose finalizer releases it.
	/// </remarks>
	public sealed class ReferenceDevice : IDisposable
	{
		private Graphics? owner;

		private ReferenceDevice(IntPtr hdc, Graphics? owner)
		{
			this.Hdc = hdc;
			this.owner = owner;
		}

		/// <summary>Gets the device context handle.</summary>
		public IntPtr Hdc { get; }

		/// <summary>Gets the reference device context of a recording.</summary>
		/// <returns>The device context; dispose it after the recording.</returns>
		public static ReferenceDevice Acquire()
		{
			if (ReferenceHdc != IntPtr.Zero)
			{
				return new ReferenceDevice(ReferenceHdc, null);
			}

#if CORPUS_GDIPLUS
			// The screen (desktop window) device context: a display device, available on a headless CI runner too.
			Graphics screen = Graphics.FromHwnd(IntPtr.Zero);
			try
			{
				return new ReferenceDevice(screen.GetHdc(), screen);
			}
			catch
			{
				screen.Dispose();
				throw;
			}
#else
			return new ReferenceDevice(IntPtr.Zero, null);
#endif
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			if (this.owner is { } screen)
			{
				this.owner = null;
#if CORPUS_GDIPLUS
				screen.ReleaseHdc(this.Hdc);
#endif
				screen.Dispose();
			}
		}
	}

	/// <summary>Returns a small test bitmap: a 16 x 12 gradient with an alpha border and a diagonal.</summary>
	/// <returns>The bitmap.</returns>
	public static Bitmap TestBitmap()
	{
		Bitmap bitmap = new(16, 12, PixelFormat.Format32bppArgb);
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				int alpha = x == 0 || y == 0 || x == bitmap.Width - 1 || y == bitmap.Height - 1 ? 128 : 255;
				Color c = x == y ? Color.FromArgb(alpha, 0, 0, 0) : Color.FromArgb(alpha, x * 16, y * 20, 255 - (x * 12));
				bitmap.SetPixel(x, y, c);
			}
		}

		return bitmap;
	}

	private static void FillRects(Graphics g)
	{
		g.FillRectangle(Brushes.SteelBlue, 8, 8, 60, 40);
		g.FillRectangle(new SolidBrush(Color.FromArgb(128, 255, 0, 0)), new RectangleF(40.5F, 20.25F, 60.5F, 40.75F));
		g.FillRectangles(Brushes.DarkGreen, new[] { new Rectangle(120, 8, 20, 20), new Rectangle(150, 8, 20, 20), new Rectangle(180, 8, 20, 20) });
		using SolidBrush translucent = new(Color.FromArgb(100, 0, 0, 255));
		g.FillRectangles(translucent, new[] { new RectangleF(120, 60, 50, 50), new RectangleF(150, 80, 50, 50) });
		g.FillRectangle(Brushes.Orange, 10, 120, 0, 30);
		g.FillRectangle(Brushes.Purple, new Rectangle(20, 120, 40, 30));
	}

	private static void DrawRects(Graphics g)
	{
		g.DrawRectangle(Pens.Black, 8, 8, 60, 40);
		using Pen thick = new(Color.Crimson, 5);
		g.DrawRectangle(thick, new RectangleF(90.5F, 10.5F, 50, 30));
		using Pen bevel = new(Color.Navy, 7) { LineJoin = LineJoin.Bevel };
		g.DrawRectangles(bevel, new[] { new Rectangle(20, 70, 40, 40), new Rectangle(80, 80, 50, 30) });
		using Pen round = new(Color.Teal, 6) { LineJoin = LineJoin.Round };
		g.DrawRectangles(round, new[] { new RectangleF(150, 70, 60, 70) });
	}

	private static void Ellipses(Graphics g)
	{
		g.FillEllipse(Brushes.Gold, 8, 8, 80, 50);
		g.DrawEllipse(Pens.Black, 8, 8, 80, 50);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.FillEllipse(Brushes.MediumOrchid, new RectangleF(100.5F, 10.25F, 60, 60));
		using Pen pen = new(Color.DarkSlateBlue, 4);
		g.DrawEllipse(pen, new Rectangle(170, 20, 60, 120));
		g.FillEllipse(Brushes.Red, 20, 100, -30, 30);
		g.DrawEllipse(pen, 40, 90, 100, 60);
	}

	private static void PiesArcs(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.FillPie(Brushes.Coral, 8, 8, 90, 90, 30, 250);
		g.DrawPie(Pens.Black, 8, 8, 90, 90, 30, 250);
		using Pen pen = new(Color.DarkGreen, 5);
		g.DrawArc(pen, 110, 10, 100, 60, -45, 200);
		g.DrawArc(pen, new Rectangle(110, 80, 100, 70), 180, -400);
		g.FillPie(Brushes.SkyBlue, new Rectangle(20, 110, 60, 50), 0, 90);
		g.DrawPie(pen, 130, 100, 50, 50, 0, 0);
	}

	private static void Lines(Graphics g)
	{
		g.DrawLine(Pens.Black, 8, 8, 230, 20);
		using Pen pen = new(Color.Blue, 6) { StartCap = LineCap.Round, EndCap = LineCap.Triangle };
		g.DrawLine(pen, new Point(20, 40), new Point(200, 60));
		using Pen joins = new(Color.DarkRed, 8) { LineJoin = LineJoin.Miter, MiterLimit = 3 };
		g.DrawLines(joins, new[] { new PointF(20, 150), new PointF(60, 80), new PointF(100, 150), new PointF(140, 90) });
		g.DrawPolygon(Pens.Green, new[] { new Point(160, 80), new Point(230, 100), new Point(200, 160), new Point(150, 140) });
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.DrawLines(Pens.Magenta, new[] { new PointF(10.5F, 70), new PointF(140.25F, 72.75F) });
	}

	private static void Polygons(Graphics g)
	{
		PointF[] star = { new(60, 10), new(80, 140), new(10, 50), new(110, 50), new(40, 140) };
		g.FillPolygon(Brushes.DarkOrange, star);
		PointF[] star2 = Array.ConvertAll(star, p => new PointF(p.X + 120, p.Y));
		g.FillPolygon(Brushes.DarkCyan, star2, FillMode.Winding);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.FillPolygon(new SolidBrush(Color.FromArgb(120, 0, 0, 0)), new[] { new Point(10, 150), new Point(230, 120), new Point(200, 165) }, FillMode.Alternate);
	}

	private static void Beziers(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using Pen pen = new(Color.Black, 3);
		g.DrawBezier(pen, 10, 150, 40, 10, 120, 10, 150, 150);
		using Pen blue = new(Color.RoyalBlue, 2);
		g.DrawBeziers(blue, new[] { new PointF(150, 20), new PointF(240, 0), new PointF(160, 80), new PointF(220, 90), new PointF(230, 140), new PointF(170, 160), new PointF(160, 120) });
	}

	private static void Curves(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		PointF[] points = { new(10, 80), new(50, 20), new(90, 100), new(130, 30), new(170, 90), new(220, 40) };
		g.DrawCurve(Pens.Black, points);
		using Pen red = new(Color.Red, 3);
		g.DrawCurve(red, points, 1, 3, 1.2F);
		g.DrawCurve(Pens.Blue, new[] { new Point(10, 160), new Point(60, 120) });
		PointF[] closed = { new(30, 110), new(90, 100), new(110, 160), new(40, 165) };
		g.FillClosedCurve(Brushes.LightGreen, closed);
		g.DrawClosedCurve(Pens.DarkGreen, closed, 0.3F, FillMode.Alternate);
		PointF[] loop = { new(140, 110), new(230, 160), new(230, 110), new(140, 160) };
		g.FillClosedCurve(Brushes.Plum, loop, FillMode.Winding, 0.8F);
	}

	private static void Paths(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath path = new();
		path.AddRectangle(new Rectangle(10, 10, 80, 60));
		path.AddEllipse(30, 20, 40, 40);
		path.AddBezier(100, 10, 140, 80, 160, -20, 200, 60);
		path.CloseFigure();
		g.FillPath(Brushes.CornflowerBlue, path);
		g.DrawPath(Pens.Black, path);
		using GraphicsPath star = new(FillMode.Winding);
		star.AddPolygon(new PointF[] { new(60, 90), new(80, 165), new(20, 115), new(100, 115), new(40, 165) });
		g.FillPath(Brushes.Goldenrod, star);
		using GraphicsPath open = new();
		open.AddArc(120, 90, 60, 60, 0, 270);
		open.AddLine(150, 120, 230, 160);
		using Pen pen = new(Color.Maroon, 4);
		g.DrawPath(pen, open);
		using GraphicsPath text = new();
		text.AddString("Ab", new FontFamily("Arial"), (int)FontStyle.Bold, 40, new Point(170, 5), StringFormat.GenericDefault);
		g.FillPath(Brushes.DarkSlateGray, text);
	}

	private static void Regions(Graphics g)
	{
		using Region region = new(new Rectangle(10, 10, 100, 80));
		region.Exclude(new Rectangle(30, 30, 30, 30));
		using GraphicsPath ellipse = new();
		ellipse.AddEllipse(80, 40, 100, 100);
		region.Xor(ellipse);
		region.Union(new RectangleF(190.5F, 10, 40, 150));
		g.FillRegion(Brushes.Teal, region);
		using Region infinite = new();
		infinite.Intersect(new Rectangle(10, 120, 60, 40));
		g.FillRegion(new HatchBrush(HatchStyle.Cross, Color.Black, Color.Yellow), infinite);
	}

	private static void ClearCase(Graphics g)
	{
		g.Clear(Color.LightYellow);
		g.SetClip(new Rectangle(40, 30, 100, 80));
		g.Clear(Color.FromArgb(160, 0, 128, 255));
		g.ResetClip();
		g.FillRectangle(Brushes.Black, 0, 0, 20, 20);
	}

	private static void Hatch(Graphics g)
	{
		int i = 0;
		foreach (HatchStyle style in new[] { HatchStyle.Horizontal, HatchStyle.DiagonalCross, HatchStyle.Percent50, HatchStyle.Weave, HatchStyle.ZigZag, HatchStyle.SolidDiamond })
		{
			using HatchBrush brush = new(style, Color.Navy, Color.FromArgb(200, 255, 230, 200));
			g.FillRectangle(brush, 10 + ((i % 3) * 75), 10 + ((i / 3) * 75), 70, 70);
			i++;
		}

		g.RenderingOrigin = new Point(3, 5);
		using HatchBrush shifted = new(HatchStyle.LargeCheckerBoard, Color.Black, Color.White);
		g.FillEllipse(shifted, 200, 120, 36, 36);
	}

	private static void LinearGradients(Graphics g)
	{
		using (LinearGradientBrush b = new(new Rectangle(10, 10, 100, 40), Color.Red, Color.Blue, LinearGradientMode.Horizontal))
		{
			g.FillRectangle(b, 10, 10, 100, 40);
		}

		using (LinearGradientBrush b = new(new Rectangle(120, 10, 100, 40), Color.Yellow, Color.Green, 30F))
		{
			b.Blend = new Blend { Positions = new[] { 0F, 0.3F, 1F }, Factors = new[] { 0F, 0.8F, 1F } };
			g.FillRectangle(b, 120, 10, 110, 40);
		}

		using (LinearGradientBrush b = new(new PointF(10, 60), new PointF(70, 100), Color.Black, Color.White))
		{
			b.InterpolationColors = new ColorBlend { Positions = new[] { 0F, 0.5F, 1F }, Colors = new[] { Color.Red, Color.Lime, Color.Blue } };
			b.WrapMode = WrapMode.TileFlipXY;
			g.FillRectangle(b, 10, 60, 220, 40);
		}

		using (LinearGradientBrush b = new(new Rectangle(0, 0, 40, 40), Color.FromArgb(40, 0, 0, 0), Color.Orange, LinearGradientMode.ForwardDiagonal))
		{
			b.RotateTransform(20);
			b.GammaCorrection = true;
			g.FillEllipse(b, 10, 110, 220, 50);
		}
	}

	private static void PathGradients(Graphics g)
	{
		using (PathGradientBrush b = new(new[] { new PointF(60, 10), new PointF(110, 80), new PointF(10, 80) }))
		{
			b.CenterColor = Color.White;
			b.SurroundColors = new[] { Color.Red, Color.Green, Color.Blue };
			g.FillRectangle(b, 0, 0, 120, 90);
		}

		using (GraphicsPath ellipse = new())
		{
			ellipse.AddEllipse(130, 10, 100, 70);
			using PathGradientBrush b = new(ellipse);
			b.CenterColor = Color.Yellow;
			b.SurroundColors = new[] { Color.DarkBlue };
			b.FocusScales = new PointF(0.3F, 0.5F);
			b.CenterPoint = new PointF(160, 40);
			g.FillEllipse(b, 130, 10, 100, 70);
		}

		using (PathGradientBrush b = new(new[] { new Point(10, 100), new Point(110, 100), new Point(110, 160), new Point(10, 160) }))
		{
			b.InterpolationColors = new ColorBlend { Positions = new[] { 0F, 0.4F, 1F }, Colors = new[] { Color.Black, Color.Red, Color.White } };
			b.WrapMode = WrapMode.Tile;
			b.TranslateTransform(5, 2);
			g.FillRectangle(b, 10, 100, 100, 60);
		}

		using (PathGradientBrush b = new(new[] { new Point(130, 100), new Point(230, 100), new Point(180, 165) }))
		{
			b.Blend = new Blend { Positions = new[] { 0F, 0.5F, 1F }, Factors = new[] { 0F, 0.2F, 1F } };
			b.CenterColor = Color.Cyan;
			b.SurroundColors = new[] { Color.Magenta };
			g.FillPolygon(b, new[] { new Point(130, 100), new Point(230, 100), new Point(180, 165) });
		}
	}

	private static void Textures(Graphics g)
	{
		using Bitmap bitmap = TestBitmap();
		using (TextureBrush b = new(bitmap))
		{
			g.FillRectangle(b, 10, 10, 100, 70);
		}

		using (TextureBrush b = new(bitmap, WrapMode.TileFlipXY))
		{
			b.ScaleTransform(2, 1.5F);
			b.RotateTransform(15);
			g.FillEllipse(b, 120, 10, 110, 70);
		}

		using (TextureBrush b = new(bitmap, WrapMode.Tile, new Rectangle(2, 2, 8, 6)))
		{
			g.FillRectangle(b, 10, 90, 100, 70);
		}

		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix { Matrix00 = 0.2F, Matrix11 = 0.5F });
		using (TextureBrush b = new(bitmap, new Rectangle(0, 0, 16, 12), attributes))
		{
			g.FillRectangle(b, 120, 90, 110, 70);
		}
	}

	private static void PenDashes(Graphics g)
	{
		DashStyle[] styles = { DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot };
		for (int i = 0; i < styles.Length; i++)
		{
			using Pen pen = new(Color.Black, 3) { DashStyle = styles[i] };
			g.DrawLine(pen, 10, 10 + (i * 15), 230, 10 + (i * 15));
		}

		using Pen custom = new(Color.DarkBlue, 4) { DashPattern = new[] { 4F, 1F, 1F, 2F }, DashOffset = 1.5F, DashCap = DashCap.Round };
		g.DrawLine(custom, 10, 80, 230, 80);
		using Pen triangle = new(Color.DarkRed, 6) { DashStyle = DashStyle.Dash, DashCap = DashCap.Triangle };
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.DrawEllipse(triangle, 20, 95, 200, 60);
	}

	private static void PenCaps(Graphics g)
	{
		LineCap[] caps = { LineCap.Square, LineCap.Round, LineCap.Triangle, LineCap.NoAnchor, LineCap.SquareAnchor, LineCap.RoundAnchor, LineCap.DiamondAnchor, LineCap.ArrowAnchor };
		g.SmoothingMode = SmoothingMode.AntiAlias;
		for (int i = 0; i < caps.Length; i++)
		{
			using Pen pen = new(Color.SaddleBrown, 5) { StartCap = caps[i], EndCap = caps[(i + 3) % caps.Length] };
			g.DrawLine(pen, 25, 12 + (i * 19), 215, 12 + (i * 19));
		}
	}

	private static void PenCustomCaps(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using AdjustableArrowCap arrow = new(4, 5, true) { MiddleInset = 1 };
		using Pen pen = new(Color.Black, 3) { CustomEndCap = arrow };
		g.DrawLine(pen, 20, 30, 200, 30);
		using AdjustableArrowCap open = new(3, 3, false);
		using Pen pen2 = new(Color.Blue, 2) { CustomStartCap = open, CustomEndCap = open };
		g.DrawLines(pen2, new[] { new Point(20, 60), new Point(120, 100), new Point(220, 60) });
		// A stroke path: GDI+ refuses a fill path that does not cross the negative y-axis (NotImplementedException).
		using GraphicsPath capPath = new();
		capPath.AddPolygon(new PointF[] { new(-2, 0), new(0, 3), new(2, 0) });
		using CustomLineCap cap = new(null, capPath, LineCap.Flat, 1) { WidthScale = 1.5F };
		using Pen pen3 = new(Color.DarkGreen, 3) { CustomStartCap = cap };
		g.DrawBezier(pen3, 30, 150, 80, 100, 160, 170, 220, 120);
	}

	private static void PenCompound(Graphics g)
	{
		using Pen pen = new(Color.Navy, 12) { CompoundArray = new[] { 0F, 0.25F, 0.5F, 0.75F, 0.9F, 1F } };
		g.DrawRectangle(pen, 20, 20, 90, 120);
		using Pen inset = new(Color.Crimson, 10) { Alignment = PenAlignment.Inset };
		g.DrawEllipse(inset, 130, 20, 90, 120);
		g.DrawEllipse(Pens.Black, 130, 20, 90, 120);
		using Pen transformed = new(Color.DarkOrange, 6);
		transformed.ScaleTransform(2, 0.5F);
		g.DrawLine(transformed, 20, 155, 220, 155);
	}

	private static void PenBrush(Graphics g)
	{
		using LinearGradientBrush gradient = new(new Rectangle(0, 0, 240, 10), Color.Red, Color.Blue, LinearGradientMode.Horizontal);
		using Pen pen = new(gradient, 12);
		g.DrawLine(pen, 10, 30, 230, 30);
		using HatchBrush hatch = new(HatchStyle.DarkUpwardDiagonal, Color.Black, Color.LightGray);
		using Pen hatched = new(hatch, 14);
		g.DrawEllipse(hatched, 30, 60, 180, 90);
		using Pen alpha = new(Color.FromArgb(128, 0, 160, 0), 20);
		g.DrawLine(alpha, 20, 160, 220, 60);
	}

	private static void Transforms(Graphics g)
	{
		g.TranslateTransform(40, 20);
		g.FillRectangle(Brushes.Red, 0, 0, 30, 20);
		g.RotateTransform(30);
		g.FillRectangle(Brushes.Green, 40, 0, 30, 20);
		g.ScaleTransform(1.5F, 0.75F, MatrixOrder.Append);
		g.FillEllipse(Brushes.Blue, 0, 40, 40, 30);
		using (Matrix m = new(1, 0.3F, 0, 1, 100, 10))
		{
			g.Transform = m;
		}

		g.DrawRectangle(Pens.Black, 10, 10, 60, 40);
		using (Matrix m = new(0.8F, 0, 0, 0.8F, 0, 60))
		{
			g.MultiplyTransform(m, MatrixOrder.Prepend);
		}

		g.FillPie(Brushes.Orange, 10, 10, 60, 60, 0, 120);
		g.ResetTransform();
		g.TranslateTransform(5.5F, 140.25F);
		g.FillRectangle(Brushes.Purple, 0, 0, 20, 20);
	}

	private static void PageUnits(Graphics g)
	{
		g.PageUnit = GraphicsUnit.Millimeter;
		g.FillRectangle(Brushes.Red, 2, 2, 20, 10);
		g.PageUnit = GraphicsUnit.Point;
		g.PageScale = 1.5F;
		g.FillEllipse(Brushes.Green, 40, 5, 30, 30);
		g.PageUnit = GraphicsUnit.Inch;
		g.PageScale = 0.5F;
		using Pen pen = new(Color.Blue, 0.05F);
		g.DrawRectangle(pen, 0.5F, 2, 3, 1.5F);
		g.PageUnit = GraphicsUnit.Pixel;
		g.PageScale = 2F;
		g.FillRectangle(Brushes.Black, 100, 60, 10, 10);
		g.PageUnit = GraphicsUnit.Document;
		g.PageScale = 1F;
		using Font font = new("Arial", 10);
		g.DrawString("Doc", font, Brushes.Black, 30, 450);
	}

	private static void ClipRect(Graphics g)
	{
		g.SetClip(new Rectangle(20, 20, 150, 100));
		g.IntersectClip(new RectangleF(40.5F, 10, 180, 80));
		g.ExcludeClip(new Rectangle(80, 40, 30, 30));
		g.FillRectangle(Brushes.DarkBlue, 0, 0, Width, Height);
		g.SetClip(new Rectangle(150, 100, 60, 50), CombineMode.Union);
		g.SetClip(new Rectangle(160, 120, 20, 20), CombineMode.Xor);
		g.FillEllipse(Brushes.Orange, 0, 0, Width, Height);
		g.ResetClip();
		g.SetClip(new Rectangle(0, 140, 60, 28), CombineMode.Complement);
		g.FillRectangle(Brushes.Green, 0, 130, 120, 38);
	}

	private static void ClipPathRegion(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath ellipse = new();
		ellipse.AddEllipse(10, 10, 140, 100);
		g.SetClip(ellipse);
		g.FillRectangle(Brushes.Crimson, 0, 0, Width, Height);
		using Region region = new(new Rectangle(100, 50, 130, 110));
		region.Exclude(new Rectangle(140, 80, 40, 40));
		g.Clip = region;
		g.FillRectangle(Brushes.Teal, 0, 0, Width, Height);

		// The clip of another Graphics (GDI+ refuses this Graphics itself: ObjectBusy).
		using (Bitmap scratch = new(Width, Height))
		using (Graphics other = Graphics.FromImage(scratch))
		{
			other.SetClip(new Rectangle(20, 20, 200, 120));
			g.SetClip(other, CombineMode.Intersect);
		}

		g.RotateTransform(10);
		g.SetClip(new Rectangle(0, 100, 80, 40));
		g.FillRectangle(Brushes.Gold, -50, -50, 400, 400);
	}

	private static void ClipTranslate(Graphics g)
	{
		g.SetClip(new Rectangle(10, 10, 60, 60));
		g.FillRectangle(Brushes.Red, 0, 0, Width, Height);
		g.TranslateClip(80, 20);
		g.FillRectangle(Brushes.Green, 0, 0, Width, Height);
		g.ScaleTransform(2, 1);
		g.TranslateClip(30, 30);
		g.FillRectangle(Brushes.Blue, 0, 0, Width, Height);
	}

	private static void SaveRestore(Graphics g)
	{
		g.TranslateTransform(10, 10);
		GraphicsState outer = g.Save();
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.SetClip(new Rectangle(0, 0, 100, 100));
		g.RotateTransform(20);
		g.FillEllipse(Brushes.Red, 0, 0, 120, 60);
		GraphicsState inner = g.Save();
		g.ScaleTransform(0.5F, 0.5F);
		g.FillRectangle(Brushes.Blue, 0, 0, 100, 100);
		g.Restore(inner);
		g.FillRectangle(Brushes.Green, 100, 0, 30, 30);
		g.Restore(outer);
		g.FillEllipse(Brushes.Black, 120, 80, 80, 60);
		GraphicsState skipped = g.Save();
		g.TranslateTransform(50, 0);
		GraphicsState inside = g.Save();
		g.Restore(skipped);
		g.Restore(inside);
		g.FillRectangle(Brushes.Orange, 0, 130, 40, 20);
	}

	private static void Containers(Graphics g)
	{
		g.TranslateTransform(20, 10);
		g.SetClip(new Rectangle(0, 0, 200, 140));
		g.SmoothingMode = SmoothingMode.AntiAlias;
		GraphicsContainer outer = g.BeginContainer();
		g.FillEllipse(Brushes.Red, 0, 0, 100, 60);
		g.RotateTransform(15);
		g.SetClip(new Rectangle(0, 0, 150, 100));
		GraphicsContainer inner = g.BeginContainer();
		g.ScaleTransform(0.5F, 0.5F);
		g.FillRectangle(Brushes.Blue, 0, 0, 300, 300);
		g.EndContainer(inner);
		g.FillEllipse(Brushes.Green, 60, 60, 100, 50);
		g.EndContainer(outer);
		g.FillEllipse(Brushes.Black, 150, 100, 60, 40);
	}

	private static void ContainerMapping(Graphics g)
	{
		GraphicsContainer c = g.BeginContainer(new RectangleF(10, 10, 100, 70), new RectangleF(0, 0, 50, 35), GraphicsUnit.Pixel);
		g.FillEllipse(Brushes.Red, 0, 0, 50, 35);
		g.DrawRectangle(Pens.Black, 5, 5, 40, 25);
		g.EndContainer(c);
		g.PageUnit = GraphicsUnit.Millimeter;
		c = g.BeginContainer(new Rectangle(30, 5, 20, 20), new Rectangle(0, 0, 100, 100), GraphicsUnit.Point);
		g.FillRectangle(Brushes.Blue, 0, 0, 100, 100);
		g.FillEllipse(Brushes.Yellow, 10, 10, 80, 80);
		g.EndContainer(c);
		g.PageUnit = GraphicsUnit.Display;
		g.FillRectangle(Brushes.Green, 10, 120, 40, 40);
	}

	private static void Antialias(Graphics g)
	{
		SmoothingMode[] modes = { SmoothingMode.None, SmoothingMode.AntiAlias, SmoothingMode.HighQuality, SmoothingMode.HighSpeed };
		for (int i = 0; i < modes.Length; i++)
		{
			g.SmoothingMode = modes[i];
			g.FillEllipse(Brushes.Black, 5 + (i * 58), 5, 52, 70);
		}

		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.FillEllipse(Brushes.DarkBlue, 10, 90, 100, 70);
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.FillEllipse(Brushes.DarkRed, 130, 90, 100, 70);
	}

	private static void Compositing(Graphics g)
	{
		g.FillRectangle(Brushes.Yellow, 0, 0, Width, Height);
		g.CompositingMode = CompositingMode.SourceCopy;
		g.FillRectangle(new SolidBrush(Color.FromArgb(100, 0, 0, 255)), 20, 20, 100, 80);
		g.CompositingMode = CompositingMode.SourceOver;
		g.CompositingQuality = CompositingQuality.HighQuality;
		g.FillRectangle(new SolidBrush(Color.FromArgb(100, 255, 0, 0)), 80, 60, 100, 80);
		g.CompositingQuality = CompositingQuality.GammaCorrected;
		g.FillEllipse(new SolidBrush(Color.FromArgb(150, 0, 128, 0)), 140, 20, 80, 60);
	}

	private static void Text(Graphics g)
	{
		using Font font = new("Arial", 12);
		g.DrawString("Hello metafile", font, Brushes.Black, 8, 8);
		using Font bold = new("Arial", 16, FontStyle.Bold | FontStyle.Underline);
		g.DrawString("Bold", bold, Brushes.DarkBlue, new PointF(8, 30));
		using Font italic = new("Times New Roman", 14, FontStyle.Italic | FontStyle.Strikeout);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		g.DrawString("Italic text", italic, Brushes.DarkRed, 100, 30);
		using Font pixels = new("Courier New", 18, GraphicsUnit.Pixel);
		g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
		g.DrawString("Mono 18px", pixels, Brushes.DarkGreen, 8, 60);
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		g.TextContrast = 8;
		using LinearGradientBrush gradient = new(new Rectangle(0, 90, 240, 30), Color.Red, Color.Blue, LinearGradientMode.Horizontal);
		using Font big = new("Arial", 20, FontStyle.Bold);
		g.DrawString("Gradient", big, gradient, 8, 90);
		g.DrawString("Wrapped text in a layout rectangle that is narrow", font, Brushes.Black, new RectangleF(140, 60, 95, 100));
	}

	private static void TextFormats(Graphics g)
	{
		using Font font = new("Arial", 10);
		using StringFormat center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		g.DrawRectangle(Pens.Gray, 8, 8, 110, 50);
		g.DrawString("Centered\nlines", font, Brushes.Black, new RectangleF(8, 8, 110, 50), center);
		using StringFormat far = new(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter };
		g.DrawRectangle(Pens.Gray, 125, 8, 110, 20);
		g.DrawString("A very long line that is trimmed", font, Brushes.Black, new RectangleF(125, 8, 110, 20), far);
		g.DrawString("Typographic", font, Brushes.Navy, 125, 35, StringFormat.GenericTypographic);
		using StringFormat tabs = new();
		tabs.SetTabStops(10, new[] { 40F, 40F });
		g.DrawString("a\tb\tc", font, Brushes.DarkGreen, 8, 70, tabs);
		using StringFormat vertical = new(StringFormatFlags.DirectionVertical);
		g.DrawString("Vertical", font, Brushes.Maroon, 220, 60, vertical);
		using StringFormat hotkey = new() { HotkeyPrefix = HotkeyPrefix.Show };
		g.DrawString("&File &Edit", font, Brushes.Black, 8, 100, hotkey);
		using StringFormat noClip = new(StringFormatFlags.NoClip);
		g.DrawString("No clip at all", font, Brushes.Black, new RectangleF(8, 130, 30, 10), noClip);
	}

	private static void TextRotated(Graphics g)
	{
		using Font font = new("Arial", 14);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TranslateTransform(120, 84);
		for (int i = 0; i < 6; i++)
		{
			g.DrawString("Rotate", font, Brushes.Black, 10, -8);
			g.RotateTransform(60);
		}

		g.ResetTransform();
		g.ScaleTransform(2, 1);
		g.DrawString("Wide", font, Brushes.Blue, 2, 140);
	}

	private static void Images(Graphics g)
	{
		using Bitmap bitmap = TestBitmap();
		g.DrawImage(bitmap, 8, 8);
		g.DrawImage(bitmap, new Rectangle(40, 8, 64, 48));
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.DrawImage(bitmap, new Rectangle(120, 8, 64, 48));
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.DrawImage(bitmap, new RectangleF(8, 70, 90.5F, 60.25F), new RectangleF(2, 2, 10, 8), GraphicsUnit.Pixel);
		g.DrawImageUnscaled(bitmap, 200, 8);
		using Bitmap rgb = new(20, 10, PixelFormat.Format24bppRgb);
		using (Graphics rg = Graphics.FromImage(rgb))
		{
			rg.Clear(Color.Orange);
			rg.FillEllipse(Brushes.Blue, 2, 2, 16, 6);
		}

		g.DrawImage(rgb, new Rectangle(120, 80, 100, 60));
	}

	private static void ImagesTransformed(Graphics g)
	{
		using Bitmap bitmap = TestBitmap();
		g.DrawImage(bitmap, new[] { new PointF(20, 20), new PointF(100, 40), new PointF(10, 80) });
		g.TranslateTransform(160, 80);
		g.RotateTransform(30);
		g.DrawImage(bitmap, -30, -20, 60, 40);
		g.ResetTransform();
		g.SetClip(new Rectangle(10, 100, 60, 40));
		g.DrawImage(bitmap, new Rectangle(0, 90, 100, 70));
	}

	private static void ImageWrap(Graphics g)
	{
		using Bitmap bitmap = TestBitmap();
		using ImageAttributes tile = new();
		tile.SetWrapMode(WrapMode.TileFlipXY);
		g.DrawImage(bitmap, new Rectangle(8, 8, 100, 70), -16, -12, 48, 36, GraphicsUnit.Pixel, tile);
		using ImageAttributes clamp = new();
		clamp.SetWrapMode(WrapMode.Clamp, Color.FromArgb(255, 0, 200, 0));
		g.DrawImage(bitmap, new Rectangle(120, 8, 100, 70), -8, -6, 32, 24, GraphicsUnit.Pixel, clamp);
	}

	private static void NestedMetafile(Graphics g)
	{
		using MemoryStream stream = Record(
			inner =>
			{
				inner.SmoothingMode = SmoothingMode.AntiAlias;
				inner.FillEllipse(Brushes.Red, 10, 10, 220, 148);
				using Font font = new("Arial", 20);
				inner.DrawString("nested", font, Brushes.White, 70, 70);
			});
		using Metafile nested = new(stream);
		g.DrawImage(nested, new Rectangle(10, 10, 120, 84));
		g.DrawImage(nested, new Rectangle(130, 90, 100, 70));
	}

	private static void Scene(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(Color.White);
		using GraphicsPath button = new();
		button.AddArc(10, 10, 20, 20, 180, 90);
		button.AddArc(110, 10, 20, 20, 270, 90);
		button.AddArc(110, 40, 20, 20, 0, 90);
		button.AddArc(10, 40, 20, 20, 90, 90);
		button.CloseFigure();
		using LinearGradientBrush fill = new(new Rectangle(10, 10, 120, 50), Color.White, Color.SteelBlue, LinearGradientMode.Vertical);
		g.FillPath(fill, button);
		g.DrawPath(Pens.DarkSlateGray, button);
		using Font font = new("Arial", 11, FontStyle.Bold);
		using StringFormat center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		g.DrawString("OK", font, Brushes.White, new RectangleF(10, 10, 120, 50), center);
		float[] values = { 30, 60, 45, 90, 70 };
		for (int i = 0; i < values.Length; i++)
		{
			g.FillRectangle(Brushes.Coral, 150 + (i * 16), 160 - values[i], 12, values[i]);
		}

		g.DrawLine(Pens.Black, 145, 160, 235, 160);
		g.FillPie(Brushes.MediumSeaGreen, 20, 80, 80, 80, -90, 120);
		g.FillPie(Brushes.Goldenrod, 20, 80, 80, 80, 30, 150);
		g.FillPie(Brushes.SlateBlue, 20, 80, 80, 80, 180, 90);
	}
}
