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

	/// <summary>Blends any colours through the coverage of a shape the GPU calculates.</summary>
	Shape,

	/// <summary><see cref="Blend"/>, but the colours are added.</summary>
	AddBlend,

	/// <summary><see cref="Shape"/>, but the colours are added.</summary>
	AddShape,

	/// <summary>Multiplies the pixels by the alpha of the colours.</summary>
	Keep,

	/// <summary><see cref="Plain"/> with opaque colours and all the coverage: the GPU need not read the pixels before.</summary>
	Cover,

	/// <summary><see cref="Blend"/> of one colour.</summary>
	Solid,

	/// <summary><see cref="Cover"/> with one colour.</summary>
	Flat,

	/// <summary><see cref="Blend"/> of another picture through one coverage, with the linear filter.</summary>
	Linear,

	/// <summary><see cref="Linear"/>, but it replaces the pixels.</summary>
	LinearReplace,

	/// <summary><see cref="Linear"/> with the cubic filter.</summary>
	Cubic,

	/// <summary><see cref="Cubic"/>, but it replaces the pixels.</summary>
	CubicReplace,

	/// <summary><see cref="Shape"/> of one colour.</summary>
	SolidShape,

	/// <summary><see cref="AddShape"/> of one colour.</summary>
	AddSolidShape,

	/// <summary><see cref="Plain"/> with the pixels of another picture, or these times a colour.</summary>
	Picture,

	/// <summary><see cref="Picture"/>, but it replaces the pixels.</summary>
	PictureCover,

	/// <summary><see cref="Picture"/>, but the colours are added.</summary>
	PictureAdd,

	/// <summary><see cref="Plain"/> with a gradient along a line.</summary>
	Gradient,

	/// <summary><see cref="Gradient"/>, but it replaces the pixels.</summary>
	GradientCover,

	/// <summary><see cref="Gradient"/>, but the colours are added.</summary>
	GradientAdd,

	/// <summary><see cref="Plain"/> with a gradient around a point.</summary>
	Radial,

	/// <summary><see cref="Radial"/>, but it replaces the pixels.</summary>
	RadialCover,

	/// <summary><see cref="Radial"/>, but the colours are added.</summary>
	RadialAdd,

	/// <summary><see cref="Radial"/> with one change of colour (<see cref="Engine.Paint.GradientSlope"/>).</summary>
	RadialSlope,

	/// <summary><see cref="RadialSlope"/>, but it replaces the pixels.</summary>
	RadialSlopeCover,

	/// <summary><see cref="RadialSlope"/>, but the colours are added.</summary>
	RadialSlopeAdd,

	/// <summary><see cref="Shape"/> with a gradient along a line.</summary>
	GradientShape,

	/// <summary><see cref="GradientShape"/>, but the colours are added.</summary>
	AddGradientShape,

	/// <summary><see cref="Shape"/> with a gradient around a point.</summary>
	RadialShape,

	/// <summary><see cref="RadialShape"/>, but the colours are added.</summary>
	AddRadialShape,

	/// <summary>Blends one colour through the coverage of the segments of a line.</summary>
	Stroke,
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
	Radial,
	ScalePicture,
	Line,
	Circle,
	Tile,
	Fan,
	Hatch,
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

/// <summary>The kinds of <see cref="GpuShape"/>.</summary>
internal enum GpuShapeKind : uint
{
	/// <summary>A box with round corners.</summary>
	Box,

	/// <summary>A blurred circle: a table of its coverage from the centre outwards.</summary>
	Circle,

	/// <summary>A blurred coverage in the texture of <see cref="GpuBlur"/>.</summary>
	Blurred,
}

/// <summary>A rectangle of a picture, with one coverage or the offset of a coverage per pixel.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuInstance
{
	/// <summary>The flag of a single coverage.</summary>
	public const uint Constant = 0x80000000u;

	/// <summary>The flags of the offset of a <see cref="GpuShape"/> in the data, in words.</summary>
	public const uint Shape = 0xC0000000u;

	/// <summary>The flag, for <see cref="GpuProgram.Stroke"/>, of the first segment of a closed line.</summary>
	public const uint First = 0x10000000u;

	/// <summary>The flag of the last one.</summary>
	public const uint Last = 0x20000000u;

	/// <summary>The flag of sides that are not upright: their corners are in the data, at 16 times the bits above the coverage.</summary>
	public const uint Slanted = 0x20000000u;

	/// <summary>The bits of a constant coverage that say where its corners are.</summary>
	public const uint Corners = 0x3FFFFF00u;

	/// <summary>The highest offset of these corners.</summary>
	public const int MaxCorners = (1 << 21) - 1;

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

/// <summary>A shape in the data, as picture.wgsl reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuShape
{
	/// <summary>The centre in device pixels; of a blurred coverage what to add to the pixels, in texels.</summary>
	public System.Numerics.Vector2 Center;
	public System.Numerics.Vector2 Axis;
	public System.Numerics.Vector2 Half;
	public System.Numerics.Vector2 Radii;
	public System.Numerics.Vector2 HoleRadii;
	public float Line;
	public float Deviation;
	public GpuShapeKind Kind;

	/// <summary>The offset of the table of a circle, in words.</summary>
	public uint Table;

	/// <summary>The entries of the table per pixel, or the texels of a blurred coverage per pixel.</summary>
	public float Scale;
	public uint Unused;
}

/// <summary>A coverage to blur before the shapes are drawn, as soften.wgsl declares it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal record struct GpuBlur
{
	// The texels of the result.
	public uint X;
	public uint Y;
	public uint Width;
	public uint Height;

	// The coverage in the data: its first byte and its size. It is zero outside.
	public uint Offset;
	public int SourceWidth;
	public int SourceHeight;

	// The pixels per texel.
	public int Reduction;

	// The first pixel of the result in the coverage.
	public int OriginX;
	public int OriginY;

	// The standard deviation in texels.
	public float Deviation;

	// Of the first blur: the size of the texture, 16 bits each.
	public uint Texture;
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
