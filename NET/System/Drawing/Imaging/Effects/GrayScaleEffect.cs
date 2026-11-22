// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Effect that converts an image to grayscale.
/// </summary>
public sealed class GrayScaleEffect : ColorMatrixEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="GrayScaleEffect"/> class: a <see cref="ColorMatrixEffect"/> that converts an image to grayscale.
	/// </summary>
	public GrayScaleEffect()
		: base(new ColorMatrix(
		[
			0.299f, 0.299f, 0.299f, 0, 0,
			0.587f, 0.587f, 0.587f, 0, 0,
			0.114f, 0.114f, 0.114f, 0, 0,
			0, 0, 0, 1, 0,
			0, 0, 0, 0, 1,
		]))
	{
	}
}
#endif
