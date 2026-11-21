// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Text: DrawString, MeasureString, MeasureCharacterRanges and StringFormat (alignment, flags, trimming, hotkeys,
/// tabs), text rendering hints, and fonts/families (metrics, styles, units). Uses only the documented font set.
/// </summary>
internal static class TextCases
{
	private const string Sample = "The quick brown fox jumps over the lazy dog";

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		string[] families = { Fonts.Sans, Fonts.Serif, Fonts.Mono };
		float[] sizes = { 8f, 9f, 12f, 20f };
		foreach (string fam in families)
		{
			string f = Util.Slug(fam);
			foreach (float size in sizes)
			{
				list.Add($"text/drawstring-{f}-{Util.N(size)}", 300, 40, c =>
				{
					using var font = new Font(fam, size);
					c.G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
					c.G.DrawString(Sample, font, Brushes.Black, 2, 2);
					c.Record("measure", c.G.MeasureString(Sample, font), 1.5);
				});
			}

			foreach (FontStyle style in new[] { FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic, FontStyle.Underline, FontStyle.Strikeout })
			{
				list.Add($"text/style-{f}-{Util.Slug(style)}", 300, 40, c =>
				{
					using var font = new Font(fam, 14, style);
					c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
					c.G.DrawString("Styled text Hgjy 123", font, Brushes.Black, 2, 2);
					c.Record("measure", c.G.MeasureString("Styled text Hgjy 123", font), 1.5);
					c.Record("style", font.Style);
				});
			}

			list.Add($"text/measure-strings-{f}", c =>
			{
				using var font = new Font(fam, 10);
				string[] texts = { string.Empty, " ", "a", "W", "Wisej", "Hello, World!", "  leading", "trailing  ", "tab\tstop", "line1\nline2", "line1\r\nline2\r\n", "iiiii", "MMMMM", "12345.67", "Ünïcödé àéîõü", "fi fl ffi" };
				for (int i = 0; i < texts.Length; i++)
				{
					c.Record("default." + i, c.G.MeasureString(texts[i], font), 1);
					c.Record("typographic." + i, c.G.MeasureString(texts[i], font, int.MaxValue, StringFormat.GenericTypographic), 1);
				}
			});
			list.Add($"text/measure-wrap-{f}", c =>
			{
				using var font = new Font(fam, 10);
				foreach (int width in new[] { 40, 80, 150, 1000 })
				{
					SizeF s = c.G.MeasureString(Sample, font, width);
					c.Record("w" + width, s, 1.5);
					c.G.MeasureString(Sample, font, new SizeF(width, 1000), StringFormat.GenericDefault, out int chars, out int lines);
					c.Record($"w{width}.chars", chars, 1);
					c.Record($"w{width}.lines", lines);
				}

				c.G.MeasureString(Sample, font, new SizeF(100, 20), StringFormat.GenericDefault, out int c2, out int l2);
				c.Record("clipped.chars", c2, 1);
				c.Record("clipped.lines", l2);
			});
			list.Add($"text/font-metrics-{f}", c =>
			{
				foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic })
				{
					using var font = new Font(fam, 12, style);
					FontFamily ff = font.FontFamily;
					string k = Util.Slug(style);
					c.Record(k + ".em", ff.GetEmHeight(style));
					c.Record(k + ".ascent", ff.GetCellAscent(style));
					c.Record(k + ".descent", ff.GetCellDescent(style));
					c.Record(k + ".linespacing", ff.GetLineSpacing(style));
					c.Record(k + ".height", font.Height);
					c.Record(k + ".getheight", font.GetHeight(), 0.01);
					c.Record(k + ".getheight-g", font.GetHeight(c.G), 0.01);
					c.Record(k + ".getheight-96", font.GetHeight(96), 0.01);
					c.Record(k + ".available", ff.IsStyleAvailable(style));
				}

				using var probe = new Font(fam, 12);
				c.Info("family", probe.FontFamily.Name);
			});
		}

		foreach (StringAlignment h in Util.Values<StringAlignment>())
		{
			foreach (StringAlignment v in Util.Values<StringAlignment>())
			{
				list.Add($"text/align-{Util.Slug(h)}-{Util.Slug(v)}", 200, 80, g =>
				{
					using var font = new Font(Fonts.Sans, 11);
					using var sf = new StringFormat { Alignment = h, LineAlignment = v };
					var rect = new RectangleF(10, 10, 180, 60);
					g.DrawRectangle(Pens.LightGray, 10, 10, 180, 60);
					g.TextRenderingHint = TextRenderingHint.AntiAlias;
					g.DrawString("Aligned text\nsecond line", font, Brushes.Black, rect, sf);
				});
			}
		}

		var flags = new (string Name, StringFormatFlags Flags)[]
		{
			("nowrap", StringFormatFlags.NoWrap),
			("noclip", StringFormatFlags.NoClip),
			("linelimit", StringFormatFlags.LineLimit),
			("vertical", StringFormatFlags.DirectionVertical),
			("rtl", StringFormatFlags.DirectionRightToLeft),
			("measure-trailing", StringFormatFlags.MeasureTrailingSpaces),
			("fitblackbox", StringFormatFlags.FitBlackBox),
			("nofontfallback", StringFormatFlags.NoFontFallback),
			("display-format-control", StringFormatFlags.DisplayFormatControl),
		};
		foreach ((string name, StringFormatFlags fl) in flags)
		{
			list.Add($"text/flags-{name}", 160, 80, c =>
			{
				using var font = new Font(Fonts.Sans, 11);
				using var sf = new StringFormat(fl);
				var rect = new RectangleF(5, 5, 150, 50);
				c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
				c.G.DrawRectangle(Pens.LightGray, 5, 5, 150, 50);
				c.G.DrawString(Sample + "  ", font, Brushes.Black, rect, sf);
				c.Record("measure", c.G.MeasureString(Sample + "  ", font, new SizeF(150, 50), sf), 1.5);
				c.Record("measure-unbounded", c.G.MeasureString("abc  ", font, 1000, sf), 1);
			});
		}

		foreach (StringTrimming t in Util.Values<StringTrimming>())
		{
			list.Add($"text/trimming-{Util.Slug(t)}", 140, 50, c =>
			{
				using var font = new Font(Fonts.Sans, 10);
				using var sf = new StringFormat { Trimming = t };
				var rect = new RectangleF(5, 5, 130, 30);
				c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
				c.G.DrawString(@"C:\Program Files\Wisej\Application\Folder\File.txt is long", font, Brushes.Black, rect, sf);
				c.G.MeasureString(@"C:\Program Files\Wisej\Application\Folder\File.txt is long", font, rect.Size, sf, out int chars, out int lines);
				c.Record("chars", chars, 1);
				c.Record("lines", lines);
			});
			list.Add($"text/trimming-nowrap-{Util.Slug(t)}", 140, 30, g =>
			{
				using var font = new Font(Fonts.Sans, 10);
				using var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = t };
				g.TextRenderingHint = TextRenderingHint.AntiAlias;
				g.DrawString("A single line that is far too long to fit", font, Brushes.Black, new RectangleF(5, 5, 130, 20), sf);
			});
		}

		foreach (HotkeyPrefix hp in Util.Values<HotkeyPrefix>())
		{
			list.Add($"text/hotkey-{Util.Slug(hp)}", 160, 30, c =>
			{
				using var font = new Font(Fonts.Sans, 11);
				using var sf = new StringFormat { HotkeyPrefix = hp };
				c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
				c.G.DrawString("&File && &Edit", font, Brushes.Black, 5, 5, sf);
				c.Record("measure", c.G.MeasureString("&File && &Edit", font, 1000, sf), 1);
			});
		}

		foreach (TextRenderingHint trh in Util.Values<TextRenderingHint>())
		{
			list.Add($"text/hint-{Util.Slug(trh)}", 220, 30, g =>
			{
				using var font = new Font(Fonts.Sans, 10);
				g.TextRenderingHint = trh;
				g.DrawString("Rendering hint: Hamburgefonstiv 0123", font, Brushes.Black, 2, 5);
			});
		}

		list.Add("text/hint-cleartype-on-transparent", 220, 30, c =>
		{
			c.G.Clear(Color.Transparent);
			c.G.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
			using var font = new Font(Fonts.Sans, 10);
			c.G.DrawString("ClearType on transparent", font, Brushes.Black, 2, 5);
		});
		list.Add("text/tabstops", 300, 60, c =>
		{
			using var font = new Font(Fonts.Sans, 10);
			using var sf = new StringFormat();
			Dyn.Call(sf, "SetTabStops", 0f, new[] { 60f, 40f, 80f });
			var args = new object?[] { 0f };
			var stops = (float[])(typeof(StringFormat).GetMethod("GetTabStops")?.Invoke(sf, args) ?? throw new MissingMethodException("StringFormat", "GetTabStops"));
			c.Record("first", (float)args[0]!);
			c.Record("stops", stops);
			c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
			c.G.DrawString("a\tb\tc\td\nlonger text\tx\ty", font, Brushes.Black, new RectangleF(5, 5, 290, 50), sf);
			c.Record("measure", c.G.MeasureString("a\tb\tc\td", font, 1000, sf), 1);
			c.Record("measure-default-tabs", c.G.MeasureString("a\tb\tc\td", font), 1);
		});
		list.Add("text/measure-character-ranges", 300, 60, c =>
		{
			using var font = new Font(Fonts.Sans, 12);
			using var sf = new StringFormat();
			Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges((0, 3), (4, 5), (10, 1), (16, 3)));
			var layout = new RectangleF(5, 5, 290, 50);
			var regions = (Region[])Dyn.Call(c.G, "MeasureCharacterRanges", Sample, font, layout, sf)!;
			c.Record("count", regions.Length);
			for (int i = 0; i < regions.Length; i++)
			{
				c.Record("r" + i, regions[i].GetBounds(c.G), 1.5);
				regions[i].Dispose();
			}

			c.G.DrawString(Sample, font, Brushes.Black, layout, sf);
		});
		list.Add("text/measure-character-ranges-wrapped-centred", 120, 80, c =>
		{
			using var font = new Font(Fonts.Serif, 11);
			using var sf = new StringFormat { Alignment = StringAlignment.Center };
			Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges((4, 5), (20, 10)));
			var layout = new RectangleF(0, 0, 120, 80);
			var regions = (Region[])Dyn.Call(c.G, "MeasureCharacterRanges", Sample, font, layout, sf)!;
			for (int i = 0; i < regions.Length; i++)
			{
				c.Record("r" + i, regions[i].GetBounds(c.G), 1.5);
				c.G.FillRegion(Brushes.Yellow, regions[i]);
			}

			c.G.DrawString(Sample, font, Brushes.Black, layout, sf);
		});
		list.Add("text/measure-character-ranges-errors", c =>
		{
			using var font = new Font(Fonts.Sans, 12);
			using var sf = new StringFormat();
			c.Throws("too-many", () => Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges(Enumerable.Range(0, 40).Select(i => (i, 1)).ToArray())));
			Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges((0, 50)));
			c.Throws("beyond-text", () => Dyn.Call(c.G, "MeasureCharacterRanges", "short", font, new RectangleF(0, 0, 100, 100), sf));
			Dyn.Call(sf, "SetMeasurableCharacterRanges", Ranges());
			c.Try("none", () => ((Region[])Dyn.Call(c.G, "MeasureCharacterRanges", "short", font, new RectangleF(0, 0, 100, 100), sf)!).Length);
		});
		list.Add("text/generic-formats", c =>
		{
			foreach ((string n, StringFormat sf) in new[] { ("default", StringFormat.GenericDefault), ("typographic", StringFormat.GenericTypographic) })
			{
				c.Record(n + ".flags", sf.FormatFlags);
				c.Record(n + ".trimming", sf.Trimming);
				c.Record(n + ".alignment", sf.Alignment);
				c.Record(n + ".hotkey", sf.HotkeyPrefix);
				c.Try(n + ".digitsubst", () => Dyn.Get(sf, "DigitSubstitutionMethod"));
			}

			using var mine = new StringFormat();
			c.Record("new.flags", mine.FormatFlags);
			c.Record("new.trimming", mine.Trimming);
		});
		list.Add("text/drawstring-transforms", 200, 200, g =>
		{
			using var font = new Font(Fonts.Sans, 14);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.TranslateTransform(100, 100);
			for (int i = 0; i < 8; i++)
			{
				g.DrawString("Rotated", font, Brushes.Black, 10, -8);
				g.RotateTransform(45);
			}
		});
		list.Add("text/drawstring-scaled", 200, 100, g =>
		{
			using var font = new Font(Fonts.Serif, 10);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.ScaleTransform(2.5f, 1.5f);
			g.DrawString("Scaled", font, Brushes.Black, 2, 2);
			g.ResetTransform();
			g.ScaleTransform(0.5f, 2f);
			using var sf = new StringFormat { Alignment = StringAlignment.Far };
			g.DrawString("Far aligned", font, Brushes.Black, new RectangleF(0, 20, 200, 20), sf);
		});
		list.Add("text/drawstring-centred-rotate-90", 200, 200, g =>
		{
			using var font = new Font(Fonts.Sans, 12);
			using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Centred", font, Brushes.Black, new RectangleF(0, 0, 200, 40), sf);
			g.TranslateTransform(100, 100);
			g.RotateTransform(90);
			g.DrawString("Centred", font, Brushes.Black, new RectangleF(-100, -20, 200, 40), sf);
		});
		list.Add("text/drawstring-brushes", 300, 60, g =>
		{
			using var font = new Font(Fonts.Sans, 28, FontStyle.Bold);
			using var lg = new LinearGradientBrush(new Rectangle(0, 0, 300, 60), Color.Red, Color.Blue, 0f);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Gradient", font, lg, 0, 5);
			using var hb = new HatchBrush(HatchStyle.Cross, Color.Black, Color.Yellow);
			g.DrawString("Hatch", font, hb, 160, 5);
		});
		list.Add("text/drawstring-alpha-color", 200, 40, g =>
		{
			g.FillRectangle(Brushes.Navy, 0, 0, 100, 40);
			using var font = new Font(Fonts.Sans, 16);
			using var b = new SolidBrush(Color.FromArgb(128, 255, 128, 0));
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Half alpha text", font, b, 5, 8);
		});
		list.Add("text/drawstring-empty-and-null", c =>
		{
			using var font = new Font(Fonts.Sans, 10);
			c.Throws("empty", () => c.G.DrawString(string.Empty, font, Brushes.Black, 0, 0));
			c.Throws("null-text", () => c.G.DrawString(null, font, Brushes.Black, 0, 0));
			c.Throws("null-font", () => c.G.DrawString("x", null!, Brushes.Black, 0, 0));
			c.Throws("null-brush", () => c.G.DrawString("x", font, null!, 0, 0));
			c.Record("measure-empty", c.G.MeasureString(string.Empty, font), 0.5);
			c.Record("measure-null", c.G.MeasureString(null, font), 0.5);
		});
		list.Add("text/drawstring-zero-rect", 100, 40, g =>
		{
			using var font = new Font(Fonts.Sans, 10);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("No layout box", font, Brushes.Black, new RectangleF(5, 5, 0, 0));
			g.DrawString("Width only", font, Brushes.Black, new RectangleF(5, 20, 50, 0));
		});
		list.Add("text/multiline-linespacing", 200, 120, g =>
		{
			using var font = new Font(Fonts.Serif, 12);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Line one\nLine two\n\nLine four after blank\r\nLine five", font, Brushes.Black, 5, 5);
		});
		list.Add("text/unicode-fallback", 300, 40, g =>
		{
			using var font = new Font(Fonts.Sans, 14);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Ωμέγα Ж ✓ € → ½ ©", font, Brushes.Black, 5, 5);
		});
		list.Add("text/units", c =>
		{
			foreach (GraphicsUnit unit in new[] { GraphicsUnit.Pixel, GraphicsUnit.Point, GraphicsUnit.Inch, GraphicsUnit.Millimeter, GraphicsUnit.Document, GraphicsUnit.World })
			{
				float size = unit switch { GraphicsUnit.Inch => 0.25f, GraphicsUnit.Millimeter => 5f, GraphicsUnit.Document => 60f, _ => 16f };
				string k = Util.Slug(unit);
				using var font = new Font(Fonts.Sans, size, FontStyle.Regular, unit);
				c.Record(k + ".sizeInPoints", font.SizeInPoints, 0.01);
				c.Record(k + ".height", font.Height);
				c.Record(k + ".getheight", font.GetHeight(c.G), 0.01);
				c.Record(k + ".measure", c.G.MeasureString("Units", font), 1);
			}

			c.Throws("display-unit", () => new Font(Fonts.Sans, 10, FontStyle.Regular, GraphicsUnit.Display));
		});
		list.Add("text/drawstring-pageunit-point", 200, 80, c =>
		{
			c.G.PageUnit = GraphicsUnit.Point;
			using var font = new Font(Fonts.Sans, 12);
			c.G.TextRenderingHint = TextRenderingHint.AntiAlias;
			c.G.DrawString("Page unit point", font, Brushes.Black, 5, 5);
			c.Record("measure", c.G.MeasureString("Page unit point", font), 1);
		});
		list.Add("text/font-props", c =>
		{
			using var font = new Font(Fonts.Sans, 10.5f, FontStyle.Bold | FontStyle.Underline);
			c.Record("size", font.Size);
			c.Record("unit", font.Unit);
			c.Record("bold", font.Bold);
			c.Record("italic", font.Italic);
			c.Record("underline", font.Underline);
			c.Record("name-is-requested", font.Name == Fonts.Sans);
			c.Info("name", font.Name);
			c.Info("tostring", font.ToString());
			c.Record("originalName", font.OriginalFontName);
			c.Record("gdiCharSet", font.GdiCharSet);
			c.Record("systemFont", font.IsSystemFont);
			using var same = new Font(Fonts.Sans, 10.5f, FontStyle.Bold | FontStyle.Underline);
			c.Record("equals", font.Equals(same));
			using var derived = new Font(font, FontStyle.Italic);
			c.Record("derived.style", derived.Style);
			c.Record("derived.size", derived.Size);
			using var clone = (Font)font.Clone();
			c.Record("clone.equals", clone.Equals(font));
			c.Throws("size-zero", () => new Font(Fonts.Sans, 0));
			c.Throws("size-negative", () => new Font(Fonts.Sans, -3));
			c.Throws("size-nan", () => new Font(Fonts.Sans, float.NaN));
		});
		list.Add("text/font-fallback-unknown-family", c =>
		{
			using var font = new Font("No Such Family 12345", 10);
			c.Info("resolved", font.FontFamily.Name);
			c.Record("name", font.Name);
			c.Record("originalName", font.OriginalFontName);
			c.Throws("family-ctor", () => new FontFamily("No Such Family 12345"));
		});
		list.Add("text/generic-families", c =>
		{
			c.Info("sans", FontFamily.GenericSansSerif.Name);
			c.Info("serif", FontFamily.GenericSerif.Name);
			c.Info("mono", FontFamily.GenericMonospace.Name);
			using var f = new Font(FontFamily.GenericSansSerif, 10);
			c.Record("height", f.Height, 1);
			c.Record("families.nonempty", FontFamily.Families.Length > 0);
			using var installed = new InstalledFontCollection();
			c.Record("installed.nonempty", installed.Families.Length > 0);
		});
		list.Add("text/private-font-collection-empty", c =>
		{
			using var pfc = new PrivateFontCollection();
			c.Record("count", pfc.Families.Length);
			c.Throws("add-missing", () => pfc.AddFontFile("/nonexistent/font.ttf"));
		});
		list.Add("text/addstring-vs-drawstring", 300, 80, g =>
		{
			using var font = new Font(Fonts.Serif, 24);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Glyphs", font, Brushes.Black, 5, 5);
			using var p = new GraphicsPath();
			p.AddString("Glyphs", font.FontFamily, (int)font.Style, g.DpiY * font.SizeInPoints / 72, new PointF(150, 5), StringFormat.GenericDefault);
			g.FillPath(Brushes.Black, p);
		});
		list.Add("text/measure-sizes-sweep", c =>
		{
			for (int size = 6; size <= 36; size += 2)
			{
				using var font = new Font(Fonts.Sans, size);
				c.Record("s" + size, c.G.MeasureString("Wisej.NET", font), 1);
				c.Record("h" + size, font.Height);
			}
		});
	}

	private static Array Ranges(params (int First, int Length)[] ranges)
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
