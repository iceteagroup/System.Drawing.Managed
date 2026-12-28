// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Raster;

/// <content>
/// Figures made of many contours that lie apart (the glyphs of a text drawn as a path): rasterized group by group, so
/// that each group crosses a sample row a few times instead of a whole line of text hundreds of times.
/// </content>
internal sealed partial class SupersampleRasterizer
{
	/// <summary>The fewest contours that are searched for groups.</summary>
	private const int MinGroupedContours = 16;

	private Rectangle[] contourBoxes = Array.Empty<Rectangle>();
	private int[] contourLefts = Array.Empty<int>();
	private int[] contourOrder = Array.Empty<int>();
	private int[] contourGroup = Array.Empty<int>();
	private int[] openContours = Array.Empty<int>();

	/// <summary>
	/// Rasterizes figures as <see cref="Rasterize{TSink}(Polylines, FillRule, Rectangle, float, ref TSink)"/> does, but
	/// not always row by row: contours whose pixels lie apart are rasterized one group after the other. Every pixel is
	/// still reported once, with the same coverage: a contour changes the winding only inside its box, so a pixel's
	/// coverage depends only on the contours whose boxes hold it, which are all in one group.
	/// </summary>
	/// <param name="figures">The figures in device coordinates.</param>
	/// <param name="fillRule">The fill rule.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="sink">Receives the coverage; it must accept rows in any order.</param>
	public void RasterizeApart<TSink>(Polylines figures, FillRule fillRule, Rectangle bounds, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		int n = figures.FigureCount;
		if (n < MinGroupedContours || this.EventSegments || !this.FindGroups(figures, pixelCenter))
		{
			this.Rasterize(figures, fillRule, bounds, pixelCenter, ref sink);
			return;
		}

		// The contours sorted by group (a group is named after its first contour, and keeps their order).
		int[] order = this.contourOrder, groups = this.contourLefts;
		for (int i = 0; i < n; i++)
		{
			order[i] = i;
			groups[i] = this.Group(i);
		}

		Array.Sort(groups, order, 0, n);
		for (int i = 0; i < n;)
		{
			this.edgeCount = 0;
			int group = groups[i];
			Rectangle box = Rectangle.Empty;
			for (; i < n && groups[i] == group; i++)
			{
				Rectangle contour = this.contourBoxes[order[i]];
				box = box.IsEmpty ? contour : Rectangle.Union(box, contour);
				this.AddContour(figures.GetFigure(order[i]));
			}

			this.Sweep(fillRule, Rectangle.Intersect(bounds, box), pixelCenter, ref sink);
		}
	}

	/// <summary>
	/// Joins the contours whose boxes share pixels into groups. Returns false when there is one group only, or when
	/// finding out takes too long (many contours over each other).
	/// </summary>
	private bool FindGroups(Polylines figures, float pixelCenter)
	{
		int n = figures.FigureCount;
		if (this.contourBoxes.Length < n)
		{
			int size = Math.Max(n, this.contourBoxes.Length * 2);
			this.contourBoxes = new Rectangle[size];
			this.contourLefts = new int[size];
			this.contourOrder = new int[size];
			this.contourGroup = new int[size];
			this.openContours = new int[size];
		}

		for (int i = 0; i < n; i++)
		{
			float left = float.PositiveInfinity, top = float.PositiveInfinity, right = float.NegativeInfinity, bottom = float.NegativeInfinity;
			foreach (PointF p in figures.GetFigure(i))
			{
				left = Math.Min(left, p.X);
				right = Math.Max(right, p.X);
				top = Math.Min(top, p.Y);
				bottom = Math.Max(bottom, p.Y);
			}

			// Coordinates beyond the exact range of a float (or not finite) are left to the sweep of all contours.
			const float Limit = 1 << 22;
			if (!(left >= -Limit && top >= -Limit && right <= Limit && bottom <= Limit))
			{
				return false;
			}

			// The pixels whose samples can be inside: pixel x holds the samples from x + c - 0.5 to x + c + 0.5.
			double shift = 0.5 - pixelCenter;
			int x0 = (int)Math.Floor(left + shift), y0 = (int)Math.Floor(top + shift);
			this.contourBoxes[i] = new Rectangle(x0, y0, (int)Math.Floor(right + shift) + 1 - x0, (int)Math.Floor(bottom + shift) + 1 - y0);
			this.contourLefts[i] = x0;
			this.contourOrder[i] = i;
			this.contourGroup[i] = i;
		}

		// From left to right: each contour against those that reach its left side.
		Array.Sort(this.contourLefts, this.contourOrder, 0, n);
		int[] open = this.openContours;
		int openCount = 0, groups = n;
		long budget = 256L * n;
		for (int i = 0; i < n; i++)
		{
			int contour = this.contourOrder[i];
			Rectangle box = this.contourBoxes[contour];
			budget -= openCount;
			if (budget < 0)
			{
				return false;
			}

			int kept = 0;
			for (int k = 0; k < openCount; k++)
			{
				int other = open[k];
				Rectangle o = this.contourBoxes[other];
				if (o.Right <= box.Left)
				{
					continue;
				}

				open[kept++] = other;
				if (o.Top < box.Bottom && box.Top < o.Bottom)
				{
					int a = this.Group(contour), b = this.Group(other);
					if (a != b)
					{
						this.contourGroup[Math.Max(a, b)] = Math.Min(a, b);
						groups--;
					}
				}
			}

			open[kept++] = contour;
			openCount = kept;
		}

		return groups > 1;
	}

	/// <summary>Returns the group of a contour: the first of the contours joined with it.</summary>
	private int Group(int contour)
	{
		int[] group = this.contourGroup;
		while (group[contour] != contour)
		{
			group[contour] = group[group[contour]];
			contour = group[contour];
		}

		return contour;
	}
}
