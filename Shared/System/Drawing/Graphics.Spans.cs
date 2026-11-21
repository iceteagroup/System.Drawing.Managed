// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The <see cref="ReadOnlySpan{T}"/> overloads of System.Drawing.Common 9. Each one forwards to the array (or
/// <see cref="string"/>) overload with a copy of the span, so it draws exactly like it; the <c>TransformPoints</c>
/// overloads write the transformed points back into the span's memory, as System.Drawing.Common does.
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>Draws a series of Bézier splines from a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawBeziers(Pen pen, params ReadOnlySpan<PointF> points)
		=> this.DrawBeziers(pen, points.ToArray());

	/// <summary>Draws a closed cardinal spline through a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawClosedCurve(Pen pen, params ReadOnlySpan<PointF> points)
		=> this.DrawClosedCurve(pen, points.ToArray());

	/// <summary>Draws a closed cardinal spline through a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	/// <param name="fillmode">The fill mode.</param>
	public void DrawClosedCurve(Pen pen, ReadOnlySpan<PointF> points, float tension, FillMode fillmode)
		=> this.DrawClosedCurve(pen, points.ToArray(), tension, fillmode);

	/// <summary>Draws a cardinal spline through a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawCurve(Pen pen, params ReadOnlySpan<PointF> points)
		=> this.DrawCurve(pen, points.ToArray());

	/// <summary>Draws a cardinal spline through a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, float tension)
		=> this.DrawCurve(pen, points.ToArray(), tension);

	/// <summary>Draws a cardinal spline through part of a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments.</param>
	public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments)
		=> this.DrawCurve(pen, points.ToArray(), offset, numberOfSegments);

	/// <summary>Draws a cardinal spline through part of a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void DrawCurve(Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments, float tension)
		=> this.DrawCurve(pen, points.ToArray(), offset, numberOfSegments, tension);

	/// <summary>Draws a series of line segments that connect a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawLines(Pen pen, params ReadOnlySpan<PointF> points)
		=> this.DrawLines(pen, points.ToArray());

	/// <summary>Draws a polygon defined by a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawPolygon(Pen pen, params ReadOnlySpan<PointF> points)
		=> this.DrawPolygon(pen, points.ToArray());

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	public void FillClosedCurve(Brush brush, params ReadOnlySpan<PointF> points)
		=> this.FillClosedCurve(brush, points.ToArray());

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillmode">The fill mode.</param>
	public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode)
		=> this.FillClosedCurve(brush, points.ToArray(), fillmode);

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillmode">The fill mode.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void FillClosedCurve(Brush brush, ReadOnlySpan<PointF> points, FillMode fillmode, float tension)
		=> this.FillClosedCurve(brush, points.ToArray(), fillmode, tension);

	/// <summary>Fills the interior of a polygon defined by a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	public void FillPolygon(Brush brush, params ReadOnlySpan<PointF> points)
		=> this.FillPolygon(brush, points.ToArray());

	/// <summary>Fills the interior of a polygon defined by a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">The fill mode.</param>
	public void FillPolygon(Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode)
		=> this.FillPolygon(brush, points.ToArray(), fillMode);

	/// <summary>Transforms a span of points, in place, from one coordinate space to another.</summary>
	/// <param name="destSpace">The destination coordinate space.</param>
	/// <param name="srcSpace">The source coordinate space.</param>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params ReadOnlySpan<PointF> pts)
	{
		PointF[] array = pts.ToArray();
		this.TransformPoints(destSpace, srcSpace, array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Draws a series of Bézier splines from a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawBeziers(Pen pen, params ReadOnlySpan<Point> points)
		=> this.DrawBeziers(pen, points.ToArray());

	/// <summary>Draws a closed cardinal spline through a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawClosedCurve(Pen pen, params ReadOnlySpan<Point> points)
		=> this.DrawClosedCurve(pen, points.ToArray());

	/// <summary>Draws a closed cardinal spline through a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	/// <param name="fillmode">The fill mode.</param>
	public void DrawClosedCurve(Pen pen, ReadOnlySpan<Point> points, float tension, FillMode fillmode)
		=> this.DrawClosedCurve(pen, points.ToArray(), tension, fillmode);

	/// <summary>Draws a cardinal spline through a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawCurve(Pen pen, params ReadOnlySpan<Point> points)
		=> this.DrawCurve(pen, points.ToArray());

	/// <summary>Draws a cardinal spline through a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, float tension)
		=> this.DrawCurve(pen, points.ToArray(), tension);

	/// <summary>Draws a cardinal spline through part of a span of points with a tension.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void DrawCurve(Pen pen, ReadOnlySpan<Point> points, int offset, int numberOfSegments, float tension)
		=> this.DrawCurve(pen, points.ToArray(), offset, numberOfSegments, tension);

	/// <summary>Draws a series of line segments that connect a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawLines(Pen pen, params ReadOnlySpan<Point> points)
		=> this.DrawLines(pen, points.ToArray());

	/// <summary>Draws a polygon defined by a span of points.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="points">The points.</param>
	public void DrawPolygon(Pen pen, params ReadOnlySpan<Point> points)
		=> this.DrawPolygon(pen, points.ToArray());

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	public void FillClosedCurve(Brush brush, params ReadOnlySpan<Point> points)
		=> this.FillClosedCurve(brush, points.ToArray());

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillmode">The fill mode.</param>
	public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode)
		=> this.FillClosedCurve(brush, points.ToArray(), fillmode);

	/// <summary>Fills the interior of a closed cardinal spline through a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillmode">The fill mode.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void FillClosedCurve(Brush brush, ReadOnlySpan<Point> points, FillMode fillmode, float tension)
		=> this.FillClosedCurve(brush, points.ToArray(), fillmode, tension);

	/// <summary>Fills the interior of a polygon defined by a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	public void FillPolygon(Brush brush, params ReadOnlySpan<Point> points)
		=> this.FillPolygon(brush, points.ToArray());

	/// <summary>Fills the interior of a polygon defined by a span of points.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">The fill mode.</param>
	public void FillPolygon(Brush brush, ReadOnlySpan<Point> points, FillMode fillMode)
		=> this.FillPolygon(brush, points.ToArray(), fillMode);

	/// <summary>Transforms a span of points, in place, from one coordinate space to another.</summary>
	/// <param name="destSpace">The destination coordinate space.</param>
	/// <param name="srcSpace">The source coordinate space.</param>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, params ReadOnlySpan<Point> pts)
	{
		Point[] array = pts.ToArray();
		this.TransformPoints(destSpace, srcSpace, array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Draws a series of rectangles.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="rects">The rectangles.</param>
	public void DrawRectangles(Pen pen, params ReadOnlySpan<RectangleF> rects)
		=> this.DrawRectangles(pen, rects.ToArray());

	/// <summary>Fills the interiors of a series of rectangles.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="rects">The rectangles.</param>
	public void FillRectangles(Brush brush, params ReadOnlySpan<RectangleF> rects)
		=> this.FillRectangles(brush, rects.ToArray());

	/// <summary>Draws a series of rectangles.</summary>
	/// <param name="pen">The <see cref="Pen"/> that determines the color, width and style.</param>
	/// <param name="rects">The rectangles.</param>
	public void DrawRectangles(Pen pen, params ReadOnlySpan<Rectangle> rects)
		=> this.DrawRectangles(pen, rects.ToArray());

	/// <summary>Fills the interiors of a series of rectangles.</summary>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="rects">The rectangles.</param>
	public void FillRectangles(Brush brush, params ReadOnlySpan<Rectangle> rects)
		=> this.FillRectangles(brush, rects.ToArray());

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="x">The x-coordinate of the text.</param>
	/// <param name="y">The y-coordinate of the text.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y)
		=> this.DrawString(s.ToString(), font, brush, x, y);

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="point">The location of the text.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point)
		=> this.DrawString(s.ToString(), font, brush, point);

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="x">The x-coordinate of the text.</param>
	/// <param name="y">The y-coordinate of the text.</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, float x, float y, StringFormat? format)
		=> this.DrawString(s.ToString(), font, brush, x, y, format);

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="point">The location of the text.</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, PointF point, StringFormat? format)
		=> this.DrawString(s.ToString(), font, brush, point, format);

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="layoutRectangle">The layout rectangle.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle)
		=> this.DrawString(s.ToString(), font, brush, layoutRectangle);

	/// <summary>Draws the specified text with the specified font and brush.</summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The <see cref="Brush"/> that determines the fill.</param>
	/// <param name="layoutRectangle">The layout rectangle.</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	public void DrawString(ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
		=> this.DrawString(s.ToString(), font, brush, layoutRectangle, format);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font)
		=> this.MeasureString(text.ToString(), font);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="width">The maximum width of the text.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width)
		=> this.MeasureString(text.ToString(), font, width);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="width">The maximum width of the text.</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, int width, StringFormat? format)
		=> this.MeasureString(text.ToString(), font, width, format);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The layout area.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea)
		=> this.MeasureString(text.ToString(), font, layoutArea);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The layout area.</param>
	/// <param name="stringFormat">The format, or <see langword="null"/>.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat)
		=> this.MeasureString(text.ToString(), font, layoutArea, stringFormat);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="origin">The origin of the text.</param>
	/// <param name="stringFormat">The format, or <see langword="null"/>.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, PointF origin, StringFormat? stringFormat)
		=> this.MeasureString(text.ToString(), font, origin, stringFormat);

	/// <summary>Measures the specified text when drawn with the specified font.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The layout area.</param>
	/// <param name="stringFormat">The format, or <see langword="null"/>.</param>
	/// <param name="charactersFitted">The number of characters in the text.</param>
	/// <param name="linesFilled">The number of lines in the text.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public SizeF MeasureString(ReadOnlySpan<char> text, Font font, SizeF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
		=> this.MeasureString(text.ToString(), font, layoutArea, stringFormat, out charactersFitted, out linesFilled);

	/// <summary>Gets the regions that bound the character ranges of the format.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutRect">The layout rectangle.</param>
	/// <param name="stringFormat">The format, or <see langword="null"/>.</param>
	/// <returns>The result of the <see cref="string"/> overload.</returns>
	public Region[] MeasureCharacterRanges(ReadOnlySpan<char> text, Font font, RectangleF layoutRect, StringFormat? stringFormat)
		=> this.MeasureCharacterRanges(text.ToString(), font, layoutRect, stringFormat);

	/// <summary>Measures the specified text when drawn with the specified font in the layout rectangle.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The layout rectangle (its size limits the text).</param>
	/// <param name="stringFormat">The format, or <see langword="null"/>.</param>
	/// <param name="charactersFitted">The number of characters in the text.</param>
	/// <param name="linesFilled">The number of lines in the text.</param>
	/// <returns>The size of the text, as <see cref="MeasureString(string, Font, SizeF, StringFormat, out int, out int)"/>.</returns>
	public SizeF MeasureStringInternal(ReadOnlySpan<char> text, Font font, RectangleF layoutArea, StringFormat? stringFormat, out int charactersFitted, out int linesFilled)
		=> this.MeasureString(text.ToString(), font, layoutArea.Size, stringFormat, out charactersFitted, out linesFilled);
}
