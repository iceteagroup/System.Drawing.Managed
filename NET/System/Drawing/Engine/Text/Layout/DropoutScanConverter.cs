// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The TrueType scan converter for aliased hinted glyphs (Apple TrueType Reference Manual, "Scan Converting";
/// OpenType <c>SCANCTRL</c>/<c>SCANTYPE</c>): a pixel is on when its centre is inside the outline or on it (non-zero
/// winding); with dropout control, a horizontal or vertical scan line that crosses the outline between two pixel
/// centres, neither of them on, turns one of them on: the left (lower) one for simple dropout control, the one nearer
/// the middle of the crossing for smart dropout control. Stubs are not excluded (<c>SCANTYPE</c> 1 and 5 behave as
/// 0 and 4).
/// </summary>
internal sealed class DropoutScanConverter
{
	private readonly List<Crossing> crossings = new();
	private readonly List<Dropout> dropouts = new();
	private Edge[] edges = new Edge[64];
	private int edgeCount;

	/// <summary>Scan converts <paramref name="figures"/> (closed, mask coordinates, y down) into <paramref name="coverage"/>.</summary>
	/// <param name="figures">The figures.</param>
	/// <param name="coverage">The mask (<paramref name="width"/> × <paramref name="height"/>, cleared), set to 0 or 255.</param>
	/// <param name="width">The mask width.</param>
	/// <param name="height">The mask height.</param>
	/// <param name="dropout">0 no dropout control, 1 simple, 2 smart.</param>
	public void Convert(Polylines figures, byte[] coverage, int width, int height, byte dropout)
	{
		this.CollectEdges(figures);
		this.dropouts.Clear();

		// Rows: scan lines through the pixel centres y + 0.5, crossings in x.
		for (int y = 0; y < height; y++)
		{
			this.Cross(y + 0.5, horizontal: true);
			this.Fill(coverage, width, height, y, horizontal: true, dropout != 0);
		}

		if (dropout != 0)
		{
			// Columns: scan lines through x + 0.5, crossings in y.
			for (int x = 0; x < width; x++)
			{
				this.Cross(x + 0.5, horizontal: false);
				this.Fill(coverage, width, height, x, horizontal: false, record: true);
			}

			foreach (Dropout d in this.dropouts)
			{
				this.ApplyDropout(coverage, width, height, d, smart: dropout == 2);
			}
		}
	}

	private void CollectEdges(Polylines figures)
	{
		this.edgeCount = 0;
		for (int f = 0; f < figures.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = figures.GetFigure(f);
			for (int i = 0; i < pts.Length; i++)
			{
				PointF a = pts[i];
				PointF b = pts[i + 1 < pts.Length ? i + 1 : 0];
				if (a == b)
				{
					continue;
				}

				if (this.edgeCount == this.edges.Length)
				{
					Array.Resize(ref this.edges, this.edges.Length * 2);
				}

				this.edges[this.edgeCount++] = new Edge(a.X, a.Y, b.X, b.Y);
			}
		}
	}

	/// <summary>Collects the crossings of the scan line at <paramref name="at"/>, sorted.</summary>
	private void Cross(double at, bool horizontal)
	{
		this.crossings.Clear();
		for (int i = 0; i < this.edgeCount; i++)
		{
			Edge e = this.edges[i];
			double u0 = horizontal ? e.Y0 : e.X0;
			double u1 = horizontal ? e.Y1 : e.X1;
			double v0 = horizontal ? e.X0 : e.Y0;
			double v1 = horizontal ? e.X1 : e.Y1;
			int direction;
			if (u0 <= at && at < u1)
			{
				direction = 1;
			}
			else if (u1 <= at && at < u0)
			{
				direction = -1;
			}
			else
			{
				continue;
			}

			double t = (at - u0) / (u1 - u0);
			this.crossings.Add(new Crossing(v0 + (t * (v1 - v0)), direction));
		}

		this.crossings.Sort(static (a, b) => a.Position.CompareTo(b.Position));
	}

	/// <summary>
	/// Turns on the pixels whose centres lie in the inside spans of the current scan line (rows only) and records the
	/// spans that contain no pixel centre (dropouts).
	/// </summary>
	private void Fill(byte[] coverage, int width, int height, int line, bool horizontal, bool record)
	{
		int winding = 0;
		double start = 0;
		int limit = horizontal ? width : height;
		foreach (Crossing c in this.crossings)
		{
			int before = winding;
			winding += c.Direction;
			if (before == 0 && winding != 0)
			{
				start = c.Position;
			}
			else if (before != 0 && winding == 0)
			{
				double end = c.Position;

				// Pixel centres i + 0.5 inside [start, end].
				int first = (int)Math.Ceiling(start - 0.5);
				int last = (int)Math.Floor(end - 0.5);
				if (first > last)
				{
					if (record)
					{
						this.dropouts.Add(new Dropout(horizontal, line, start, end));
					}
				}
				else if (horizontal)
				{
					first = Math.Max(first, 0);
					last = Math.Min(last, limit - 1);
					if (first <= last)
					{
						coverage.AsSpan((line * width) + first, last - first + 1).Fill(255);
					}
				}
			}
		}
	}

	private void ApplyDropout(byte[] coverage, int width, int height, Dropout d, bool smart)
	{
		// The two pixel centres around the span: lower at floor(start - 0.5) + 0.5, upper one further.
		int lower = (int)Math.Floor(d.Start - 0.5);
		int upper = lower + 1;
		int Index(int along) => d.Horizontal ? (d.Line * width) + along : (along * width) + d.Line;
		bool Inside(int along) => along >= 0 && along < (d.Horizontal ? width : height);
		if ((Inside(lower) && coverage[Index(lower)] != 0) || (Inside(upper) && coverage[Index(upper)] != 0))
		{
			return;
		}

		int pick;
		if (smart)
		{
			double middle = (d.Start + d.End) / 2;
			pick = middle - (lower + 0.5) <= (upper + 0.5) - middle ? lower : upper;
		}
		else
		{
			// Simple dropout control: the left pixel of a row, the lower pixel of a column (y down: the larger row).
			pick = d.Horizontal ? lower : upper;
		}

		if (!Inside(pick))
		{
			pick = pick == lower ? upper : lower;
		}

		if (Inside(pick))
		{
			coverage[Index(pick)] = 255;
		}
	}

	private readonly record struct Edge(float X0, float Y0, float X1, float Y1);

	private readonly record struct Crossing(double Position, int Direction);

	private readonly record struct Dropout(bool Horizontal, int Line, double Start, double End);
}
