// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Points and contour ends of a decoded TrueType glyph (font units).</summary>
internal sealed class GlyphPoints
{
	private int count;
	private int contourCount;

	/// <summary>Gets the x coordinates.</summary>
	public float[] X { get; private set; } = new float[32];

	/// <summary>Gets the y coordinates.</summary>
	public float[] Y { get; private set; } = new float[32];

	/// <summary>Gets the on-curve flags.</summary>
	public bool[] On { get; private set; } = new bool[32];

	/// <summary>Gets the index of the last point of each contour.</summary>
	public int[] ContourEnds { get; private set; } = new int[4];

	/// <summary>Gets the number of points.</summary>
	public int Count => this.count;

	/// <summary>Gets the number of contours.</summary>
	public int ContourCount => this.contourCount;

	/// <summary>Returns point <paramref name="i"/>.</summary>
	public PointF Point(int i) => new(this.X[i], this.Y[i]);

	/// <summary>Removes all points and contours (keeping the capacity).</summary>
	public void Clear()
	{
		this.count = 0;
		this.contourCount = 0;
	}

	/// <summary>Makes room for <paramref name="capacity"/> points.</summary>
	public void EnsureCapacity(int capacity)
	{
		if (capacity > this.X.Length)
		{
			int n = Math.Max(capacity, this.X.Length * 2);
			this.X = Resize(this.X, n);
			this.Y = Resize(this.Y, n);
			this.On = Resize(this.On, n);
		}
	}

	/// <summary>Appends a point.</summary>
	public void Add(float x, float y, bool on)
	{
		this.EnsureCapacity(this.count + 1);
		this.X[this.count] = x;
		this.Y[this.count] = y;
		this.On[this.count] = on;
		this.count++;
	}

	/// <summary>Appends a contour end index.</summary>
	public void AddContourEnd(int index)
	{
		if (this.contourCount == this.ContourEnds.Length)
		{
			this.ContourEnds = Resize(this.ContourEnds, this.contourCount * 2);
		}

		this.ContourEnds[this.contourCount++] = index;
	}

	private static T[] Resize<T>(T[] array, int size)
	{
		var result = new T[size];
		Array.Copy(array, result, array.Length);
		return result;
	}
}
