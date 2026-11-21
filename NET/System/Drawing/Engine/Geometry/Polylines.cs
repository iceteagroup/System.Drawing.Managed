// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// A set of flattened figures (polylines), each open or closed, stored in one point buffer. Produced by flattening a
/// path, and used as the hairline output of the stroker (device-space polylines drawn one pixel wide).
/// </summary>
internal sealed class Polylines
{
	/// <summary>Default upper bound of the total point count (about 16 MB of points).</summary>
	public const int DefaultPointBudget = 1 << 21;

	private PointF[] points = new PointF[64];
	private int count;
	private int[] ends = new int[8];
	private bool[] closed = new bool[8];
	private int figureCount;
	private int figureStart = -1;

	/// <summary>Gets or sets the point budget: once <see cref="PointCount"/> exceeds it, curves are flattened to their
	/// chords, so the output stays bounded whatever the input.</summary>
	public int PointBudget { get; set; } = DefaultPointBudget;

	/// <summary>Gets the number of completed figures.</summary>
	public int FigureCount => this.figureCount;

	/// <summary>Gets the total number of points.</summary>
	public int PointCount => this.count;

	/// <summary>Gets the number of points and figures the storage can hold without growing (memory it keeps).</summary>
	public int Capacity => Math.Max(this.points.Length, this.ends.Length);

	/// <summary>Gets a value indicating whether gets whether the point budget is exhausted.</summary>
	public bool OverBudget => this.count >= this.PointBudget;

	/// <summary>Gets the points of figure <paramref name="index"/>.</summary>
	public ReadOnlySpan<PointF> GetFigure(int index)
	{
		int start = index == 0 ? 0 : this.ends[index - 1];
		return new ReadOnlySpan<PointF>(this.points, start, this.ends[index] - start);
	}

	/// <summary>Gets whether figure <paramref name="index"/> is closed.</summary>
	public bool IsClosed(int index) => this.closed[index];

	/// <summary>Gets the last point added, if a figure is open and has points.</summary>
	public bool TryGetLast(out PointF point)
	{
		if (this.figureStart >= 0 && this.count > this.figureStart)
		{
			point = this.points[this.count - 1];
			return true;
		}

		point = default;
		return false;
	}

	/// <summary>Starts a figure (ends an open one as open).</summary>
	public void BeginFigure()
	{
		if (this.figureStart >= 0)
		{
			this.EndFigure(false);
		}

		this.figureStart = this.count;
	}

	/// <summary>Adds a point to the open figure (starting one if needed).</summary>
	public void Add(PointF point)
	{
		if (this.figureStart < 0)
		{
			this.figureStart = this.count;
		}

		if (this.count == this.points.Length)
		{
			Array.Resize(ref this.points, checked(this.points.Length * 2));
		}

		this.points[this.count++] = point;
	}

	/// <summary>Appends <paramref name="n"/> points to the open figure and returns them to be filled.</summary>
	public Span<PointF> Append(int n)
	{
		if (this.figureStart < 0)
		{
			this.figureStart = this.count;
		}

		int needed = checked(this.count + n);
		if (needed > this.points.Length)
		{
			Array.Resize(ref this.points, Math.Max(needed, checked(this.points.Length * 2)));
		}

		var span = new Span<PointF>(this.points, this.count, n);
		this.count = needed;
		return span;
	}

	/// <summary>Ends the open figure. A figure without points is dropped.</summary>
	public void EndFigure(bool isClosed)
	{
		if (this.figureStart < 0)
		{
			return;
		}

		if (this.count > this.figureStart)
		{
			if (this.figureCount == this.ends.Length)
			{
				Array.Resize(ref this.ends, this.ends.Length * 2);
				Array.Resize(ref this.closed, this.closed.Length * 2);
			}

			this.ends[this.figureCount] = this.count;
			this.closed[this.figureCount] = isClosed;
			this.figureCount++;
		}

		this.figureStart = -1;
	}

	/// <summary>Removes all figures.</summary>
	public void Clear()
	{
		this.count = 0;
		this.figureCount = 0;
		this.figureStart = -1;
	}

	/// <summary>Returns the figures as polygon contours (each implicitly closed); figures with fewer than three points
	/// are skipped since they enclose no area.</summary>
	public Polygon ToPolygon(FillRule fillRule)
	{
		var polygon = new Polygon(fillRule);
		for (int i = 0; i < this.figureCount; i++)
		{
			ReadOnlySpan<PointF> figure = this.GetFigure(i);
			if (figure.Length >= 3)
			{
				polygon.Contours.Add(figure.ToArray());
			}
		}

		return polygon;
	}
}
