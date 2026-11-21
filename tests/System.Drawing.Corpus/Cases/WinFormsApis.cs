// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;

namespace DrawingCorpus.Cases;

/// <summary>
/// APIs WinForms uses: rounded rectangles, DrawImageAbort, GetNearestColor, BufferedGraphics, and the
/// ImageAttributes/ColorMatrix span overloads.
/// </summary>
/// <remarks>
/// The net8.0 golden runner references System.Drawing.Common 8.0, which lacks most .NET 9 APIs (rounded rectangles, the
/// point, path and matrix span overloads): their cases are compiled only when the API exists (the SDM flavour, or the
/// net9.0 golden runner with System.Drawing.Common 9). The span cases that have an array equivalent in .NET 8 use it in
/// the GDI+ flavour, so the goldens check that the span overloads behave like the array ones. Flush,
/// GetContextInfo(out ...) and TransformElements exist in System.Drawing.Common 8.0, so their cases run in both.
/// </remarks>
internal static class WinFormsApis
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		RegisterRoundedRectangles(list);
		RegisterDrawImageAbort(list);
		RegisterNearestColor(list);
		RegisterBufferedGraphics(list);
		RegisterSpanOverloads(list);
		RegisterGraphicsExtras(list);
	}

	private static void RegisterRoundedRectangles(CaseList list)
	{
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
		(string Name, RectangleF Rect, SizeF Radius)[] shapes =
		[
			("corner-20", new RectangleF(10, 10, 100, 50), new SizeF(20, 20)),
			("corner-30x10", new RectangleF(10, 10, 100, 50), new SizeF(30, 10)),
			("corner-zero", new RectangleF(10, 10, 100, 50), SizeF.Empty),
			("corner-zero-width", new RectangleF(10, 10, 100, 50), new SizeF(0, 12)),
			("corner-larger-than-rect", new RectangleF(10, 10, 100, 50), new SizeF(300, 200)),
			("corner-equals-rect", new RectangleF(10, 10, 100, 50), new SizeF(100, 50)),
			("corner-fractional", new RectangleF(10.5F, 10.25F, 60.5F, 30.75F), new SizeF(9.5F, 7.25F)),
			("corner-negative", new RectangleF(10, 10, 100, 50), new SizeF(-20, -20)),
			("rect-negative-width", new RectangleF(110, 10, -100, 50), new SizeF(20, 20)),
		];
		foreach ((string name, RectangleF rect, SizeF radius) in shapes)
		{
			list.Add("paths/rounded-rectangle-points-" + name, c =>
			{
				using GraphicsPath path = new();
				c.Throws("add", () => path.AddRoundedRectangle(rect, radius));
				c.Record("points", path.PathPoints, 0.01);
				c.Record("types", path.PathTypes.Select(t => (float)t).ToArray());
				c.Record("bounds", path.GetBounds(), 0.01);
			});
		}

		list.Add("paths/rounded-rectangle-points-int-overload", c =>
		{
			using GraphicsPath path = new();
			path.AddRoundedRectangle(new Rectangle(5, 6, 40, 30), new Size(10, 8));
			c.Record("points", path.PathPoints, 0.01);
			c.Record("types", path.PathTypes.Select(t => (float)t).ToArray());
		});
		list.Add("paths/rounded-rectangle-points-after-open-figure", c =>
		{
			using GraphicsPath path = new();
			path.AddLine(0, 0, 5, 5);
			path.AddRoundedRectangle(new RectangleF(10, 10, 40, 20), new SizeF(8, 8));
			path.AddLine(60, 60, 70, 70);
			c.Record("points", path.PathPoints, 0.01);
			c.Record("types", path.PathTypes.Select(t => (float)t).ToArray());
		});

		// Each call is recorded on its own: an empty corner makes GraphicsPath.AddArc throw inside the call.
		list.Add("fills/rounded-rectangle", 240, 140, c =>
		{
			Graphics g = c.G;
			c.Throws("int", () => g.FillRoundedRectangle(Brushes.SteelBlue, new Rectangle(10, 10, 100, 50), new Size(20, 20)));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			c.Throws("fractional", () => g.FillRoundedRectangle(Brushes.OrangeRed, new RectangleF(125.5F, 10.25F, 100, 50), new SizeF(40, 16)));
			c.Throws("corner-larger", () => g.FillRoundedRectangle(Brushes.SeaGreen, new RectangleF(10, 75, 100, 50), new SizeF(300, 300)));
			c.Throws("corner-empty", () => g.FillRoundedRectangle(Brushes.Goldenrod, new RectangleF(125, 75, 100, 50), SizeF.Empty));
		});
		list.Add("strokes/rounded-rectangle", 240, 140, c =>
		{
			Graphics g = c.G;
			using Pen thin = new(Color.Navy, 1);
			using Pen wide = new(Color.Crimson, 5) { LineJoin = LineJoin.Round };
			using Pen dashed = new(Color.DarkGreen, 2) { DashStyle = DashStyle.Dash };
			c.Throws("int", () => g.DrawRoundedRectangle(thin, new Rectangle(10, 10, 100, 50), new Size(20, 20)));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			c.Throws("wide", () => g.DrawRoundedRectangle(wide, new RectangleF(125.5F, 10.5F, 100, 50), new SizeF(30, 30)));
			c.Throws("dashed-corner-larger", () => g.DrawRoundedRectangle(dashed, new RectangleF(10, 75, 100, 50), new SizeF(120, 80)));
			c.Throws("corner-empty", () => g.DrawRoundedRectangle(thin, new RectangleF(125, 75, 100, 50), new SizeF(0, 0)));
		});
#endif
	}

	private static void RegisterDrawImageAbort(CaseList list)
	{
		// What GDI+ does with the callback: when and how often it calls it, what an abort draws, whether it throws.
		foreach ((string name, bool abort, bool large) in new[] { ("false", false, false), ("true", true, false), ("false-large", false, true), ("true-large", true, true) })
		{
			list.Add("drawimage/abort-callback-" + name, 160, 120, c =>
			{
				int size = large ? 1200 : 40;
				using Bitmap image = new(size, size, PixelFormat.Format32bppArgb);
				using (Graphics ig = Graphics.FromImage(image))
				{
					ig.Clear(Color.Red);
					ig.FillEllipse(Brushes.Blue, 0, 0, size, size);
				}

				int calls = 0;
				long data = -1;
				Graphics.DrawImageAbort callback = d =>
				{
					calls++;
					data = d.ToInt64();
					return abort;
				};
				c.Throws("rect-float", () => c.G.DrawImage(image, new Rectangle(5, 5, 70, 50), 0F, 0F, size, size, GraphicsUnit.Pixel, null, callback));
				c.Record("rect-float.calls", calls);
				c.Record("rect-float.data", data);
				calls = 0;
				data = -1;
				c.Throws("rect-int-data", () => c.G.DrawImage(image, new Rectangle(85, 5, 70, 50), 0, 0, size, size, GraphicsUnit.Pixel, null, callback, new IntPtr(1234)));
				c.Record("rect-int-data.calls", calls);
				c.Record("rect-int-data.data", data);
				calls = 0;
				data = -1;
				PointF[] points = [new(5, 65), new(75, 65), new(5, 115)];
				c.Throws("points-data", () => c.G.DrawImage(image, points, new RectangleF(0, 0, size, size), GraphicsUnit.Pixel, null, callback, 77));
				c.Record("points-data.calls", calls);
				c.Record("points-data.data", data);
				calls = 0;
				data = -1;
				using ImageAttributes attributes = new();
				attributes.SetGamma(0.8F);
				Point[] ipoints = [new(85, 65), new(155, 65), new(85, 115)];
				c.Throws("points-attributes", () => c.G.DrawImage(image, ipoints, new Rectangle(0, 0, size, size), GraphicsUnit.Pixel, attributes, callback));
				c.Record("points-attributes.calls", calls);
				c.Record("points-attributes.data", data);
			});
		}

		list.Add("drawimage/abort-callback-null", 80, 60, c =>
		{
			using Bitmap image = new(20, 20, PixelFormat.Format32bppArgb);
			using (Graphics ig = Graphics.FromImage(image))
			{
				ig.Clear(Color.Teal);
			}

			c.Throws("null-callback", () => c.G.DrawImage(image, new Rectangle(10, 10, 60, 40), 0, 0, 20, 20, GraphicsUnit.Pixel, null, null));
		});
	}

	private static void RegisterNearestColor(CaseList list)
	{
		PixelFormat[] formats =
		[
			PixelFormat.Format16bppRgb555, PixelFormat.Format16bppRgb565, PixelFormat.Format24bppRgb, PixelFormat.Format32bppRgb,
			PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format48bppRgb, PixelFormat.Format64bppArgb,
			PixelFormat.Format64bppPArgb, PixelFormat.Format8bppIndexed,
		];
		Color[] colors = [Color.Red, Color.FromArgb(12, 34, 56), Color.FromArgb(100, 200, 150, 50), Color.FromArgb(0, 10, 20, 30), Color.FromArgb(255, 123, 77, 201)];
		foreach (PixelFormat format in formats)
		{
			list.Add("misc/get-nearest-color-" + format.ToString().Replace("Format", string.Empty).ToLowerInvariant(), c =>
			{
				using Bitmap bitmap = new(8, 8, format);
				Graphics? g = null;
				c.Throws("fromimage", () => g = Graphics.FromImage(bitmap));
				if (g == null)
				{
					return;
				}

				using (g)
				{
					for (int i = 0; i < colors.Length; i++)
					{
						Color nearest = g.GetNearestColor(colors[i]);
						c.Record("color" + i, nearest);
						c.Record("color" + i + ".named", nearest.IsNamedColor);
					}
				}
			});
		}
	}

	private static void RegisterBufferedGraphics(CaseList list)
	{
		list.Add("misc/buffered-graphics-context", c =>
		{
			using BufferedGraphicsContext context = new();
			c.Record("maximum", context.MaximumBuffer.Width + "x" + context.MaximumBuffer.Height);
			c.Throws("maximum.zero", () => context.MaximumBuffer = new Size(0, 10));
			c.Throws("maximum.negative", () => context.MaximumBuffer = new Size(10, -1));
			c.Record("current.same", ReferenceEquals(BufferedGraphicsManager.Current, BufferedGraphicsManager.Current));
			using BufferedGraphics buffer = context.Allocate(c.G, new Rectangle(7, 9, 30, 20));
			using Matrix transform = buffer.Graphics.Transform;
			c.Record("graphics.transform", transform.Elements);
			c.Record("graphics.clip", buffer.Graphics.ClipBounds, 0.01);
			c.Record("graphics.pageunit", buffer.Graphics.PageUnit);
			c.Record("graphics.dpix", buffer.Graphics.DpiX);
		});
		list.Add("misc/buffered-graphics-render-sourcecopy", 120, 80, c =>
		{
			c.G.Clear(Color.FromArgb(255, 40, 120, 200));
			using BufferedGraphicsContext context = new();
			using (BufferedGraphics buffer = context.Allocate(c.G, new Rectangle(10, 10, 100, 60)))
			{
				Graphics bg = buffer.Graphics;
				bg.FillRectangle(Brushes.White, 10, 10, 50, 30);
				bg.FillEllipse(Brushes.DarkRed, 30, 20, 60, 40);
				using (SolidBrush translucent = new(Color.FromArgb(128, 255, 255, 0)))
				{
					bg.FillRectangle(translucent, 70, 15, 35, 50);
				}

				buffer.Render();
			}
		});
		list.Add("misc/buffered-graphics-render-target-transform", 120, 80, c =>
		{
			c.G.Clear(Color.Gainsboro);
			using BufferedGraphicsContext context = new();
			using BufferedGraphics buffer = context.Allocate(c.G, new Rectangle(20, 10, 60, 40));
			buffer.Graphics.Clear(Color.MediumPurple);
			buffer.Graphics.DrawLine(Pens.Black, 20, 10, 79, 49);
			c.G.TranslateTransform(15, 12);
			c.G.ScaleTransform(1.5F, 1.5F);
			c.G.SetClip(new Rectangle(0, 0, 40, 40));
			buffer.Render(c.G);
			c.G.ResetClip();
			c.G.ResetTransform();
			c.Record("compositing", c.G.CompositingMode);
		});
	}

	private static void RegisterSpanOverloads(CaseList list)
	{
		list.Add("imageattributes/remap-span", 120, 40, c =>
		{
			using Bitmap source = new(20, 20, PixelFormat.Format32bppArgb);
			using (Graphics sg = Graphics.FromImage(source))
			{
				sg.Clear(Color.Red);
				sg.FillRectangle(Brushes.Lime, 5, 5, 10, 10);
			}

			using ImageAttributes pairs = new();
			using ImageAttributes maps = new();
			using ImageAttributes typed = new();
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			pairs.SetRemapTable(new (Color OldColor, Color NewColor)[] { (Color.Red, Color.Blue), (Color.Lime, Color.FromArgb(128, 255, 255, 0)) });
			maps.SetRemapTable(new ColorMap[] { new() { OldColor = Color.Red, NewColor = Color.Purple } }.AsSpan());
			typed.SetRemapTable(ColorAdjustType.Bitmap, new (Color OldColor, Color NewColor)[] { (Color.Lime, Color.Orange) }.AsSpan());
#else
			pairs.SetRemapTable(new ColorMap[] { new() { OldColor = Color.Red, NewColor = Color.Blue }, new() { OldColor = Color.Lime, NewColor = Color.FromArgb(128, 255, 255, 0) } });
			maps.SetRemapTable(new ColorMap[] { new() { OldColor = Color.Red, NewColor = Color.Purple } });
			typed.SetRemapTable(new ColorMap[] { new() { OldColor = Color.Lime, NewColor = Color.Orange } }, ColorAdjustType.Bitmap);
#endif
			c.G.DrawImage(source, new Rectangle(5, 10, 20, 20), 0, 0, 20, 20, GraphicsUnit.Pixel, pairs);
			c.G.DrawImage(source, new Rectangle(35, 10, 20, 20), 0, 0, 20, 20, GraphicsUnit.Pixel, maps);
			c.G.DrawImage(source, new Rectangle(65, 10, 20, 20), 0, 0, 20, 20, GraphicsUnit.Pixel, typed);
		});
		list.Add("imageattributes/colormatrix-span", 80, 40, c =>
		{
			float[] values =
			[
				0.3F, 0.3F, 0.3F, 0, 0,
				0.59F, 0.59F, 0.59F, 0, 0,
				0.11F, 0.11F, 0.11F, 0, 0,
				0, 0, 0, 0.5F, 0,
				0.1F, 0, 0, 0, 1,
			];
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			ColorMatrix matrix = new(values.AsSpan());
#else
			ColorMatrix matrix = new(Enumerable.Range(0, 5).Select(r => values.Skip(r * 5).Take(5).ToArray()).ToArray());
#endif
			c.Record("m01", matrix.Matrix01);
			c.Record("m10", matrix.Matrix10);
			c.Record("m33", matrix.Matrix33);
			c.Record("m40", matrix.Matrix40);
			using Bitmap source = new(20, 20, PixelFormat.Format32bppArgb);
			using (Graphics sg = Graphics.FromImage(source))
			{
				sg.Clear(Color.OrangeRed);
				sg.FillEllipse(Brushes.DodgerBlue, 2, 2, 16, 16);
			}

			using ImageAttributes attributes = new();
			attributes.SetColorMatrix(matrix);
			c.G.DrawImage(source, new Rectangle(10, 10, 20, 20), 0, 0, 20, 20, GraphicsUnit.Pixel, attributes);
			c.G.DrawImage(source, new Rectangle(45, 10, 20, 20));
		});
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
		list.Add("imageattributes/colormatrix-span-length", c =>
		{
			c.Throws("empty", () => _ = new ColorMatrix(ReadOnlySpan<float>.Empty));
			c.Throws("24", () => _ = new ColorMatrix(new float[24].AsSpan()));
			c.Throws("26", () => _ = new ColorMatrix(new float[26].AsSpan()));
			c.Throws("25", () => _ = new ColorMatrix(new float[25].AsSpan()));
		});
#endif
	}

	private static void RegisterGraphicsExtras(CaseList list)
	{
		PointF[] points = [new(8, 60), new(30, 10), new(55, 50), new(80, 12), new(100, 58), new(60, 70), new(20, 68)];
		PointF[] bezier = [new(6, 40), new(20, 0), new(45, 75), new(60, 30), new(75, -5), new(95, 70), new(112, 35)];
		RectangleF[] rects = [new(4.5F, 4, 30, 14), new(70, 52.5F, 40, 20)];

		// The .NET 9 span overloads, drawn with spans (image) and compared with the array overloads (values). System.Drawing.Common
		// 8 has only the DrawString span overload: its golden flavour draws the rest with the array overloads, which
		// misc/span-overloads-equal-arrays shows draw the same pixels on GDI+.
		void DrawWith(Graphics g, bool spans)
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Pen pen = new(Color.Navy, 2);
			if (spans)
			{
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
				g.FillClosedCurve(Brushes.LightSteelBlue, points.AsSpan(), FillMode.Winding, 0.6F);
				g.DrawLines(pen, points.AsSpan());
				g.DrawBeziers(Pens.Crimson, bezier.AsSpan());
				g.DrawCurve(Pens.DarkGreen, points.AsSpan(), 1, 3, 0.8F);
				g.FillRectangles(Brushes.Goldenrod, rects.AsSpan());
				g.DrawPolygon(Pens.Black, points.AsSpan(0, 3));
#else
				g.FillClosedCurve(Brushes.LightSteelBlue, points, FillMode.Winding, 0.6F);
				g.DrawLines(pen, points);
				g.DrawBeziers(Pens.Crimson, bezier);
				g.DrawCurve(Pens.DarkGreen, points, 1, 3, 0.8F);
				g.FillRectangles(Brushes.Goldenrod, rects);
				g.DrawPolygon(Pens.Black, points.AsSpan(0, 3).ToArray());
#endif
				g.DrawString("span".AsSpan(), new Font("Arial", 9), Brushes.Black, 40, 2);
			}
			else
			{
				g.FillClosedCurve(Brushes.LightSteelBlue, points, FillMode.Winding, 0.6F);
				g.DrawLines(pen, points);
				g.DrawBeziers(Pens.Crimson, bezier);
				g.DrawCurve(Pens.DarkGreen, points, 1, 3, 0.8F);
				g.FillRectangles(Brushes.Goldenrod, rects);
				g.DrawPolygon(Pens.Black, points.AsSpan(0, 3).ToArray());
				g.DrawString("span", new Font("Arial", 9), Brushes.Black, 40, 2);
			}
		}

		list.Add("misc/span-overloads-draw", 120, 80, c => DrawWith(c.G, spans: true));
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER

		// Each step on its own: GDI+ fails GetPathPoints(Span) with OutOfMemoryException ("Buffer is too small") when the
		// span is shorter than the path, which used to end the case.
		list.Add("misc/span-overloads-equal-arrays", c =>
		{
			c.Try("pixels.equal", () =>
			{
				using Bitmap a = new(120, 80, PixelFormat.Format32bppArgb);
				using Bitmap b = new(120, 80, PixelFormat.Format32bppArgb);
				using (Graphics g = Graphics.FromImage(a))
				{
					DrawWith(g, spans: false);
				}

				using (Graphics g = Graphics.FromImage(b))
				{
					DrawWith(g, spans: true);
				}

				for (int y = 0; y < 80; y++)
				{
					for (int x = 0; x < 120; x++)
					{
						if (a.GetPixel(x, y) != b.GetPixel(x, y))
						{
							return false;
						}
					}
				}

				return true;
			});
			using GraphicsPath pa = new();
			using GraphicsPath pb = new();
			pa.AddCurve(points, 0.7F);
			pa.AddBeziers(bezier);
			pb.AddCurve(points.AsSpan(), 0.7F);
			pb.AddBeziers(bezier.AsSpan());
			c.Try("path.equal", () => pa.PathPoints.SequenceEqual(pb.PathPoints) && pa.PathTypes.SequenceEqual(pb.PathTypes));
			c.Record("path.count", pb.PointCount);
			PointF[] shortPoints = new PointF[4];
			c.Try("path.getpoints.short.returns", () => pb.GetPathPoints(shortPoints.AsSpan()));
			c.Record("path.getpoints.short", shortPoints, 0.01);
			c.Try("path.getpoints.empty-span", () => pb.GetPathPoints(Span<PointF>.Empty));
			PointF[] exact = new PointF[pb.PointCount];
			c.Try("path.getpoints.exact.returns", () => pb.GetPathPoints(exact.AsSpan()));
			c.Record("path.getpoints.exact.equal", exact.SequenceEqual(pb.PathPoints));
			PointF[] longer = Enumerable.Repeat(new PointF(-1, -1), 200).ToArray();
			c.Try("path.getpoints.long.returns", () => pb.GetPathPoints(longer.AsSpan()));
			c.Record("path.getpoints.long.head-equal", longer.Take(pb.PointCount).SequenceEqual(pb.PathPoints));
			c.Record("path.getpoints.long.tail-untouched", longer.Skip(pb.PointCount).All(p => p == new PointF(-1, -1)));
			byte[] shortTypes = new byte[4];
			c.Try("path.gettypes.short.returns", () => pb.GetPathTypes(shortTypes.AsSpan()));
			c.Record("path.gettypes.short", shortTypes.Select(t => (float)t).ToArray());
			byte[] exactTypes = new byte[pb.PointCount];
			c.Try("path.gettypes.exact.returns", () => pb.GetPathTypes(exactTypes.AsSpan()));
			c.Record("path.gettypes.exact.equal", exactTypes.SequenceEqual(pb.PathTypes));
			byte[] longerTypes = Enumerable.Repeat((byte)0xEE, 200).ToArray();
			c.Try("path.gettypes.long.returns", () => pb.GetPathTypes(longerTypes.AsSpan()));
			c.Record("path.gettypes.long.tail-untouched", longerTypes.Skip(pb.PointCount).All(t => t == 0xEE));
			using GraphicsPath empty = new();
			c.Try("empty.getpoints.empty-span", () => empty.GetPathPoints(Span<PointF>.Empty));
			c.Try("empty.getpoints.4", () => empty.GetPathPoints(new PointF[4].AsSpan()));
			c.Try("empty.gettypes.empty-span", () => empty.GetPathTypes(Span<byte>.Empty));
			c.Try("empty.gettypes.4", () => empty.GetPathTypes(new byte[4].AsSpan()));
		});
#endif

		// The in-place transformations; System.Drawing.Common 8 has only the array overloads, which its golden flavour
		// uses (they transform the array in place too). The ".array" values use the array overloads in both flavours,
		// the halves (x.5) show how each integer overload rounds.
		list.Add("misc/span-overloads-transform-in-place", c =>
		{
			c.G.TranslateTransform(3, 4);
			c.G.ScaleTransform(2, 1.5F);
			PointF[] pts = [new(1, 1), new(10, -2)];
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			c.G.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<PointF>)pts);
#else
			c.G.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, pts);
#endif
			c.Record("graphics", pts, 0.01);
			Point[] ints = [new(1, 2)];
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			c.G.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<Point>)ints);
#else
			c.G.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, ints);
#endif
			c.Record("graphics.int", ints[0].X + "," + ints[0].Y);
			using Matrix matrix = new(2, 0.5F, 0, 3, 10, 20);
			PointF[] m = [new(1, 1)];
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			matrix.TransformPoints((ReadOnlySpan<PointF>)m);
#else
			matrix.TransformPoints(m);
#endif
			c.Record("matrix.points", m, 0.01);
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			matrix.TransformVectors((ReadOnlySpan<PointF>)m);
#else
			matrix.TransformVectors(m);
#endif
			c.Record("matrix.vectors", m, 0.01);
			Point[] v = [new(3, 1)];
#if !CORPUS_GDIPLUS || NET9_0_OR_GREATER
			matrix.VectorTransformPoints((ReadOnlySpan<Point>)v);
#else
			matrix.VectorTransformPoints(v);
#endif
			c.Record("matrix.vector-points", v[0].X + "," + v[0].Y);
			Point[] va = [new(3, 1)];
			c.Try("matrix.vector-points.array", () => { matrix.VectorTransformPoints(va); return Format(va); });

			// Halves, positive and negative, through every integer overload.
			Point[] halves = [new(1, 1), new(3, -1), new(-3, -5), new(5, -7), new(-1, 9)];
			using Matrix half = new(0.5F, 0, 0, 0.5F, 0, 0);
			c.Try("halves.matrix.points", () => { Point[] p = (Point[])halves.Clone(); half.TransformPoints(p); return Format(p); });
			c.Try("halves.matrix.vectors", () => { Point[] p = (Point[])halves.Clone(); half.TransformVectors(p); return Format(p); });
			c.Try("halves.matrix.vector-points", () => { Point[] p = (Point[])halves.Clone(); half.VectorTransformPoints(p); return Format(p); });
			using Matrix halfOffset = new(1, 0, 0, 1, 0.5F, -0.5F);
			c.Try("halves.matrix.offset-points", () => { Point[] p = (Point[])halves.Clone(); halfOffset.TransformPoints(p); return Format(p); });
			c.G.ResetTransform();
			c.G.ScaleTransform(0.5F, 0.5F);
			c.Try("halves.graphics", () => { Point[] p = (Point[])halves.Clone(); c.G.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, p); return Format(p); });
			c.G.ResetTransform();

			static string Format(Point[] p) => string.Join(";", p.Select(q => q.X + "," + q.Y));
		});
		list.Add("misc/flush", c =>
		{
			using Bitmap bitmap = new(8, 8);
			Graphics g = Graphics.FromImage(bitmap);
			c.Throws("flush", () => g.Flush());
			c.Throws("flush.sync", () => g.Flush(FlushIntention.Sync));
			c.Throws("flush.flush", () => g.Flush(FlushIntention.Flush));
			g.Dispose();
			c.Throws("flush.disposed", () => g.Flush());
		});
		list.Add("misc/transform-elements", c =>
		{
			Graphics g = c.G;
			c.Record("initial.identity", g.TransformElements.IsIdentity);
			g.TranslateTransform(5, 6);
			g.RotateTransform(30);
			Matrix3x2 e = g.TransformElements;
			c.Record("rotated", new[] { e.M11, e.M12, e.M21, e.M22, e.M31, e.M32 }, 0.0001);
			c.Throws("set", () => g.TransformElements = new Matrix3x2(2, 0, 0, 3, 7, 8));
			using (Matrix m = g.Transform)
			{
				c.Record("set.transform", m.Elements, 0.0001);
			}

			c.Throws("set.singular", () => g.TransformElements = new Matrix3x2(0, 0, 0, 0, 1, 1));
			using (Matrix m = g.Transform)
			{
				c.Record("after-singular.transform", m.Elements, 0.0001);
			}

			g.ResetTransform();
		});
		list.Add("misc/get-context-info", c =>
		{
			Graphics g = c.G;
			g.GetContextInfo(out PointF offset, out Region? clip);
			c.Record("initial.offset", offset);
			c.Record("initial.clip-null", clip == null);
			clip?.Dispose();
			g.TranslateTransform(3, 4);
			g.SetClip(new Rectangle(1, 2, 10, 12));
			g.GetContextInfo(out offset, out clip);
			c.Record("translated.offset", offset);
			c.Record("translated.clip", clip?.GetBounds(g) ?? RectangleF.Empty);
			clip?.Dispose();
			GraphicsContainer container = g.BeginContainer();
			g.TranslateTransform(10, 20);
			g.ScaleTransform(2, 2);
			g.SetClip(new Rectangle(0, 0, 4, 4));
			g.GetContextInfo(out offset, out clip);
			c.Record("container.offset", offset);
			c.Record("container.clip", clip?.GetBounds(g) ?? RectangleF.Empty);
			clip?.Dispose();
			g.GetContextInfo(out PointF only);
			c.Record("container.offset-only", only);
#pragma warning disable SYSLIB0016
			object info = g.GetContextInfo();
#pragma warning restore SYSLIB0016
			if (info is object[] parts && parts.Length == 2 && parts[0] is Region region && parts[1] is Matrix matrix)
			{
				c.Record("object.clip", region.GetBounds(g));
				c.Record("object.transform", matrix.Elements, 0.0001);
				region.Dispose();
				matrix.Dispose();
			}
			else
			{
				c.Record("object", info?.GetType().FullName);
			}

			g.EndContainer(container);
			g.ResetTransform();
			g.ResetClip();

			// More steps, each on its own, to pin the rules down: a container clip that overlaps the local one, a local
			// clip left infinite, a Save inside a container, nested containers, the page scale.
			c.Try("overlap", () =>
			{
				g.TranslateTransform(3, 4);
				g.SetClip(new Rectangle(1, 2, 30, 32));
				GraphicsContainer k = g.BeginContainer();
				g.TranslateTransform(10, 20);
				g.ScaleTransform(2, 2);
				g.SetClip(new Rectangle(0, 0, 4, 4));
				g.GetContextInfo(out PointF o, out Region? r);
				string text = Describe(o, r, g);
				r?.Dispose();
				g.EndContainer(k);
				g.ResetTransform();
				g.ResetClip();
				return text;
			});
			c.Try("local-infinite", () =>
			{
				g.TranslateTransform(3, 4);
				g.SetClip(new Rectangle(1, 2, 30, 32));
				GraphicsContainer k = g.BeginContainer();
				g.TranslateTransform(10, 20);
				g.GetContextInfo(out PointF o, out Region? r);
				string text = Describe(o, r, g);
				r?.Dispose();
				g.EndContainer(k);
				g.ResetTransform();
				g.ResetClip();
				return text;
			});
			c.Try("save-in-container", () =>
			{
				g.TranslateTransform(3, 4);
				GraphicsContainer k = g.BeginContainer();
				g.TranslateTransform(10, 20);
				GraphicsState s = g.Save();
				g.ScaleTransform(2, 2);
				g.GetContextInfo(out PointF o);
				g.Restore(s);
				g.EndContainer(k);
				g.ResetTransform();
				return o.X + "," + o.Y;
			});
			c.Try("save-only", () =>
			{
				g.TranslateTransform(3, 4);
				GraphicsState s = g.Save();
				g.TranslateTransform(10, 20);
				g.ScaleTransform(2, 2);
				g.GetContextInfo(out PointF o);
				g.Restore(s);
				g.ResetTransform();
				return o.X + "," + o.Y;
			});
			c.Try("nested", () =>
			{
				g.TranslateTransform(1, 2);
				g.ScaleTransform(3, 3);
				GraphicsContainer k1 = g.BeginContainer();
				g.TranslateTransform(4, 5);
				g.ScaleTransform(2, 2);
				GraphicsContainer k2 = g.BeginContainer();
				g.TranslateTransform(6, 7);
				g.ScaleTransform(5, 5);
				g.GetContextInfo(out PointF o);
#pragma warning disable SYSLIB0016
				object nestedInfo = g.GetContextInfo();
#pragma warning restore SYSLIB0016
				string text = o.X + "," + o.Y;
				if (nestedInfo is object[] p && p.Length == 2 && p[1] is Matrix mm)
				{
					text += " m=" + string.Join(",", mm.Elements.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
					mm.Dispose();
					(p[0] as Region)?.Dispose();
				}

				g.EndContainer(k2);
				g.EndContainer(k1);
				g.ResetTransform();
				return text;
			});
			c.Try("page-scale", () =>
			{
				g.PageScale = 2;
				g.TranslateTransform(3, 4);
				g.SetClip(new Rectangle(1, 2, 10, 12));
				g.GetContextInfo(out PointF o, out Region? r);
				string text = Describe(o, r, g);
				r?.Dispose();
				g.ResetTransform();
				g.ResetClip();
				g.PageScale = 1;
				return text;
			});
			c.Try("probe.empty-region-translated", () =>
			{
				using Region r = new();
				r.MakeEmpty();
				r.Translate(5, 6);
				return Bounds(r.GetBounds(g));
			});
			c.Try("probe.zero-rect-region", () =>
			{
				using Region r = new(new RectangleF(5, 6, 0, 0));
				return Bounds(r.GetBounds(g));
			});

			static string Bounds(RectangleF b)
				=> string.Join(",", new[] { b.X, b.Y, b.Width, b.Height }.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

			static string Describe(PointF o, Region? r, Graphics g)
				=> o.X + "," + o.Y + " clip=" + (r == null ? "null" : Bounds(r.GetBounds(g)));
		});
	}
}
