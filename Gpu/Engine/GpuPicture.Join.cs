// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Gpu;

/// <summary>
/// Joins the rows of a shape. A GPU shades pixels in blocks, so that rows one pixel high cost several times their pixels.
/// </summary>
internal sealed unsafe partial class GpuPicture
{
	/// <summary>The rectangles from which a shape is worth the search.</summary>
	private const int MinJoined = 4;

	/// <summary>The pixels per rectangle that are worth it: for one colour, and for others, which take the GPU longer.</summary>
	private const int SolidJoined = 64;
	private const int PaintJoined = 24;

	/// <summary>The pieces that grow at the same time: a shape has one, or a few next to each other.</summary>
	private const int OpenJoins = 4;

	// How far a side may be from the edges of the rows it replaces: half a pixel is that of the next centre. The rest
	// is for the rounding of the GPU, which is at least to 1/256.
	private const double SideReach = 0.5 - (1.0 / 32);
	private const float SideUnits = 256;
	private const int CornerBytes = 32;

	// The sides of a piece begin and end inside the rows, at the centres or before them: there they may cross.
	private const double RowInset = 0.25;

	private static readonly Comparison<Join> ByAge = (a, b) => a.Age.CompareTo(b.Age);

	private readonly GpuList<GpuInstance> joined = new();
	private Join[]? joins;

	/// <summary>Replaces rows of the last shape by larger pieces with the same pixels and coverage.</summary>
	/// <param name="count">The instances of the shape.</param>
	/// <returns>The instances that are left.</returns>
	private int JoinRows(int count)
	{
		GpuList<GpuInstance> all = this.recording.Instances;
		this.joins ??= CreateJoins();
		this.joined.Count = 0;
		for (int i = this.first; i < this.first + count; i++)
		{
			GpuInstance next = all.Items[i];
			if ((next.Coverage & GpuInstance.Shape) != GpuInstance.Constant)
			{
				this.joined.Add(next);
				continue;
			}

			Rectangle area = next.Bounds;
			Join? free = null;
			bool found = false;
			foreach (Join join in this.joins)
			{
				if (join.Count > 0 && join.Add(next, area, i))
				{
					found = true;
					break;
				}

				if (free is null || (free.Count > 0 && (join.Count == 0 || join.Age < free.Age)))
				{
					free = join;
				}
			}

			if (!found)
			{
				this.EndJoin(free!);
				free!.Start(next, area, i);
			}
		}

		// In the order of the shape, whatever the joins held before.
		Array.Sort(this.joins, ByAge);
		foreach (Join join in this.joins)
		{
			this.EndJoin(join);
		}

		// The pieces do not overlap. The large ones have a program of their own.
		int to = this.first;
		for (int large = 1; large >= 0; large--)
		{
			for (int i = 0; i < this.joined.Count; i++)
			{
				ref GpuInstance piece = ref this.joined.Items[i];
				if ((piece.Area >= PlainPixels && (piece.Coverage & GpuInstance.Constant) != 0) == (large == 1))
				{
					all.Items[to++] = piece;
				}
			}
		}

		all.Count = to;
		return to - this.first;
	}

	/// <inheritdoc/>
	public override void Box(PointF corner, PointF right, PointF down, Rectangle area)
	{
		int at = this.AddCorners();
		Span<int> corners = this.Corners(at);
		Set(corners, corner);
		Set(corners.Slice(2), right);
		Set(corners.Slice(4), down);
		Set(corners.Slice(6), new PointF(right.X + down.X - corner.X, right.Y + down.Y - corner.Y));
		this.recording.Instances.Add(new GpuInstance(area.X, area.Y, area.Width, area.Height, 0, GpuInstance.Constant | GpuInstance.Slanted | 255 | ((uint)(at / 16) << 8)));

		static void Set(Span<int> to, PointF point)
		{
			to[0] = (int)Math.Round(point.X * SideUnits);
			to[1] = (int)Math.Round(point.Y * SideUnits);
		}
	}

	/// <summary>Adds room for the four corners of a piece: the upper ones, then the lower ones, from left to right.</summary>
	private int AddCorners() => (this.recording.AddData(CornerBytes + 15) + 15) & ~15;

	private Span<int> Corners(int at) => MemoryMarshal.Cast<byte, int>(this.recording.Data.Items.AsSpan(at, CornerBytes));

	private static Join[] CreateJoins()
	{
		Join[] joins = new Join[OpenJoins];
		for (int i = 0; i < joins.Length; i++)
		{
			joins[i] = new Join();
		}

		return joins;
	}

	private void EndJoin(Join join)
	{
		ReadOnlySpan<GpuInstance> parts = join.Parts;
		if (parts.Length == 0)
		{
			return;
		}

		join.Count = 0;
		if (parts.Length == 1)
		{
			this.joined.Add(parts[0]);
		}
		else
		{
			this.JoinSides(parts, join);
		}
	}

	private void JoinSides(ReadOnlySpan<GpuInstance> parts, Join join)
	{
		(double left, double leftSlope) = join.Left.Line;
		(double right, double rightSlope) = join.Right.Line;
		int origin = parts[0].Bounds.Y, first = 0, last = parts.Length - 1;

		// At a tip the sides cross between the last centre and the end of the row: that row stays a rectangle.
		double y0 = parts[first].Bounds.Top + RowInset, y1 = parts[last].Bounds.Bottom - RowInset;
		if (At(left, leftSlope, y0) > At(right, rightSlope, y0))
		{
			this.joined.Add(parts[first++]);
			y0 = parts[first].Bounds.Top + RowInset;
		}

		if (last > first && At(left, leftSlope, y1) > At(right, rightSlope, y1))
		{
			this.joined.Add(parts[last--]);
			y1 = parts[last].Bounds.Bottom - RowInset;
		}

		// The offset of the corners has the bits of the coverage that a constant one does not need.
		int at = this.AddCorners();
		if (last - first < 1 || at / 16 > GpuInstance.MaxCorners
			|| At(left, leftSlope, y0) > At(right, rightSlope, y0) || At(left, leftSlope, y1) > At(right, rightSlope, y1))
		{
			for (int i = first; i <= last; i++)
			{
				this.joined.Add(parts[i]);
			}

			return;
		}

		Span<int> corners = this.Corners(at);
		corners[0] = At(left, leftSlope, y0);
		corners[2] = At(right, rightSlope, y0);
		corners[4] = At(left, leftSlope, y1);
		corners[6] = At(right, rightSlope, y1);
		corners[1] = corners[3] = (int)(y0 * SideUnits);
		corners[5] = corners[7] = (int)(y1 * SideUnits);
		Rectangle area = parts[first].Bounds;
		for (int i = first + 1; i <= last; i++)
		{
			area = Rectangle.Union(area, parts[i].Bounds);
		}

		this.joined.Add(new GpuInstance(area.X, area.Y, area.Width, area.Height, 0, parts[first].Coverage | GpuInstance.Slanted | ((uint)(at / 16) << 8)));

		int At(double x, double slope, double y) => (int)Math.Round((x + (slope * (y - origin - 0.5))) * SideUnits);
	}

	/// <summary>Instances one below the other that become one.</summary>
	private sealed class Join
	{
		private GpuInstance[] parts = new GpuInstance[64];
		private uint coverage;

		public int Count { get; set; }

		public int Age { get; private set; }

		public Rectangle Area { get; private set; }

		public Side Left { get; } = new();

		public Side Right { get; } = new();

		public ReadOnlySpan<GpuInstance> Parts => this.parts.AsSpan(0, this.Count);

		public void Start(in GpuInstance part, Rectangle area, int age)
		{
			this.parts[0] = part;
			this.Count = 1;
			this.Age = age;
			this.Area = area;
			this.coverage = part.Coverage;
			this.Left.Start(area.Left, area.Height);
			this.Right.Start(area.Right, area.Height);
		}

		/// <summary>Adds an instance, when it continues this one.</summary>
		public bool Add(in GpuInstance part, Rectangle area, int age)
		{
			if (area.Y != this.Area.Bottom || part.Coverage != this.coverage)
			{
				return false;
			}

			Rectangle last = this.parts[this.Count - 1].Bounds;
			if (area.Left >= last.Right || area.Right <= last.Left
				|| !Side.Continue(this.Left, area.Left, this.Right, area.Right, area.Top - this.Area.Top, area.Height))
			{
				return false;
			}

			if (this.Count == this.parts.Length)
			{
				Array.Resize(ref this.parts, this.parts.Length * 2);
			}

			this.parts[this.Count++] = part;
			this.Area = Rectangle.Union(this.Area, area);
			this.Age = age;
			return true;
		}
	}

	/// <summary>
	/// The lines that pass all edges of the rows so far at less than half a pixel: a convex polygon of the positions in the
	/// first row and the slopes.
	/// </summary>
	private sealed class Side
	{
		private const double MaxSlope = 1 << 14;
		private const int MaxCorners = 30;
		private (double X, double Slope)[] corners = new (double X, double Slope)[MaxCorners + 2];
		private (double X, double Slope)[] next = new (double X, double Slope)[MaxCorners + 2];
		private (double X, double Slope)[] spare = new (double X, double Slope)[MaxCorners + 2];
		private int count;
		private int nextCount;

		/// <summary>Gets the line in the middle.</summary>
		public (double X, double Slope) Line
		{
			get
			{
				double x = 0, slope = 0;
				for (int i = 0; i < this.count; i++)
				{
					x += this.corners[i].X;
					slope += this.corners[i].Slope;
				}

				return (x / this.count, slope / this.count);
			}
		}

		public void Start(int edge, int rows)
		{
			this.corners[0] = (edge - SideReach, -MaxSlope);
			this.corners[1] = (edge + SideReach, -MaxSlope);
			this.corners[2] = (edge + SideReach, MaxSlope);
			this.corners[3] = (edge - SideReach, MaxSlope);
			this.count = 4;
			if (rows > 1 && this.Limit(edge, rows - 1, 1))
			{
				this.Accept();
			}
		}

		/// <summary>Continues both sides, or none.</summary>
		public static bool Continue(Side left, int leftEdge, Side right, int rightEdge, int row, int rows)
		{
			if (!left.Limit(leftEdge, row, rows) || !right.Limit(rightEdge, row, rows))
			{
				return false;
			}

			left.Accept();
			right.Accept();
			return true;
		}

		/// <summary>Looks for the lines that also pass the same edge in more rows.</summary>
		private bool Limit(int edge, int row, int rows)
		{
			this.corners.AsSpan(0, this.count).CopyTo(this.next);
			this.nextCount = this.count;
			if (this.Fits(edge, row) && (rows == 1 || this.Fits(edge, row + rows - 1)))
			{
				return true;
			}

			return this.Cut(edge, row, 1) && this.Cut(edge, row, -1)
				&& (rows == 1 || (this.Cut(edge, row + rows - 1, 1) && this.Cut(edge, row + rows - 1, -1)));
		}

		private bool Fits(int edge, int row)
		{
			foreach ((double x, double slope) in this.corners.AsSpan(0, this.count))
			{
				if (Math.Abs(x + (slope * row) - edge) > SideReach)
				{
					return false;
				}
			}

			return true;
		}

		private void Accept()
		{
			(this.corners, this.next) = (this.next, this.corners);
			this.count = this.nextCount;
		}

		/// <summary>Cuts the part of the polygon off that is too far on one side of an edge.</summary>
		private bool Cut(int edge, int row, int sign)
		{
			int kept = 0;
			bool all = true;
			(double X, double Slope) before = this.next[this.nextCount - 1];
			double beforeOver = (sign * (before.X + (before.Slope * row) - edge)) - SideReach;
			for (int i = 0; i < this.nextCount; i++)
			{
				(double X, double Slope) corner = this.next[i];
				double over = (sign * (corner.X + (corner.Slope * row) - edge)) - SideReach;
				if ((over > 0) != (beforeOver > 0))
				{
					double t = beforeOver / (beforeOver - over);
					this.spare[kept++] = (before.X + ((corner.X - before.X) * t), before.Slope + ((corner.Slope - before.Slope) * t));
				}

				if (over <= 0)
				{
					this.spare[kept++] = corner;
				}

				all &= over <= 0;
				before = corner;
				beforeOver = over;
			}

			if (!all)
			{
				(this.next, this.spare) = (this.spare, this.next);
				this.nextCount = kept;
			}

			return this.nextCount is > 0 and <= MaxCorners;
		}
	}
}
