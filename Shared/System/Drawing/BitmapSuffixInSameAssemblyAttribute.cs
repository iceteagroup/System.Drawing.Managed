// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Opt-in flag of an assembly: <see cref="ToolboxBitmapAttribute"/> looks for the toolbox bitmaps in the same assembly, with the bitmap suffix of the configuration (Button.bmp, then Button.VisualStudio.11.0.bmp).
/// </summary>
/// <remarks>
/// Kept for source and binary compatibility. The suffix is a setting of the .NET Framework configuration
/// (<c>system.drawing</c>, <c>bitmapSuffix</c>), which .NET does not have: there, as with System.Drawing.Common,
/// <see cref="ToolboxBitmapAttribute"/> looks only for the images without a suffix and this attribute has no effect.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public class BitmapSuffixInSameAssemblyAttribute : Attribute
{
}
