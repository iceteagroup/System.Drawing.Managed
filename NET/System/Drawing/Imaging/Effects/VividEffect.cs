// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Effect that makes colors in an image more vivid.
/// </summary>
public sealed class VividEffect : ColorMatrixEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="VividEffect"/> class: a <see cref="ColorMatrixEffect"/> that makes colors in an image more vivid.
	/// </summary>
	public VividEffect()
		: base(new ColorMatrix(
		[
			1.2f, -0.1f, -0.1f, 0, 0,
			-0.1f, 1.2f, -0.1f, 0, 0,
			-0.1f, -0.1f, 1.2f, 0, 0,
			0, 0, 0, 1, 0,
			0, 0, 0, 0, 1,
		]))
	{
	}
}
#endif
