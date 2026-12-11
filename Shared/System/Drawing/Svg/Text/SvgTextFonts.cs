// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Drawing.Text;
using System.Globalization;

namespace System.Drawing.Svg.Text;

/// <summary>
/// A resolved font face (installed family + GDI+ style) with its metrics, per em (multiply by the font size).
/// </summary>
internal sealed class SvgFontFace
{
	public SvgFontFace(FontFamily family, FontStyle style)
	{
		this.Family = family;
		this.Style = style;
	}

	/// <summary>Gets the installed family.</summary>
	public FontFamily Family { get; }

	/// <summary>Gets the GDI+ style (bold / italic).</summary>
	public FontStyle Style { get; }

	/// <summary>Gets or sets the ascent above the alphabetic baseline, per em (positive).</summary>
	public float Ascent { get; set; } = 0.8f;

	/// <summary>Gets or sets the descent below the alphabetic baseline, per em (positive).</summary>
	public float Descent { get; set; } = 0.2f;

	/// <summary>Gets or sets the x-height, per em.</summary>
	public float XHeight { get; set; } = 0.5f;

	/// <summary>Gets or sets the distance from the AddString origin down to the alphabetic baseline, per em.</summary>
	public float BaselineOffset { get; set; } = 0.8f;

	/// <summary>Gets or sets the horizontal shear (tan of the slant angle) applied to synthesize oblique glyphs; 0 for none.</summary>
	public float SyntheticSkew { get; set; }

	/// <summary>Gets or sets the font used for measuring at the reference size (owned by the cache).</summary>
	public Font? MeasureFont { get; set; }

	/// <summary>Gets the code points known to be present (true) or missing (false) in the face.</summary>
	internal Dictionary<int, bool> Coverage { get; } = new();

	/// <summary>Gets or sets the outline the font engine produces for a code point the face does not map (lazy).</summary>
	internal SvgGlyphOutline? MissingGlyph { get; set; }
}

/// <summary>
/// A glyph (or glyph run) outline at the reference size, relative to the pen position on the alphabetic baseline.
/// </summary>
/// <param name="Commands">The path commands.</param>
/// <param name="Points">The points (MoveTo/LineTo 1, CubicTo 3, Close 0).</param>
/// <param name="Advance">The horizontal advance at the reference size.</param>
internal sealed record SvgGlyphOutline(SvgPathCommand[] Commands, Vector2[] Points, float Advance);

/// <summary>
/// Font matching and per-call caches of faces, outlines, advances and kerning pairs.
/// One instance per <see cref="SvgTextLayout.Layout"/> call: it is not thread-safe and owns GDI objects.
/// </summary>
/// <remarks>
/// <para>
/// Outlines come from <see cref="GraphicsPath.AddString(string, FontFamily, int, float, PointF, StringFormat)"/> and
/// advances from <see cref="Graphics.MeasureString(string, Font, PointF, StringFormat)"/> with
/// <see cref="StringFormat.GenericTypographic"/>, both at <see cref="ReferenceSize"/> px and scaled linearly
/// (no hinting is applied to either, so the scaling is exact and the cache is shared across font sizes).
/// </para>
/// <para>
/// Kerning pairs are measured as advance("ab") − advance("a") − advance("b").
/// </para>
/// </remarks>
internal sealed class SvgTextFonts : IDisposable
{
	/// <summary>The em size at which outlines and advances are measured.</summary>
	public const float ReferenceSize = 1000f;

	private static readonly string[] SerifFamilies = { "Times New Roman", "Times", "Liberation Serif", "DejaVu Serif", "FreeSerif", "Noto Serif", "Bitstream Charter", "Caladea" };
	private static readonly string[] SansFamilies = { "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "FreeSans", "Noto Sans", "Carlito", "Inter" };
	private static readonly string[] MonoFamilies = { "Courier New", "Courier", "Liberation Mono", "DejaVu Sans Mono", "FreeMono", "Noto Sans Mono", "JetBrains Mono", "Courier 10 Pitch" };
	private static readonly string[] VerdanaFamilies = { "DejaVu Sans", "Bitstream Vera Sans", "Liberation Sans", "Arial", "FreeSans" };
	private static readonly string[] CursiveFamilies = { "Comic Sans MS", "Comic Neue", "URW Chancery L", "Z003" };
	private static readonly string[] FantasyFamilies = { "Impact", "Papyrus", "Luminari" };

	/// <summary>A code point no font maps (a Unicode noncharacter), used to recognise the font engine's missing-glyph output.</summary>
	private const string MissingCharacter = "\uFFFF";

	/// <summary>
	/// Families tried, in order, for characters the requested font does not have (wide-coverage fonts first). SDM has
	/// its own fallback chain now, but it does not report which face drew a character, so the layout
	/// would keep the requested face's metrics; letting SDM fall back scored worse (W3C text-intro-12-t 10.5 → 12.6).
	/// </summary>
	private static readonly string[] FallbackFamilies =
	{
		"DejaVu Sans", "FreeSerif", "FreeSans", "Noto Sans", "Noto Serif", "Arial Unicode MS", "Segoe UI", "Tahoma",
		"Noto Sans CJK SC", "Noto Sans CJK JP", "Noto Sans CJK KR", "Source Han Sans", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei",
		"Droid Sans Fallback", "IPAGothic", "IPAPGothic", "Microsoft YaHei", "SimSun", "MS Gothic", "Yu Gothic", "Malgun Gothic",
		"Segoe UI Symbol", "Segoe UI Emoji", "Nirmala UI", "Mangal", "Loma", "OpenSymbol", "Unifont",
	};

	private static readonly Lazy<Dictionary<string, FontFamily>> Installed = new(CreateInstalled, true);

	private readonly string defaultFamily;
	private readonly Dictionary<string, SvgFontFace?> facesByStyle = new(StringComparer.Ordinal);
	private readonly Dictionary<(string Family, FontStyle Style), SvgFontFace> faces = new();
	private readonly Dictionary<(SvgFontFace Face, string Text), SvgGlyphOutline> outlines = new();
	private readonly Dictionary<(SvgFontFace Face, string A, string B), float> kerning = new();
	private readonly Dictionary<(SvgFontFace Face, int CodePoint), SvgFontFace> fallbacks = new();
	private readonly StringFormat format;
	private Bitmap? bitmap;
	private Graphics? graphics;

	public SvgTextFonts(string defaultFamily)
	{
		this.defaultFamily = defaultFamily;

		// GenericTypographic without hotkey processing, measuring trailing spaces.
		this.format = new StringFormat(StringFormat.GenericTypographic);
		// NoFontFallback: font selection (CSS font-family plus FallbackFamilies) is done here per character, and Covers
		// detects a missing glyph by comparing outlines, which only works when the font engine does not substitute.
		this.format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoFontFallback;
		this.format.HotkeyPrefix = global::System.Drawing.Text.HotkeyPrefix.None;

		// Browsers kern SVG text (font-kerning: auto); GDI+ does not. The pair kerning option of this format only
		// (the library default stays GDI+), so GetKerning measures the font's kerned pair widths.
		this.format.Kerning = true;
	}

	/// <summary>Returns the face for a computed style, or null when no font is available at all.</summary>
	public SvgFontFace? GetFace(ComputedStyle style)
	{
		FontStyle fontStyle = FontStyle.Regular;
		if (style.FontWeight >= 600)
		{
			fontStyle |= FontStyle.Bold;
		}

		if (style.FontStyle != SvgFontStyle.Normal)
		{
			fontStyle |= FontStyle.Italic;
		}

		string key = string.Join("\u0001", style.FontFamily) + "\u0002" + ((int)fontStyle).ToString(global::System.Globalization.CultureInfo.InvariantCulture);
		if (this.facesByStyle.TryGetValue(key, out SvgFontFace? cached))
		{
			return cached;
		}

		FontFamily? family = null;
		foreach (string name in style.FontFamily)
		{
			family = FindFamily(name);
			if (family is not null)
			{
				break;
			}
		}

		family ??= FindFamily(this.defaultFamily) ?? FindFamily("sans-serif") ?? FindFamily("serif") ?? FirstInstalled();
		SvgFontFace? face = family is null ? null : this.GetFace(family, fontStyle);
		this.facesByStyle[key] = face;
		return face;
	}

	/// <summary>
	/// Returns whether the face has a glyph for the code point. The System.Drawing API exposes no character map, so a
	/// character is missing when the font engine draws it exactly like a noncharacter (the face's missing glyph).
	/// ASCII (in a face the engine could load), white space and invisible format characters count as covered.
	/// </summary>
	public bool Covers(SvgFontFace face, int codePoint)
	{
		if (IsInvisible(codePoint))
		{
			return true;
		}

		if (face.MeasureFont is null)
		{
			// The font engine could not load the face: let a fallback face draw the character.
			return false;
		}

		if (codePoint < 0x80)
		{
			return true;
		}

		if (face.Coverage.TryGetValue(codePoint, out bool covered))
		{
			return covered;
		}

		face.MissingGlyph ??= this.GetOutline(face, MissingCharacter);
		SvgGlyphOutline glyph = this.GetOutline(face, char.ConvertFromUtf32(codePoint));
		covered = !SameOutline(glyph, face.MissingGlyph);
		face.Coverage[codePoint] = covered;
		return covered;
	}

	/// <summary>
	/// Returns the face to draw a character the requested face does not have: the next requested family that has it,
	/// else the first fallback family that has it, else <paramref name="face"/> itself (its missing glyph).
	/// </summary>
	public SvgFontFace GetFallbackFace(SvgFontFace face, ComputedStyle style, int codePoint)
	{
		if (this.fallbacks.TryGetValue((face, codePoint), out SvgFontFace? result))
		{
			return result;
		}

		result = null;
		foreach (string name in style.FontFamily)
		{
			if (FindFamily(name) is { } family && family.CanonicalName != face.Family.CanonicalName)
			{
				SvgFontFace candidate = this.GetFace(family, face.Style);
				if (this.Covers(candidate, codePoint))
				{
					result = candidate;
					break;
				}
			}
		}

		if (result is null)
		{
			Dictionary<string, FontFamily> installed = Installed.Value;
			foreach (string name in FallbackFamilies)
			{
				if (installed.TryGetValue(name, out FontFamily? family) && family.CanonicalName != face.Family.CanonicalName)
				{
					SvgFontFace candidate = this.GetFace(family, face.Style);
					if (this.Covers(candidate, codePoint))
					{
						result = candidate;
						break;
					}
				}
			}
		}

		result ??= face;
		this.fallbacks[(face, codePoint)] = result;
		return result;
	}

	/// <summary>Returns the outline and advance of <paramref name="text"/> at <see cref="ReferenceSize"/>.</summary>
	public SvgGlyphOutline GetOutline(SvgFontFace face, string text)
	{
		if (this.outlines.TryGetValue((face, text), out SvgGlyphOutline? outline))
		{
			return outline;
		}

		var commands = new List<SvgPathCommand>();
		var points = new List<Vector2>();
		try
		{
			using var path = new GraphicsPath();
			path.AddString(text, face.Family, (int)face.Style, ReferenceSize, PointF.Empty, this.format);
			AppendPath(path, new Vector2(0, -face.BaselineOffset * ReferenceSize), commands, points);
		}
		catch (Exception)
		{
			// A font the engine cannot read draws nothing (a safety net: SDM reads CID-keyed CFF).
			commands.Clear();
			points.Clear();
		}

		if (face.SyntheticSkew != 0)
		{
			// Synthetic oblique: lean the glyphs right around the baseline (y is negative above it).
			for (int i = 0; i < points.Count; i++)
			{
				points[i] = new Vector2(points[i].X - (points[i].Y * face.SyntheticSkew), points[i].Y);
			}
		}

		outline = new SvgGlyphOutline(commands.ToArray(), points.ToArray(), this.Measure(face, text));
		this.outlines[(face, text)] = outline;
		return outline;
	}

	/// <summary>Returns the kerning adjustment between two clusters at <see cref="ReferenceSize"/> (usually ≤ 0).</summary>
	public float GetKerning(SvgFontFace face, string a, string b)
	{
		if (this.kerning.TryGetValue((face, a, b), out float value))
		{
			return value;
		}

		value = this.Measure(face, a + b) - this.GetOutline(face, a).Advance - this.GetOutline(face, b).Advance;

		// Ligatures or shaping can change the pair width a lot; only keep plausible kerning values.
		if (float.IsNaN(value) || SvgTextMath.Abs(value) > ReferenceSize * 0.5f)
		{
			value = 0;
		}

		this.kerning[(face, a, b)] = value;
		return value;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (SvgFontFace face in this.faces.Values)
		{
			face.MeasureFont?.Dispose();
			face.MeasureFont = null;
		}

		this.graphics?.Dispose();
		this.bitmap?.Dispose();
		this.format.Dispose();
	}

	/// <summary>Converts GDI+ path data into path commands, translated by <paramref name="offset"/>.</summary>
	internal static void AppendPath(GraphicsPath path, Vector2 offset, List<SvgPathCommand> commands, List<Vector2> points)
	{
		PointF[] pts = path.PointsView;
		byte[] types = path.TypesView;
		int n = Math.Min(pts.Length, types.Length);
		bool open = false;
		Vector2 current = Vector2.Zero;
		int i = 0;
		while (i < n)
		{
			int type = types[i] & 0x07;
			int last = i;
			Vector2 p = new Vector2(pts[i].X, pts[i].Y) + offset;
			if (type == 0)
			{
				commands.Add(SvgPathCommand.MoveTo);
				points.Add(p);
				current = p;
				open = true;
				i++;
			}
			else if (type == 3 && i + 2 < n)
			{
				if (!open)
				{
					commands.Add(SvgPathCommand.MoveTo);
					points.Add(current);
					open = true;
				}

				Vector2 c2 = new Vector2(pts[i + 1].X, pts[i + 1].Y) + offset;
				Vector2 end = new Vector2(pts[i + 2].X, pts[i + 2].Y) + offset;
				commands.Add(SvgPathCommand.CubicTo);
				points.Add(p);
				points.Add(c2);
				points.Add(end);
				current = end;
				last = i + 2;
				i += 3;
			}
			else
			{
				if (!open)
				{
					commands.Add(SvgPathCommand.MoveTo);
					points.Add(current);
					open = true;
				}

				if (p != current)
				{
					commands.Add(SvgPathCommand.LineTo);
					points.Add(p);
					current = p;
				}

				i++;
			}

			if ((types[last] & 0x80) != 0 && open)
			{
				commands.Add(SvgPathCommand.Close);
				open = false;
			}
		}
	}

	private static Dictionary<string, FontFamily> CreateInstalled()
	{
		var map = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
		try
		{
			foreach (FontFamily family in FontFamily.Families)
			{
				if (!map.ContainsKey(family.CanonicalName))
				{
					map.Add(family.CanonicalName, family);
				}
			}
		}
		catch (Exception)
		{
			// No font support on this machine: text is not rendered.
		}

		return map;
	}

	private static FontFamily? FirstInstalled()
	{
		foreach (FontFamily family in Installed.Value.Values)
		{
			return family;
		}

		return null;
	}

	private static FontFamily? FindFamily(string name)
	{
		string[]? generic = name switch
		{
			"serif" => SerifFamilies,
			"sans-serif" => SansFamilies,
			"monospace" => MonoFamilies,
			"cursive" => CursiveFamilies,
			"fantasy" => FantasyFamilies,
			_ => null,
		};

		Dictionary<string, FontFamily> installed = Installed.Value;
		if (generic is not null)
		{
			foreach (string candidate in generic)
			{
				if (installed.TryGetValue(candidate, out FontFamily? family))
				{
					return family;
				}
			}

			// cursive / fantasy without a matching font fall back to serif / sans-serif.
			return name switch
			{
				"cursive" => FindFamily("serif"),
				"fantasy" => FindFamily("sans-serif"),
				_ => null,
			};
		}

		name = name.Trim();
		if (name.Length == 0)
		{
			return null;
		}

		// The aliases of FontRegistry.AddAlias apply as in every other lookup by name (new Font, the fallback lists).
		name = FontRegistry.ApplyAlias(name);
		if (installed.TryGetValue(name, out FontFamily? exact))
		{
			return exact;
		}

		// A family registered after the snapshot of the installed families was taken (FontRegistry.AddMemoryFont,
		// AddFontFile, AddFontDirectory).
		if (FontRegistry.ResolveInstalled(name) is { } registered)
		{
			try
			{
				return new FontFamily(registered);
			}
			catch (ArgumentException)
			{
				// Removed in the meantime: the metric-compatible aliases below.
			}
		}

		// Common metric-compatible aliases.
		string[]? aliases = name.ToLowerInvariant() switch
		{
			// DejaVu Sans keeps the metrics of Bitstream Vera, which were designed after Verdana's.
			"verdana" => VerdanaFamilies,
			"helvetica" or "arial" or "helvetica neue" or "tahoma" or "arial unicode ms" or "lucida sans unicode" or "segoe ui" => SansFamilies,
			"times" or "times new roman" or "georgia" => SerifFamilies,
			"courier" or "courier new" or "consolas" or "menlo" or "monaco" => MonoFamilies,
			_ => null,
		};

		if (aliases is not null)
		{
			foreach (string candidate in aliases)
			{
				if (installed.TryGetValue(candidate, out FontFamily? family))
				{
					return family;
				}
			}
		}

		return null;
	}

	private SvgFontFace GetFace(FontFamily family, FontStyle style)
	{
		if (this.faces.TryGetValue((family.CanonicalName, style), out SvgFontFace? face))
		{
			return face;
		}

		face = new SvgFontFace(family, style);
		try
		{
			float em = family.GetEmHeight(style);
			if (em > 0)
			{
				float ascent = family.GetCellAscent(style) / em;
				float descent = SvgTextMath.Abs(family.GetCellDescent(style)) / em;
				float lineSpacing = family.GetLineSpacing(style) / em;
				if (ascent > 0 && ascent < 4)
				{
					face.Ascent = ascent;
				}

				if (descent >= 0 && descent < 4)
				{
					face.Descent = descent;
				}

				// Where AddString puts the baseline: the font engine centres the em box in the line box
				// (half leading) and the line box in GDI+'s 1.145 line spacing. Calibrated below.
				face.BaselineOffset = face.Ascent - ((lineSpacing - 1) / 2f) + ((1.145f - 1f) / 2f);
			}

			face.MeasureFont = new Font(family, ReferenceSize, style, GraphicsUnit.Pixel);

			// Calibrate the baseline with a flat-bottomed capital, and measure the x-height.
			RectangleF h = this.GetRawBounds(face, "H");
			if (h.Height > 0 && SvgTextMath.Abs((h.Bottom / ReferenceSize) - face.BaselineOffset) < 0.15f)
			{
				face.BaselineOffset = h.Bottom / ReferenceSize;
			}

			RectangleF x = this.GetRawBounds(face, "x");
			if (x.Height > 0)
			{
				float xHeight = ((face.BaselineOffset * ReferenceSize) - x.Top) / ReferenceSize;
				if (xHeight > 0.2f && xHeight < 0.9f)
				{
					face.XHeight = xHeight;
				}
			}

			// The font engine falls back to the regular face when the family has no italic: slant it ourselves
			// (CSS synthesizes oblique faces with a 14° slant).
			if ((style & FontStyle.Italic) != 0 && h.Height > 0 && h == this.GetRawBounds(family, style & ~FontStyle.Italic, "H"))
			{
				face.SyntheticSkew = (float)Math.Tan(14.0 * Math.PI / 180.0);
			}
		}
		catch (Exception)
		{
			// Keep the fallback metrics.
		}

		this.faces[(family.CanonicalName, style)] = face;
		return face;
	}

	private RectangleF GetRawBounds(SvgFontFace face, string text) => this.GetRawBounds(face.Family, face.Style, text);

	private RectangleF GetRawBounds(FontFamily family, FontStyle style, string text)
	{
		using var path = new GraphicsPath();
		path.AddString(text, family, (int)style, ReferenceSize, PointF.Empty, this.format);
		PointF[] points = path.PointsView;
		if (points.Length == 0)
		{
			return RectangleF.Empty;
		}

		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		foreach (PointF p in points)
		{
			minX = SvgTextMath.Min(minX, p.X);
			minY = SvgTextMath.Min(minY, p.Y);
			maxX = SvgTextMath.Max(maxX, p.X);
			maxY = SvgTextMath.Max(maxY, p.Y);
		}

		return RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	/// <summary>White space, controls and format characters (joiners, variation selectors) draw nothing by themselves.</summary>
	private static bool IsInvisible(int codePoint)
	{
		if (codePoint > 0xFFFF)
		{
			return codePoint is >= 0xE0000 and <= 0xE0FFF;
		}

		if ((codePoint >= 0xFE00 && codePoint <= 0xFE0F) || codePoint == 0xFEFF)
		{
			return true;
		}

		UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory((char)codePoint);
		return category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
			or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate;
	}

	private static bool SameOutline(SvgGlyphOutline a, SvgGlyphOutline b)
	{
		if (a.Points.Length != b.Points.Length || a.Commands.Length != b.Commands.Length || SvgTextMath.Abs(a.Advance - b.Advance) > 0.01f)
		{
			return false;
		}

		for (int i = 0; i < a.Points.Length; i++)
		{
			if (Vector2.DistanceSquared(a.Points[i], b.Points[i]) > 0.01f)
			{
				return false;
			}
		}

		return true;
	}

	private static bool IsTrailingSpace(char c) => c != '\u00A0' && c != '\u2007' && c != '\u202F' && char.IsWhiteSpace(c);

	private float Measure(SvgFontFace face, string text)
	{
		if (face.MeasureFont is null)
		{
			return text.Length * ReferenceSize * 0.5f;
		}

		if (this.graphics is null)
		{
			this.bitmap = new Bitmap(1, 1);
			this.graphics = Graphics.FromImage(this.bitmap);
			this.graphics.PageUnit = GraphicsUnit.Pixel;
		}

		try
		{
			// Trailing white space is measured separately. SDM honours MeasureTrailingSpaces now, but
			// measuring the whole string moves W3C linking-a-09-b from 0.753 to 1.286 (over its maximum).
			int end = text.Length;
			while (end > 0 && IsTrailingSpace(text[end - 1]))
			{
				end--;
			}

			if (end == text.Length || end == 0)
			{
				return this.graphics.MeasureString(text, face.MeasureFont, PointF.Empty, this.format).Width;
			}

			return this.graphics.MeasureString(text.Substring(0, end), face.MeasureFont, PointF.Empty, this.format).Width
				+ this.graphics.MeasureString(text.Substring(end), face.MeasureFont, PointF.Empty, this.format).Width;
		}
		catch (Exception)
		{
			return 0;
		}
	}
}
