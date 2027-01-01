// Copyright (c) Ice Tea Group LLC.

using System.Threading;

namespace System.Drawing.Engine.Paint;

/// <summary>The triangles between a centre point and the sides of a polygon. Nothing of it changes, so paints share it.</summary>
internal sealed class PathGradientFan
{
	private double ellipseDeviation = -1;

	/// <summary>Initializes a new instance of the <see cref="PathGradientFan"/> class.</summary>
	public PathGradientFan(PointF[] points, PointF center)
	{
		this.Center = center;
		int n = points.Length;
		this.E1X = new double[n];
		this.E1Y = new double[n];
		this.E2X = new double[n];
		this.E2Y = new double[n];
		this.Det = new double[n];
		this.InvDet = new double[n];
		double cx = center.X, cy = center.Y, reach = 0;
		int sign = 0;
		bool consistent = true;
		int up = 0, down = 0;
		for (int i = 0; i < n; i++)
		{
			PointF v0 = points[i];
			PointF v1 = points[i + 1 == n ? 0 : i + 1];
			double ax = v0.X - cx, ay = v0.Y - cy;
			double bx = v1.X - cx, by = v1.Y - cy;
			this.E1X[i] = ax;
			this.E1Y[i] = ay;
			this.E2X[i] = bx;
			this.E2Y[i] = by;
			reach = Math.Max(reach, (ax * ax) + (ay * ay));
			double cross = (ax * by) - (ay * bx);
			this.Det[i] = cross;
			double inv = cross != 0 ? 1 / cross : 0;
			this.InvDet[i] = MathCompat.IsFinite(inv) ? inv : 0;
			up += ay < 0 && by >= 0 ? 1 : 0;
			down += ay >= 0 && by < 0 ? 1 : 0;
			if (cross != 0)
			{
				int s = Math.Sign(cross);
				consistent &= sign == 0 || s == sign;
				sign = s;
			}
			else if ((ax * bx) + (ay * by) <= 0)
			{
				// The centre lies on this edge or is a point of it: the fan folds back.
				consistent = false;
			}
		}

		// When every edge turns the same way, by less than half a turn, it is once around when the ray to the right is
		// crossed once.
		this.Reach = reach;
		this.IsStarShaped = consistent && sign != 0 && (sign > 0 ? up : down) == 1;
	}

	/// <summary>Gets the centre point.</summary>
	public PointF Center { get; }

	/// <summary>Gets the vectors from the centre to the first corner of every triangle.</summary>
	public double[] E1X { get; }

	/// <summary>Gets the other part of <see cref="E1X"/>.</summary>
	public double[] E1Y { get; }

	/// <summary>Gets the vectors from the centre to the second corner.</summary>
	public double[] E2X { get; }

	/// <summary>Gets the other part of <see cref="E2X"/>.</summary>
	public double[] E2Y { get; }

	/// <summary>Gets the determinants of the two vectors.</summary>
	public double[] Det { get; }

	/// <summary>Gets their reciprocals, or 0.</summary>
	public double[] InvDet { get; }

	/// <summary>Gets the square of the longest vector.</summary>
	public double Reach { get; }

	/// <summary>
	/// Gets a value indicating whether the triangles tile the polygon without overlap: all turn the same way, once around.
	/// </summary>
	public bool IsStarShaped { get; }

	/// <summary>
	/// Gets or sets how far the polygon is off the ellipse in its bounds, or a negative number before a paint has worked
	/// it out.
	/// </summary>
	public double EllipseDeviation
	{
		get => Volatile.Read(ref this.ellipseDeviation);
		set => Volatile.Write(ref this.ellipseDeviation, value);
	}
}
