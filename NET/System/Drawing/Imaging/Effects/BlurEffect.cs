// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Applies a Gaussian blur.
/// </summary>
public class BlurEffect : Effect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BlurEffect"/> class.
	/// </summary>
	/// <param name="radius">
	/// Real number that specifies the blur radius (the radius of the Gaussian convolution kernel) in pixels. The
	/// radius must be in the range 0 through 256. As the radius increases, the resulting bitmap becomes more blurry.
	/// </param>
	/// <param name="expandEdge">
	/// Boolean value that specifies whether the bitmap expands by an amount equal to the blur radius. If
	/// <see langword="true"/>, the bitmap expands by an amount equal to the radius so that it can have soft edges. If
	/// <see langword="false"/>, the bitmap remains the same size and the soft edges are clipped.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="radius"/> is less than 0 or greater than 256.</exception>
	public BlurEffect(float radius, bool expandEdge)
	{
		CheckRange(radius, 0, 256, nameof(radius));
		this.Radius = radius;
		this.ExpandEdge = expandEdge;
	}

	/// <summary>
	/// Gets the blur radius (the radius of the Gaussian convolution kernel) in pixels, 0 through 256.
	/// </summary>
	public float Radius { get; }

	/// <summary>
	/// Gets a value indicating whether the bitmap expands by an amount equal to the blur radius (soft edges) or keeps
	/// its size (the soft edges are clipped).
	/// </summary>
	public bool ExpandEdge { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (the kernel: a Gaussian whose standard deviation is a third of the radius, so that the
	// radius is where it fades out; with ExpandEdge the area fades into transparency at its edges, without it the edge
	// pixels repeat, since an area changed in place cannot grow).
	internal override void Apply(Bitmap bitmap, Rectangle area)
		=> ImageEffects.GaussianBlur(bitmap, area, this.Radius / 3F, this.ExpandEdge ? BlurEdgeMode.Transparent : BlurEdgeMode.Duplicate);
}
#endif
