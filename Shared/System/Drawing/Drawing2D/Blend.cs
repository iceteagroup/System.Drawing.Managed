// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines a blend pattern for a <see cref="LinearGradientBrush"/> object. This class cannot be inherited.
/// </summary>
public sealed class Blend
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Blend"/> class.
	/// </summary>
	public Blend()
	{
		this.Factors = new float[1];
		this.Positions = new float[1];
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Blend"/> class with the specified number of factors and positions.
	/// </summary>
	/// <param name="count">
	/// The number of elements in the <see cref="Factors"/> and <see cref="Positions"/> arrays.
	/// </param>
	public Blend(int count)
	{
		this.Factors = new float[count];
		this.Positions = new float[count];
	}

	/// <summary>
	/// Gets or sets an array of blend factors for the gradient.
	/// </summary>
	public float[] Factors { get; set; }

	/// <summary>
	/// Gets or sets an array of blend positions for the gradient.
	/// </summary>
	public float[] Positions { get; set; }

	/// <summary>
	/// Returns a copy of this blend with copies of its arrays (GDI+ brushes never share their blend with the caller).
	/// </summary>
	/// <returns>The copy.</returns>
	internal Blend Copy() => new(0)
	{
		Factors = (float[])this.Factors?.Clone()!,
		Positions = (float[])this.Positions?.Clone()!,
	};
}
