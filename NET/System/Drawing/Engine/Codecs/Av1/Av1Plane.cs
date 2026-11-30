// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>A plane of samples of any bit depth (8 to 12), row-major.</summary>
internal sealed class Av1Plane
{
	/// <summary>Initializes a new instance of the <see cref="Av1Plane"/> class.</summary>
	/// <param name="width">The width in samples.</param>
	/// <param name="height">The height in samples.</param>
	public Av1Plane(int width, int height)
	{
		this.Width = width;
		this.Height = height;
		this.Stride = width;
		this.Data = new ushort[(long)width * height];
	}

	/// <summary>Gets the width in samples.</summary>
	public int Width { get; }

	/// <summary>Gets the height in samples.</summary>
	public int Height { get; }

	/// <summary>Gets the distance between rows, in samples.</summary>
	public int Stride { get; }

	/// <summary>Gets the samples.</summary>
	public ushort[] Data { get; }

	/// <summary>Gets or sets the sample at (x, y), which must be inside the plane.</summary>
	/// <param name="x">The column.</param>
	/// <param name="y">The row.</param>
	public ushort this[int x, int y]
	{
		get => this.Data[(y * this.Stride) + x];
		set => this.Data[(y * this.Stride) + x] = value;
	}

	/// <summary>Returns a copy.</summary>
	/// <returns>The copy.</returns>
	public Av1Plane Clone()
	{
		var copy = new Av1Plane(this.Width, this.Height);
		Array.Copy(this.Data, copy.Data, this.Data.Length);
		return copy;
	}
}
