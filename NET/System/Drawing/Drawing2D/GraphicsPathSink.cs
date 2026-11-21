// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Drawing2D;

/// <summary>
/// An <see cref="IPathSink"/> that appends figures to a <see cref="GraphicsPath"/>: lines as line points, quadratic
/// curves as the equivalent cubic Bézier points (GDI+ paths only have cubic curves), closed figures marked closed.
/// </summary>
internal sealed class GraphicsPathSink : IPathSink
{
	private readonly GraphicsPath path;
	private PointF current;

	/// <summary>Initializes a new instance of the <see cref="GraphicsPathSink"/> class.</summary>
	/// <param name="path">The path that receives the figures.</param>
	public GraphicsPathSink(GraphicsPath path) => this.path = path;

	/// <inheritdoc/>
	public void MoveTo(PointF point)
	{
		this.path.StartFigure();
		this.path.Append(point.X, point.Y, PathPointType.Start, false);
		this.current = point;
	}

	/// <inheritdoc/>
	public void LineTo(PointF point)
	{
		this.path.Append(point.X, point.Y, PathPointType.Line, false);
		this.current = point;
	}

	/// <inheritdoc/>
	public void QuadraticTo(PointF control, PointF end)
	{
		PointF p0 = this.current;
		this.CubicTo(
			new PointF(p0.X + (2F / 3F * (control.X - p0.X)), p0.Y + (2F / 3F * (control.Y - p0.Y))),
			new PointF(end.X + (2F / 3F * (control.X - end.X)), end.Y + (2F / 3F * (control.Y - end.Y))),
			end);
	}

	/// <inheritdoc/>
	public void CubicTo(PointF control1, PointF control2, PointF end)
	{
		this.path.Append(control1.X, control1.Y, PathPointType.Bezier3, false);
		this.path.Append(control2.X, control2.Y, PathPointType.Bezier3, false);
		this.path.Append(end.X, end.Y, PathPointType.Bezier3, false);
		this.current = end;
	}

	/// <inheritdoc/>
	public void Close() => this.path.CloseFigure();
}
