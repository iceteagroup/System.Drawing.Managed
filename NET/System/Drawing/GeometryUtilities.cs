// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing;

internal static class GeometryUtilities
{
	/// <summary>
	/// Calculates the tangents for a set of points that define a curve.
	/// </summary>
	/// <param name="points">The array of points defining the curve.</param>
	/// <param name="count">The number of points in the array.</param>
	/// <param name="tension">The tension parameter for the curve, which affects the smoothness.</param>
	/// <param name="type">The type of the curve, either open or closed.</param>
	/// <returns>An array of points representing the tangents for each point on the curve.</returns>
	public static PointF[] GetCurveTangents(ReadOnlySpan<PointF> points, int count, float tension, CurveType type)
	{
		// Scale the tangents based on the tension parameter.
		// A lower tension results in smoother curves.
		float coefficient = tension / 3F;

		PointF[] tangents = new PointF[count];

		// Handle the edge case where the number of points is 2 or fewer.
		if (count <= 2)
		{
			if (count == 2)
			{
				// Calculate the tangent for the two points in the curve.
				PointF tangent = new(
					(points[1].X - points[0].X) * coefficient,
					(points[1].Y - points[0].Y) * coefficient);

				if (type == CurveType.Open)
				{
					// For an open curve, assign the same tangent to both points.
					tangents[0] = tangent;
					tangents[1] = tangent;
				}
				else
				{
					// For a closed curve, reverse the tangent for the first point to
					// simulate wrapping.
					tangents[0] = new PointF(-tangent.X, -tangent.Y);
					tangents[1] = tangent;
				}

				return tangents;
			}

			// If fewer than two points are provided, throw an exception as tangents
			// cannot be calculated.
			throw new ArgumentException("Not enough points.");
		}

		// Calculate tangents for each point in the curve.
		for (int i = 0; i < count; i++)
		{
			// Determine the indices of the next (r) and previous (s) points.
			int r = ClampIndex(i + 1, count, type); // Wraps or clamps index for next point.
			int s = ClampIndex(i - 1, count, type); // Wraps or clamps index for previous point.

			// Calculate the tangent vector by scaling the difference between the next and previous points.
			tangents[i] = new PointF(
				coefficient * (points[r].X - points[s].X),
				coefficient * (points[r].Y - points[s].Y));
		}

		return tangents;
	}

	private static int ClampIndex(int index, int count, CurveType type)
	{
		if (type == CurveType.Open)
		{
			return MathCompat.Clamp(index, 0, count - 1);
		}

		return (index + count) % count; // Wrap-around for closed curves
	}

	/// <summary>
	/// Determines if a <see cref="GraphicsPath"/> contains a curve.
	/// </summary>
	/// <param name="path">The graphics path.</param>
	/// <returns>
	/// <c>true</c> if the path contains a curve; otherwise, <c>false</c>.
	/// </returns>
	public static bool PathHasCurve(GraphicsPath path)
	{
		if (path is null)
		{
			return false;
		}

		byte[] types = path.PathTypes;
		for (int i = 0; i < types.Length; i++)
		{
			if (types[i] == (byte)PathPointType.Bezier)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Determines whether a given point is inside a polygon defined by a list of <see cref="PointF"/> using
	/// the winding number algorithm.
	/// </summary>
	/// <param name="point">The point to test.</param>
	/// <param name="polygon">The list of PointF that defines the polygon.</param>
	/// <returns><c>true</c> if the point is inside the polygon; otherwise, <c>false</c>.</returns>
	public static bool IsPointInPolygon(PointF point, ReadOnlySpan<PointF> polygon)
	{
		int windingNumber = 0;
		int numPoints = polygon.Length;

		for (int i = 0; i < numPoints; i++)
		{
			PointF p1 = polygon[i];
			PointF p2 = polygon[(i + 1) % numPoints];

			if (p1.Y <= point.Y)
			{
				if (p2.Y > point.Y && IsLeft(p1, p2, point) > 0)
				{
					windingNumber++;
				}
			}
			else
			{
				if (p2.Y <= point.Y && IsLeft(p1, p2, point) < 0)
				{
					windingNumber--;
				}
			}
		}

		return windingNumber != 0;
	}

	/// <summary>
	/// Determines if a point is to the left, on, or to the right of a line segment.
	/// </summary>
	/// <param name="p1">The start point of the line segment.</param>
	/// <param name="p2">The end point of the line segment.</param>
	/// <param name="point">The point to test.</param>
	/// <returns>A positive value if the point is to the left, a negative value if to the right, and 0 if on the line segment.</returns>
	private static float IsLeft(PointF p1, PointF p2, PointF point)
		=> ((p2.X - p1.X) * (point.Y - p1.Y)) - ((point.X - p1.X) * (p2.Y - p1.Y));

	/// <summary>
	/// Determines if a point is to the left, on, or to the right of a line segment.
	/// </summary>
	/// <param name="p1">The start point of the line segment.</param>
	/// <param name="p2">The end point of the line segment.</param>
	/// <param name="point">The point to test.</param>
	/// <returns>A positive value if the point is to the left, a negative value if to the right, and 0 if on the line segment.</returns>
	private static float IsLeft(Vector2 p1, Vector2 p2, Vector2 point)
		=> ((p2.X - p1.X) * (point.Y - p1.Y)) - ((point.X - p1.X) * (p2.Y - p1.Y));

	/// <summary>
	/// Converts a quadratic Bézier curve to a cubic Bézier curve.
	/// </summary>
	/// <param name="start">The starting point of the quadratic Bézier curve.</param>
	/// <param name="controlPoint">The control point of the quadratic Bézier curve.</param>
	/// <param name="end">The ending point of the quadratic Bézier curve.</param>
	/// <param name="controlPoint1">The first control point of the resulting cubic Bézier curve.</param>
	/// <param name="controlPoint2">The second control point of the resulting cubic Bézier curve.</param>
	/// <remarks>
	/// The method calculates the two control points required for a cubic Bézier curve that approximates the given quadratic Bézier curve.
	/// It uses the formula:
	/// <code>
	/// controlPoint1 = start + 2/3 * (controlPoint - start)
	/// controlPoint2 = end + 2/3 * (controlPoint - end)
	/// </code>
	/// </remarks>
	public static void QuadraticToCubic(PointF start, PointF controlPoint, PointF end, out PointF controlPoint1, out PointF controlPoint2)
	{
		const float quadCubeCoeff = 2F / 3F;

		controlPoint1 = PointF.Empty;
		controlPoint2 = PointF.Empty;

		controlPoint1.X = start.X + (quadCubeCoeff * (controlPoint.X - start.X));
		controlPoint2.X = end.X + (quadCubeCoeff * (controlPoint.X - end.X));

		controlPoint1.Y = start.Y + (quadCubeCoeff * (controlPoint.Y - start.Y));
		controlPoint2.Y = end.Y + (quadCubeCoeff * (controlPoint.Y - end.Y));
	}

	/// <summary>
	/// Computes the orientation line (start and end points) of a linear gradient within a rectangle based on the specified angle.
	/// This matches the gradient orientation behavior defined by System.Drawing.
	/// </summary>
	/// <param name="rect">The bounding rectangle for the gradient.</param>
	/// <param name="angle">The angle, in degrees, of the gradient.</param>
	/// <param name="start">Output parameter that receives the starting point of the gradient.</param>
	/// <param name="end">The computed end point of the gradient.</param>
	internal static void ComputeOrientationLine(RectangleF rect, float angle, out PointF start, out PointF end)
	{
		// We start by breaking the angle up into quadrants:
		// 0–90 degrees: start line through upper-left corner, ending line through lower-right corner.
		// 90–179 degrees: start line through lower-right corner, end line through upper-left corner.
		// 180–269 degrees: start line through lower-left corner, end line through upper-right corner.
		// 270–359 degrees: start line through upper-right corner, end line through lower-left corner.
		//
		// Think of a rectangle within a circle. Start from one of the quadrants above and find the point
		// on the circumference of the circle. The starting line is perpendicular to the gradient axis
		// and passes through the determined corner. All points on the starting line have the starting color.
		// The ending line is perpendicular to the gradient axis, passes through the opposite corner, and all
		// points on it have the ending color.
		start = PointF.Empty;
		end = PointF.Empty;

		// Convert angle from degrees to radians.
		float radAngle = angle * (MathF.PI / 180F);
		SizeF tanSize = SizeF.Empty;

		// Break down the angle into quadrants according to System.Drawing behavior.
		if (angle < 90F)
		{
			start.X = rect.Left;
			start.Y = rect.Top;
			tanSize.Width = rect.Width;
			tanSize.Height = rect.Height;
		}
		else if (angle < 180F)
		{
			start.X = rect.Right;
			start.Y = rect.Top;
			tanSize.Width = -rect.Width;
			tanSize.Height = rect.Height;
		}
		else if (angle < 270F)
		{
			start.X = rect.Right;
			start.Y = rect.Bottom;
			tanSize.Width = -rect.Width;
			tanSize.Height = -rect.Height;
		}
		else
		{
			start.X = rect.Left;
			start.Y = rect.Bottom;
			tanSize.Width = rect.Width;
			tanSize.Height = -rect.Height;
		}

		// Calculate the radius (diagonal distance) of the rectangle.
		float radius = MathF.Sqrt((rect.Width * rect.Width) + (rect.Height * rect.Height));

		// Calculate slope angle based on rectangle dimensions.
		float slopeAngle = MathF.Atan2(tanSize.Height, tanSize.Width);

		// Compute the projected distance along the gradient direction.
		float distance = radius * MathF.Cos(slopeAngle - radAngle);

		// Parametric Equation for a circle
		// Calculate the end point using start point, angle, and projected distance.
		end.X = start.X + (distance * MathF.Cos(radAngle));
		end.Y = start.Y + (distance * MathF.Sin(radAngle));
	}

	/// <summary>
	/// Generates a blend curve shaped like a sigma (bell-shaped) normal distribution.
	/// </summary>
	/// <param name="focus">The focal position (0–1) indicating the peak of the curve.</param>
	/// <param name="scale">The scaling factor for the curve's amplitude.</param>
	/// <returns>A <see cref="Blend"/> object containing positions and factors representing the sigma curve.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown if <paramref name="focus"/> or <paramref name="scale"/> are outside the range of 0 to 1.
	/// </exception>
	public static Blend CreateSigmaBellShape(float focus, float scale)
	{
		if (focus < 0 || focus > 1)
		{
			throw new ArgumentOutOfRangeException(nameof(focus), "Focus must be between 0 and 1.");
		}

		if (scale < 0 || scale > 1)
		{
			throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be between 0 and 1.");
		}

		// The blend curve is constructed by sampling points from the cumulative distribution function (CDF) of a normal (Gaussian) distribution,
		// resulting in a smooth "bell-shaped" curve. The curve is generated in two halves:
		//
		// - The first half spans from the start (0) to the specified focus point, sampled at 255 intervals.
		// - The second half spans from the focus point to the end (1), also sampled at 255 intervals.
		// - Including the focus midpoint, this totals 511 points (0–510 indices).
		int count = 511;
		float pos;
		int index;
		float sigma;
		float mean;
		const float fallOffLength = 2F; // Curve fall-off length in terms of sigma
		float delta; // Distance between two samples

		float phi; // Phi (CDF of normal distribution)

		// We get a curve not starting from 0 and not ending at 1.
		// Adjust by subtracting the bottom and dividing by curve height
		float curveBottom;
		float curveTop;
		float curveHeight;

		if (focus == 0 || focus == 1)
		{
			count = 256;
		}

		Blend blend = new();
		if (blend.Positions.Length != count)
		{
			blend = new Blend(count);
		}

		// Set the blend colors using the CDF (Phi) of the Normal Distribution.
		// Reference: http://mathworld.wolfram.com/NormalDistribution.html
		if (focus == 0)
		{
			// Right side of curve with a complete fall in fall_off_len * sigma
			sigma = 1F / fallOffLength;
			mean = 0.5F;
			delta = 1F / 255F;

			curveBottom = (float)Phi((1F - mean) / sigma);
			curveTop = (float)Phi((focus - mean) / sigma);
			curveHeight = curveTop - curveBottom;

			// Set the start
			blend.Positions[0] = focus;
			blend.Factors[0] = scale;

			for (index = 1, pos = delta; index < 255; index++, pos += delta)
			{
				blend.Positions[index] = pos;
				phi = (float)Phi((pos - mean) / sigma);
				blend.Factors[index] = (scale / curveHeight) * (phi - curveBottom);
			}

			// Set the end
			blend.Positions[count - 1] = 1F;
			blend.Factors[count - 1] = 0F;
		}
		else if (focus == 1)
		{
			// Left part of the curve with a complete rise in fall_off_len * sigma
			sigma = 1F / fallOffLength;
			mean = 0.5F;
			delta = 1F / 255F;

			curveBottom = (float)Phi((0F - mean) / sigma);
			curveTop = (float)Phi((focus - mean) / sigma);
			curveHeight = curveTop - curveBottom;

			// Set the start
			blend.Positions[0] = 0F;
			blend.Factors[0] = 0F;

			for (index = 1, pos = delta; index < 255; index++, pos += delta)
			{
				blend.Positions[index] = pos;
				phi = (float)Phi((pos - mean) / sigma);
				blend.Factors[index] = (scale / curveHeight) * (phi - curveBottom);
			}

			// Set the end
			blend.Positions[count - 1] = focus;
			blend.Factors[count - 1] = scale;
		}
		else
		{
			// Left part of the curve with a complete fall in fall_off_len * sigma
			sigma = focus / (2 * fallOffLength);
			mean = focus / 2F;
			delta = focus / 255F;

			// Set the start
			blend.Positions[0] = 0F;
			blend.Factors[0] = 0F;

			curveBottom = (float)Phi((0F - mean) / sigma);
			curveTop = (float)Phi((focus - mean) / sigma);
			curveHeight = curveTop - curveBottom;

			for (index = 1, pos = delta; index < 255; index++, pos += delta)
			{
				blend.Positions[index] = pos;
				phi = (float)Phi((pos - mean) / sigma);
				blend.Factors[index] = (scale / curveHeight) * (phi - curveBottom);
			}

			blend.Positions[index] = focus;
			blend.Factors[index] = scale;

			// Right part of the curve with a complete fall in fallOffLength * sigma
			sigma = (1F - focus) / (2F * fallOffLength);
			mean = (1F + focus) / 2F;
			delta = (1F - focus) / 255F;

			curveBottom = (float)Phi((1F - mean) / sigma);
			curveTop = (float)Phi((focus - mean) / sigma);
			curveHeight = curveTop - curveBottom;

			index++;
			pos = focus + delta;

			for (; index < 510; index++, pos += delta)
			{
				blend.Positions[index] = pos;
				phi = (float)Phi((pos - mean) / sigma);
				blend.Factors[index] = (scale / curveHeight) * (phi - curveBottom);
			}

			// Set the end
			blend.Positions[count - 1] = 1F;
			blend.Factors[count - 1] = 0F;
		}

		return blend;
	}

	/// <summary>
	/// Creates a triangular-shaped <see cref="Blend"/> with a peak defined by the specified focus and scale.
	/// </summary>
	/// <param name="focus">
	/// The focal position along the gradient (between 0 and 1) where the peak of the triangle occurs.
	/// </param>
	/// <param name="scale">
	/// The scale factor (between 0 and 1) defining the height of the triangular peak.
	/// </param>
	/// <returns>
	/// A <see cref="Blend"/> instance configured to represent a triangular shape.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown if <paramref name="focus"/> or <paramref name="scale"/> are outside the range of 0 to 1.
	/// </exception>
	public static Blend CreateTriangularShape(float focus, float scale)
	{
		if (focus < 0 || focus > 1)
		{
			throw new ArgumentOutOfRangeException(nameof(focus), "Focus must be between 0 and 1.");
		}

		if (scale < 0 || scale > 1)
		{
			throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be between 0 and 1.");
		}

		Blend blend = new(3);
		blend.Positions[1] = focus;
		blend.Positions[2] = 1F;
		blend.Factors[1] = scale;

		return blend;
	}

	/// <summary>
	/// The function Φ(x) is the cumulative density function (CDF) of a standard normal (Gaussian) random variable.
	/// It is closely related to the error function erf(x).
	/// <see href="http://www.johndcook.com/csharp_phi.html"/>
	/// </summary>
	/// <param name="x">The value at which to evaluate the CDF.</param>
	/// <returns>
	/// The value of the CDF at <paramref name="x"/>.
	/// </returns>
	public static double Phi(double x)
	{
		// constants
		const double a1 = 0.254829592;
		const double a2 = -0.284496736;
		const double a3 = 1.421413741;
		const double a4 = -1.453152027;
		const double a5 = 1.061405429;
		const double p = 0.3275911;

		// Save the sign of x
		int sign = x < 0 ? -1 : 1;
		double absX = Math.Abs(x) / Math.Sqrt(2.0);

		// A&S refers to Handbook of Mathematical Functions by Abramowitz and Stegun.
		// See Stand-alone error function for details of the algorithm.
		// http://www.johndcook.com/blog/2009/01/19/stand-alone-error-function-erf/
		// A&S formula 7.1.26
		double t = 1.0 / (1.0 + (p * absX));
		double erf = 1 - (((((((((a5 * t) + a4) * t) + a3) * t) + a2) * t) + a1) * t * Math.Exp(-absX * absX));

		return 0.5 * (1.0 + (sign * erf));
	}
}
