// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// The <see cref="CurveChannel"/> enumeration specifies which color channels are affected by a <see cref="ColorCurveEffect"/>.
/// </summary>
public enum CurveChannel
{
	/// <summary>
	/// Specifies that the color adjustment applies to all channels.
	/// </summary>
	All = 0,

	/// <summary>
	/// Specifies that the color adjustment applies only to the red channel.
	/// </summary>
	Red = 1,

	/// <summary>
	/// Specifies that the color adjustment applies only to the green channel.
	/// </summary>
	Green = 2,

	/// <summary>
	/// Specifies that the color adjustment applies only to the blue channel.
	/// </summary>
	Blue = 3,
}
#endif
