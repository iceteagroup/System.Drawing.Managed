// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a 3-by-3 affine matrix that represents a geometric transform. This class cannot be inherited.
/// </summary>
/// <remarks>
/// The <see cref="ReadOnlySpan{T}"/> overloads of System.Drawing.Common 9. Like there, they transform the points in
/// place: the results are written back into the span's memory.
/// </remarks>
public sealed partial class Matrix
{
	/// <summary>Applies the geometric transform to a span of points, in place.</summary>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformPoints(params ReadOnlySpan<PointF> pts)
	{
		PointF[] array = pts.ToArray();
		this.TransformPoints(array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Applies the geometric transform to a span of points, in place.</summary>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformPoints(params ReadOnlySpan<Point> pts)
	{
		Point[] array = pts.ToArray();
		this.TransformPoints(array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Applies only the scale and rotate components of this matrix to a span of points, in place.</summary>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformVectors(params ReadOnlySpan<PointF> pts)
	{
		PointF[] array = pts.ToArray();
		this.TransformVectors(array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Applies only the scale and rotate components of this matrix to a span of points, in place.</summary>
	/// <param name="pts">The points, transformed in place.</param>
	public void TransformVectors(params ReadOnlySpan<Point> pts)
	{
		Point[] array = pts.ToArray();
		this.TransformVectors(array);
		SpanInterop.WriteBack(pts, array);
	}

	/// <summary>Multiplies each vector in a span by the matrix, without the translation, in place.</summary>
	/// <param name="pts">The points, transformed in place.</param>
	public void VectorTransformPoints(params ReadOnlySpan<Point> pts)
	{
		Point[] array = pts.ToArray();
		this.VectorTransformPoints(array);
		SpanInterop.WriteBack(pts, array);
	}
}
