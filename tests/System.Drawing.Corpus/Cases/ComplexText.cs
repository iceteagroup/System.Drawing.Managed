// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Complex scripts: Arabic (joining forms, ligatures, right-to-left, Arabic-Indic digits), Hebrew (right-to-left,
/// points) and Devanagari (conjuncts, reph, pre-base matra). Drawn with the Noto fonts in <c>Cases/Fonts</c>, loaded
/// through <see cref="PrivateFontCollection"/>, so GDI+ and SDM use the same font files and the comparison measures
/// shaping, bidi and layout. Ids are under <c>text/complex-</c> (the text area threshold applies).
/// </summary>
internal static class ComplexTextCases
{
	private static readonly Lazy<PrivateFontCollection> Collection = new(Load);

	private static readonly (string Name, string File, string Short, string Long)[] Scripts =
	{
		("arabic", "NotoSansArabic-Regular.ttf", "مرحبا بالعالم ١٢٣", "السلام عليكم ورحمة الله وبركاته، هذا نص عربي طويل لاختبار التفاف الأسطر في المستطيل"),
		("hebrew", "NotoSansHebrew-Regular.ttf", "שָׁלוֹם עוֹלָם", "שלום עולם, זהו טקסט עברי ארוך כדי לבדוק את גלישת השורות בתוך המלבן"),
		("devanagari", "NotoSansDevanagari-Regular.ttf", "नमस्ते क्षत्रिय धर्म कि", "यह एक लंबा हिंदी पाठ है जो आयत के भीतर पंक्तियों के लपेटने की जाँच करता है"),
	};

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		foreach (var (name, file, shortText, longText) in Scripts)
		{
			foreach (float size in new[] { 12f, 20f })
			{
				list.Add($"text/complex-{name}-drawstring-{Util.N(size)}", 320, 50, c =>
				{
					using var font = Font(file, size);
					c.Info("family", font.FontFamily.Name);
					c.G.DrawString(shortText, font, Brushes.Black, 4, 4);
					c.Record("measure", c.G.MeasureString(shortText, font), 1.5);
					c.Record("measure-typographic", c.G.MeasureString(shortText, font, int.MaxValue, StringFormat.GenericTypographic), 1.5);
				});
			}

			list.Add($"text/complex-{name}-antialias", 320, 50, c =>
			{
				using var font = Font(file, 18);
				c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
				c.G.DrawString(shortText, font, Brushes.Black, 4, 4);
			});

			list.Add($"text/complex-{name}-rtl", 320, 50, c =>
			{
				using var font = Font(file, 16);
				using var sf = new StringFormat(StringFormatFlags.DirectionRightToLeft);
				var rect = new RectangleF(4, 4, 312, 42);
				c.G.DrawRectangle(Pens.LightGray, Rectangle.Round(rect));
				c.G.DrawString(shortText, font, Brushes.Black, rect, sf);
				c.Record("measure", c.G.MeasureString(shortText, font, new SizeF(312, 42), sf), 1.5);
			});

			list.Add($"text/complex-{name}-align", 320, 120, c =>
			{
				using var font = Font(file, 14);
				int y = 2;
				foreach (StringAlignment a in new[] { StringAlignment.Near, StringAlignment.Center, StringAlignment.Far })
				{
					using var sf = new StringFormat { Alignment = a };
					var rect = new RectangleF(4, y, 312, 36);
					c.G.DrawRectangle(Pens.LightGray, Rectangle.Round(rect));
					c.G.DrawString(shortText, font, Brushes.Black, rect, sf);
					y += 39;
				}
			});

			list.Add($"text/complex-{name}-wrap", 200, 160, c =>
			{
				using var font = Font(file, 12);
				var rect = new RectangleF(4, 4, 192, 152);
				c.G.DrawRectangle(Pens.LightGray, Rectangle.Round(rect));
				c.G.DrawString(longText, font, Brushes.Black, rect);
				c.G.MeasureString(longText, font, rect.Size, StringFormat.GenericDefault, out int chars, out int lines);
				c.Record("chars", chars, 2);
				c.Record("lines", lines, 0);
				c.Record("measure", c.G.MeasureString(longText, font, 192), 1.5);
			});

			list.Add($"text/complex-{name}-wrap-rtl", 200, 160, c =>
			{
				using var font = Font(file, 12);
				using var sf = new StringFormat(StringFormatFlags.DirectionRightToLeft);
				var rect = new RectangleF(4, 4, 192, 152);
				c.G.DrawRectangle(Pens.LightGray, Rectangle.Round(rect));
				c.G.DrawString(longText, font, Brushes.Black, rect, sf);
				c.G.MeasureString(longText, font, rect.Size, sf, out int chars, out int lines);
				c.Record("chars", chars, 2);
				c.Record("lines", lines, 0);
			});

			list.Add($"text/complex-{name}-character-ranges", 320, 50, c =>
			{
				using var font = Font(file, 16);
				using var sf = new StringFormat();
				var words = WordRanges(shortText);
				Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges(words));
				var layout = new RectangleF(4, 4, 312, 42);
				var regions = (Region[])Dyn.Call(c.G, "MeasureCharacterRanges", shortText, font, layout, sf)!;
				c.Record("count", regions.Length);
				for (int i = 0; i < regions.Length; i++)
				{
					RectangleF r = regions[i].GetBounds(c.G);
					c.Record("r" + i, r, 2);
					c.G.FillRectangle(Brushes.LightYellow, r);
					regions[i].Dispose();
				}

				c.G.DrawString(shortText, font, Brushes.Black, layout, sf);
			});

			list.Add($"text/complex-{name}-path", 320, 60, c =>
			{
				using var family = Family(file);
				using var path = new GraphicsPath();
				path.AddString(shortText, family, (int)FontStyle.Regular, 26, new PointF(4, 4), StringFormat.GenericDefault);
				c.G.SmoothingMode = SmoothingMode.AntiAlias;
				c.G.FillPath(Brushes.Black, path);
				c.Record("bounds", path.GetBounds(), 2);
			});
		}

		list.Add("text/complex-arabic-joining", 320, 50, c =>
		{
			// One letter in its isolated, initial, medial and final forms, and the lam-alef ligature.
			using var font = Font("NotoSansArabic-Regular.ttf", 20);
			const string text = "ب بب ببب لا";
			c.G.DrawString(text, font, Brushes.Black, 4, 4);
			c.Record("measure", c.G.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic), 1.5);
		});

		list.Add("text/complex-hebrew-points", 320, 50, c =>
		{
			// Points (niqqud) and a dagesh attached to their base letters.
			using var font = Font("NotoSansHebrew-Regular.ttf", 24);
			const string text = "בְּרֵאשִׁית";
			c.G.DrawString(text, font, Brushes.Black, 4, 4);
			c.Record("measure", c.G.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic), 1.5);
		});

		list.Add("text/complex-devanagari-clusters", 320, 50, c =>
		{
			// Pre-base i-matra, reph, half forms and a conjunct.
			using var font = Font("NotoSansDevanagari-Regular.ttf", 22);
			const string text = "कि र्क स्त क्ष श्र";
			c.G.DrawString(text, font, Brushes.Black, 4, 4);
			c.Record("measure", c.G.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic), 1.5);
		});
	}

	private static Font Font(string file, float size) => new(Family(file), size);

	private static FontFamily Family(string file)
	{
		string name = file switch
		{
			"NotoSansArabic-Regular.ttf" => "Noto Sans Arabic",
			"NotoSansHebrew-Regular.ttf" => "Noto Sans Hebrew",
			_ => "Noto Sans Devanagari",
		};
		return new FontFamily(name, Collection.Value);
	}

	private static PrivateFontCollection Load()
	{
		// Files, not memory fonts: GDI+ only uses memory fonts for drawing when they are also registered with GDI.
		string dir = Path.Combine(Path.GetTempPath(), "drawing-corpus-fonts");
		Directory.CreateDirectory(dir);
		var pfc = new PrivateFontCollection();
		foreach (var (_, file, _, _) in Scripts)
		{
			string path = Path.Combine(dir, file);
			using (Stream source = typeof(ComplexTextCases).Assembly.GetManifestResourceStream("DrawingCorpus.Fonts." + file)
				?? throw new InvalidOperationException("Missing embedded font " + file))
			{
				if (!File.Exists(path) || new FileInfo(path).Length != source.Length)
				{
					using FileStream target = File.Create(path);
					source.CopyTo(target);
				}
			}

			pfc.AddFontFile(path);
		}

		return pfc;
	}

	private static (int First, int Length)[] WordRanges(string text)
	{
		var ranges = new List<(int, int)>();
		int start = 0;
		for (int i = 0; i <= text.Length; i++)
		{
			if (i == text.Length || text[i] == ' ')
			{
				if (i > start)
				{
					ranges.Add((start, i - start));
				}

				start = i + 1;
			}
		}

		return ranges.ToArray();
	}

	private static Array Ranges((int First, int Length)[] ranges)
	{
		Type type = Dyn.Type("System.Drawing.CharacterRange");
		var array = Array.CreateInstance(type, ranges.Length);
		for (int i = 0; i < ranges.Length; i++)
		{
			array.SetValue(Dyn.New("System.Drawing.CharacterRange", ranges[i].First, ranges[i].Length), i);
		}

		return array;
	}
}
