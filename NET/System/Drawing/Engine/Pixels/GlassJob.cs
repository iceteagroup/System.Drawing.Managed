// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>A piece of glass in device pixels (<see cref="GlassRenderer"/>).</summary>
internal readonly record struct GlassJob
{
	/// <summary>The refractive index of the glass.</summary>
	public const float Index = 1.5F;

	/// <summary>Gets the glass.</summary>
	public Rectangle Bounds { get; init; }

	/// <summary>Gets the pixels of the picture it reads: the bounds and what the blur reaches around them, inside the picture.</summary>
	public Rectangle Area { get; init; }

	/// <summary>Gets the corner radius, at most half of the shorter side.</summary>
	public float Radius { get; init; }

	/// <summary>Gets the standard deviation of the blur.</summary>
	public float Deviation { get; init; }

	/// <summary>Gets the width of the bent edge, at most half of the shorter side.</summary>
	public float Edge { get; init; }

	/// <summary>Gets the thickness.</summary>
	public float Depth { get; init; }

	/// <summary>Gets the strength of the light on the rim.</summary>
	public float Highlight { get; init; }

	/// <summary>Gets the saturation.</summary>
	public float Saturation { get; init; }

	/// <summary>Gets the colour, not premultiplied; its alpha is the strength.</summary>
	public uint Tint { get; init; }

	/// <summary>Gets the device pixels of a unit, for the width of the rim.</summary>
	public float Scale { get; init; }
}
