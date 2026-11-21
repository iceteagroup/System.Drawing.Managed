// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The System.Drawing.Common 9 span overloads draw and build exactly like the array ones, and the other WinForms
/// members (Flush, GetContextInfo, TransformElements, CopyFromScreen).
/// </summary>
public class SpanOverloadTests
{
	private static readonly PointF[] PointsF = [new(5, 30), new(20, 4), new(35, 28), new(50, 6), new(58, 34), new(30, 38), new(10, 36)];
	private static readonly Point[] PointsI = Array.ConvertAll(PointsF, p => Point.Round(p));
	private static readonly PointF[] BezierF = [new(4, 30), new(15, 0), new(30, 40), new(40, 10), new(48, -5), new(55, 35), new(60, 20)];
	private static readonly Point[] BezierI = Array.ConvertAll(BezierF, p => Point.Round(p));
	private static readonly RectangleF[] RectsF = [new(3.5F, 4, 20, 10), new(30, 15.5F, 25, 18)];
	private static readonly Rectangle[] RectsI = [new(3, 4, 20, 10), new(30, 15, 25, 18)];

	public static TheoryData<string> Draws()
	{
		TheoryData<string> data = new();
		foreach (string name in Pairs.Keys)
		{
			data.Add(name);
		}

		return data;
	}

	private static readonly Dictionary<string, (Action<Graphics> Array, Action<Graphics> Span)> Pairs = new()
	{
		["DrawLines-F"] = (g => g.DrawLines(Pens.Red, PointsF), g => g.DrawLines(Pens.Red, PointsF.AsSpan())),
		["DrawLines-I"] = (g => g.DrawLines(Pens.Red, PointsI), g => g.DrawLines(Pens.Red, PointsI.AsSpan())),
		["DrawPolygon-F"] = (g => g.DrawPolygon(Pens.Red, PointsF), g => g.DrawPolygon(Pens.Red, PointsF.AsSpan())),
		["DrawPolygon-I"] = (g => g.DrawPolygon(Pens.Red, PointsI), g => g.DrawPolygon(Pens.Red, PointsI.AsSpan())),
		["FillPolygon-F"] = (g => g.FillPolygon(Brushes.Red, PointsF, FillMode.Winding), g => g.FillPolygon(Brushes.Red, PointsF.AsSpan(), FillMode.Winding)),
		["FillPolygon-I"] = (g => g.FillPolygon(Brushes.Red, PointsI), g => g.FillPolygon(Brushes.Red, PointsI.AsSpan())),
		["DrawBeziers-F"] = (g => g.DrawBeziers(Pens.Red, BezierF), g => g.DrawBeziers(Pens.Red, BezierF.AsSpan())),
		["DrawBeziers-I"] = (g => g.DrawBeziers(Pens.Red, BezierI), g => g.DrawBeziers(Pens.Red, BezierI.AsSpan())),
		["DrawCurve-F"] = (g => g.DrawCurve(Pens.Red, PointsF, 1, 3, 0.8F), g => g.DrawCurve(Pens.Red, PointsF.AsSpan(), 1, 3, 0.8F)),
		["DrawCurve-F2"] = (g => g.DrawCurve(Pens.Red, PointsF, 1, 3), g => g.DrawCurve(Pens.Red, PointsF.AsSpan(), 1, 3)),
		["DrawCurve-I"] = (g => g.DrawCurve(Pens.Red, PointsI, 0.3F), g => g.DrawCurve(Pens.Red, PointsI.AsSpan(), 0.3F)),
		["DrawClosedCurve-F"] = (g => g.DrawClosedCurve(Pens.Red, PointsF, 0.7F, FillMode.Winding), g => g.DrawClosedCurve(Pens.Red, PointsF.AsSpan(), 0.7F, FillMode.Winding)),
		["DrawClosedCurve-I"] = (g => g.DrawClosedCurve(Pens.Red, PointsI), g => g.DrawClosedCurve(Pens.Red, PointsI.AsSpan())),
		["FillClosedCurve-F"] = (g => g.FillClosedCurve(Brushes.Red, PointsF, FillMode.Winding, 0.9F), g => g.FillClosedCurve(Brushes.Red, PointsF.AsSpan(), FillMode.Winding, 0.9F)),
		["FillClosedCurve-I"] = (g => g.FillClosedCurve(Brushes.Red, PointsI, FillMode.Alternate), g => g.FillClosedCurve(Brushes.Red, PointsI.AsSpan(), FillMode.Alternate)),
		["DrawRectangles-F"] = (g => g.DrawRectangles(Pens.Red, RectsF), g => g.DrawRectangles(Pens.Red, RectsF.AsSpan())),
		["DrawRectangles-I"] = (g => g.DrawRectangles(Pens.Red, RectsI), g => g.DrawRectangles(Pens.Red, RectsI.AsSpan())),
		["FillRectangles-F"] = (g => g.FillRectangles(Brushes.Red, RectsF), g => g.FillRectangles(Brushes.Red, RectsF.AsSpan())),
		["FillRectangles-I"] = (g => g.FillRectangles(Brushes.Red, RectsI), g => g.FillRectangles(Brushes.Red, RectsI.AsSpan())),
		["DrawString-xy"] = (g => g.DrawString("Span", SystemFonts.DefaultFont, Brushes.Black, 2, 3), g => g.DrawString("Span".AsSpan(), SystemFonts.DefaultFont, Brushes.Black, 2, 3)),
		["DrawString-rect"] = (g => g.DrawString("Span text wraps", SystemFonts.DefaultFont, Brushes.Black, new RectangleF(2, 2, 40, 30), StringFormat.GenericTypographic), g => g.DrawString("Span text wraps".AsSpan(), SystemFonts.DefaultFont, Brushes.Black, new RectangleF(2, 2, 40, 30), StringFormat.GenericTypographic)),
	};

	[Theory]
	[MemberData(nameof(Draws))]
	public void SpanOverloadDrawsLikeTheArrayOverload(string name)
	{
		(Action<Graphics> array, Action<Graphics> span) = Pairs[name];
		Assert.Equal(Render(array), Render(span));
	}

	[Fact]
	public void SpanOverloadsMeasureLikeTheStringOverloads()
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Font font = SystemFonts.DefaultFont;
		const string Text = "Measure this text";
		Assert.Equal(g.MeasureString(Text, font), g.MeasureString(Text.AsSpan(), font));
		Assert.Equal(g.MeasureString(Text, font, 40), g.MeasureString(Text.AsSpan(), font, 40));
		Assert.Equal(g.MeasureString(Text, font, new SizeF(40, 100), null, out int c1, out int l1), g.MeasureString(Text.AsSpan(), font, new SizeF(40, 100), null, out int c2, out int l2));
		Assert.Equal((c1, l1), (c2, l2));
		Assert.Equal(g.MeasureString(Text, font, new SizeF(40, 100)), g.MeasureStringInternal(Text.AsSpan(), font, new RectangleF(5, 5, 40, 100), null, out _, out _));
		using StringFormat format = new();
		format.SetMeasurableCharacterRanges([new CharacterRange(0, 7)]);
		Region[] a = g.MeasureCharacterRanges(Text, font, new RectangleF(0, 0, 200, 50), format);
		Region[] b = g.MeasureCharacterRanges(Text.AsSpan(), font, new RectangleF(0, 0, 200, 50), format);
		Assert.Equal(a[0].GetBounds(g), b[0].GetBounds(g));
	}

	[Fact]
	public void TransformPointsWritesIntoTheSpan()
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TranslateTransform(3, 4);
		g.ScaleTransform(2, 2);
		PointF[] expected = [new(1, 1), new(2.5F, -3)];
		PointF[] actual = (PointF[])expected.Clone();
		g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, expected);
		g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<PointF>)actual);
		Assert.Equal(expected, actual);
		Point[] ints = [new(1, 2)];
		g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, (ReadOnlySpan<Point>)ints);
		Assert.Equal(new Point(5, 8), ints[0]);

		using Matrix matrix = new(2, 0, 0, 3, 10, 20);
		PointF[] m = [new(1, 1)];
		matrix.TransformPoints((ReadOnlySpan<PointF>)m);
		Assert.Equal(new PointF(12, 23), m[0]);
		matrix.TransformVectors((ReadOnlySpan<PointF>)m);
		Assert.Equal(new PointF(24, 69), m[0]);
		Point[] v = [new(1, 1)];
		matrix.VectorTransformPoints((ReadOnlySpan<Point>)v);
		Assert.Equal(new Point(2, 3), v[0]);

		// GDI+ (misc/span-overloads-transform-in-place): integer results round halves up, floor(x + 0.5): 4.5 to 5.
		using Matrix skew = new(2, 0.5F, 0, 3, 10, 20);
		Point[] half = [new(3, 1)];
		skew.VectorTransformPoints((ReadOnlySpan<Point>)half);
		Assert.Equal(new Point(6, 5), half[0]);
		Point[] halfArray = [new(3, 1)];
		skew.VectorTransformPoints(halfArray);
		Assert.Equal(new Point(6, 5), halfArray[0]);

		// Negative halves round up too: -1.5 to -1, -2.5 to -2, -0.5 to 0, in every integer overload.
		Point[] halves = [new(1, 1), new(3, -1), new(-3, -5), new(5, -7), new(-1, 9)];
		Point[] expectedHalves = [new(1, 1), new(2, 0), new(-1, -2), new(3, -3), new(0, 5)];
		using Matrix halfScale = new(0.5F, 0, 0, 0.5F, 0, 0);
		Point[] byPoints = (Point[])halves.Clone();
		halfScale.TransformPoints(byPoints);
		Assert.Equal(expectedHalves, byPoints);
		Point[] byVectors = (Point[])halves.Clone();
		halfScale.TransformVectors(byVectors);
		Assert.Equal(expectedHalves, byVectors);
		using Bitmap halfBitmap = new(4, 4);
		using Graphics halfGraphics = Graphics.FromImage(halfBitmap);
		halfGraphics.ScaleTransform(0.5F, 0.5F);
		Point[] byGraphics = (Point[])halves.Clone();
		halfGraphics.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, byGraphics);
		Assert.Equal(expectedHalves, byGraphics);
	}

	[Fact]
	public void PathSpanOverloadsBuildTheSamePath()
	{
		Action<GraphicsPath>[] arrays =
		[
			p => p.AddLines(PointsF), p => p.AddLines(PointsI), p => p.AddBeziers(BezierF), p => p.AddBeziers(BezierI),
			p => p.AddCurve(PointsF, 0.7F), p => p.AddCurve(PointsI), p => p.AddClosedCurve(PointsF), p => p.AddClosedCurve(PointsI, 0.2F),
			p => p.AddPolygon(PointsF), p => p.AddPolygon(PointsI), p => p.AddRectangles(RectsF), p => p.AddRectangles(RectsI),
		];
		Action<GraphicsPath>[] spans =
		[
			p => p.AddLines(PointsF.AsSpan()), p => p.AddLines(PointsI.AsSpan()), p => p.AddBeziers(BezierF.AsSpan()), p => p.AddBeziers(BezierI.AsSpan()),
			p => p.AddCurve(PointsF.AsSpan(), 0.7F), p => p.AddCurve(PointsI.AsSpan()), p => p.AddClosedCurve(PointsF.AsSpan()), p => p.AddClosedCurve(PointsI.AsSpan(), 0.2F),
			p => p.AddPolygon(PointsF.AsSpan()), p => p.AddPolygon(PointsI.AsSpan()), p => p.AddRectangles(RectsF.AsSpan()), p => p.AddRectangles(RectsI.AsSpan()),
		];
		for (int i = 0; i < arrays.Length; i++)
		{
			using GraphicsPath a = new();
			using GraphicsPath b = new();
			arrays[i](a);
			spans[i](b);
			Assert.Equal(a.PathPoints, b.PathPoints);
			Assert.Equal(a.PathTypes, b.PathTypes);
		}

		using GraphicsPath source = new();
		source.AddLines(PointsF);
		using GraphicsPath fromSpans = new(source.PathPoints.AsSpan(), source.PathTypes.AsSpan(), FillMode.Winding);
		Assert.Equal(source.PathPoints, fromSpans.PathPoints);
		Assert.Equal(FillMode.Winding, fromSpans.FillMode);

		// GDI+ (misc/span-overloads-equal-arrays): a span shorter than the path fails with InsufficientBuffer, which
		// System.Drawing.Common reports as an OutOfMemoryException.
		Assert.Throws<OutOfMemoryException>(() => source.GetPathPoints(new PointF[3].AsSpan()));
		Assert.Throws<OutOfMemoryException>(() => source.GetPathTypes(new byte[3].AsSpan()));

		// An empty span returns 0 (GDI+ is not called).
		Assert.Equal(0, source.GetPathPoints(Span<PointF>.Empty));
		Assert.Equal(0, source.GetPathTypes(Span<byte>.Empty));
		Span<PointF> points = stackalloc PointF[PointsF.Length];
		Span<byte> types = stackalloc byte[PointsF.Length];
		Assert.Equal(PointsF.Length, source.GetPathPoints(points));
		Assert.Equal(PointsF.Length, source.GetPathTypes(types));
		Assert.Equal(source.PathPoints[2], points[2]);
		PointF[] all = new PointF[20];
		Assert.Equal(PointsF.Length, source.GetPathPoints(all));

		using GraphicsPathIterator iterator = new(source);
		PointF[] ip = new PointF[PointsF.Length];
		byte[] it = new byte[PointsF.Length];
		Assert.Equal(PointsF.Length, iterator.Enumerate(ip.AsSpan(), it.AsSpan()));
		Assert.Equal(source.PathPoints, ip);
		Assert.Equal(2, iterator.CopyData(ip.AsSpan(0, 2), it.AsSpan(0, 2), 1, 2));
		Assert.Equal(source.PathPoints[2], ip[1]);

		using GraphicsPath warpedA = (GraphicsPath)source.Clone();
		using GraphicsPath warpedB = (GraphicsPath)source.Clone();
		PointF[] dest = [new(0, 0), new(100, 10), new(10, 80)];
		warpedA.Warp(dest, new RectangleF(0, 0, 60, 40));
		warpedB.Warp(dest.AsSpan(), new RectangleF(0, 0, 60, 40));
		Assert.Equal(warpedA.PathPoints, warpedB.PathPoints);
	}

	[Fact]
	public void PathGradientBrushSpanConstructors()
	{
		int[] Fill(Brush brush)
		{
			using Bitmap bitmap = new(64, 44, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.FillRectangle(brush, 0, 0, 64, 44);
			}

			return RoundedRectangleTests.Pixels(bitmap);
		}

		using PathGradientBrush a = new(PointsF, WrapMode.TileFlipX) { CenterColor = Color.Red, SurroundColors = [Color.Blue] };
		using PathGradientBrush b = new(WrapMode.TileFlipX, PointsF.AsSpan()) { CenterColor = Color.Red, SurroundColors = [Color.Blue] };
		Assert.Equal(Fill(a), Fill(b));
		using PathGradientBrush c = new(PointsI) { CenterColor = Color.Red, SurroundColors = [Color.Blue] };
		using PathGradientBrush d = new(PointsI.AsSpan()) { CenterColor = Color.Red, SurroundColors = [Color.Blue] };
		Assert.Equal(Fill(c), Fill(d));
	}

	[Fact]
	public void FlushValidatesTheState()
	{
		using Bitmap bitmap = new(4, 4);
		Graphics g = Graphics.FromImage(bitmap);
		g.Flush();
		g.Flush(FlushIntention.Sync);
		g.Dispose();
		Assert.Throws<ArgumentException>(() => g.Flush());
		Assert.Throws<ArgumentException>(() => g.Flush(FlushIntention.Flush));
	}

	[Fact]
	public void TransformElementsIsTheWorldTransform()
	{
		using Bitmap bitmap = new(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.True(g.TransformElements.IsIdentity);
		g.TranslateTransform(5, 6);
		g.RotateTransform(30);
		using (Matrix m = g.Transform)
		{
			Assert.Equal(m.MatrixElements, g.TransformElements);
		}

		g.TransformElements = new Matrix3x2(2, 0, 0, 3, 7, 8);
		using (Matrix m = g.Transform)
		{
			Assert.Equal(new float[] { 2, 0, 0, 3, 7, 8 }, m.Elements);
		}

		Assert.Throws<ArgumentException>(() => g.TransformElements = new Matrix3x2(0, 0, 0, 0, 1, 1));
	}

	[Fact]
	public void GetContextInfoIsTheCumulativeOffsetAndClip()
	{
		using Bitmap bitmap = new(40, 40);
		using Graphics g = Graphics.FromImage(bitmap);
		g.GetContextInfo(out PointF offset, out Region? clip);
		Assert.Equal(PointF.Empty, offset);
		Assert.Null(clip);

		g.TranslateTransform(3, 4);
		g.SetClip(new Rectangle(1, 2, 10, 12));
		GraphicsContainer container = g.BeginContainer();
		g.TranslateTransform(10, 20);
		g.GetContextInfo(out offset, out clip);
		Assert.Equal(new PointF(13, 24), offset);
		Assert.NotNull(clip);

		// The clip is in the current world coordinates: device (4, 6, 10, 12) less the device offset (13, 24).
		Assert.Equal(new RectangleF(-9, -18, 10, 12), clip!.GetBounds(g));
		clip.Dispose();

		// GDI+ (misc/get-context-info): the container offset is prepended to the local transformation, so a local
		// scale scales it: (10, 20) + 2 * (3, 4).
		g.ScaleTransform(2, 2);
		g.SetClip(new Rectangle(0, 0, 4, 4));
		g.GetContextInfo(out PointF only);
		Assert.Equal(new PointF(16, 28), only);
		g.GetContextInfo(out _, out clip);
		Assert.Equal(new RectangleF(-6.5F, -12, 0, 0), clip!.GetBounds(g));
		clip.Dispose();
#pragma warning disable SYSLIB0016
		object[] info = (object[])g.GetContextInfo();
#pragma warning restore SYSLIB0016
		using Region region = Assert.IsType<Region>(info[0]);
		using Matrix matrix = Assert.IsType<Matrix>(info[1]);
		Assert.Equal(new float[] { 2, 0, 0, 2, 16, 28 }, matrix.Elements);
		Assert.Equal(new RectangleF(-6.5F, -12, 0, 0), region.GetBounds(g));
		g.EndContainer(container);
		g.ResetTransform();
		g.ResetClip();

		// Save states count like containers, with the transformation they saved, which a Save does not reset
		// (save-only: (13, 24) + 2 (3, 4); save-in-container: (10, 20) + 2 ((3, 4) + (10, 20))).
		g.TranslateTransform(3, 4);
		GraphicsState state = g.Save();
		g.TranslateTransform(10, 20);
		g.ScaleTransform(2, 2);
		g.GetContextInfo(out offset);
		Assert.Equal(new PointF(19, 32), offset);
		g.Restore(state);
		container = g.BeginContainer();
		g.TranslateTransform(10, 20);
		state = g.Save();
		g.ScaleTransform(2, 2);
		g.GetContextInfo(out offset);
		Assert.Equal(new PointF(36, 68), offset);
		g.Restore(state);
		g.EndContainer(container);
	}

	[Fact]
	public void CopyFromScreenNeedsWindows()
	{
		Assert.Equal(0x00CC0020, (int)CopyPixelOperation.SourceCopy);
		Assert.Equal(unchecked((int)0x80000000), (int)CopyPixelOperation.NoMirrorBitmap);
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		using Bitmap bitmap = new(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(0, 0, 0, 0, new Size(4, 4)));
		Assert.Throws<PlatformNotSupportedException>(() => g.CopyFromScreen(Point.Empty, Point.Empty, new Size(4, 4), CopyPixelOperation.SourceInvert));
	}

	private static int[] Render(Action<Graphics> draw)
	{
		using Bitmap bitmap = new(64, 44, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			draw(g);
		}

		return RoundedRectangleTests.Pixels(bitmap);
	}
}
