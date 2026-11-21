// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>How a polygon's interior is decided.</summary>
internal enum FillRule
{
	/// <summary>Even-odd (GDI+ <c>FillMode.Alternate</c>).</summary>
	EvenOdd = 0,

	/// <summary>Non-zero winding (GDI+ <c>FillMode.Winding</c>).</summary>
	NonZero = 1,
}

/// <summary>
/// Flattened geometry in device space: closed contours of straight segments, ready for the rasterizer. The stroker
/// produces it from a path and a pen; fills produce it by flattening a path.
/// </summary>
/// <remarks>Shared contract between streams S (producer) and R (consumer); changes go through the coordinator.</remarks>
internal sealed class Polygon
{
	/// <summary>Initializes an empty polygon.</summary>
	public Polygon(FillRule fillRule = FillRule.NonZero)
	{
		this.FillRule = fillRule;
	}

	/// <summary>Gets or sets the fill rule.</summary>
	public FillRule FillRule { get; set; }

	/// <summary>Gets the contours. Each is implicitly closed (the last point connects to the first).</summary>
	public List<PointF[]> Contours { get; } = new();

	/// <summary>Gets the bounds of all points, or <see cref="RectangleF.Empty"/> when there are none.</summary>
	public RectangleF GetBounds()
	{
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		foreach (PointF[] contour in this.Contours)
		{
			foreach (PointF p in contour)
			{
				minX = Math.Min(minX, p.X);
				minY = Math.Min(minY, p.Y);
				maxX = Math.Max(maxX, p.X);
				maxY = Math.Max(maxY, p.Y);
			}
		}

		return minX > maxX ? RectangleF.Empty : RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}
}
