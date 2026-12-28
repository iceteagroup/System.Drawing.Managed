// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Comparison;

/// <summary>
/// The settings of <see cref="ImageComparer.Compare(Image, Image, ImageComparerOptions?)"/>. By default every
/// difference counts.
/// </summary>
public sealed class ImageComparerOptions
{
	private int tolerance;
	private int edgeTolerance;
	private int regionDistance = 8;

	/// <summary>
	/// Gets or sets how much a color channel may differ, from 0 (the default) to 255, before the pixel counts as
	/// different.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than 255.</exception>
	public int Tolerance
	{
		get => this.tolerance;
		set => this.tolerance = value is >= 0 and <= 255 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The tolerance is a number from 0 to 255.");
	}

	/// <summary>
	/// Gets or sets how far text and shapes may move, in pixels from 0 (the default) to 4, without counting as different.
	/// 1 ignores what moved by a pixel or by a part of one, a common false alarm of screenshot tests.
	/// </summary>
	/// <remarks>
	/// A pixel that differs is harmless when one move by up to this distance explains it and the pixels around it: their
	/// colors lie between those that the other image has there. Something that appears, disappears, changes its color or
	/// moves farther still counts. A shape that only gets wider or narrower by this
	/// distance may not count: compare with 0 to find it. A move by a part of a pixel also changes the colors of an edge
	/// a little: set <see cref="Tolerance"/> to 24 as well. Of text under 14 pixels, a digit that looks much like the old one
	/// (8 for 6) can then get lost. The harmless pixels are counted in
	/// <see cref="ImageComparisonResult.HarmlessPixels"/>.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than 4.</exception>
	public int EdgeTolerance
	{
		get => this.edgeTolerance;
		set => this.edgeTolerance = value is >= 0 and <= 4 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The edge tolerance is a number from 0 to 4.");
	}

	/// <summary>
	/// Gets or sets how far apart, in pixels from 1 to 256, different pixels may be to belong to the same region of
	/// <see cref="ImageComparisonResult.Regions"/>. The default is 8, which keeps the letters of a word together.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or greater than 256.</exception>
	public int RegionDistance
	{
		get => this.regionDistance;
		set => this.regionDistance = value is >= 1 and <= 256 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The region distance is a number from 1 to 256.");
	}

	/// <summary>
	/// Gets the areas that are not compared, in pixels: a clock, a blinking caret, an advertisement. Their pixels are left
	/// out of every number of the result.
	/// </summary>
	public IList<Rectangle> IgnoredAreas { get; } = new List<Rectangle>();
}
