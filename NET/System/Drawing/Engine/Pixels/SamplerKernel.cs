// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Pixels;

/// <summary>The kernel of an <see cref="ImageSampler"/>.</summary>
/// <param name="Bilinear">The 8-bit bilinear filter; otherwise the cubic one.</param>
/// <param name="AxisAligned">Neither rotated nor skewed.</param>
/// <param name="ScaleX">How much a reduction widens the cubic horizontally (1: not).</param>
/// <param name="ScaleY">How much a reduction widens the cubic vertically (1: not).</param>
/// <param name="Source">The number of texels.</param>
/// <param name="DeviceToSource">The mapping of device to source pixels.</param>
/// <param name="PixelCost">The time per pixel on one core, in nanoseconds.</param>
internal readonly record struct SamplerKernel(bool Bilinear, bool AxisAligned, float ScaleX, float ScaleY, Size Source, Matrix3x2 DeviceToSource, int PixelCost);
