// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines arrays of colors and positions used for interpolating color blending in a multicolor gradient.
/// This class cannot be inherited.
/// </summary>
public sealed class ColorBlend
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ColorBlend"/> class.
	/// </summary>
	public ColorBlend()
	{
		this.Colors = new Color[1];
		this.Positions = new float[1];
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorBlend"/> class with the specified number of colors and positions.
	/// </summary>
	/// <param name="count">
	/// The number of elements in the <see cref="Colors"/> and <see cref="Positions"/> arrays.
	/// </param>
	public ColorBlend(int count)
	{
		this.Colors = new Color[count];
		this.Positions = new float[count];
	}

	/// <summary>
	/// Gets or sets an array of colors that represents the colors to use at corresponding positions along a gradient.
	/// </summary>
	public Color[] Colors { get; set; }

	/// <summary>
	/// Gets or sets the positions along a gradient line.
	/// </summary>
	public float[] Positions { get; set; }

	/// <summary>
	/// Returns a copy of this blend with copies of its arrays (GDI+ brushes never share their blend with the caller).
	/// </summary>
	/// <returns>The copy.</returns>
	internal ColorBlend Copy() => new(0)
	{
		Colors = (Color[])this.Colors?.Clone()!,
		Positions = (float[])this.Positions?.Clone()!,
	};
}
