// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// A zone of the TrueType interpreter: the twilight zone or the glyph zone. Coordinates are 26.6 fixed point pixels,
/// y up: the original (scaled, unhinted) and the current (hinted) position of every point, its touched flags, and for
/// the glyph zone the on-curve flags and contour ends.
/// </summary>
internal sealed class HintingZone
{
	/// <summary>Touched in x.</summary>
	public const byte TouchX = 1;

	/// <summary>Touched in y.</summary>
	public const byte TouchY = 2;

	/// <summary>Initializes a new instance of the <see cref="HintingZone"/> class.</summary>
	/// <param name="capacity">The initial number of points.</param>
	public HintingZone(int capacity)
	{
		this.Allocate(Math.Max(capacity, 4));
	}

	/// <summary>Gets the original x coordinates.</summary>
	public int[] OrgX { get; private set; } = [];

	/// <summary>Gets the original y coordinates.</summary>
	public int[] OrgY { get; private set; } = [];

	/// <summary>Gets the current x coordinates.</summary>
	public int[] CurX { get; private set; } = [];

	/// <summary>Gets the current y coordinates.</summary>
	public int[] CurY { get; private set; } = [];

	/// <summary>Gets the touched flags (<see cref="TouchX"/>, <see cref="TouchY"/>).</summary>
	public byte[] Touched { get; private set; } = [];

	/// <summary>Gets the on-curve flags.</summary>
	public bool[] OnCurve { get; private set; } = [];

	/// <summary>Gets the last point of every contour.</summary>
	public int[] ContourEnds { get; private set; } = new int[8];

	/// <summary>Gets or sets the number of points (phantom points included in the glyph zone).</summary>
	public int Count { get; set; }

	/// <summary>Gets or sets the number of contours.</summary>
	public int ContourCount { get; set; }

	/// <summary>Gets the point capacity.</summary>
	public int Capacity => this.CurX.Length;

	/// <summary>Makes room for <paramref name="points"/> points and <paramref name="contours"/> contours.</summary>
	/// <param name="points">The number of points.</param>
	/// <param name="contours">The number of contours.</param>
	public void EnsureCapacity(int points, int contours)
	{
		if (points > this.CurX.Length)
		{
			this.Allocate(Math.Max(points, this.CurX.Length * 2));
		}

		if (contours > this.ContourEnds.Length)
		{
			this.ContourEnds = new int[Math.Max(contours, this.ContourEnds.Length * 2)];
		}
	}

	/// <summary>Copies the first <see cref="Count"/> points of <paramref name="source"/> into this zone.</summary>
	/// <param name="source">The zone to copy.</param>
	public void CopyFrom(HintingZone source)
	{
		int n = source.Count;
		this.EnsureCapacity(n, source.ContourCount);
		Array.Copy(source.OrgX, this.OrgX, n);
		Array.Copy(source.OrgY, this.OrgY, n);
		Array.Copy(source.CurX, this.CurX, n);
		Array.Copy(source.CurY, this.CurY, n);
		Array.Copy(source.Touched, this.Touched, n);
		Array.Copy(source.OnCurve, this.OnCurve, n);
		Array.Copy(source.ContourEnds, this.ContourEnds, source.ContourCount);
		this.Count = n;
		this.ContourCount = source.ContourCount;
	}

	/// <summary>Resets <paramref name="count"/> points to the origin, untouched.</summary>
	/// <param name="count">The number of points.</param>
	public void Reset(int count)
	{
		this.EnsureCapacity(count, 0);
		Array.Clear(this.OrgX, 0, count);
		Array.Clear(this.OrgY, 0, count);
		Array.Clear(this.CurX, 0, count);
		Array.Clear(this.CurY, 0, count);
		Array.Clear(this.Touched, 0, count);
		Array.Clear(this.OnCurve, 0, count);
		this.Count = count;
		this.ContourCount = 0;
	}

	private void Allocate(int n)
	{
		this.OrgX = Resize(this.OrgX, n);
		this.OrgY = Resize(this.OrgY, n);
		this.CurX = Resize(this.CurX, n);
		this.CurY = Resize(this.CurY, n);
		this.Touched = Resize(this.Touched, n);
		this.OnCurve = Resize(this.OnCurve, n);
	}

	private static T[] Resize<T>(T[] array, int size)
	{
		var result = new T[size];
		Array.Copy(array, result, Math.Min(array.Length, size));
		return result;
	}
}
