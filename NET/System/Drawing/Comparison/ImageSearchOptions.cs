// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Comparison;

/// <summary>
/// The settings of <see cref="ImageComparer.Find(Image, Image, ImageSearchOptions?)"/>.
/// </summary>
public sealed class ImageSearchOptions
{
	private double minSimilarity = 0.9;
	private int maxMatches = int.MaxValue;

	/// <summary>
	/// Gets or sets the smallest <see cref="ImageMatch.Similarity"/> of a match, over 0 and up to 1. The default is 0.9;
	/// 1 finds only exact copies.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not over 0, or is over 1.</exception>
	public double MinSimilarity
	{
		get => this.minSimilarity;
		set => this.minSimilarity = value is > 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The similarity is a number over 0 and up to 1.");
	}

	/// <summary>Gets or sets the largest number of matches to return, the best ones. By default all are returned.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
	public int MaxMatches
	{
		get => this.maxMatches;
		set => this.maxMatches = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "At least one match must be allowed.");
	}
}
