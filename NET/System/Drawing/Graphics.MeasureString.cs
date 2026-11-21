// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" /> and formatted with the
	/// specified <see cref="StringFormat" />.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="width">Maximum width of the string.</param>
	/// <param name="format"><see cref="StringFormat" /> that represents formatting information, such as line spacing, for the string.</param>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by the
	/// <see cref="PageUnit" /> property, of the string specified in the <paramref name="text" /> parameter as
	/// drawn with the <paramref name="font" /> parameter and the <paramref name="format" /> parameter.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="font" /> is <see langword="null" />.</exception>
	public SizeF MeasureString(string? text, Font font, int width, StringFormat? format)
		=> this.MeasureString(text, font, new SizeF(width, 0), format);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" /> within the specified layout area.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> defines the text format of the string.</param>
	/// <param name="layoutArea"><see cref="SizeF" /> structure that specifies the maximum layout area for the text.</param>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by
	/// the <see cref="PageUnit" /> property, of the string specified by the <paramref name="text" />
	/// parameter as drawn with the <paramref name="font" /> parameter.
	/// </returns>
	public SizeF MeasureString(string? text, Font font, SizeF layoutArea)
		=> this.MeasureString(text, font, layoutArea, null);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" /> and formatted with the
	/// specified <see cref="StringFormat" />.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> defines the text format of the string.</param>
	/// <param name="layoutArea"><see cref="SizeF" /> structure that specifies the maximum layout area for the text.</param>
	/// <param name="stringFormat"><see cref="StringFormat" /> that represents formatting information, such as line spacing, for the string.</param>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by the
	/// <see cref="PageUnit" /> property, of the string specified in the <paramref name="text" /> parameter as
	/// drawn with the <paramref name="font" /> parameter and the <paramref name="stringFormat" /> parameter.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? stringFormat)
		=> this.MeasureString(text, font, layoutArea, stringFormat, out _, out _);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" /> and formatted with
	/// the specified <see cref="StringFormat" />.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> defines the text format of the string.</param>
	/// <param name="origin"><see cref="PointF" /> structure that represents the upper-left corner of the string.</param>
	/// <param name="stringFormat"><see cref="StringFormat" /> that represents formatting information, such as line spacing, for the string.</param>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by the
	/// <see cref="PageUnit" /> property, of the string specified in the <paramref name="text" /> parameter as
	/// drawn with the <paramref name="font" /> parameter and the <paramref name="stringFormat" /> parameter.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public SizeF MeasureString(string? text, Font font, PointF origin, StringFormat? stringFormat)
		=> this.MeasureString(text, font, SizeF.Empty, stringFormat, out _, out _);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" />.
	/// </summary>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by
	/// the <see cref="PageUnit" />
	/// property, of the string specified in the <paramref name="text" /> parameter as drawn with the
	/// <paramref name="font" /> parameter.
	/// </returns>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> that defines the format of the string.</param>
	/// <param name="width">Maximum width of the string in pixels.</param>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public SizeF MeasureString(string? text, Font font, int width)
		=> this.MeasureString(text, font, width, null);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font" />.
	/// </summary>
	/// <returns>
	/// This method returns a <see cref="SizeF" /> structure that represents the size, in the units specified by
	/// the <see cref="PageUnit" />
	/// property, of the string specified in the <paramref name="text" /> parameter as drawn with the
	/// <paramref name="font" /> parameter.
	/// </returns>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> that defines the format of the string.</param>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public SizeF MeasureString(string? text, Font font)
		=> this.MeasureString(text, font, 0, null);

	/// <summary>
	/// Measures the specified string when drawn with the specified <see cref="Font"/> and formatted with the
	/// specified <see cref="StringFormat"/>.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font" /> defines the text format of the string.</param>
	/// <param name="layoutArea"><see cref="SizeF" /> structure that specifies the maximum layout area for the text.</param>
	/// <param name="stringFormat"><see cref="StringFormat" /> that represents formatting information, such as line spacing, for the string.</param>
	/// <param name="charactersFitted">Number of characters in the string.</param>
	/// <param name="linesFilled">Number of text lines in the string.</param>
	/// <returns>
	/// This method returns a <see cref="SizeF"/> structure that represents the size of the string, in the units
	/// specified by the <see cref="PageUnit"/> property, of the <paramref name="text"/> parameter as drawn with
	/// the <paramref name="font"/> parameter and the <paramref name="stringFormat"/> parameter.
	/// </returns>
	public SizeF MeasureString(
		string? text,
		Font font,
		SizeF layoutArea,
		StringFormat? stringFormat,
		out int charactersFitted,
		out int linesFilled)
	{
		Arguments.ThrowIfNull(font);
		charactersFitted = 0;
		linesFilled = 0;
		if (text is null || text.Length == 0)
		{
			return SizeF.Empty;
		}

		TextLayout layout = TextLayout.Rent();
		try
		{
			float emSize = this.GetEmSize(font);
			layout.Run(
				text,
				TextLayoutBridge.CreateLayoutFont(font, emSize),
				new RectangleF(PointF.Empty, layoutArea),
				TextLayoutBridge.ToLayoutFormat(stringFormat, this.TextLayoutMode, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), this.cssTextOptions));
			charactersFitted = layout.CharactersFitted;
			linesFilled = layout.LinesFilled;
			return layout.Size;
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>
	/// Gets an array of <see cref="Region"/> objects, each of which bounds a range of character positions within the
	/// specified string.
	/// </summary>
	/// <param name="text">String to measure.</param>
	/// <param name="font"><see cref="Font"/> that defines the text format of the string.</param>
	/// <param name="layoutRect"><see cref="RectangleF"/> structure that specifies the layout rectangle for the string.</param>
	/// <param name="stringFormat">
	/// <see cref="StringFormat"/> that represents formatting information, such as line spacing, for the string; its
	/// measurable character ranges are measured.
	/// </param>
	/// <returns>One <see cref="Region"/> per character range of <paramref name="stringFormat"/>, in world units.</returns>
	public Region[] MeasureCharacterRanges(string? text, Font font, RectangleF layoutRect, StringFormat? stringFormat)
	{
		if (text is null || text.Length == 0)
		{
			return [];
		}

		Arguments.ThrowIfNull(font);
		CharacterRange[] ranges = stringFormat?.MeasurableCharacterRanges ?? [];
		if (ranges.Length == 0)
		{
			return [];
		}

		// Like GDI+, every range must lie in the text (a negative length counts backwards from First).
		(int First, int Length)[] spans = new (int, int)[ranges.Length];
		for (int i = 0; i < ranges.Length; i++)
		{
			int first = ranges[i].First;
			int length = ranges[i].Length;
			if (length < 0)
			{
				first += length;
				length = -length;
			}

			if (first < 0 || (long)first + length > text.Length)
			{
				throw new ArgumentException("Parameter is not valid.");
			}

			spans[i] = (first, length);
		}

		TextLayout layout = TextLayout.Rent();
		try
		{
			Matrix3x2 worldToDevice = this.GetWorldToDevice();
			float emSize = this.GetEmSize(font);
			TextLayoutMode mode = this.TextLayoutMode;
			TextLayoutFormat layoutFormat = TextLayoutBridge.ToLayoutFormat(stringFormat, mode, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), this.cssTextOptions);
			layout.GridFitScale = this.GetGridFitScale(worldToDevice);
			layout.GridFit = this.GetGridFitMode();

			// The CSS layout keeps fractional positions with every rendering hint (the browser does).
			layout.FractionalAdvances = layout.GridFitScale > 0 && (this.FractionalGridFitAdvances || mode == TextLayoutMode.Css);
			layout.Run(
				text,
				TextLayoutBridge.CreateLayoutFont(font, emSize),
				layoutRect,
				layoutFormat);
			Matrix3x2 deviceToWorld = Matrix3x2.Identity;

			// With FractionalGridFitAdvances the ranges keep the fractional positions the text is drawn at.
			bool snap = layout.GridFitScale > 0 && !layout.FractionalAdvances && Matrix3x2.Invert(worldToDevice, out deviceToWorld);
			bool clip = !layoutFormat.Has(TextLayoutFlags.NoClip);
			Region[] regions = new Region[spans.Length];
			List<RectangleF> rectangles = [];
			for (int i = 0; i < spans.Length; i++)
			{
				rectangles.Clear();
				layout.GetRangeBounds(spans[i].First, spans[i].Length, rectangles);
				Region region = new();
				region.MakeEmpty();
				foreach (RectangleF bounds in rectangles)
				{
					RectangleF r = bounds;
					if (clip)
					{
						r = ClipToLayout(r, layoutRect);
						if (r.Width <= 0 || r.Height <= 0)
						{
							continue;
						}
					}

					// GDI+ parity: a range that starts at the origin keeps its fractional size (Courier New 9 pt typographic,
					// first character 0, 0, 7.201 x 13.594; the next ones whole pixels; Windows Server 2025).
					if (snap && !(r.Left == 0 && r.Top == 0))
					{
						r = TextLayout.TransformRect(deviceToWorld, TextLayout.SnapRangeToPixels(TextLayout.TransformRect(worldToDevice, r)));
					}

					region.Union(r);
				}

				regions[i] = region;
			}

			return regions;
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>
	/// Clips a character range rectangle to the bounded axes of the layout rectangle (a width or height of 0 or less
	/// is unbounded).
	/// </summary>
	// GDI+ parity: the ranges are clipped to the layout rectangle unless NoClip is set: text/complex-arabic-character-ranges
	// returns a height of 42 (the layout height) for a 45.06 px line.
	private static RectangleF ClipToLayout(RectangleF r, RectangleF layout)
	{
		float left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
		if (layout.Width > 0 && MathCompat.IsFinite(layout.Width))
		{
			left = MathF.Max(left, layout.Left);
			right = MathF.Min(right, layout.Right);
		}

		if (layout.Height > 0 && MathCompat.IsFinite(layout.Height))
		{
			top = MathF.Max(top, layout.Top);
			bottom = MathF.Min(bottom, layout.Bottom);
		}

		return RectangleF.FromLTRB(left, top, right, bottom);
	}
}
