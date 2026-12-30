// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>The programs of picture.wgsl.</summary>
internal enum GpuProgram
{
	/// <summary>Blends any colours through any coverage.</summary>
	Blend,

	/// <summary>Blends colours that need little arithmetic through one coverage: for large rectangles.</summary>
	Plain,

	/// <summary>Replaces the pixels.</summary>
	Replace,

	/// <summary>Works the pixels out from those before.</summary>
	Read,
}

/// <summary>The kinds of <see cref="GpuPaint"/>.</summary>
internal enum GpuPaintKind : uint
{
	Solid,
	Gradient,
	Copy,
	Sample,
	CopyPicture,
	SamplePicture,
	Tint,
}

/// <summary>What <see cref="GpuProgram.Read"/> does.</summary>
internal enum GpuReadMode
{
	None,
	Copy,
	Gamma,
	GammaCopy,
	Text,
}

/// <summary>A rectangle of a picture, with one coverage or the offset of a coverage per pixel.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuInstance
{
	/// <summary>The flag of a single coverage.</summary>
	public const uint Constant = 0x80000000u;

	public uint Position;
	public uint Size;
	public uint Paint;
	public uint Coverage;

	public GpuInstance(int x, int y, int width, int height, uint paint, uint coverage)
	{
		this.Position = (uint)x | ((uint)y << 16);
		this.Size = (uint)width | ((uint)height << 16);
		this.Paint = paint;
		this.Coverage = coverage;
	}

	public readonly Rectangle Bounds => new((int)(this.Position & 0xFFFF), (int)(this.Position >> 16), (int)(this.Size & 0xFFFF), (int)(this.Size >> 16));

	public readonly long Area => (long)(this.Size & 0xFFFF) * (this.Size >> 16);
}

/// <summary>The colours of shapes, as picture.wgsl declares them.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuPaint
{
	public GpuPaintKind Kind;
	public uint Color;
	public uint Offset;
	public uint Stride;
	public int A0;
	public int A1;
	public int A2;
	public GpuReadMode Read;
	public int WholeX;
	public int WholeY;
	public float FractionX;
	public float FractionY;
	public float M11;
	public float M12;
	public float M21;
	public float M22;
	public int AnchorX;
	public int AnchorY;
	public float ScaleX;
	public float ScaleY;
}

/// <summary>Instances one program draws.</summary>
internal struct GpuDraw
{
	public int First;
	public int Count;

	/// <summary>The passes before: those that wrote what the instances read.</summary>
	public int Level;
	public GpuProgram Program;
	public GpuTexture? Image;
}
