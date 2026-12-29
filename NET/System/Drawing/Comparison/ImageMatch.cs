// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Comparison;

/// <summary>
/// A place where an image shows another one (see <see cref="ImageComparer.Find(Image, Image, ImageSearchOptions?)"/>).
/// </summary>
public sealed class ImageMatch
{
	internal ImageMatch(Rectangle bounds, double similarity)
	{
		this.Bounds = bounds;
		this.Similarity = similarity;
	}

	/// <summary>Gets the place, which has the size of the searched picture.</summary>
	public Rectangle Bounds { get; }

	/// <summary>Gets how similar the place is: 1 for an exact copy.</summary>
	public double Similarity { get; }

	/// <inheritdoc/>
	public override string ToString() => FormattableString.Invariant(
		$"{this.Bounds.Width} x {this.Bounds.Height} at ({this.Bounds.X}, {this.Bounds.Y}): {this.Similarity:0.####}");
}
