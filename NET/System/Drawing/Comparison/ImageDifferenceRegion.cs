// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Comparison;

/// <summary>
/// A part of two compared images that differs (see <see cref="ImageComparisonResult.Regions"/>).
/// </summary>
public sealed class ImageDifferenceRegion
{
	internal ImageDifferenceRegion(Rectangle bounds, long differentPixels, int maxDifference)
	{
		this.Bounds = bounds;
		this.DifferentPixels = differentPixels;
		this.MaxDifference = maxDifference;
	}

	/// <summary>Gets the smallest rectangle around the different pixels of the region.</summary>
	public Rectangle Bounds { get; }

	/// <summary>Gets the number of different pixels in the region.</summary>
	public long DifferentPixels { get; }

	/// <summary>Gets the largest difference of a color channel in the region, from 1 to 255.</summary>
	public int MaxDifference { get; }

	/// <inheritdoc/>
	public override string ToString() => FormattableString.Invariant(
		$"{this.Bounds.Width} x {this.Bounds.Height} at ({this.Bounds.X}, {this.Bounds.Y}): {this.DifferentPixels} pixels, by up to {this.MaxDifference}");
}
