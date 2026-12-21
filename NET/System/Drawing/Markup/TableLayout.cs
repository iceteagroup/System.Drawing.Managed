// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>A cell of a <see cref="TableGrid"/>.</summary>
/// <param name="Box">The box.</param>
/// <param name="Row">The first row.</param>
/// <param name="Column">The first column.</param>
/// <param name="RowSpan">The rows it takes, all in the table.</param>
/// <param name="ColumnSpan">The columns it takes.</param>
internal sealed record TableCell(Box Box, int Row, int Column, int RowSpan, int ColumnSpan);

/// <summary>A row of a <see cref="TableGrid"/>.</summary>
/// <param name="Box">The box.</param>
/// <param name="Group">The group it is in, or null.</param>
internal sealed record TableRow(Box Box, Box? Group);

/// <summary>The rows and columns of a table.</summary>
internal sealed class TableGrid
{
	/// <summary>
	/// Initializes a new instance of the <see cref="TableGrid"/> class.
	/// </summary>
	/// <param name="table">The box of the table.</param>
	public TableGrid(Box table)
	{
		foreach (Box child in table.Children)
		{
			switch (child.Style.Display)
			{
				case BoxDisplay.TableRow when child.Paragraph is null:
					this.Rows.Add(new TableRow(child, null));
					break;
				case BoxDisplay.TableRowGroup when child.Paragraph is null:
					foreach (Box row in child.Children)
					{
						if (row.Style.Display == BoxDisplay.TableRow && row.Paragraph is null)
						{
							this.Rows.Add(new TableRow(row, child));
						}
					}

					break;
				default:
					this.Captions.Add(child);
					break;
			}
		}

		this.PlaceCells();
		this.ColumnLines = new float[this.ColumnCount + 1];
		this.RowLines = new float[this.Rows.Count + 1];
		if (table.Style.Collapse && this.ColumnCount > 0)
		{
			this.FindLines(table.Style);
		}
	}

	/// <summary>Gets what is not a row, shown above them.</summary>
	public List<Box> Captions { get; } = new();

	/// <summary>Gets the rows.</summary>
	public List<TableRow> Rows { get; } = new();

	/// <summary>Gets the cells.</summary>
	public List<TableCell> Cells { get; } = new();

	/// <summary>Gets the number of columns.</summary>
	public int ColumnCount { get; private set; }

	/// <summary>
	/// Gets the widths of the vertical lines before, between and after the columns: those of the borders the cells share
	/// when they collapse, else 0.
	/// </summary>
	public float[] ColumnLines { get; private set; } = [];

	/// <summary>Gets the heights of the horizontal lines above, between and below the rows.</summary>
	public float[] RowLines { get; private set; } = [];

	/// <summary>Gets or sets the height of the captions.</summary>
	public float CaptionHeight { get; set; }

	private void PlaceCells()
	{
		// For each column, the row after the last one a cell above takes.
		int[] taken = new int[MarkupLimits.MaxColumns];
		for (int row = 0; row < this.Rows.Count; row++)
		{
			int column = 0;
			foreach (Box box in this.Rows[row].Box.Children)
			{
				if (box.Style.Display != BoxDisplay.TableCell || box.Paragraph is not null)
				{
					continue;
				}

				while (column < taken.Length && taken[column] > row)
				{
					column++;
				}

				if (column >= taken.Length)
				{
					break;
				}

				int columnSpan = Math.Min(box.ColumnSpan, taken.Length - column);
				int rowSpan = Math.Min(box.RowSpan, this.Rows.Count - row);
				this.Cells.Add(new TableCell(box, row, column, rowSpan, columnSpan));
				for (int i = 0; i < columnSpan; i++)
				{
					taken[column + i] = Math.Max(taken[column + i], row + rowSpan);
				}

				column += columnSpan;
				this.ColumnCount = Math.Max(this.ColumnCount, column);
			}
		}
	}

	// The widest of the borders that meet in each line.
	private void FindLines(BoxStyle table)
	{
		int rows = this.Rows.Count;
		Widen(this.ColumnLines, 0, table.BorderWidth(BoxSide.Left));
		Widen(this.ColumnLines, this.ColumnCount, table.BorderWidth(BoxSide.Right));
		Widen(this.RowLines, 0, table.BorderWidth(BoxSide.Top));
		Widen(this.RowLines, rows, table.BorderWidth(BoxSide.Bottom));
		for (int i = 0; i < rows; i++)
		{
			Widen(this.RowLines, i, this.Rows[i].Box.Style.BorderWidth(BoxSide.Top));
			Widen(this.RowLines, i + 1, this.Rows[i].Box.Style.BorderWidth(BoxSide.Bottom));
		}

		foreach (TableCell cell in this.Cells)
		{
			BoxStyle style = cell.Box.Style;
			(int left, int right) = this.GetLines(cell, table.RightToLeft);
			Widen(this.ColumnLines, left, style.BorderWidth(BoxSide.Left));
			Widen(this.ColumnLines, right, style.BorderWidth(BoxSide.Right));
			Widen(this.RowLines, cell.Row, style.BorderWidth(BoxSide.Top));
			Widen(this.RowLines, cell.Row + cell.RowSpan, style.BorderWidth(BoxSide.Bottom));
		}

		foreach (TableCell cell in this.Cells)
		{
			(int left, int right) = this.GetLines(cell, table.RightToLeft);
			cell.Box.SharedBorders = new BoxSides<float>
			{
				Top = this.RowLines[cell.Row],
				Right = this.ColumnLines[right],
				Bottom = this.RowLines[cell.Row + cell.RowSpan],
				Left = this.ColumnLines[left],
			};
		}

		static void Widen(float[] lines, int index, float width) => lines[index] = Math.Max(lines[index], width);
	}

	// The lines at the left and right of a cell: columns go from right to left in some tables.
	private (int Left, int Right) GetLines(TableCell cell, bool rightToLeft)
		=> rightToLeft ? (cell.Column + cell.ColumnSpan, cell.Column) : (cell.Column, cell.Column + cell.ColumnSpan);
}

/// <summary>
/// Lays out tables: the widths of the columns come from the narrowest and widest content of their cells, as in the
/// automatic table layout of browsers (CSS 2.1, 17.5.2.2).
/// </summary>
internal static class TableLayout
{
	/// <summary>Returns the width of a table in a space.</summary>
	/// <param name="table">The box.</param>
	/// <param name="available">The space.</param>
	/// <param name="containing">The width of the box around.</param>
	/// <returns>The width, with the borders.</returns>
	public static float GetWidth(Box table, float available, float containing)
	{
		BoxStyle style = table.Style;
		(float min, float max) = BlockLayout.GetContentWidths(table);
		float width = style.Width.IsAuto ? Math.Min(max, Math.Max(0F, available)) : BlockLayout.AddEdges(table, style.Width.Resolve(containing), containing);
		if (!style.MaxWidth.IsAuto)
		{
			width = Math.Min(width, style.MaxWidth.Resolve(containing));
		}

		if (!style.MinWidth.IsAuto)
		{
			width = Math.Max(width, style.MinWidth.Resolve(containing));
		}

		// Where words can be broken, a table is not wider than the space: its cells break theirs.
		return Math.Max(width, style.BreakWords ? Math.Min(min, available) : min);
	}

	/// <summary>Returns the narrowest and widest widths of a table, with the borders.</summary>
	/// <param name="table">The box.</param>
	/// <returns>The widths.</returns>
	public static (float Min, float Max) GetContentWidths(Box table)
	{
		TableGrid grid = GetGrid(table);
		Columns columns = MeasureColumns(table, grid, 0F);
		float outer = GetOuterWidth(table, grid);
		float min = Sum(columns.Min) + outer, max = Sum(columns.Max) + outer;
		foreach (Box caption in grid.Captions)
		{
			min = Math.Max(min, BlockLayout.GetContentWidths(caption).Min);
		}

		if (table.Style.Width.Unit == BoxLengthUnit.Pixel)
		{
			min = Math.Max(min, table.Style.Width.Value);
			max = min;
		}

		return (min, Math.Max(min, max));
	}

	/// <summary>Lays a table out: sets its height and the places of its rows and cells.</summary>
	/// <param name="table">The box.</param>
	/// <param name="width">Its width.</param>
	/// <param name="containing">The width of the box around.</param>
	public static void Layout(Box table, float width, float containing)
	{
		BoxStyle style = table.Style;
		TableGrid grid = GetGrid(table);
		float y = 0F;
		foreach (Box caption in grid.Captions)
		{
			BlockLayout.Layout(caption, width, width);
			caption.X = 0F;
			caption.Y = y + caption.MarginTop;
			y = caption.Y + caption.Height + caption.MarginBottom;
		}

		grid.CaptionHeight = y;
		if (grid.ColumnCount == 0)
		{
			table.Height = y;
			return;
		}

		// The columns and rows are without the lines and gaps between them.
		float inner = width - GetOuterWidth(table, grid);
		float[] widths = GetColumnWidths(MeasureColumns(table, grid, width), inner, grid.ColumnLines);
		float gapX = style.Collapse ? 0F : style.SpacingX, gapY = style.Collapse ? 0F : style.SpacingY;
		float[] lefts = Accumulate(widths, grid.ColumnLines, gapX, style.Collapse ? 0F : table.Edge(BoxSide.Left, containing));
		float[] heights = GetRowHeights(grid, lefts, gapX, gapY);
		float[] tops = Accumulate(heights, grid.RowLines, gapY, y + (style.Collapse ? 0F : table.Edge(BoxSide.Top, containing)));
		float left = lefts[0], right = GetEnd(lefts, grid.ColumnLines, gapX, widths.Length - 1);
		PlaceRows(grid, left, right - left, tops, gapY);
		foreach (TableCell cell in grid.Cells)
		{
			Box box = cell.Box;
			float cellLeft = lefts[cell.Column] - left;
			box.X = style.RightToLeft ? right - left - cellLeft - box.Width : cellLeft;
			box.Y = 0F;
			box.Height = GetEnd(tops, grid.RowLines, gapY, cell.Row + cell.RowSpan - 1) - tops[cell.Row];
			box.ContentOffset = box.Style.VerticalAlign switch
			{
				BoxVerticalAlign.Middle => (box.Height - box.NaturalHeight) / 2F,
				BoxVerticalAlign.Bottom => box.Height - box.NaturalHeight,
				_ => 0F,
			};
		}

		table.Height = GetEnd(tops, grid.RowLines, gapY, heights.Length - 1) + (style.Collapse ? 0F : gapY + table.Edge(BoxSide.Bottom, containing));
	}

	// Where each column or row starts, with the line before it, and where one after the last would.
	private static float[] Accumulate(float[] sizes, float[] lines, float gap, float start)
	{
		float[] result = new float[sizes.Length + 1];
		result[0] = start + gap;
		for (int i = 0; i < sizes.Length; i++)
		{
			result[i + 1] = result[i] + lines[i] + sizes[i] + gap;
		}

		return result;
	}

	// Where a column or row ends, with the line after it.
	private static float GetEnd(float[] starts, float[] lines, float gap, int index) => starts[index + 1] - gap + lines[index + 1];

	private static TableGrid GetGrid(Box table) => table.Grid ??= new TableGrid(table);

	private static float Sum(float[] values)
	{
		float sum = 0F;
		foreach (float value in values)
		{
			sum += value;
		}

		return sum;
	}

	// What the table takes besides its columns.
	private static float GetOuterWidth(Box table, TableGrid grid) => table.Style.Collapse ? Sum(grid.ColumnLines)
		: table.Edge(BoxSide.Left, 0F) + table.Edge(BoxSide.Right, 0F) + (table.Style.SpacingX * (grid.ColumnCount + 1));

	private static void PlaceRows(TableGrid grid, float left, float width, float[] tops, float gap)
	{
		Box? group = null;
		for (int i = 0; i < grid.Rows.Count; i++)
		{
			TableRow row = grid.Rows[i];
			if (row.Group is not null && row.Group != group)
			{
				row.Group.X = left;
				row.Group.Y = tops[i];
				row.Group.Width = width;
			}

			group = row.Group;
			row.Box.X = group is null ? left : 0F;
			row.Box.Y = tops[i] - (group?.Y ?? 0F);
			row.Box.Width = width;
			row.Box.Height = GetEnd(tops, grid.RowLines, gap, i) - tops[i];
			if (group is not null)
			{
				group.Height = row.Box.Y + row.Box.Height;
			}
		}
	}

	private static float[] GetRowHeights(TableGrid grid, float[] lefts, float gapX, float gapY)
	{
		float[] heights = new float[grid.Rows.Count];
		for (int i = 0; i < heights.Length; i++)
		{
			BoxStyle style = grid.Rows[i].Box.Style;
			heights[i] = Math.Max(style.Height.Unit == BoxLengthUnit.Pixel ? style.Height.Value : 0F, style.MinHeight.Unit == BoxLengthUnit.Pixel ? style.MinHeight.Value : 0F);
		}

		// The cells of one row first: what the others need more goes to their last row.
		var spanning = new List<TableCell>();
		foreach (TableCell cell in grid.Cells)
		{
			float width = GetEnd(lefts, grid.ColumnLines, gapX, cell.Column + cell.ColumnSpan - 1) - lefts[cell.Column];
			BlockLayout.Layout(cell.Box, width, width);
			if (cell.RowSpan == 1)
			{
				heights[cell.Row] = Math.Max(heights[cell.Row], cell.Box.NaturalHeight - grid.RowLines[cell.Row] - grid.RowLines[cell.Row + 1]);
			}
			else
			{
				spanning.Add(cell);
			}
		}

		spanning.Sort(static (a, b) => a.RowSpan != b.RowSpan ? a.RowSpan.CompareTo(b.RowSpan) : a.Row.CompareTo(b.Row));
		foreach (TableCell cell in spanning)
		{
			int last = cell.Row + cell.RowSpan - 1;
			float have = (gapY * (cell.RowSpan - 1)) + grid.RowLines[cell.Row];
			for (int i = cell.Row; i <= last; i++)
			{
				have += heights[i] + grid.RowLines[i + 1];
			}

			heights[last] += Math.Max(0F, cell.Box.NaturalHeight - have);
		}

		return heights;
	}

	private static Columns MeasureColumns(Box table, TableGrid grid, float tableWidth)
	{
		var columns = new Columns(grid.ColumnCount);
		var spanning = new List<TableCell>();
		foreach (TableCell cell in grid.Cells)
		{
			if (cell.ColumnSpan > 1)
			{
				spanning.Add(cell);
				continue;
			}

			(float min, float max) = GetCellWidths(cell, grid);
			int column = cell.Column;
			columns.Min[column] = Math.Max(columns.Min[column], min);
			columns.Max[column] = Math.Max(columns.Max[column], max);
			BoxStyle style = cell.Box.Style;
			float width = style.Width.Unit switch
			{
				BoxLengthUnit.Pixel => BlockLayout.AddEdges(cell.Box, style.Width.Value, 0F) - grid.ColumnLines[column] - grid.ColumnLines[column + 1],
				BoxLengthUnit.Percent => (style.Width.Value * tableWidth / 100F) - ((grid.ColumnLines[column] + grid.ColumnLines[column + 1]) / 2F),
				_ => 0F,
			};
			columns.Set[column] = Math.Max(columns.Set[column], width);
		}

		spanning.Sort(static (a, b) => a.ColumnSpan != b.ColumnSpan ? a.ColumnSpan.CompareTo(b.ColumnSpan) : a.Column.CompareTo(b.Column));
		float gap = table.Style.Collapse ? 0F : table.Style.SpacingX;
		foreach (TableCell cell in spanning)
		{
			(float min, float max) = GetCellWidths(cell, grid);
			float gaps = gap * (cell.ColumnSpan - 1);
			Spread(columns.Min, cell, min - gaps);
			Spread(columns.Max, cell, max - gaps);
		}

		for (int i = 0; i < columns.Set.Length; i++)
		{
			columns.Max[i] = Math.Max(columns.Min[i], columns.Max[i]);
			if (columns.Set[i] > 0F)
			{
				columns.Set[i] = Math.Max(columns.Set[i], columns.Min[i]);
				columns.Max[i] = columns.Set[i];
			}
		}

		return columns;
	}

	private static (float Min, float Max) GetCellWidths(TableCell cell, TableGrid grid)
	{
		(float min, float max) = BlockLayout.GetContentWidths(cell.Box);
		float lines = 0F;
		for (int i = 0; i <= cell.ColumnSpan; i++)
		{
			lines += grid.ColumnLines[cell.Column + i];
		}

		return (min - lines, max - lines);
	}

	// What a cell of several columns needs more than they have goes to them, in proportion to their widths.
	private static void Spread(float[] widths, TableCell cell, float needed)
	{
		float have = 0F;
		for (int i = 0; i < cell.ColumnSpan; i++)
		{
			have += widths[cell.Column + i];
		}

		float more = needed - have;
		if (more <= 0F)
		{
			return;
		}

		for (int i = 0; i < cell.ColumnSpan; i++)
		{
			widths[cell.Column + i] += have > 0F ? more * widths[cell.Column + i] / have : more / cell.ColumnSpan;
		}
	}

	private static float[] GetColumnWidths(Columns columns, float available, float[] lines)
	{
		// Browsers share the width out between columns with half of the lines around them.
		int count = columns.Min.Length;
		float[] halves = new float[count];
		for (int i = 0; i < count; i++)
		{
			halves[i] = (lines[i] + lines[i + 1]) / 2F;
			columns.Min[i] += halves[i];
			columns.Max[i] += halves[i];
			columns.Set[i] += columns.Set[i] > 0F ? halves[i] : 0F;
			available += halves[i];
		}

		float[] widths = new float[count];
		float min = Sum(columns.Min), max = Sum(columns.Max);

		// Columns with a width have it before the others get more than they need.
		float set = 0F;
		for (int i = 0; i < count; i++)
		{
			set += Math.Max(columns.Set[i], columns.Min[i]);
		}

		if (set <= available)
		{
			for (int i = 0; i < count; i++)
			{
				columns.Min[i] = Math.Max(columns.Set[i], columns.Min[i]);
			}

			min = set;
		}

		if (available >= max)
		{
			// The rest goes to the columns without a width of their own.
			float free = 0F;
			for (int i = 0; i < count; i++)
			{
				free += columns.Set[i] > 0F ? 0F : columns.Max[i];
			}

			for (int i = 0; i < count; i++)
			{
				float share = free > 0F ? (columns.Set[i] > 0F ? 0F : columns.Max[i] / free) : max > 0F ? columns.Max[i] / max : 1F / count;
				widths[i] = columns.Max[i] + ((available - max) * share);
			}
		}
		else if (available >= min)
		{
			for (int i = 0; i < count; i++)
			{
				widths[i] = columns.Min[i] + ((available - min) * (columns.Max[i] - columns.Min[i]) / (max - min));
			}
		}
		else
		{
			Shrink(columns.Min, widths, Math.Max(0F, available));
		}

		for (int i = 0; i < count; i++)
		{
			widths[i] = Math.Max(0F, widths[i] - halves[i]);
		}

		return widths;
	}

	// Columns narrower than their words: those that need less than an equal share keep their width.
	private static void Shrink(float[] min, float[] widths, float available)
	{
		bool[] kept = new bool[min.Length];
		int left = min.Length;
		bool changed = true;
		while (changed && left > 0)
		{
			changed = false;
			float share = available / left;
			for (int i = 0; i < min.Length; i++)
			{
				if (!kept[i] && min[i] <= share)
				{
					widths[i] = min[i];
					kept[i] = true;
					available -= min[i];
					left--;
					changed = true;
				}
			}
		}

		for (int i = 0; i < min.Length; i++)
		{
			widths[i] = kept[i] ? widths[i] : available / left;
		}
	}

	private sealed class Columns
	{
		public Columns(int count)
		{
			this.Min = new float[count];
			this.Max = new float[count];
			this.Set = new float[count];
		}

		public float[] Min { get; }

		public float[] Max { get; }

		public float[] Set { get; }
	}
}
