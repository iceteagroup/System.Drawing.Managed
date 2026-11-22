// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies how the interior of a closed path is filled.
/// </summary>
public enum FillMode
{
	/// <summary>
	/// Specifies the alternate fill mode.
	/// </summary>
	Alternate = 0,

	/// <summary>
	/// Specifies the winding fill mode.
	/// </summary>
	Winding = 1
}
