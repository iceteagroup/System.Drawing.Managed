// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>A pass of filter.wgsl, as that declares it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuStep
{
	/// <summary>The alpha times <see cref="Tint"/>.</summary>
	public const uint Tinted = 1;

	/// <summary>The result has no alpha.</summary>
	public const uint Opaque = 2;

	public Rectangle Place;
	public Rectangle Area;
	public float Width;
	public float Height;
	public float ScaleX;
	public float ScaleY;
	public Size Taps;
	public int First;
	public int Count;
	public uint Flags;
	public int Padding;
	public Size Unused;
	public System.Numerics.Vector4 Tint;
}
