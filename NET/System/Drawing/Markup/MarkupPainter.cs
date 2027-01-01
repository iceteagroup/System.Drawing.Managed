// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing.Markup;

/// <summary>Draws the boxes of a document, in CSS pixels.</summary>
internal sealed class MarkupPainter : IDisposable
{
	private readonly Graphics graphics;
	private readonly RectangleF? clip;
	private readonly Matrix3x2 toDevice;
	private readonly bool snaps;
	private readonly StringFormat rightToLeft;
	private readonly SolidBrush brush = new(Color.Black);
	private MarkupFont? font;

	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupPainter"/> class. The caller restores the state of the graphics.
	/// </summary>
	/// <param name="graphics">The graphics, with a transformation from CSS pixels.</param>
	public MarkupPainter(Graphics graphics)
	{
		this.graphics = graphics;
		graphics.TextLayoutMode = TextLayoutMode.Css;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.PixelOffsetMode = PixelOffsetMode.Half;
		graphics.StrictPixelOffset = true;
		this.rightToLeft = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap | StringFormatFlags.NoClip);
		this.toDevice = graphics.GetWorldToDevice();
		if (graphics.Recorder is null)
		{
			this.clip = graphics.VisibleClipBounds;

			// Backgrounds and borders are on whole pixels, as in browsers. A page has none.
			this.snaps = this.toDevice.M12 == 0F && this.toDevice.M21 == 0F && this.toDevice.M11 > 0F && this.toDevice.M22 > 0F;
		}
	}

	/// <summary>Gets or sets the start of the selection, in the text of the document.</summary>
	public int SelectionStart { get; set; }

	/// <summary>Gets or sets the end of the selection.</summary>
	public int SelectionEnd { get; set; }

	/// <summary>Gets or sets the color of the selection.</summary>
	public Color SelectionColor { get; set; }

	/// <inheritdoc/>
	public void Dispose()
	{
		this.rightToLeft.Dispose();
		this.brush.Dispose();
	}

	/// <summary>Draws a box and those inside.</summary>
	/// <param name="box">The box.</param>
	/// <param name="x">The left edge of the box around it.</param>
	/// <param name="y">The top edge of the box around it.</param>
	public void Draw(Box box, float x, float y) => this.Draw(box, x, y, true);

	// The background and borders of a cell are drawn before, with those of the table.
	private void Draw(Box box, float x, float y, bool hasDecoration)
	{
		x += box.X;
		y += box.Y;
		if (box.Paragraph is { } paragraph)
		{
			foreach (Line line in paragraph.Lines)
			{
				if (this.IsVisible(y + line.Top - line.Height, line.Height * 3F))
				{
					this.DrawLine(paragraph, line, x, y);
				}
			}

			return;
		}

		BoxStyle style = box.Style;
		if (!box.IsReplaced && !style.Hidden)
		{
			float captions = box.Grid?.CaptionHeight ?? 0F;
			var bounds = new RectangleF(x, y + captions, box.Width, box.Height - captions);
			if (hasDecoration && this.IsVisible(bounds.Y, bounds.Height))
			{
				// The borders of a table that collapse are drawn with those of its cells.
				if (box.Grid is not null && style.Collapse)
				{
					this.DrawBackground(style, this.Snap(bounds));
				}
				else
				{
					this.DrawBox(style, bounds);
				}
			}

			if (box.Marker is { } marker)
			{
				this.DrawMarker(box, marker, bounds);
			}
		}

		// What goes past a box can only be cut where the box does not grow with its content.
		GraphicsState? state = null;
		if (style.ClipsOverflow && box.HasExactHeight)
		{
			state = this.graphics.Save();
			this.graphics.IntersectClip(this.Snap(RectangleF.FromLTRB(
				x + style.BorderWidth(BoxSide.Left),
				y + style.BorderWidth(BoxSide.Top),
				x + box.Width - style.BorderWidth(BoxSide.Right),
				y + box.Height - style.BorderWidth(BoxSide.Bottom))));
		}

		if (box.Grid is { } grid)
		{
			this.DrawTable(box, grid, x, y);
		}
		else
		{
			foreach (Box child in GetShown(box))
			{
				this.Draw(child, x, y + box.ContentOffset);
			}
		}

		if (state is not null)
		{
			this.graphics.Restore(state);

			// The state has the options of the text.
			this.font = null;
		}
	}

	/// <summary>Returns the boxes inside a box that have a place: a table only has rows, and a row cells.</summary>
	/// <param name="box">The box.</param>
	/// <returns>The boxes, in the order of the text.</returns>
	public static IEnumerable<Box> GetShown(Box box)
	{
		// The rows of a table and their groups are not laid out as boxes.
		BoxDisplay? only = box.LaidOut is not null ? null : box.Style.Display switch
		{
			BoxDisplay.TableRowGroup => BoxDisplay.TableRow,
			BoxDisplay.TableRow => BoxDisplay.TableCell,
			_ => null,
		};
		foreach (Box child in box.Children)
		{
			if (only is null || (child.Style.Display == only && child.Paragraph is null && (only == BoxDisplay.TableRow || child.LaidOut is not null)))
			{
				yield return child;
			}
		}
	}

	/// <summary>Returns the part of a fragment that shows a range of the text of its paragraph.</summary>
	/// <param name="paragraph">The paragraph.</param>
	/// <param name="fragment">The fragment.</param>
	/// <param name="start">The start of the range.</param>
	/// <param name="end">The end of the range.</param>
	/// <returns>The left edge, in the paragraph, and the width; null when the fragment shows none of it.</returns>
	public static (float X, float Width)? GetRange(Paragraph paragraph, Fragment fragment, int start, int end)
	{
		start = Math.Max(start, fragment.Start);
		end = Math.Min(end, fragment.End);
		if (start >= end || fragment.Item.Content is { HasText: true })
		{
			// The text of a box is shown by its own lines.
			return null;
		}

		if (fragment.Item.Kind != InlineKind.Text || (start == fragment.Start && end == fragment.End))
		{
			return (fragment.X, fragment.Width);
		}

		MarkupFont font = fragment.Item.Style.Font;
		float from = font.Measure(paragraph.Text.Substring(fragment.Start, start - fragment.Start));
		float to = font.Measure(paragraph.Text.Substring(fragment.Start, end - fragment.Start));
		return (fragment.RightToLeft ? fragment.X + fragment.Width - to : fragment.X + from, to - from);
	}

	private static GraphicsPath CreateRounded(RectangleF bounds, float radius)
	{
		float size = 2F * Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2F);
		var path = new GraphicsPath();
		if (size <= 0F)
		{
			path.AddRectangle(bounds);
			return path;
		}

		path.AddArc(bounds.X, bounds.Y, size, size, 180, 90);
		path.AddArc(bounds.Right - size, bounds.Y, size, size, 270, 90);
		path.AddArc(bounds.Right - size, bounds.Bottom - size, size, size, 0, 90);
		path.AddArc(bounds.X, bounds.Bottom - size, size, size, 90, 90);
		path.CloseFigure();
		return path;
	}

	private bool IsVisible(float top, float height) => this.clip is not { } bounds || (top <= bounds.Bottom && top + height >= bounds.Top);

	// Moves the edges to whole pixels of the device.
	private RectangleF Snap(RectangleF bounds)
	{
		if (!this.snaps)
		{
			return bounds;
		}

		float left = this.SnapX(bounds.Left), top = this.SnapY(bounds.Top);
		return new RectangleF(left, top, Math.Max(0F, this.SnapX(bounds.Right) - left), Math.Max(0F, this.SnapY(bounds.Bottom) - top));
	}

	private float SnapX(float x) => (MathF.Floor((x * this.toDevice.M11) + this.toDevice.M31 + 0.5F) - this.toDevice.M31) / this.toDevice.M11;

	private float SnapY(float y) => (MathF.Floor((y * this.toDevice.M22) + this.toDevice.M32 + 0.5F) - this.toDevice.M32) / this.toDevice.M22;

	// Borders are at least a pixel wide, and whole pixels.
	private float SnapWidth(float width) => !this.snaps || width <= 0F ? width : Math.Max(1F, MathF.Floor((width * this.toDevice.M11) + 0.001F)) / this.toDevice.M11;

	private SolidBrush GetBrush(Color color)
	{
		this.brush.Color = color;
		return this.brush;
	}

	private void Fill(Color color, RectangleF bounds)
	{
		if (color.A != 0 && bounds.Width > 0F && bounds.Height > 0F)
		{
			this.graphics.SmoothingMode = this.snaps ? SmoothingMode.None : SmoothingMode.AntiAlias;
			this.graphics.FillRectangle(this.GetBrush(color), bounds);
			this.graphics.SmoothingMode = SmoothingMode.AntiAlias;
		}
	}

	private void DrawBox(BoxStyle style, RectangleF bounds, bool hasLeft = true, bool hasRight = true)
	{
		if (!style.HasDecoration)
		{
			return;
		}

		bounds = this.Snap(bounds);
		this.DrawBackground(style, bounds);
		this.DrawBorders(style, bounds, hasLeft, hasRight);
	}

	private void DrawBackground(BoxStyle style, RectangleF bounds)
	{
		if (style.BackColor.A == 0 || bounds.Width <= 0F || bounds.Height <= 0F)
		{
			return;
		}

		if (style.Radius > 0F)
		{
			using GraphicsPath path = CreateRounded(bounds, style.Radius);
			this.graphics.FillPath(this.GetBrush(style.BackColor), path);
		}
		else
		{
			this.Fill(style.BackColor, bounds);
		}
	}

	private void DrawBorders(BoxStyle style, RectangleF bounds, bool hasLeft = true, bool hasRight = true)
	{
		float top = this.SnapWidth(style.BorderWidth(BoxSide.Top)), bottom = this.SnapWidth(style.BorderWidth(BoxSide.Bottom));
		float left = hasLeft ? this.SnapWidth(style.BorderWidth(BoxSide.Left)) : 0F, right = hasRight ? this.SnapWidth(style.BorderWidth(BoxSide.Right)) : 0F;
		Color color = style.BorderColors.Top ?? style.Color;
		if (style.Radius > 0F && top > 0F && top == bottom && top == left && top == right && style.BorderColors.Left == style.BorderColors.Top)
		{
			if (style.BorderStyles.Top is not (BoxBorderStyle.Dashed or BoxBorderStyle.Dotted))
			{
				// The ring between two outlines: a line of a pen is half a pixel off where the page has no StrictPixelOffset.
				using GraphicsPath ring = CreateRounded(bounds, style.Radius);
				var inner = RectangleF.Inflate(bounds, -top, -top);
				if (inner.Width > 0F && inner.Height > 0F)
				{
					using GraphicsPath hole = CreateRounded(inner, style.Radius - top);
					ring.AddPath(hole, false);
				}

				ring.FillMode = FillMode.Alternate;
				this.graphics.FillPath(this.GetBrush(color), ring);
				return;
			}

			using GraphicsPath path = CreateRounded(new RectangleF(bounds.X + (top / 2F), bounds.Y + (top / 2F), Math.Max(0F, bounds.Width - top), Math.Max(0F, bounds.Height - top)), style.Radius - (top / 2F));
			using Pen pen = CreatePen(color, top, style.BorderStyles.Top);
			this.graphics.DrawPath(pen, path);
			return;
		}

		this.DrawBorder(color, style.BorderStyles.Top, new RectangleF(bounds.X, bounds.Y, bounds.Width, top), true);
		this.DrawBorder(style.BorderColors.Bottom ?? style.Color, style.BorderStyles.Bottom, new RectangleF(bounds.X, bounds.Bottom - bottom, bounds.Width, bottom), true);

		// The corners belong to the lines above and below.
		float between = Math.Max(0F, bounds.Height - top - bottom);
		this.DrawBorder(style.BorderColors.Left ?? style.Color, style.BorderStyles.Left, new RectangleF(bounds.X, bounds.Y + top, left, between), false);
		this.DrawBorder(style.BorderColors.Right ?? style.Color, style.BorderStyles.Right, new RectangleF(bounds.Right - right, bounds.Y + top, right, between), false);
	}

	// A table in the layers of CSS 2.1, 17.5.1: a cell of several rows is above the backgrounds of all of them.
	private void DrawTable(Box table, TableGrid grid, float x, float y)
	{
		foreach (Box caption in grid.Captions)
		{
			this.Draw(caption, x, y);
		}

		bool collapse = table.Style.Collapse;
		if (!collapse)
		{
			Box? group = null;
			foreach (TableRow row in grid.Rows)
			{
				if (row.Group is not null && row.Group != group)
				{
					this.DrawRowBorders(row.Group, x, y);
				}

				group = row.Group;
				this.DrawRowBorders(row.Box, x + (group?.X ?? 0F), y + (group?.Y ?? 0F));
			}
		}

		foreach (TableCell cell in grid.Cells)
		{
			// The background of a row is that of the cells that start in it.
			TableRow row = grid.Rows[cell.Row];
			PointF origin = GetOrigin(row);
			var bounds = new RectangleF(x + origin.X + cell.Box.X, y + origin.Y + cell.Box.Y, cell.Box.Width, cell.Box.Height);
			if (!this.IsVisible(bounds.Y, bounds.Height))
			{
				continue;
			}

			RectangleF snapped = this.Snap(bounds);
			if (row.Group is { Style.Hidden: false })
			{
				this.DrawBackground(row.Group.Style, snapped);
			}

			if (!row.Box.Style.Hidden)
			{
				this.DrawBackground(row.Box.Style, snapped);
			}

			if (!cell.Box.Style.Hidden)
			{
				this.DrawBackground(cell.Box.Style, snapped);
				if (!collapse)
				{
					this.DrawBorders(cell.Box.Style, snapped);
				}
			}
		}

		if (collapse)
		{
			foreach (TableBorder border in grid.GetBorders(table))
			{
				RectangleF line = border.Line;
				line.Offset(x, y);
				if (this.IsVisible(line.Y, line.Height))
				{
					this.DrawCollapsedBorder(border, line);
				}
			}
		}

		foreach (TableCell cell in grid.Cells)
		{
			PointF origin = GetOrigin(grid.Rows[cell.Row]);
			this.Draw(cell.Box, x + origin.X, y + origin.Y, false);
		}

		static PointF GetOrigin(TableRow row) => new(row.Box.X + (row.Group?.X ?? 0F), row.Box.Y + (row.Group?.Y ?? 0F));
	}

	private void DrawRowBorders(Box box, float x, float y)
	{
		if (!box.Style.Hidden && box.Style.HasDecoration)
		{
			this.DrawBorders(box.Style, this.Snap(new RectangleF(x + box.X, y + box.Y, box.Width, box.Height)));
		}
	}

	// A border is in the middle of a line made for the widest one.
	private void DrawCollapsedBorder(TableBorder border, RectangleF line)
	{
		line = this.Snap(line);
		float width = this.SnapWidth(border.Width);
		if (border.IsHorizontal)
		{
			float top = line.Y + ((line.Height - width) / 2F);
			line = new RectangleF(line.X, this.snaps ? this.SnapY(top) : top, line.Width, width);
		}
		else
		{
			float left = line.X + ((line.Width - width) / 2F);
			line = new RectangleF(this.snaps ? this.SnapX(left) : left, line.Y, width, line.Height);
		}

		this.DrawBorder(border.Color, border.Style, line, border.IsHorizontal);
	}

	private static Pen CreatePen(Color color, float width, BoxBorderStyle style) => new(color, width)
	{
		DashStyle = style switch
		{
			BoxBorderStyle.Dashed => DashStyle.Dash,
			BoxBorderStyle.Dotted => DashStyle.Dot,
			_ => DashStyle.Solid,
		},
	};

	private void DrawBorder(Color color, BoxBorderStyle style, RectangleF bounds, bool isHorizontal)
	{
		if (bounds.Width <= 0F || bounds.Height <= 0F || color.A == 0)
		{
			return;
		}

		if (style is not (BoxBorderStyle.Dashed or BoxBorderStyle.Dotted))
		{
			this.Fill(color, bounds);
			return;
		}

		using Pen pen = CreatePen(color, isHorizontal ? bounds.Height : bounds.Width, style);
		if (isHorizontal)
		{
			float middle = bounds.Y + (bounds.Height / 2F);
			this.graphics.DrawLine(pen, bounds.X, middle, bounds.Right, middle);
		}
		else
		{
			float middle = bounds.X + (bounds.Width / 2F);
			this.graphics.DrawLine(pen, middle, bounds.Y, middle, bounds.Bottom);
		}
	}

	private void DrawLine(Paragraph paragraph, Line line, float x, float y)
	{
		this.DrawDecorations(line, x, y);
		if (this.SelectionEnd > this.SelectionStart)
		{
			int start = this.SelectionStart - paragraph.Start, end = this.SelectionEnd - paragraph.Start;
			foreach (Fragment fragment in line.Fragments)
			{
				if (GetRange(paragraph, fragment, start, end) is { } range)
				{
					this.Fill(this.SelectionColor, this.Snap(new RectangleF(x + range.X, y + line.Top, range.Width, line.Height)));
				}
			}
		}

		foreach (Fragment fragment in line.Fragments)
		{
			BoxStyle style = fragment.Item.Style;
			if ((style.Hidden && fragment.Item.Content?.Box is null) || fragment.Length == 0)
			{
				continue;
			}

			if (fragment.Item.Kind == InlineKind.Text)
			{
				this.DrawText(fragment.GetText(paragraph), style, x + fragment.X, y + line.Baseline + style.BaselineShift, fragment.Width, fragment.RightToLeft);
			}
			else if (fragment.Item.Content?.Box is { } box)
			{
				this.Draw(box, x, y);
			}
			else if (fragment.Item.Content is { Object: null } image)
			{
				this.DrawImage(image, style, new RectangleF(x + fragment.X, y + fragment.Top, fragment.Width, fragment.Height), paragraph);
			}
		}
	}

	private void DrawText(string text, BoxStyle style, float x, float baseline, float width, bool isRightToLeft)
	{
		if (style.Color.A == 0)
		{
			return;
		}

		this.SetFont(style.Font);
		float top = (this.snaps ? this.SnapY(baseline) : baseline) - style.Font.Baseline;
		if (isRightToLeft)
		{
			this.graphics.DrawString(text, style.Font.Font, this.GetBrush(style.Color), new RectangleF(x, top, width, style.Font.Height * 2F), this.rightToLeft);
		}
		else
		{
			this.graphics.DrawString(text, style.Font.Font, this.GetBrush(style.Color), x, top);
		}
	}

	private void SetFont(MarkupFont value)
	{
		if (this.font != value)
		{
			this.font = value;
			this.graphics.CssTextOptions = value.Options;
		}
	}

	private void DrawImage(InlineContent content, BoxStyle style, RectangleF bounds, Paragraph paragraph)
	{
		if (style.IsInline)
		{
			bounds.X += style.Margin.Left.Resolve(0F);
			bounds.Width -= style.Margin.Left.Resolve(0F) + style.Margin.Right.Resolve(0F);
		}

		this.DrawBox(style, bounds);
		float left = style.Edge(BoxSide.Left, 0F), top = style.Edge(BoxSide.Top, 0F);
		var inner = new RectangleF(bounds.X + left, bounds.Y + top, bounds.Width - left - style.Edge(BoxSide.Right, 0F), bounds.Height - top - style.Edge(BoxSide.Bottom, 0F));
		if (inner.Width <= 0F || inner.Height <= 0F)
		{
			return;
		}

		if (content.Image is { } image)
		{
			RectangleF place = this.Snap(inner);
			if (this.graphics.Recorder is not null)
			{
				this.graphics.DrawImage(image, place);
				return;
			}

			// The edges of a scaled picture are not mixed with what is behind it.
			using var attributes = new ImageAttributes();
			attributes.SetWrapMode(WrapMode.TileFlipXY);
			GraphicsUnit unit = GraphicsUnit.Pixel;
			PointF[] corners = [place.Location, new PointF(place.Right, place.Top), new PointF(place.Left, place.Bottom)];
			this.graphics.DrawImage(image, corners, image.GetBounds(ref unit), unit, attributes);
		}
		else if (content.AlternativeText.Length > 0)
		{
			this.SetFont(style.Font);
			using var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
			if (paragraph.RightToLeft)
			{
				format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
			}

			// A little wider, so that a text that fits is not cut by the rounding of its width.
			this.graphics.DrawString(content.AlternativeText, style.Font.Font, this.GetBrush(style.Color), new RectangleF(inner.X, inner.Y, inner.Width + 0.05F, inner.Height), format);
		}
	}

	// The backgrounds and borders of the inline elements, the outer ones first.
	private void DrawDecorations(Line line, float x, float y)
	{
		List<InlineDecoration>? decorations = null;
		foreach (Fragment fragment in line.Fragments)
		{
			int at = decorations?.Count ?? 0;
			for (InlineDecoration? decoration = fragment.Item.Decoration; decoration is not null; decoration = decoration.Parent)
			{
				if (decorations is not null && decorations.Contains(decoration, ReferenceEqualityComparer.Instance))
				{
					break;
				}

				(decorations ??= new()).Insert(at, decoration);
			}
		}

		if (decorations is null)
		{
			return;
		}

		foreach (InlineDecoration decoration in decorations)
		{
			for (int i = 0; i < line.Fragments.Count; i++)
			{
				if (!IsIn(line.Fragments[i], decoration))
				{
					continue;
				}

				int first = i;
				while (i + 1 < line.Fragments.Count && IsIn(line.Fragments[i + 1], decoration))
				{
					i++;
				}

				this.DrawDecoration(decoration.Style, line, line.Fragments[first], line.Fragments[i], decoration, x, y);
			}
		}
	}

	private static bool IsIn(Fragment fragment, InlineDecoration decoration)
	{
		for (InlineDecoration? around = fragment.Item.Decoration; around is not null; around = around.Parent)
		{
			if (ReferenceEquals(around, decoration))
			{
				return true;
			}
		}

		return false;
	}

	private void DrawDecoration(BoxStyle style, Line line, Fragment first, Fragment last, InlineDecoration decoration, float x, float y)
	{
		if (style.Hidden)
		{
			return;
		}

		// The sides where the element starts and ends in this line; its margins are outside.
		bool hasLeft = IsEdge(first), hasRight = IsEdge(last);
		float left = x + first.X + (hasLeft ? style.Margin.Left.Resolve(0F) : 0F);
		float right = x + last.X + last.Width - (hasRight ? style.Margin.Right.Resolve(0F) : 0F);
		float top = y + line.Baseline + style.BaselineShift - style.Font.Baseline - style.Edge(BoxSide.Top, 0F);
		float height = style.Font.Height + style.Edge(BoxSide.Top, 0F) + style.Edge(BoxSide.Bottom, 0F);
		if (right > left)
		{
			this.DrawBox(style, new RectangleF(left, top, right - left, height), hasLeft, hasRight);
		}

		bool IsEdge(Fragment fragment) => fragment.Item.Kind is InlineKind.Open or InlineKind.Close && ReferenceEquals(fragment.Item.Decoration, decoration);
	}

	private void DrawMarker(Box item, ListMarker marker, RectangleF bounds)
	{
		// The baseline of the first line, or of the empty item.
		BoxStyle style = item.Style;
		float baseline = bounds.Y + item.Edge(BoxSide.Top, 0F) + style.Font.GetBaseline(style.GetLineHeight());
		float y = bounds.Y;
		for (Box box = item; ;)
		{
			if (box.Paragraph is { } paragraph)
			{
				baseline = paragraph.Lines.Count > 0 ? y + paragraph.Lines[0].Baseline : baseline;
				break;
			}

			Box? next = null;
			foreach (Box child in GetShown(box))
			{
				if (!child.IsEmpty)
				{
					next = child;
					break;
				}
			}

			if (next is null)
			{
				break;
			}

			y += next.Y + box.ContentOffset;
			box = next;
		}

		if (!this.IsVisible(baseline - (style.FontSize * 2F), style.FontSize * 3F))
		{
			return;
		}

		bool rtl = style.RightToLeft;
		if (marker.Kind == ListMarkerKind.Text)
		{
			float width = style.Font.Measure(marker.Text);
			this.DrawText(marker.Text, style, rtl ? bounds.Right : bounds.X - width, baseline, width, false);
			return;
		}

		if (marker.Kind is ListMarkerKind.Checked or ListMarkerKind.Unchecked)
		{
			float size = MathF.Round(style.FontSize * 0.86F);
			float space = style.FontSize / 2F;
			this.DrawCheck(style, new RectangleF(rtl ? bounds.Right + space : bounds.X - space - size, baseline - size + (style.FontSize * 0.08F), size, size), marker.Kind == ListMarkerKind.Checked);
			return;
		}

		// The size and place of the marks of Chromium, in whole CSS pixels.
		int ascent = (int)MathF.Round(style.Font.Baseline), step = ascent * 2 / 3;
		float mark = (step + 1) / 2, gap = step + 8F;
		var place = new RectangleF(rtl ? bounds.Right + gap - mark : bounds.X - gap, baseline - ascent + (3 * (ascent - step) / 2), mark, mark);
		if (this.snaps)
		{
			place = new RectangleF(this.SnapX(place.X), this.SnapY(place.Y), mark, mark);
		}

		switch (marker.Kind)
		{
			case ListMarkerKind.Disc:
				this.graphics.FillEllipse(this.GetBrush(style.Color), place);
				break;
			case ListMarkerKind.Square:
				this.Fill(style.Color, place);
				break;
			default:
				using (var pen = new Pen(style.Color, 1F))
				{
					this.graphics.DrawEllipse(pen, place.X + 0.5F, place.Y + 0.5F, Math.Max(1F, mark - 1F), Math.Max(1F, mark - 1F));
				}

				break;
		}
	}

	private void DrawCheck(BoxStyle style, RectangleF bounds, bool isChecked)
	{
		bounds = this.Snap(bounds);
		float radius = bounds.Width / 6F;
		if (!isChecked)
		{
			using GraphicsPath outline = CreateRounded(new RectangleF(bounds.X + 0.5F, bounds.Y + 0.5F, bounds.Width - 1F, bounds.Height - 1F), radius);
			using var pen = new Pen(Color.FromArgb(style.Color.A * 5 / 10, style.Color), 1F);
			this.graphics.DrawPath(pen, outline);
			return;
		}

		using GraphicsPath path = CreateRounded(bounds, radius);
		this.graphics.FillPath(this.GetBrush(style.AccentColor), path);
		Color accent = style.AccentColor;
		bool isLight = (accent.R * 299) + (accent.G * 587) + (accent.B * 114) > 160_000;
		using var tick = new Pen(isLight ? Color.Black : Color.White, Math.Max(1F, bounds.Width / 7.5F));
		PointF[] points =
		[
			new PointF(bounds.X + (bounds.Width * 0.22F), bounds.Y + (bounds.Height * 0.52F)),
			new PointF(bounds.X + (bounds.Width * 0.42F), bounds.Y + (bounds.Height * 0.72F)),
			new PointF(bounds.X + (bounds.Width * 0.78F), bounds.Y + (bounds.Height * 0.3F)),
		];
		this.graphics.DrawLines(tick, points);
	}
}
