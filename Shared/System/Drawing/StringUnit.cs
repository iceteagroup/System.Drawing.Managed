// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>Specifies the units of measure for a text string.</summary>
public enum StringUnit
{
	/// <summary>World units.</summary>
	World = GraphicsUnit.World,

	/// <summary>The device unit.</summary>
	Display = GraphicsUnit.Display,

	/// <summary>A pixel.</summary>
	Pixel = GraphicsUnit.Pixel,

	/// <summary>A printer's point (1/72 inch).</summary>
	Point = GraphicsUnit.Point,

	/// <summary>An inch.</summary>
	Inch = GraphicsUnit.Inch,

	/// <summary>1/300 of an inch.</summary>
	Document = GraphicsUnit.Document,

	/// <summary>A millimeter.</summary>
	Millimeter = GraphicsUnit.Millimeter,

	/// <summary>A printer's em size of 32.</summary>
	Em = 32,
}
