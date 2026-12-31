// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// A shape that a <see cref="PictureCanvas"/> calculates the coverage of: a box with round corners, turned by any angle,
/// that may be hollow and blurred. A rectangle, an ellipse, a line and the outlines of the first two are such boxes.
/// </summary>
internal readonly struct CanvasShape
{
	/// <summary>Gets the centre in device coordinates, where the first pixel is from 0 to 1.</summary>
	public Vector2 Center { get; init; }

	/// <summary>Gets the direction of the width, of length 1.</summary>
	public Vector2 Axis { get; init; }

	/// <summary>Gets half the size, in pixels.</summary>
	public Vector2 Half { get; init; }

	/// <summary>Gets the radii of the corners; those of an ellipse are <see cref="Half"/>.</summary>
	public Vector2 Radii { get; init; }

	/// <summary>Gets the width of the outline inside the box, or 0 for a filled box.</summary>
	public float Line { get; init; }

	/// <summary>Gets the radii of the corners of the hole in an outline.</summary>
	public Vector2 HoleRadii { get; init; }

	/// <summary>Gets the standard deviation of the blur in pixels, or 0.</summary>
	public float Deviation { get; init; }

	/// <summary>Gets a value indicating whether the box is not turned.</summary>
	public bool IsUpright => this.Axis.X == 0 || this.Axis.Y == 0;

	/// <summary>Returns the pixels that the shape reaches.</summary>
	public Rectangle GetBounds(Rectangle limit) => this.Around(this.Half, this.Deviation > 0 ? (3 * this.Deviation) + 1 : 1, limit);

	/// <summary>Returns pixels inside an upright box that <paramref name="inset"/> keeps from its edges, rounded inwards.</summary>
	public Rectangle GetInside(Vector2 inset, Rectangle limit)
	{
		Vector2 half = this.Half - inset;
		if (!this.IsUpright || half.X <= 0 || half.Y <= 0)
		{
			return Rectangle.Empty;
		}

		if (this.Axis.X == 0)
		{
			half = new Vector2(half.Y, half.X);
		}

		Vector2 low = this.Center - half, high = this.Center + half;
		int left = (int)MathF.Ceiling(MathCompat.Clamp(low.X, limit.Left, limit.Right)), top = (int)MathF.Ceiling(MathCompat.Clamp(low.Y, limit.Top, limit.Bottom));
		int right = (int)MathF.Floor(MathCompat.Clamp(high.X, limit.Left, limit.Right)), bottom = (int)MathF.Floor(MathCompat.Clamp(high.Y, limit.Top, limit.Bottom));
		return right > left && bottom > top ? Rectangle.FromLTRB(left, top, right, bottom) : Rectangle.Empty;
	}

	private Rectangle Around(Vector2 half, float more, Rectangle limit)
	{
		float x = Math.Abs(half.X * this.Axis.X) + Math.Abs(half.Y * this.Axis.Y) + more, y = Math.Abs(half.X * this.Axis.Y) + Math.Abs(half.Y * this.Axis.X) + more;
		int left = (int)MathF.Floor(MathCompat.Clamp(this.Center.X - x, limit.Left, limit.Right)), top = (int)MathF.Floor(MathCompat.Clamp(this.Center.Y - y, limit.Top, limit.Bottom));
		int right = (int)MathF.Ceiling(MathCompat.Clamp(this.Center.X + x, limit.Left, limit.Right)), bottom = (int)MathF.Ceiling(MathCompat.Clamp(this.Center.Y + y, limit.Top, limit.Bottom));
		return Rectangle.FromLTRB(left, top, Math.Max(left, right), Math.Max(top, bottom));
	}
}
