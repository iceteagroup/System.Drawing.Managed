// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// A channel of floating point samples. Each row has a margin on both sides, so that filters can look past the edges and
/// loops can read and write whole vectors.
/// </summary>
internal sealed class JxlPlane
{
	/// <summary>The number of samples before and after each row.</summary>
	public const int Margin = 24;

	/// <summary>Creates a plane of zeros.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	public JxlPlane(int width, int height)
		: this(width, height, width, height)
	{
	}

	/// <summary>Creates a plane of zeros with room for whole blocks.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="paddedWidth">The number of samples of a row that can be written.</param>
	/// <param name="paddedHeight">The number of rows that can be written.</param>
	public JxlPlane(int width, int height, int paddedWidth, int paddedHeight)
	{
		this.Width = width;
		this.Height = height;
		this.Stride = Math.Max(width, paddedWidth) + (2 * Margin);
		this.Samples = new float[checked(this.Stride * Math.Max(height, paddedHeight))];
	}

	private JxlPlane(int width, int height, float[] samples)
	{
		this.Width = width;
		this.Height = height;
		this.Stride = width + (2 * Margin);
		this.Samples = samples;
	}

	private JxlPlane(JxlPlane other)
	{
		this.Width = other.Width;
		this.Height = other.Height;
		this.Stride = other.Stride;
		this.Samples = (float[])other.Samples.Clone();
	}

	/// <summary>Gets the width.</summary>
	public int Width { get; }

	/// <summary>Gets the height.</summary>
	public int Height { get; }

	/// <summary>Gets the distance between rows.</summary>
	public int Stride { get; }

	/// <summary>Gets the samples; see <see cref="Start"/>.</summary>
	public float[] Samples { get; }

	/// <summary>Creates a plane whose samples are all written before they are read.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>The plane, with undefined samples.</returns>
	public static JxlPlane CreateUninitialized(int width, int height) =>
		new(width, height, ArrayCompat.AllocateUninitialized<float>(checked((width + (2 * Margin)) * height)));

	/// <summary>Reads a vector.</summary>
	/// <param name="source">The first sample.</param>
	/// <returns>The vector.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static unsafe Vector<float> Load(float* source) => Unsafe.ReadUnaligned<Vector<float>>(source);

	/// <summary>Writes a vector.</summary>
	/// <param name="target">The first sample.</param>
	/// <param name="value">The vector.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static unsafe void Store(float* target, Vector<float> value) => Unsafe.WriteUnaligned(target, value);

	/// <summary>Returns the index of the sample, or row, that lies at a position that may be outside a plane.</summary>
	/// <param name="position">The position.</param>
	/// <param name="size">The width or height.</param>
	/// <returns>The mirrored position.</returns>
	public static int Mirror(int position, int size)
	{
		while (position < 0 || position >= size)
		{
			position = position < 0 ? -position - 1 : (2 * size) - 1 - position;
		}

		return position;
	}

	/// <summary>Returns the index in <see cref="Samples"/> of the first sample of a row.</summary>
	/// <param name="y">The row.</param>
	/// <returns>The index.</returns>
	public int Start(int y) => (y * this.Stride) + Margin;

	/// <summary>Returns the index in <see cref="Samples"/> of the first sample of a row that may be above or below the plane.</summary>
	/// <param name="y">The row.</param>
	/// <returns>The index.</returns>
	public int MirroredStart(int y) => this.Start(Mirror(y, this.Height));

	/// <summary>Returns the samples of a row.</summary>
	/// <param name="y">The row.</param>
	/// <returns>The samples.</returns>
	public Span<float> Row(int y) => this.Samples.AsSpan(this.Start(y), this.Width);

	/// <summary>Fills the samples next to the edges of a row with the mirrored ones.</summary>
	/// <param name="y">The row.</param>
	/// <param name="border">The number of samples on each side.</param>
	public void ExtendRow(int y, int border)
	{
		Span<float> row = this.Samples.AsSpan(this.Start(y) - Margin, this.Width + (2 * Margin));
		for (int i = 1; i <= border; i++)
		{
			row[Margin - i] = row[Margin + Mirror(-i, this.Width)];
			row[Margin + this.Width - 1 + i] = row[Margin + Mirror(this.Width - 1 + i, this.Width)];
		}
	}

	/// <summary>Fills the samples next to the edges of all rows with the mirrored ones.</summary>
	/// <param name="border">The number of samples on each side.</param>
	public void ExtendRows(int border)
	{
		for (int y = 0; y < this.Height; y++)
		{
			this.ExtendRow(y, border);
		}
	}

	/// <summary>Copies the plane.</summary>
	/// <returns>The copy.</returns>
	public JxlPlane Clone() => new(this);
}
