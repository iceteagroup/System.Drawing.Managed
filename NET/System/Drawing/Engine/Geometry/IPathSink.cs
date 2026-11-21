// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// Receives a path as drawing commands. Glyph outlines (stream F1), path flattening and the stroker (stream S) and
/// the metafile players all speak this interface, so producers and consumers do not depend on each other.
/// </summary>
/// <remarks>Shared contract (see Engine/README.md); changes go through the coordinator.</remarks>
internal interface IPathSink
{
	/// <summary>Starts a new figure at <paramref name="point"/>.</summary>
	void MoveTo(PointF point);

	/// <summary>Adds a straight segment from the current point.</summary>
	void LineTo(PointF point);

	/// <summary>Adds a quadratic Bézier segment from the current point.</summary>
	void QuadraticTo(PointF control, PointF end);

	/// <summary>Adds a cubic Bézier segment from the current point.</summary>
	void CubicTo(PointF control1, PointF control2, PointF end);

	/// <summary>Closes the current figure (a segment back to its start point).</summary>
	void Close();
}
