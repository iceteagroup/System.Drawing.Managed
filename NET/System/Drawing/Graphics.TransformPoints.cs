// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Transforms an array of points from one coordinate space to another using the current world and page
	/// transformations of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="destSpace">The coordinate space to transform the points to.</param>
	/// <param name="srcSpace">The coordinate space of the points.</param>
	/// <param name="pts">The points to transform, transformed in place.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pts"/> is <see langword="null"/>.</exception>
	public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, PointF[] pts)
	{
		Arguments.ThrowIfNull(pts);
		Matrix3x2 m = this.GetSpaceTransform(destSpace, srcSpace);
		for (int i = 0; i < pts.Length; i++)
		{
			Vector2 v = Vector2.Transform(new Vector2(pts[i].X, pts[i].Y), m);
			pts[i] = new PointF(v.X, v.Y);
		}
	}

	/// <summary>
	/// Transforms an array of points from one coordinate space to another using the current world and page
	/// transformations of this <see cref="Graphics"/>; the results are rounded to integers, halves up (floor(x + 0.5)),
	/// as GDI+ does.
	/// </summary>
	/// <param name="destSpace">The coordinate space to transform the points to.</param>
	/// <param name="srcSpace">The coordinate space of the points.</param>
	/// <param name="pts">The points to transform, transformed in place.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pts"/> is <see langword="null"/>.</exception>
	public void TransformPoints(CoordinateSpace destSpace, CoordinateSpace srcSpace, Point[] pts)
	{
		Arguments.ThrowIfNull(pts);
		Matrix3x2 m = this.GetSpaceTransform(destSpace, srcSpace);
		for (int i = 0; i < pts.Length; i++)
		{
			Vector2 v = Vector2.Transform(new Vector2(pts[i].X, pts[i].Y), m);
			pts[i] = Matrix.RoundPoint(v);
		}
	}

	private Matrix3x2 GetSpaceTransform(CoordinateSpace destSpace, CoordinateSpace srcSpace)
	{
		if (destSpace is < CoordinateSpace.World or > CoordinateSpace.Device || srcSpace is < CoordinateSpace.World or > CoordinateSpace.Device)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		Vector2 page = this.GetPageScale();
		Matrix3x2 source = this.SpaceToDevice(srcSpace, page);
		if (!Matrix3x2.Invert(this.SpaceToDevice(destSpace, page), out Matrix3x2 fromDevice))
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		return source * fromDevice;
	}

	private Matrix3x2 SpaceToDevice(CoordinateSpace space, Vector2 page) => space switch
	{
		CoordinateSpace.World => this.WorldToPage * Matrix3x2.CreateScale(page),
		CoordinateSpace.Page => Matrix3x2.CreateScale(page),
		_ => Matrix3x2.Identity,
	};
}
