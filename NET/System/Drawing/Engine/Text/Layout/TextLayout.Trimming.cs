// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>Trimming of the last visible line (GDI+ <c>StringTrimming</c>).</summary>
internal sealed partial class TextLayout
{
	/// <summary>
	/// Called when the line limit is reached with text left at <paramref name="next"/>: trims the last line when it
	/// belongs to the same paragraph (the paragraph continues beyond it).
	/// </summary>
	/// <param name="next">The first code unit that was not laid out.</param>
	/// <param name="paragraphEnd">The end of the paragraph of <paramref name="next"/>.</param>
	private void TrimLastLine(int next, int paragraphEnd)
	{
		if (this.lineCount == 0 || this.format.Trimming == TextTrimming.None)
		{
			return;
		}

		ref Line last = ref this.lines[this.lineCount - 1];
		if (last.ParagraphEnd != paragraphEnd || next >= paragraphEnd)
		{
			// GDI+ parity: unverified (whether a line that ends at a hard break gets an ellipsis when more paragraphs
			// follow)
			return;
		}

		if (this.format.Trimming == TextTrimming.EllipsisPath && this.lineCount >= 2 && this.TrimPathOverLines(paragraphEnd))
		{
			return;
		}

		this.TrimLine(ref last, paragraphEnd);
	}

	/// <summary>
	/// EllipsisPath over several lines (as GDI+ draws it): the last line shows the last path segment, the line before
	/// it the start of the text up to an ellipsis. Returns false when the last segment does not fit in one line.
	/// </summary>
	private bool TrimPathOverLines(int paragraphEnd)
	{
		ref Line previous = ref this.lines[this.lineCount - 2];
		ref Line last = ref this.lines[this.lineCount - 1];
		if (previous.ParagraphEnd != paragraphEnd)
		{
			return false;
		}

		int separator = -1;
		for (int i = paragraphEnd - 1; i > previous.Start; i--)
		{
			if (this.chars[i] is '\\' or '/')
			{
				separator = i;
				break;
			}
		}

		if (separator < 0 || this.MeasureRun(separator, paragraphEnd).Width > this.avail + Epsilon)
		{
			return false;
		}

		this.trimmed = true;
		previous.End = this.FitEnd(previous.Start, separator, this.avail - this.EllipsisWidth(), words: false);
		previous.SuffixStart = previous.SuffixEnd = previous.End;
		previous.HasEllipsis = true;
		last.Start = separator;
		last.End = paragraphEnd;
		last.SuffixStart = last.SuffixEnd = paragraphEnd;
		last.SourceEnd = this.length;
		last.HasEllipsis = false;
		return true;
	}

	/// <summary>Trims a line that should show [line.Start, <paramref name="contentEnd"/>) but does not fit.</summary>
	private void TrimLine(ref Line line, int contentEnd)
	{
		TextTrimming trimming = this.format.Trimming;
		this.trimmed = true;
		float ellipsis = trimming is TextTrimming.EllipsisCharacter or TextTrimming.EllipsisWord or TextTrimming.EllipsisPath ? this.EllipsisWidth() : 0;
		switch (trimming)
		{
			case TextTrimming.Character:
			case TextTrimming.EllipsisCharacter:
				line.End = this.FitEnd(line.Start, contentEnd, this.avail - ellipsis, words: false);
				break;
			case TextTrimming.Word:
			case TextTrimming.EllipsisWord:
				line.End = this.FitEnd(line.Start, contentEnd, this.avail - ellipsis, words: true);
				break;
			case TextTrimming.EllipsisPath:
				this.TrimPath(ref line, contentEnd, ellipsis);
				return;
			default:
				return;
		}

		line.SourceEnd = line.End;
		line.SuffixStart = line.SuffixEnd = line.End;
		line.HasEllipsis = ellipsis > 0;
	}

	/// <summary>
	/// Returns the end of the longest prefix of [start, end) whose width (without trailing white space) fits in
	/// <paramref name="limit"/>: at a grapheme boundary, or at a line break opportunity when <paramref name="words"/>
	/// is set (falling back to graphemes when no word fits).
	/// </summary>
	private int FitEnd(int start, int end, float limit, bool words)
	{
		ReadOnlySpan<char> text = new(this.chars, 0, this.length);
		bool haveBreaks = words && !this.format.Has(TextLayoutFlags.NoWrap) && this.alongBounded;
		if (words && !haveBreaks)
		{
			LineBreaker.GetBreakOpportunities(text, this.breaks);
		}

		float pos = 0;
		int fit = start;
		int wordFit = -1;
		int i = start;
		while (i < end)
		{
			int next = TextSegmenter.NextGraphemeClusterBoundary(text, i);
			if (next > end)
			{
				next = end;
			}

			if (words && i > start && this.breaks[i] != LineBreakKind.None)
			{
				wordFit = i;
			}

			float after = pos;
			bool ink = false;
			for (int j = i; j < next; j++)
			{
				switch (this.kinds[j])
				{
					case CharKind.Tab:
						after = this.NextTabStop(after);
						ink = true;
						break;
					case CharKind.Glyph:
						after += this.advances[j];
						ink = true;
						break;
					default:
						after += this.advances[j];
						break;
				}
			}

			if (ink && after > limit + Epsilon)
			{
				break;
			}

			pos = after;
			i = next;
			fit = i;
		}

		if (i >= end)
		{
			return end;
		}

		if (words && wordFit > start)
		{
			return wordFit;
		}

		return fit;
	}

	/// <summary>
	/// EllipsisPath: keeps the start of the line and as much as possible of its last path segment (from the last
	/// backslash or slash), with an ellipsis in between.
	/// </summary>
	private void TrimPath(ref Line line, int contentEnd, float ellipsis)
	{
		int separator = -1;
		for (int i = contentEnd - 1; i > line.Start; i--)
		{
			if (this.chars[i] is '\\' or '/')
			{
				separator = i;
				break;
			}
		}

		int suffixStart = separator >= 0 ? separator : contentEnd;
		(float suffixWidth, _) = this.MeasureRun(suffixStart, contentEnd);

		// The last segment alone does not fit: drop characters from its start.
		while (suffixStart < contentEnd && suffixWidth + ellipsis > this.avail + Epsilon)
		{
			suffixStart++;
			while (suffixStart < contentEnd && this.kinds[suffixStart] == CharKind.Trail)
			{
				suffixStart++;
			}

			(suffixWidth, _) = this.MeasureRun(suffixStart, contentEnd);
		}

		line.End = this.FitEnd(line.Start, suffixStart, this.avail - ellipsis - suffixWidth, words: false);
		line.SuffixStart = suffixStart;
		line.SuffixEnd = contentEnd;
		line.SourceEnd = contentEnd;
		line.HasEllipsis = true;
	}
}
