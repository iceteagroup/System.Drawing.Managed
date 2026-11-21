// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Globalization;
using System.Text;

namespace System.Drawing.Svg.Text;

/// <summary>
/// One <see cref="SvgTextLayout.Layout"/> call: collects the addressable characters, resolves the
/// positioning attributes, measures glyphs, positions them in text chunks, and emits the runs.
/// </summary>
/// <remarks>
/// <para><b>Pipeline.</b></para>
/// <list type="number">
/// <item>Walk the text subtree (tspan, a, altGlyph, tref, textPath) in document order and collect the
/// characters after white-space processing (SVG 1.1 §10.15). Characters are Unicode code points; each one
/// is an addressable character for x/y/dx/dy/rotate.</item>
/// <item>Apply x/y/dx/dy/rotate lists in pre-order, so values of descendants override the values of ancestors
/// for their own characters while ancestors keep counting them (SVG 1.1 §10.5). rotate repeats its last value.</item>
/// <item>Group characters into clusters (base + combining marks / ZWJ sequences) and clusters into layout
/// units. A unit is a single cluster, or — when nothing needs per-glyph control — a maximal run of clusters of
/// the same element without positioning values. Such runs are laid out by the font engine as a whole, which
/// keeps kerning, ligatures, shaping and bidi reordering inside the run.</item>
/// <item>Per-cluster units are measured one by one (outline via AddString, advance via MeasureString), with
/// pair kerning measured as advance("ab") − advance("a") − advance("b"). This loses ligatures and contextual
/// shaping (e.g. Arabic joining) where per-glyph positioning, letter-spacing, textLength or textPath is used;
/// it is the trade-off for exact per-glyph control with the public System.Drawing API.</item>
/// <item>textLength adjustments (innermost first), then pen positioning, text chunks (new chunk at each
/// absolute x/y and at textPath), text-anchor per chunk, then the final per-glyph transforms (rotate, baseline,
/// textPath placement at the glyph midpoint, vertical text).</item>
/// </list>
/// <para>
/// Not supported: SVG 2 textPath <c>path</c>, <c>side</c>, <c>method="stretch"</c>, <c>spacing="auto"</c>;
/// font-variant small-caps; glyph-orientation-horizontal; unicode-bidi embed (treated as normal); SVG fonts.
/// </para>
/// <para>
/// <b>Bidi.</b> A simplified Unicode bidirectional algorithm resolves a level per character
/// (<see cref="ResolveBidi"/>); units never cross a level change, and right-to-left units only hold strong
/// right-to-left text, which the font engine draws right to left. Each horizontal text chunk is then placed in
/// visual order (<see cref="ReorderChunk"/>).
/// </para>
/// </remarks>
internal sealed class SvgTextLayoutEngine : IDisposable
{
	private const float DegToRad = (float)(Math.PI / 180.0);

	private readonly SvgElement text;
	private readonly SvgTextLayoutContext context;
	private readonly SvgTextFonts fonts;
	private readonly int maxChars;
	private readonly bool vertical;
	private readonly bool rtl;

	private readonly StringBuilder buffer = new();
	private readonly List<int> charStart = new();
	private readonly List<Span> charSpan = new();
	private readonly List<Span> spans = new();
	private readonly List<Unit> units = new();
	private bool lastWasSpace = true;
	private bool lastCollapsible;
	private bool limitReached;

	private float[] x = Array.Empty<float>();
	private float[] y = Array.Empty<float>();
	private float[] dx = Array.Empty<float>();
	private float[] dy = Array.Empty<float>();
	private float[] rotate = Array.Empty<float>();
	private byte[] levels = Array.Empty<byte>();
	private bool[] neutral = Array.Empty<bool>();
	private bool reorder;

	public SvgTextLayoutEngine(SvgElement text, SvgTextLayoutContext context)
	{
		this.text = text;
		this.context = context;
		this.fonts = new SvgTextFonts(context.DefaultFontFamily);
		this.maxChars = text.Document?.Options?.Limits?.MaxTextLength ?? 100_000;
		this.vertical = text.Style.WritingMode != SvgWritingMode.HorizontalTb;
		this.rtl = !this.vertical && text.Style.Direction == SvgDirection.Rtl;
	}

	private int Count => this.charSpan.Count;

	/// <summary>Runs the layout.</summary>
	public IReadOnlyList<SvgTextRun> Run()
	{
		if (this.text.Style.Display == SvgDisplay.None)
		{
			return Array.Empty<SvgTextRun>();
		}

		this.Walk(this.text, null, null);
		this.TrimTrailingSpace();
		if (this.Count == 0)
		{
			return Array.Empty<SvgTextRun>();
		}

		this.ResolvePositions();
		this.ResolveBidi();
		this.BuildUnits();
		this.ApplyTextLength();
		this.Position();
		return this.Emit();
	}

	/// <inheritdoc/>
	public void Dispose() => this.fonts.Dispose();

	// ---- 1. Characters -----------------------------------------------------------------------

	private static bool IsCombining(string s, int index)
	{
		char c = s[index];
		if (c == '\u200D' || (c >= '\uFE00' && c <= '\uFE0F') || c == '\u20E3')
		{
			return true;
		}

		UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(s, index);
		return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
	}

	private static bool IsUpright(string s)
	{
		int cp = char.ConvertToUtf32(s, 0);
		return (cp >= 0x1100 && cp <= 0x11FF)
			|| (cp >= 0x2E80 && cp <= 0xA4CF)
			|| (cp >= 0xAC00 && cp <= 0xD7A3)
			|| (cp >= 0xF900 && cp <= 0xFAFF)
			|| (cp >= 0xFE30 && cp <= 0xFE4F)
			|| (cp >= 0xFF00 && cp <= 0xFF60)
			|| (cp >= 0xFFE0 && cp <= 0xFFE6)
			|| (cp >= 0x20000 && cp <= 0x3FFFF);
	}

	private void Walk(SvgElement element, Span? parent, PathInfo? path)
	{
		var span = new Span(element, parent, path);
		this.spans.Add(span);
		span.Start = this.Count;

		foreach (SvgNode node in element.Children)
		{
			if (this.limitReached)
			{
				break;
			}

			if (node is SvgTextNode textNode)
			{
				this.AddText(textNode.Text, span);
				continue;
			}

			if (node is not SvgElement child || !child.IsSvg || child.Style.Display == SvgDisplay.None)
			{
				continue;
			}

			switch (child.LocalName)
			{
				case "tspan":
				case "a":
				case "altGlyph":
					this.Walk(child, span, path);
					break;

				case "tref":
					this.WalkTref(child, span, path);
					break;

				case "textPath":
					if (path is null)
					{
						PathInfo? info = this.ResolveTextPath(child);
						if (info is not null)
						{
							this.Walk(child, span, info);
						}
					}

					break;
			}
		}

		span.End = this.Count;
	}

	private void WalkTref(SvgElement tref, Span parent, PathInfo? path)
	{
		var span = new Span(tref, parent, path);
		this.spans.Add(span);
		span.Start = this.Count;

		string? href = tref.Href?.Trim();
		SvgElement? target = null;
		if (href is not null && this.context.ResolveElement is { } resolve)
		{
			target = resolve(href);
		}
		else if (href is not null && href.StartsWith("#", StringComparison.Ordinal))
		{
			target = tref.Document?.GetElementById(href.Substring(1));
		}

		if (target is null)
		{
			this.context.Warn(SvgWarningKind.BrokenReference, "tref reference not found: " + (href ?? "(none)"), tref);
		}
		else
		{
			this.AddText(target.GetTextContent(), span);
		}

		span.End = this.Count;
	}

	private PathInfo? ResolveTextPath(SvgElement textPath)
	{
		if (textPath.HasAttribute("path"))
		{
			this.context.Warn(SvgWarningKind.Unsupported, "textPath 'path' attribute is not supported.", textPath);
		}

		if (textPath.GetAttribute("side") is "right")
		{
			this.context.Warn(SvgWarningKind.Unsupported, "textPath side=\"right\" is not supported.", textPath);
		}

		if (textPath.GetAttribute("method") is "stretch" || textPath.GetAttribute("spacing") is "auto")
		{
			this.context.Warn(SvgWarningKind.Unsupported, "textPath method=\"stretch\" / spacing=\"auto\" are not supported.", textPath);
		}

		string? href = textPath.Href?.Trim();
		SvgPath? path = string.IsNullOrEmpty(href) ? null : this.context.ResolvePath(href!);
		if (path is null || path.IsEmpty)
		{
			this.context.Warn(SvgWarningKind.BrokenReference, "textPath reference not found: " + (href ?? "(none)"), textPath);
			return null;
		}

		float length = path.GetLength();
		float startOffset = 0;
		string? offsetText = textPath.GetAttribute("startOffset");
		if (offsetText is not null)
		{
			if (SvgValueParser.TryParseLength(offsetText, out SvgLength offset))
			{
				if (offset.IsPercent)
				{
					startOffset = offset.Value / 100f * length;
				}
				else
				{
					// Lengths along the path are in the referenced element's pathLength units.
					startOffset = this.Resolve(offset, SvgLengthAxis.Horizontal, textPath.Style.FontSize);
					SvgElement? target = href!.StartsWith("#", StringComparison.Ordinal) ? textPath.Document?.GetElementById(href.Substring(1)) : null;
					float scale = target is null ? 1f : SvgShapeBuilder.GetPathLengthScale(target, path);
					if (startOffset != 0 && !float.IsNaN(scale) && !float.IsInfinity(scale))
					{
						startOffset *= scale;
					}
				}
			}
			else
			{
				this.context.Warn(SvgWarningKind.InvalidValue, "Invalid startOffset: " + offsetText, textPath);
			}
		}

		return new PathInfo(path, length, startOffset);
	}

	private void AddText(string s, Span span)
	{
		bool preserve = span.Element.Style.PreserveWhiteSpace;
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			int length = 1;
			if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
			{
				length = 2;
			}

			if (length == 1)
			{
				if (c is '\n' or '\r')
				{
					if (!preserve)
					{
						continue;
					}

					c = ' ';
				}
				else if (c == '\t')
				{
					c = ' ';
				}

				if (c == ' ' && !preserve && this.lastWasSpace)
				{
					continue;
				}
			}

			if (this.Count >= this.maxChars)
			{
				this.limitReached = true;
				this.context.Warn(SvgWarningKind.LimitExceeded, "Text longer than " + this.maxChars.ToString(CultureInfo.InvariantCulture) + " characters was truncated.", this.text);
				return;
			}

			this.charStart.Add(this.buffer.Length);
			this.charSpan.Add(span);
			if (length == 2)
			{
				this.buffer.Append(s, i, 2);
				i++;
			}
			else
			{
				this.buffer.Append(c);
			}

			this.lastWasSpace = length == 1 && c == ' ';
			this.lastCollapsible = this.lastWasSpace && !preserve;
		}
	}

	private void TrimTrailingSpace()
	{
		if (!this.lastCollapsible || this.Count == 0)
		{
			return;
		}

		int last = this.Count - 1;
		this.buffer.Length = this.charStart[last];
		this.charStart.RemoveAt(last);
		this.charSpan.RemoveAt(last);
		foreach (Span span in this.spans)
		{
			span.Start = Math.Min(span.Start, last);
			span.End = Math.Min(span.End, last);
		}
	}

	private string GetChars(int start, int end)
	{
		int from = this.charStart[start];
		int to = end < this.Count ? this.charStart[end] : this.buffer.Length;
		return this.buffer.ToString(from, to - from);
	}

	// ---- 2. Positioning attributes ------------------------------------------------------------

	private void ResolvePositions()
	{
		int n = this.Count;
		this.x = NaNs(n);
		this.y = NaNs(n);
		this.dx = NaNs(n);
		this.dy = NaNs(n);
		this.rotate = NaNs(n);

		// Pre-order: descendants override their ancestors' values for their own characters.
		foreach (Span span in this.spans)
		{
			SvgElement e = span.Element;
			if (e.LocalName is "textPath" or "a" || span.End <= span.Start)
			{
				continue;
			}

			this.ApplyLengths(span, "x", this.x, SvgLengthAxis.Horizontal);
			this.ApplyLengths(span, "y", this.y, SvgLengthAxis.Vertical);
			this.ApplyLengths(span, "dx", this.dx, SvgLengthAxis.Horizontal);
			this.ApplyLengths(span, "dy", this.dy, SvgLengthAxis.Vertical);

			string? rotateText = e.GetAttribute("rotate");
			if (rotateText is not null)
			{
				IReadOnlyList<float>? list = SvgValueParser.ParseNumberList(rotateText);
				if (list is null || list.Count == 0)
				{
					this.WarnInvalid(e, "rotate", rotateText);
				}
				else
				{
					for (int i = span.Start; i < span.End; i++)
					{
						this.rotate[i] = list[Math.Min(i - span.Start, list.Count - 1)];
					}
				}
			}
		}

		static float[] NaNs(int n)
		{
			float[] values = new float[n];
			values.AsSpan().Fill(float.NaN);
			return values;
		}
	}

	private void ApplyLengths(Span span, string name, float[] target, SvgLengthAxis axis)
	{
		string? value = span.Element.GetAttribute(name);
		if (value is null)
		{
			return;
		}

		IReadOnlyList<SvgLength>? list = SvgValueParser.ParseLengthList(value);
		if (list is null || list.Count == 0)
		{
			this.WarnInvalid(span.Element, name, value);
			return;
		}

		int count = Math.Min(list.Count, span.End - span.Start);
		float fontSize = span.Element.Style.FontSize;
		for (int i = 0; i < count; i++)
		{
			target[span.Start + i] = this.Resolve(list[i], axis, fontSize);
		}
	}

	/// <summary>Converts a length specified on an element with the given font size (for em / ex) to user units.</summary>
	private float Resolve(SvgLength length, SvgLengthAxis axis, float fontSize)
	{
		float value = SvgValueParser.ResolveLength(length, this.context.Lengths with { FontSize = fontSize }, axis);
		return float.IsNaN(value) || float.IsInfinity(value) ? 0 : value;
	}

	private void WarnInvalid(SvgElement element, string name, string value)
	{
		if (!string.IsNullOrWhiteSpace(value))
		{
			this.context.Warn(SvgWarningKind.InvalidValue, "Invalid " + name + " value: " + value, element);
		}
	}

	// ---- 2b. Bidi -------------------------------------------------------------------------------

	private enum BidiClass : byte
	{
		Neutral,
		L,
		R,
		Number,
		Mark,
	}

	/// <summary>A simplified bidi class (UAX #9 §3.2): strong L / R (R and AL), numbers, marks, neutrals.</summary>
	private static BidiClass GetBidiClass(string s, int index)
	{
		int cp = char.IsHighSurrogate(s[index]) && index + 1 < s.Length && char.IsLowSurrogate(s[index + 1])
			? char.ConvertToUtf32(s[index], s[index + 1])
			: s[index];
		if (cp == 0x200E)
		{
			return BidiClass.L;
		}

		if (cp == 0x200F)
		{
			return BidiClass.R;
		}

		UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(s, index);
		if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
		{
			return BidiClass.Mark;
		}

		if (category == UnicodeCategory.DecimalDigitNumber)
		{
			return BidiClass.Number;
		}

		bool rtlBlock = (cp >= 0x0590 && cp <= 0x08FF) || (cp >= 0xFB1D && cp <= 0xFDFF) || (cp >= 0xFE70 && cp <= 0xFEFE)
			|| (cp >= 0x10800 && cp <= 0x10FFF) || (cp >= 0x1E800 && cp <= 0x1EFFF);
		if (rtlBlock && category is not (UnicodeCategory.SpaceSeparator or UnicodeCategory.Control or UnicodeCategory.Format))
		{
			return BidiClass.R;
		}

		return category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
			or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.SpacingCombiningMark
			? BidiClass.L
			: BidiClass.Neutral;
	}

	/// <summary>
	/// Resolves a bidi level per character with a simplified Unicode bidirectional algorithm (UAX #9): the base
	/// level comes from the text element's direction; unicode-bidi="bidi-override" forces its element's direction;
	/// numbers after right-to-left text stay left-to-right (W2, I1); neutrals between two strong characters of
	/// the same direction take it, otherwise the base direction (N1, N2). Embeddings are treated as normal.
	/// </summary>
	private void ResolveBidi()
	{
		int n = this.Count;
		this.levels = new byte[n];
		this.neutral = new bool[n];
		if (this.vertical)
		{
			return;
		}

		foreach (Span span in this.spans)
		{
			span.Override = span.Parent?.Override;
			if (span.Element.Specified.TryGetValue("unicode-bidi", out string? bidi) && bidi.Trim() == "bidi-override")
			{
				span.Override = span.Element.Style.Direction;
			}
		}

		bool rtlBase = this.rtl;
		var classes = new BidiClass[n];
		BidiClass previous = rtlBase ? BidiClass.R : BidiClass.L;
		bool any = rtlBase;
		for (int i = 0; i < n; i++)
		{
			Span span = this.charSpan[i];
			BidiClass c;
			if (span.Override is { } forced)
			{
				c = forced == SvgDirection.Rtl ? BidiClass.R : BidiClass.L;
			}
			else
			{
				int offset = this.charStart[i];
				c = GetBidiClass(this.buffer.ToString(offset, Math.Min(2, this.buffer.Length - offset)), 0);
				if (c == BidiClass.Mark)
				{
					c = previous;
				}
			}

			classes[i] = c;
			previous = c;
			any |= c == BidiClass.R;
		}

		if (!any)
		{
			return;
		}

		// Numbers: after R they stay numbers (level 2 in an LTR paragraph), else they join the L text.
		BidiClass lastStrong = rtlBase ? BidiClass.R : BidiClass.L;
		var directions = new BidiClass[n];
		for (int i = 0; i < n; i++)
		{
			BidiClass c = classes[i];
			if (c is BidiClass.L or BidiClass.R)
			{
				lastStrong = c;
			}
			else if (c == BidiClass.Number && lastStrong == BidiClass.L)
			{
				c = BidiClass.L;
			}

			directions[i] = c;
		}

		// Neutrals: N1 / N2 (numbers count as R for their neighbours).
		BidiClass baseDirection = rtlBase ? BidiClass.R : BidiClass.L;
		int k = 0;
		while (k < n)
		{
			if (directions[k] != BidiClass.Neutral)
			{
				k++;
				continue;
			}

			int end = k;
			while (end < n && directions[end] == BidiClass.Neutral)
			{
				end++;
			}

			BidiClass before = k > 0 ? Strong(directions[k - 1]) : baseDirection;
			BidiClass after = end < n ? Strong(directions[end]) : baseDirection;
			BidiClass resolved = before == after ? before : baseDirection;
			for (int i = k; i < end; i++)
			{
				directions[i] = resolved;
				this.neutral[i] = true;
			}

			k = end;
		}

		for (int i = 0; i < n; i++)
		{
			this.levels[i] = directions[i] switch
			{
				BidiClass.R => 1,
				BidiClass.Number => 2,
				_ => (byte)(rtlBase ? 2 : 0),
			};

			this.reorder |= this.levels[i] != (rtlBase ? 1 : 0);
		}

		static BidiClass Strong(BidiClass c) => c == BidiClass.Number ? BidiClass.R : c;
	}

	/// <summary>Whether the cluster at <paramref name="next"/> may join the unit starting at <paramref name="first"/>.</summary>
	private bool CanMerge(int first, int next)
	{
		if (this.levels[next] != this.levels[first])
		{
			return false;
		}

		// In right-to-left runs, neutrals (spaces, punctuation) are units of their own, so that the font engine
		// only ever reorders strong right-to-left text.
		return (this.levels[first] & 1) == 0 || (!this.neutral[first] && !this.neutral[next]);
	}

	private static string Mirror(string s) => s switch
	{
		"(" => ")",
		")" => "(",
		"[" => "]",
		"]" => "[",
		"{" => "}",
		"}" => "{",
		"<" => ">",
		">" => "<",
		"\u00AB" => "\u00BB",
		"\u00BB" => "\u00AB",
		"\u2039" => "\u203A",
		"\u203A" => "\u2039",
		_ => s,
	};

	/// <summary>
	/// Places the units of a horizontal chunk in visual order (UAX #9 L2: from the highest level to the lowest odd
	/// level, reverse every run at that level or higher), left to right across the chunk's extent.
	/// </summary>
	private void ReorderChunk(Chunk chunk)
	{
		int count = chunk.EndUnit - chunk.FirstUnit;
		if (count <= 0)
		{
			return;
		}

		var order = new Unit[count];
		byte highest = 0;
		byte lowestOdd = byte.MaxValue;
		for (int i = 0; i < count; i++)
		{
			Unit unit = this.units[chunk.FirstUnit + i];
			if (unit.Span.Path is not null)
			{
				return;
			}

			order[i] = unit;
			highest = Math.Max(highest, unit.Level);
			if ((unit.Level & 1) != 0)
			{
				lowestOdd = Math.Min(lowestOdd, unit.Level);
			}
		}

		for (int level = highest; level >= lowestOdd && level > 0; level--)
		{
			int i = 0;
			while (i < count)
			{
				if (order[i].Level < level)
				{
					i++;
					continue;
				}

				int end = i;
				while (end < count && order[end].Level >= level)
				{
					end++;
				}

				Array.Reverse(order, i, end - i);
				i = end;
			}
		}

		float x = Math.Min(chunk.Start, chunk.End);
		foreach (Unit unit in order)
		{
			x += unit.Gap;
			unit.Position = new Vector2(x, unit.Position.Y);
			x += (unit.Advance * unit.ScaleX) + unit.Extra;
		}
	}

	// ---- 3. Units ---------------------------------------------------------------------------

	private bool HasPosition(int i) =>
		!float.IsNaN(this.x[i]) || !float.IsNaN(this.y[i]) || !float.IsNaN(this.dx[i]) || !float.IsNaN(this.dy[i])
		|| (!float.IsNaN(this.rotate[i]) && this.rotate[i] != 0);

	private int ClusterEnd(int start)
	{
		int end = start + 1;
		string s = this.buffer.ToString(this.charStart[start], (start + 1 < this.Count ? this.charStart[start + 1] : this.buffer.Length) - this.charStart[start]);
		bool joiner = s == "\u200D";
		while (end < this.Count && this.charSpan[end] == this.charSpan[start])
		{
			int offset = this.charStart[end];
			if (!joiner && !IsCombining(this.buffer.ToString(offset, Math.Min(2, this.buffer.Length - offset)), 0))
			{
				break;
			}

			joiner = this.buffer[offset] == '\u200D';
			end++;
		}

		return end;
	}

	private void BuildUnits()
	{
		foreach (Span span in this.spans)
		{
			this.PrepareSpan(span);
		}

		int k = 0;
		while (k < this.Count)
		{
			int end = this.ClusterEnd(k);
			Span span = this.charSpan[k];
			SvgFontFace? face = this.GetClusterFace(span, k, end);
			if (span.Mergeable && (float.IsNaN(this.rotate[k]) || this.rotate[k] == 0))
			{
				while (end < this.Count && this.charSpan[end] == span)
				{
					int next = this.ClusterEnd(end);
					bool positioned = false;
					for (int i = end; i < next && !positioned; i++)
					{
						positioned = this.HasPosition(i);
					}

					// A cluster drawn with another (fallback) face, or at another bidi level, starts a new unit.
					if (positioned || this.GetClusterFace(span, end, next) != face || !this.CanMerge(k, end))
					{
						break;
					}

					end = next;
				}
			}

			string chars = this.GetChars(k, end);
			byte level = this.levels[k];
			if ((level & 1) != 0 && this.neutral[k] && end - k == 1)
			{
				// Mirrored glyphs for paired punctuation in right-to-left runs (UAX #9 L4).
				chars = Mirror(chars);
			}

			var unit = new Unit(span, k, end, chars) { Face = face, Level = level };
			this.Measure(unit);
			this.units.Add(unit);
			k = end;
		}

		// Letter / word spacing (single-cluster units only: merged units never have spacing) and pair kerning
		// between adjacent units (inside merged units the font engine kerns).
		for (int i = 0; i < this.units.Count; i++)
		{
			Unit unit = this.units[i];
			ComputedStyle style = unit.Span.Element.Style;
			if (!unit.Span.Mergeable)
			{
				unit.Extra += style.LetterSpacing;
				if (unit.Text is " " or "\u00A0")
				{
					unit.Extra += style.WordSpacing;
				}
			}

			if (style.Kerning && !this.vertical && i + 1 < this.units.Count && unit.Outline is not null)
			{
				Unit next = this.units[i + 1];
				int f = next.First;
				// Pair kerning only between left-to-right neighbours (the measured pair would be shaped and reordered
				// by the font engine in right-to-left runs).
				if (next.Face == unit.Face && next.Span.FontSize == unit.Span.FontSize && next.Span.Path == unit.Span.Path
					&& (unit.Level & 1) == 0 && (next.Level & 1) == 0
					&& next.Outline is not null && next.Span.Element.Style.Kerning && float.IsNaN(this.x[f]) && float.IsNaN(this.y[f]))
				{
					unit.Extra += this.fonts.GetKerning(unit.Face!, LastCharacter(unit.Text), FirstCharacter(next.Text)) * unit.Scale;
				}
			}
		}
	}

	/// <summary>
	/// The face that draws a cluster: the span's face, or a fallback face when the span's face lacks one of its
	/// characters (per-character font fallback, CSS Fonts 4 §5).
	/// </summary>
	private SvgFontFace? GetClusterFace(Span span, int start, int end)
	{
		SvgFontFace? face = span.Face;
		if (face is null)
		{
			return null;
		}

		int from = this.charStart[start];
		int to = end < this.Count ? this.charStart[end] : this.buffer.Length;
		for (int i = from; i < to; i++)
		{
			char c = this.buffer[i];
			int codePoint = c;
			if (char.IsHighSurrogate(c) && i + 1 < to && char.IsLowSurrogate(this.buffer[i + 1]))
			{
				codePoint = char.ConvertToUtf32(c, this.buffer[i + 1]);
				i++;
			}

			if (!this.fonts.Covers(face, codePoint))
			{
				return this.fonts.GetFallbackFace(face, span.Element.Style, codePoint);
			}
		}

		return face;
	}

	private static string FirstCharacter(string s)
		=> s.Length >= 2 && char.IsHighSurrogate(s[0]) && char.IsLowSurrogate(s[1]) ? s.Substring(0, 2) : s.Substring(0, 1);

	private static string LastCharacter(string s)
		=> s.Length >= 2 && char.IsLowSurrogate(s[s.Length - 1]) && char.IsHighSurrogate(s[s.Length - 2]) ? s.Substring(s.Length - 2) : s.Substring(s.Length - 1);

	private void PrepareSpan(Span span)
	{
		ComputedStyle style = span.Element.Style;
		span.Face = this.fonts.GetFace(style);
		span.FontSize = style.FontSize > 0 && !float.IsNaN(style.FontSize) && !float.IsInfinity(style.FontSize) ? style.FontSize : 0;
		span.InTextLength = (span.Parent?.InTextLength ?? false) || span.Element.HasAttribute("textLength");
		span.Mergeable = style.LetterSpacing == 0 && style.WordSpacing == 0 && style.Kerning
			&& span.Path is null && !this.vertical && !span.InTextLength && span.Override is null;

		// baseline-shift accumulates through the ancestors (positive = up). The style resolver converts
		// sub/super and em to px; a percentage refers to the line height (the font size).
		float shift = 0;
		SvgLength baselineShift = style.BaselineShift;
		if (baselineShift.Value != 0)
		{
			shift = baselineShift.IsPercent
				? baselineShift.Value / 100f * span.FontSize
				: this.Resolve(baselineShift, SvgLengthAxis.Vertical, span.FontSize);
		}

		span.BaselineShift = (span.Parent?.BaselineShift ?? 0) + shift;
		if (this.vertical)
		{
			span.VerticalOrientation = this.GetVerticalOrientation(span.Element);
		}

		// alignment-baseline of the element, else the nearest dominant-baseline.
		SvgBaseline baseline = style.AlignmentBaseline;
		if (baseline is SvgBaseline.Auto or SvgBaseline.Baseline)
		{
			baseline = SvgBaseline.Auto;
			for (Span? s = span; s is not null && baseline == SvgBaseline.Auto; s = s.Parent)
			{
				SvgBaseline dominant = s.Element.Style.DominantBaseline;
				if (dominant is not (SvgBaseline.Auto or SvgBaseline.UseScript or SvgBaseline.NoChange or SvgBaseline.ResetSize))
				{
					baseline = dominant;
				}
			}
		}

		span.BaselineDy = GetBaselineOffset(baseline, span.Face, span.FontSize) - span.BaselineShift;
	}

	/// <summary>
	/// The inherited glyph-orientation-vertical (SVG 1.1 §10.7.3) of an element: 0, 90, 180 or 270 degrees, or -1
	/// for auto (full-width and ideographic characters upright, others sideways).
	/// </summary>
	private int GetVerticalOrientation(SvgElement element)
	{
		for (SvgElement? e = element; e is not null; e = e.Parent)
		{
			if (!e.Specified.TryGetValue("glyph-orientation-vertical", out string? value))
			{
				continue;
			}

			value = value.Trim();
			if (value == "auto" || value == "inherit")
			{
				return value == "auto" ? -1 : this.GetVerticalOrientation(e.Parent!);
			}

			if (value.EndsWith("deg", StringComparison.OrdinalIgnoreCase))
			{
				value = value.Substring(0, value.Length - 3);
			}

			if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float angle))
			{
				int degrees = (int)Math.Round(angle);
				degrees = ((degrees % 360) + 360) % 360;
				if (degrees % 90 == 0)
				{
					return degrees;
				}
			}

			this.context.Warn(SvgWarningKind.InvalidValue, "Invalid glyph-orientation-vertical: " + value, e);
			return -1;
		}

		return -1;
	}

	/// <summary>The y offset (down) of the glyph origin so that the given baseline sits on the current text position.</summary>
	internal static float GetBaselineOffset(SvgBaseline baseline, SvgFontFace? face, float fontSize)
	{
		float ascent = (face?.Ascent ?? 0.8f) * fontSize;
		float descent = (face?.Descent ?? 0.2f) * fontSize;
		float xHeight = (face?.XHeight ?? 0.5f) * fontSize;
		return baseline switch
		{
			SvgBaseline.Middle => xHeight / 2f,
			SvgBaseline.Central => (ascent - descent) / 2f,
			SvgBaseline.Hanging => ascent * 0.8f,
			SvgBaseline.Mathematical => ascent * 0.5f,
			SvgBaseline.TextBeforeEdge or SvgBaseline.BeforeEdge => ascent,
			SvgBaseline.TextAfterEdge or SvgBaseline.AfterEdge or SvgBaseline.Ideographic => -descent,
			_ => 0,
		};
	}

	private void Measure(Unit unit)
	{
		Span span = unit.Span;
		if (unit.Face is null || span.FontSize <= 0)
		{
			return;
		}

		unit.Outline = this.fonts.GetOutline(unit.Face, unit.Text);
		unit.Scale = span.FontSize / SvgTextFonts.ReferenceSize;
		int orientation = span.VerticalOrientation;
		unit.Upright = this.vertical && (orientation < 0 ? IsUpright(unit.Text) : orientation is 0 or 180);
		unit.Flipped = this.vertical && orientation is 180 or 270;

		// Upright glyphs advance by 1em (the default vertical advance of SVG 1.1 fonts, vert-adv-y).
		unit.Advance = unit.Upright ? span.FontSize : unit.Outline.Advance * unit.Scale;
	}

	// ---- 4. textLength ------------------------------------------------------------------------

	private void ApplyTextLength()
	{
		// Map characters to units.
		int[] unitOfChar = new int[this.Count];
		for (int u = 0; u < this.units.Count; u++)
		{
			for (int i = this.units[u].First; i < this.units[u].End; i++)
			{
				unitOfChar[i] = u;
			}
		}

		// Innermost first (reverse pre-order visits descendants before ancestors).
		for (int s = this.spans.Count - 1; s >= 0; s--)
		{
			Span span = this.spans[s];
			string? value = span.Element.GetAttribute("textLength");
			if (value is null || span.End <= span.Start)
			{
				continue;
			}

			if (!SvgValueParser.TryParseLength(value, out SvgLength length))
			{
				this.WarnInvalid(span.Element, "textLength", value);
				continue;
			}

			float target = this.Resolve(length, this.vertical ? SvgLengthAxis.Vertical : SvgLengthAxis.Horizontal, span.FontSize);
			if (target < 0 || float.IsNaN(target))
			{
				this.WarnInvalid(span.Element, "textLength", value);
				continue;
			}

			int first = unitOfChar[span.Start];
			int last = unitOfChar[span.End - 1];
			float total = 0;
			for (int u = first; u <= last; u++)
			{
				total += (this.units[u].Advance * this.units[u].ScaleX) + this.units[u].Extra;
			}

			if (span.Element.GetAttribute("lengthAdjust")?.Trim() == "spacingAndGlyphs")
			{
				if (total > 0)
				{
					float factor = target / total;
					for (int u = first; u <= last; u++)
					{
						this.units[u].ScaleX *= factor;
						this.units[u].Extra *= factor;
					}
				}
			}
			else if (last > first)
			{
				float extra = (target - total) / (last - first);
				for (int u = first; u < last; u++)
				{
					this.units[u].Extra += extra;
				}
			}
		}
	}

	// ---- 5. Positioning, chunks and anchors --------------------------------------------------

	private void Position()
	{
		Vector2 pen = Vector2.Zero;
		PathInfo? currentPath = null;
		var chunks = new List<Chunk>();
		Chunk? chunk = null;

		for (int ui = 0; ui < this.units.Count; ui++)
		{
			Unit unit = this.units[ui];
			int k = unit.First;
			PathInfo? path = unit.Span.Path;
			bool newChunk = chunk is null;

			if (path != currentPath)
			{
				if (currentPath is not null)
				{
					// Continue after the path at the point where the last glyph ended.
					pen = currentPath.Path.GetPointAtLength(pen.X).Point;
				}

				if (path is not null)
				{
					pen = new Vector2(path.StartOffset, 0);
				}

				currentPath = path;
				newChunk = true;
			}

			if (!float.IsNaN(this.x[k]))
			{
				pen.X = this.x[k];
				newChunk = true;
			}

			if (!float.IsNaN(this.y[k]) && path is null)
			{
				pen.Y = this.y[k];
				newChunk = true;
			}

			if (!float.IsNaN(this.dx[k]))
			{
				pen.X += this.dx[k];
				unit.Gap = this.dx[k];
			}

			if (!float.IsNaN(this.dy[k]))
			{
				pen.Y += this.dy[k];
			}

			if (newChunk)
			{
				chunk = new Chunk(ui, this.Inline(pen), unit.Span.Element.Style.TextAnchor);
				chunks.Add(chunk);
			}

			unit.Rotate = float.IsNaN(this.rotate[k]) ? 0 : this.rotate[k];
			float advance = (unit.Advance * unit.ScaleX) + unit.Extra;
			if (this.vertical)
			{
				unit.Position = pen;
				pen.Y += advance;
			}
			else if (this.rtl)
			{
				unit.Position = new Vector2(pen.X - (unit.Advance * unit.ScaleX), pen.Y);
				pen.X -= advance;
			}
			else
			{
				unit.Position = pen;
				pen.X += advance;
			}

			chunk!.End = this.Inline(pen);
			chunk.EndUnit = ui + 1;
		}

		if (this.reorder && !this.vertical)
		{
			foreach (Chunk c in chunks)
			{
				this.ReorderChunk(c);
			}
		}

		foreach (Chunk c in chunks)
		{
			float factor = c.Anchor switch
			{
				SvgTextAnchor.Middle => 0.5f,
				SvgTextAnchor.End => 1f,
				_ => 0f,
			};

			float shift = -(c.End - c.Start) * factor;
			for (int u = c.FirstUnit; u < c.EndUnit; u++)
			{
				Unit unit = this.units[u];
				unit.LastInChunk = u == c.EndUnit - 1;
				if (shift != 0)
				{
					unit.Position = this.vertical
						? new Vector2(unit.Position.X, unit.Position.Y + shift)
						: new Vector2(unit.Position.X + shift, unit.Position.Y);
				}
			}
		}
	}

	private float Inline(Vector2 pen) => this.vertical ? pen.Y : pen.X;

	// ---- 6. Transforms and runs --------------------------------------------------------------

	/// <summary>Computes the transform from the unit's local px space (pen at the origin, baseline y = 0) to user space.</summary>
	private bool TryGetTransform(Unit unit, out Matrix3x2 transform)
	{
		Span span = unit.Span;
		float fontSize = span.FontSize;
		Matrix3x2 rotation = unit.Rotate != 0 ? Matrix3x2.CreateRotation(unit.Rotate * DegToRad) : Matrix3x2.Identity;
		Matrix3x2 scaleX = Matrix3x2.CreateScale(unit.ScaleX, 1f);

		if (this.vertical)
		{
			SvgFontFace? face = unit.Face ?? span.Face;
			float ascent = (face?.Ascent ?? 0.8f) * fontSize;
			float descent = (face?.Descent ?? 0.2f) * fontSize;
			// baseline-shift moves glyphs across the line: towards the right (the "over" side) when positive.
			Vector2 position = unit.Position + new Vector2(span.BaselineShift, 0);
			if (unit.Upright)
			{
				float width = (unit.Outline?.Advance ?? 0) * unit.Scale;
				Matrix3x2 flip = unit.Flipped
					? Matrix3x2.CreateRotation((float)Math.PI, new Vector2(0, (ascent + descent) / 2f))
					: Matrix3x2.Identity;
				transform = Matrix3x2.CreateTranslation(-width / 2f, ascent) * flip * rotation * Matrix3x2.CreateTranslation(position);
			}
			else
			{
				Matrix3x2 flip = unit.Flipped
					? Matrix3x2.CreateRotation((float)Math.PI, new Vector2(unit.Advance * unit.ScaleX / 2f, 0))
					: Matrix3x2.Identity;
				transform = scaleX * Matrix3x2.CreateTranslation(0, (ascent - descent) / 2f) * flip * rotation
					* Matrix3x2.CreateRotation((float)(Math.PI / 2.0)) * Matrix3x2.CreateTranslation(position);
			}

			return true;
		}

		if (span.Path is { } path)
		{
			float advance = unit.Advance * unit.ScaleX;
			float mid = unit.Position.X + (advance / 2f);
			if (mid < 0 || mid > path.Length)
			{
				transform = default;
				return false;
			}

			(Vector2 point, float angle) = path.Path.GetPointAtLength(mid);
			transform = scaleX * rotation * Matrix3x2.CreateTranslation(-advance / 2f, unit.Position.Y + span.BaselineDy)
				* Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(point);
			return true;
		}

		transform = scaleX * rotation * Matrix3x2.CreateTranslation(unit.Position.X, unit.Position.Y + span.BaselineDy);
		return true;
	}

	private List<SvgTextRun> Emit()
	{
		var runs = new List<SvgTextRun>();
		RunBuilder? run = null;

		foreach (Unit unit in this.units)
		{
			if (run is null || run.Span.Element != unit.Span.Element)
			{
				run?.Flush(runs);
				run = new RunBuilder(unit.Span);
			}

			if (unit.Span.Element.Style.Visibility != SvgVisibility.Visible || unit.Outline is null)
			{
				continue;
			}

			if (!this.TryGetTransform(unit, out Matrix3x2 transform))
			{
				continue;
			}

			Matrix3x2 glyphTransform = Matrix3x2.CreateScale(unit.Scale) * transform;
			SvgGlyphOutline outline = unit.Outline;
			int p = 0;
			foreach (SvgPathCommand command in outline.Commands)
			{
				switch (command)
				{
					case SvgPathCommand.MoveTo:
						run.Glyphs.MoveTo(Vector2.Transform(outline.Points[p++], glyphTransform));
						break;
					case SvgPathCommand.LineTo:
						run.Glyphs.LineTo(Vector2.Transform(outline.Points[p++], glyphTransform));
						break;
					case SvgPathCommand.CubicTo:
						run.Glyphs.CubicTo(
							Vector2.Transform(outline.Points[p], glyphTransform),
							Vector2.Transform(outline.Points[p + 1], glyphTransform),
							Vector2.Transform(outline.Points[p + 2], glyphTransform));
						p += 3;
						break;
					case SvgPathCommand.Close:
						run.Glyphs.Close();
						break;
				}
			}

			this.AddDecorations(run, unit, transform);
		}

		run?.Flush(runs);
		return runs;
	}

	private void AddDecorations(RunBuilder run, Unit unit, Matrix3x2 transform)
	{
		SvgTextDecoration decoration = unit.Span.Element.Style.TextDecoration;
		if (decoration == SvgTextDecoration.None || unit.Upright)
		{
			return;
		}

		Span span = unit.Span;
		float fontSize = span.FontSize;
		float ascent = (span.Face?.Ascent ?? 0.8f) * fontSize;
		float descent = (span.Face?.Descent ?? 0.2f) * fontSize;
		float xHeight = (span.Face?.XHeight ?? 0.5f) * fontSize;
		float thickness = fontSize * 0.05f;

		float x0 = 0;
		float x1 = unit.Advance;
		if (!unit.LastInChunk && !this.rtl && unit.ScaleX > 0)
		{
			x1 += unit.Extra / unit.ScaleX;
		}

		if (x1 <= x0)
		{
			return;
		}

		bool axisAligned = transform.M12 == 0 && transform.M21 == 0;
		for (int i = 0; i < 3; i++)
		{
			var flag = (SvgTextDecoration)(1 << i);
			if ((decoration & flag) == 0)
			{
				continue;
			}

			float center = flag switch
			{
				SvgTextDecoration.Underline => Math.Max(thickness, descent * 0.45f),
				SvgTextDecoration.Overline => -ascent + (thickness / 2f),
				_ => -xHeight / 2f,
			};

			float top = center - (thickness / 2f);
			float bottom = center + (thickness / 2f);
			run.AddRectangle(i, x0, top, x1, bottom, transform, axisAligned);
		}
	}

	private sealed class PathInfo
	{
		public PathInfo(SvgPath path, float length, float startOffset)
		{
			this.Path = path;
			this.Length = length;
			this.StartOffset = startOffset;
		}

		/// <summary>Gets the path (its measuring table is cached and thread-safe).</summary>
		public SvgPath Path { get; }

		public float Length { get; }

		public float StartOffset { get; }
	}

	/// <summary>An element of the text subtree with the characters it contains.</summary>
	private sealed class Span
	{
		public Span(SvgElement element, Span? parent, PathInfo? path)
		{
			this.Element = element;
			this.Parent = parent;
			this.Path = path;
		}

		public SvgElement Element { get; }

		public Span? Parent { get; }

		public PathInfo? Path { get; }

		/// <summary>Gets or sets the first character (inclusive).</summary>
		public int Start { get; set; }

		/// <summary>Gets or sets the last character (exclusive), descendants included.</summary>
		public int End { get; set; }

		public SvgFontFace? Face { get; set; }

		public float FontSize { get; set; }

		public bool Mergeable { get; set; }

		public bool InTextLength { get; set; }

		/// <summary>Gets or sets the direction forced by unicode-bidi="bidi-override" on this element or an ancestor (null when none).</summary>
		public SvgDirection? Override { get; set; }

		/// <summary>Gets or sets the glyph-orientation-vertical angle (0, 90, 180, 270), or -1 for auto.</summary>
		public int VerticalOrientation { get; set; } = -1;

		/// <summary>Gets or sets the accumulated baseline-shift in px (positive = up).</summary>
		public float BaselineShift { get; set; }

		/// <summary>Gets or sets the y offset of the glyph origin (alignment baseline and baseline-shift).</summary>
		public float BaselineDy { get; set; }
	}

	/// <summary>A layout unit: one cluster, or a run of clusters laid out by the font engine as a whole.</summary>
	private sealed class Unit
	{
		public Unit(Span span, int first, int end, string text)
		{
			this.Span = span;
			this.First = first;
			this.End = end;
			this.Text = text;
		}

		public Span Span { get; }

		public int First { get; }

		public int End { get; }

		public string Text { get; }

		/// <summary>Gets or sets the face that draws the unit (the span's face or a fallback face).</summary>
		public SvgFontFace? Face { get; set; }

		public SvgGlyphOutline? Outline { get; set; }

		/// <summary>Gets or sets the scale from the reference size to the font size.</summary>
		public float Scale { get; set; }

		/// <summary>Gets or sets the advance in px along the inline direction (before textLength scaling).</summary>
		public float Advance { get; set; }

		/// <summary>Gets or sets the extra space after the unit (letter/word spacing, kerning, textLength).</summary>
		public float Extra { get; set; }

		/// <summary>Gets or sets the horizontal glyph scale (lengthAdjust="spacingAndGlyphs").</summary>
		public float ScaleX { get; set; } = 1f;

		public bool Upright { get; set; }

		/// <summary>Gets or sets whether the glyph is turned by an extra 180° (glyph-orientation-vertical 180 / 270).</summary>
		public bool Flipped { get; set; }

		/// <summary>Gets or sets the pen position: user space, or (distance along path, perpendicular offset) on a textPath.</summary>
		public Vector2 Position { get; set; }

		/// <summary>Gets or sets the supplemental rotation in degrees.</summary>
		public float Rotate { get; set; }

		public bool LastInChunk { get; set; }

		/// <summary>Gets or sets the bidi embedding level (UAX #9): odd levels run right to left.</summary>
		public byte Level { get; set; }

		/// <summary>Gets or sets the dx shift applied before the unit (kept when the chunk is reordered).</summary>
		public float Gap { get; set; }
	}

	private sealed class Chunk
	{
		public Chunk(int firstUnit, float start, SvgTextAnchor anchor)
		{
			this.FirstUnit = firstUnit;
			this.EndUnit = firstUnit;
			this.Start = start;
			this.End = start;
			this.Anchor = anchor;
		}

		public int FirstUnit { get; }

		public int EndUnit { get; set; }

		public float Start { get; }

		public float End { get; set; }

		public SvgTextAnchor Anchor { get; }
	}

	/// <summary>Accumulates the glyphs and decorations of one element's run.</summary>
	private sealed class RunBuilder
	{
		private readonly SvgPath?[] decorations = new SvgPath?[3];
		private readonly RectangleF?[] pending = new RectangleF?[3];

		public RunBuilder(Span span)
		{
			this.Span = span;
		}

		public Span Span { get; }

		public SvgPath Glyphs { get; } = new();

		public void AddRectangle(int kind, float x0, float y0, float x1, float y1, Matrix3x2 transform, bool axisAligned)
		{
			if (axisAligned)
			{
				Vector2 a = Vector2.Transform(new Vector2(x0, y0), transform);
				Vector2 b = Vector2.Transform(new Vector2(x1, y1), transform);
				var rect = RectangleF.FromLTRB(SvgTextMath.Min(a.X, b.X), SvgTextMath.Min(a.Y, b.Y), SvgTextMath.Max(a.X, b.X), SvgTextMath.Max(a.Y, b.Y));

				// Merge with the previous rectangle when it continues it (adjacent glyphs on one line).
				if (this.pending[kind] is RectangleF previous
					&& SvgTextMath.Abs(previous.Top - rect.Top) < 1e-3f && SvgTextMath.Abs(previous.Bottom - rect.Bottom) < 1e-3f
					&& rect.Left >= previous.Left - 1e-3f && rect.Left <= previous.Right + 1e-3f)
				{
					this.pending[kind] = RectangleF.FromLTRB(previous.Left, previous.Top, SvgTextMath.Max(previous.Right, rect.Right), previous.Bottom);
					return;
				}

				this.FlushPending(kind);
				this.pending[kind] = rect;
				return;
			}

			SvgPath path = this.decorations[kind] ??= new SvgPath();
			path.MoveTo(Vector2.Transform(new Vector2(x0, y0), transform));
			path.LineTo(Vector2.Transform(new Vector2(x1, y0), transform));
			path.LineTo(Vector2.Transform(new Vector2(x1, y1), transform));
			path.LineTo(Vector2.Transform(new Vector2(x0, y1), transform));
			path.Close();
		}

		public void Flush(List<SvgTextRun> runs)
		{
			for (int i = 0; i < 3; i++)
			{
				this.FlushPending(i);
			}

			SvgElement element = this.Span.Element;

			// Group underline / overline by the element that declared them (it provides their paint).
			var groups = new List<(SvgElement Declarer, SvgPath Path)>();
			for (int i = 0; i < 2; i++)
			{
				if (this.decorations[i] is not { IsEmpty: false } path)
				{
					continue;
				}

				SvgElement declarer = FindDeclarer(element, (SvgTextDecoration)(1 << i));
				int index = groups.FindIndex(g => g.Declarer == declarer);
				if (index < 0)
				{
					groups.Add((declarer, path));
				}
				else
				{
					Append(groups[index].Path, path);
				}
			}

			SvgPath? lineThrough = this.decorations[2] is { IsEmpty: false } through ? through : null;
			ComputedStyle? lineThroughStyle = lineThrough is null ? null : FindDeclarer(element, SvgTextDecoration.LineThrough).Style;

			if (this.Glyphs.IsEmpty && groups.Count == 0 && lineThrough is null)
			{
				return;
			}

			// Extra underline / overline groups go first, so that they paint under the glyphs too.
			for (int i = 1; i < groups.Count; i++)
			{
				runs.Add(new SvgTextRun(element, element.Style, new SvgPath(), groups[i].Path, groups[i].Declarer.Style));
			}

			runs.Add(new SvgTextRun(
				element,
				element.Style,
				this.Glyphs,
				groups.Count > 0 ? groups[0].Path : null,
				groups.Count > 0 ? groups[0].Declarer.Style : null,
				lineThrough,
				lineThroughStyle));
		}

		/// <summary>
		/// The element whose style paints a decoration: the nearest ancestor-or-self that specifies it, else the
		/// outermost ancestor whose computed text-decoration still has it.
		/// </summary>
		internal static SvgElement FindDeclarer(SvgElement owner, SvgTextDecoration flag)
		{
			string keyword = flag switch
			{
				SvgTextDecoration.Underline => "underline",
				SvgTextDecoration.Overline => "overline",
				_ => "line-through",
			};

			for (SvgElement? e = owner; e is not null; e = e.Parent)
			{
				if (e.Specified.TryGetValue("text-decoration", out string? value)
					&& value.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return e;
				}
			}

			SvgElement result = owner;
			while (result.Parent is { } parent && (parent.Style.TextDecoration & flag) != 0)
			{
				result = parent;
			}

			return result;
		}

		private static void Append(SvgPath target, SvgPath source)
		{
			int p = 0;
			foreach (SvgPathCommand command in source.Commands)
			{
				switch (command)
				{
					case SvgPathCommand.MoveTo:
						target.MoveTo(source.Points[p++]);
						break;
					case SvgPathCommand.LineTo:
						target.LineTo(source.Points[p++]);
						break;
					case SvgPathCommand.CubicTo:
						target.CubicTo(source.Points[p], source.Points[p + 1], source.Points[p + 2]);
						p += 3;
						break;
					default:
						target.Close();
						break;
				}
			}
		}

		private void FlushPending(int kind)
		{
			if (this.pending[kind] is not RectangleF rect)
			{
				return;
			}

			SvgPath path = this.decorations[kind] ??= new SvgPath();
			path.MoveTo(new Vector2(rect.Left, rect.Top));
			path.LineTo(new Vector2(rect.Right, rect.Top));
			path.LineTo(new Vector2(rect.Right, rect.Bottom));
			path.LineTo(new Vector2(rect.Left, rect.Bottom));
			path.Close();
			this.pending[kind] = null;
		}
	}
}
