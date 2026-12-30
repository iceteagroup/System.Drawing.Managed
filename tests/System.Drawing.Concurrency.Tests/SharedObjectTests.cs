// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Svg.Filters;
using System.Drawing.Text;
using System.Reflection;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>Objects that GDI+ lets several threads share, and the process-wide caches behind them.</summary>
public class SharedObjectTests
{
	[Fact]
	public void StockBrushesAndPensCannotBeChangedOrDisposed()
	{
		Assert.Throws<ArgumentException>(() => ((SolidBrush)Brushes.Red).Color = Color.Blue);
		Assert.Throws<ArgumentException>(() => Pens.Red.Width = 5);
		Assert.Throws<ArgumentException>(() => Pens.Red.Color = Color.Blue);

		// System.Drawing.Common refuses to dispose a stock brush or pen (ArgumentException); it stays usable.
		Assert.Throws<ArgumentException>(Brushes.Red.Dispose);
		Assert.Throws<ArgumentException>(Pens.Red.Dispose);
		Assert.Equal(Color.Red.ToArgb(), ((SolidBrush)Brushes.Red).Color.ToArgb());
		Assert.Equal(1f, Pens.Red.Width);
	}

	[Fact]
	public void ChangingAReturnedDashPatternDoesNotChangeOtherPens()
	{
		using Pen first = new(Color.Black) { DashStyle = DashStyle.Dash };
		float[] pattern = first.DashPattern;
		pattern[0] = 42;
		Assert.Equal(3f, first.DashPattern[0]);

		using Pen second = new(Color.Black) { DashStyle = DashStyle.Dash };
		Assert.Equal(new[] { 3f, 1f }, second.DashPattern);

		float[] custom = [2f, 2f];
		second.DashPattern = custom;
		custom[0] = 50;
		Assert.Equal(2f, second.DashPattern[0]);
	}

	[Fact]
	public void DashPatternNullOrEmptyIsRejected()
	{
		// GDI+ InvalidParameter; the pen keeps its pattern.
		using Pen pen = new(Color.Black) { DashStyle = DashStyle.Dot };
		Assert.Throws<ArgumentException>(() => pen.DashPattern = null!);
		Assert.Throws<ArgumentException>(() => pen.DashPattern = []);
		Assert.Equal(DashStyle.Dot, pen.DashStyle);
		Assert.Equal(new[] { 1f, 1f }, pen.DashPattern);
	}

	[Fact]
	public void GradientBrushArraysAreCopiedInAndOut()
	{
		// As GDI+, a gradient brush never shares an array with its caller.
		using LinearGradientBrush linear = new(new Rectangle(0, 0, 10, 10), Color.Red, Color.Blue, 0f);
		Color[] linearColors = linear.LinearColors;
		linearColors[0] = Color.Lime;
		Assert.Equal(Color.Red.ToArgb(), linear.LinearColors[0].ToArgb());
		Color[] newColors = [Color.Black, Color.White];
		linear.LinearColors = newColors;
		newColors[0] = Color.Lime;
		Assert.Equal(Color.Black.ToArgb(), linear.LinearColors[0].ToArgb());

		Blend blend = new() { Factors = [0f, 0.5f, 1f], Positions = [0f, 0.5f, 1f] };
		linear.Blend = blend;
		blend.Factors[1] = 0.9f;
		Assert.Equal(0.5f, linear.Blend.Factors[1]);
		linear.Blend.Factors[1] = 0.9f;
		linear.Blend.Positions[1] = 0.9f;
		Assert.Equal(0.5f, linear.Blend.Factors[1]);
		Assert.Equal(0.5f, linear.Blend.Positions[1]);
		Assert.NotSame(linear.Blend, linear.Blend);

		ColorBlend colors = new() { Colors = [Color.Red, Color.Green, Color.Blue], Positions = [0f, 0.5f, 1f] };
		linear.InterpolationColors = colors;
		colors.Colors[1] = Color.Lime;
		colors.Positions[1] = 0.9f;
		Assert.Equal(Color.Green.ToArgb(), linear.InterpolationColors!.Colors[1].ToArgb());
		linear.InterpolationColors!.Positions[1] = 0.9f;
		Assert.Equal(0.5f, linear.InterpolationColors!.Positions[1]);

		using GraphicsPath path = new();
		path.AddRectangle(new Rectangle(0, 0, 10, 10));
		using PathGradientBrush radial = new(path);
		Color[] surround = [Color.Red, Color.Blue];
		radial.SurroundColors = surround;
		surround[0] = Color.Lime;
		Assert.Equal(Color.Red.ToArgb(), radial.SurroundColors[0].ToArgb());
		radial.SurroundColors[1] = Color.Lime;
		Assert.Equal(Color.Blue.ToArgb(), radial.SurroundColors[1].ToArgb());

		radial.Blend = blend;
		blend.Factors[0] = 0.25f;
		Assert.Equal(0f, radial.Blend.Factors[0]);
		radial.Blend.Factors[0] = 0.25f;
		Assert.Equal(0f, radial.Blend.Factors[0]);

		radial.InterpolationColors = colors;
		colors.Colors[0] = Color.Black;
		Assert.Equal(Color.Red.ToArgb(), radial.InterpolationColors!.Colors[0].ToArgb());
		radial.InterpolationColors!.Colors[0] = Color.Black;
		Assert.Equal(Color.Red.ToArgb(), radial.InterpolationColors!.Colors[0].ToArgb());
	}

	[Fact]
	public void LinearGradientBrushValidatesBlendsLikeGdiPlus()
	{
		// The corpus case brushes/linear-interpolation-invalid (GDI+ goldens); the brush keeps its blend.
		using LinearGradientBrush brush = new(new Rectangle(0, 0, 10, 10), Color.Red, Color.Blue, 0f);
		float[] factors = brush.Blend.Factors;
#if NET9_0_OR_GREATER
		Assert.Throws<ArgumentException>(() => brush.Blend = new Blend { Factors = [0f, 1f], Positions = [0f] });
#else
		Assert.Throws<ArgumentOutOfRangeException>(() => brush.Blend = new Blend { Factors = [0f, 1f], Positions = [0f] });
#endif
		Assert.Throws<ArgumentException>(() => brush.InterpolationColors = new ColorBlend { Colors = [Color.Red, Color.Blue], Positions = [0.1f, 1f] });
		Assert.Throws<ArgumentException>(() => brush.InterpolationColors = new ColorBlend { Colors = [Color.Red], Positions = [0f] });
		Assert.Throws<ArgumentException>(() => brush.InterpolationColors = new ColorBlend { Colors = [Color.Red, Color.Blue], Positions = [0f, 0.5f, 1f] });
		Assert.Equal(factors, brush.Blend.Factors);
		Assert.Null(brush.InterpolationColors);
	}

	[Fact]
	public void FontScriptMapStaysADictionaryAndHandsOutCopies()
	{
		// Binary compatibility with 4.2: Map is the public static readonly Dictionary field.
		// GetFallbackList returns a copy, so a caller cannot change the fallback fonts of every thread.
		FieldInfo map = typeof(FontScriptMap).GetField(nameof(FontScriptMap.Map), BindingFlags.Public | BindingFlags.Static)!;
		Assert.NotNull(map);
		Assert.Equal(typeof(Dictionary<ScriptClass, string[]>), map.FieldType);
		Assert.True(map.IsInitOnly);

		string[] list = FontScriptMap.GetFallbackList(ScriptClass.Han);
		string first = list[0];
		list[0] = "Not A Font";
		Assert.Equal(first, FontScriptMap.GetFallbackList(ScriptClass.Han)[0]);
		Assert.Equal(first, FontScriptMap.Map[ScriptClass.Han][0]);
		Assert.NotSame(FontScriptMap.GetFallbackList(ScriptClass.Han), FontScriptMap.GetFallbackList(ScriptClass.Han));
	}

	[Fact]
	public void FontScriptMapNullEntriesDoNotBreakTheTextLayout()
	{
		// A null list falls back to the generic list; a null name is skipped.
		// Gothic is used by no other test, and its fallback chain is built (and cached) once, here.
		string[] saved = FontScriptMap.Map[ScriptClass.Gothic];
		try
		{
			FontScriptMap.Map[ScriptClass.Gothic] = null!;
			Assert.NotEmpty(FontScriptMap.GetFallbackList(ScriptClass.Gothic));

			FontScriptMap.Map[ScriptClass.Gothic] = [null!, .. saved];
			using Font font = new("DejaVu Sans", 12f);
			TestInputs.OnThreads(8, t =>
			{
				using Bitmap bitmap = new(60, 20);
				using Graphics g = Graphics.FromImage(bitmap);
				for (int i = 0; i < 20; i++)
				{
					g.DrawString("a\U00010330\U00010331 " + t, font, Brushes.Black, 0, 0);
					Assert.True(g.MeasureString("\U00010332" + i, font).Width > 0);
				}
			});
		}
		finally
		{
			FontScriptMap.Map[ScriptClass.Gothic] = saved;
		}
	}

	[Fact]
	public void TextureBrushClonesConfiguredOnSeveralThreadsDrawIndependently()
	{
		using Bitmap texture = WorkloadInputs.CreatePhoto(16, 16, 5);
		using TextureBrush shared = new(texture);
		ulong[] reference = new ulong[4];
		for (int mode = 0; mode < 4; mode++)
		{
			reference[mode] = DrawWithClone(shared, (WrapMode)mode);
		}

		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < 40; i++)
			{
				int mode = (i + t) % 4;
				Assert.Equal(reference[mode], DrawWithClone(shared, (WrapMode)mode));
			}
		});
	}

	[Fact]
	public void SharedFontFamilyAndFontAreSafeToReadConcurrently()
	{
		using FontFamily family = new(TestFamilies.WideSans);
		using Font font = new(family, 12f);
		using Bitmap bitmap = new(1, 1);
		float lineSpacing = family.GetLineSpacing(FontStyle.Bold);
		bool italic = family.IsStyleAvailable(FontStyle.Italic);
		SizeF size;
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			size = g.MeasureString(WorkloadInputs.Texts[2], font);
		}

		TestInputs.OnThreads(16, t =>
		{
			using Bitmap own = new(1, 1);
			using Graphics g = Graphics.FromImage(own);
			for (int i = 0; i < 200; i++)
			{
				Assert.Equal(lineSpacing, family.GetLineSpacing(FontStyle.Bold));
				Assert.Equal(size, g.MeasureString(WorkloadInputs.Texts[2], font));
				Assert.Equal(italic, family.IsStyleAvailable(FontStyle.Italic));
			}
		});
	}

	[SkippableFact]
	public void FontIndexLookupsWhileFacesAreAddedNeverFail()
	{
		string? path = new[] { "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "C:/Windows/Fonts/arial.ttf" }.FirstOrDefault(File.Exists);
		if (path == null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadFile(path);
		FontCollectionIndex index = new();
		index.Add(faces);
		string family = faces[0].FamilyName;
		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < 500; i++)
			{
				if (t == 0)
				{
					index.Add(faces);
				}
				else
				{
					Assert.NotNull(index.Match(family, FontStyleFlags.Bold));
					Assert.NotEmpty(index.FamilyNames);
				}
			}
		});
	}

	[Fact]
	public void GlyphOutlineCacheIsBoundedAndConsistentUnderConcurrentUse()
	{
		// A TrueType font of the system: DejaVu Sans on Linux, Arial on Windows.
		Assert.True(File.Exists(TestFamilies.WideSansFile), $"The test font {TestFamilies.WideSansFile} is missing (DejaVu Sans on Linux: fonts-dejavu-core; arial.ttf in the Fonts folder on Windows).");
		IReadOnlyList<FontFaceInfo> infos = FontInfoReader.ReadFile(TestFamilies.WideSansFile);
		Assert.True(infos.Count > 0, $"{TestFamilies.WideSansFile} has no readable font face.");
		OpenTypeFace face = infos[0].LoadFace();

		// A small cache: entries are evicted all the time. Another thread can evict an entry between two lookups of
		// one thread (a shard holds about 100 outlines and seven threads insert into it), and the second lookup then
		// decodes the glyph again: a new instance with the same outline, not the same instance.
		GlyphOutlineCache cache = new(2 << 20);
		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < 3000; i++)
			{
				int glyph = ((i * 13) + t) % face.GlyphCount;
				GlyphOutline a = cache.Get(face, glyph, 10 + (i % 30), out _);
				GlyphOutline b = cache.Get(face, glyph, 10 + (i % 30), out _);
				Assert.True(ReferenceEquals(a, b) || SameOutline(a, b), $"glyph {glyph} at {10 + (i % 30)} px");
			}
		});

		Assert.True(cache.SizeBytes <= (2 << 20) + (64 * 1024), cache.SizeBytes.ToString());
		Assert.Equal(8 * 3000 * 2, cache.Hits + cache.Misses);

		// A cache that holds every outline of the run: nothing is evicted, so every lookup after the first one of a key,
		// on any thread, returns the instance that was cached first.
		GlyphOutlineCache large = new(256L << 20);
		GlyphOutline[,] first = new GlyphOutline[8, 500];
		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < 500; i++)
			{
				first[t, i] = large.Get(face, i % 100, 10 + (i % 5), out _);
				Assert.Same(first[t, i], large.Get(face, i % 100, 10 + (i % 5), out _));
			}
		});

		for (int i = 0; i < 500; i++)
		{
			GlyphOutline cached = large.Get(face, i % 100, 10 + (i % 5), out _);
			for (int t = 0; t < 8; t++)
			{
				Assert.Same(cached, first[t, i]);
			}
		}

		// 100 keys: the size (i % 5) follows from the glyph (i % 100).
		Assert.Equal(100, large.Count);

		static bool SameOutline(GlyphOutline a, GlyphOutline b) =>
			a.Verbs.SequenceEqual(b.Verbs) && a.Points.SequenceEqual(b.Points) && a.Bounds == b.Bounds;
	}

	[SkippableTheory]
	[InlineData("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf")]
	[InlineData("/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf")]
	[InlineData("/usr/share/fonts/opentype/unifont/unifont_sample.otf")]
	public void OneParsedFaceDecodesOutlinesOnManyThreads(string path)
	{
		// Released 4.2 shares a hinting interpreter per font and fails here; the engine must keep all
		// decoding state (glyf points, CFF charstring interpreter, outline builder) per call or per thread.
		if (!File.Exists(path))
		{
			throw new SkipException("The font of the test is not installed.");
		}

		OpenTypeFace face = FontFile.Load(path).GetFace(0);
		int count = Math.Min(face.GlyphCount, 1500);
		string[] reference = new string[count];
		for (int g = 0; g < count; g++)
		{
			reference[g] = Describe(face.GetGlyphOutline(g));
		}

		TestInputs.OnThreads(16, t =>
		{
			for (int i = 0; i < count; i++)
			{
				int g = ((i * 7) + (t * 101)) % count;
				Assert.Equal(reference[g], Describe(face.GetGlyphOutline(g)));
				_ = face.Kern;
				_ = face.Gpos;
				_ = face.Gsub;
			}
		});

		static string Describe(GlyphOutline outline)
		{
			System.Text.StringBuilder sb = new();
			foreach (PointF p in outline.Points)
			{
				sb.Append(p.X).Append(',').Append(p.Y).Append(';');
			}

			return sb.ToString();
		}
	}

	[Fact]
	public void NestedParallelLoopsRunOnTheCallingThread()
	{
		int[] owner = new int[64];
		ParallelRows.For(0, 4, 1 << 20, outer =>
		{
			int caller = Environment.CurrentManagedThreadId;
			ParallelRows.For(0, 16, 1 << 20, inner => owner[(outer * 16) + inner] = Environment.CurrentManagedThreadId == caller ? 1 : 2);
		});

		Assert.All(owner, o => Assert.Equal(1, o));
	}

	[Fact]
	public void SharedSvgDocumentRendersConcurrently()
	{
		WorkloadInputs inputs = TestInputs.Inputs;
		ulong reference;
		using (Bitmap bitmap = inputs.SharedSvg.ToBitmap(240))
		{
			reference = WorkloadInputs.HashPixels(bitmap);
		}

		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < 3; i++)
			{
				using Bitmap bitmap = inputs.SharedSvg.ToBitmap(240);
				Assert.Equal(reference, WorkloadInputs.HashPixels(bitmap));
			}
		});
	}

	[Fact]
	public void SharedBitmapIsDrawnByManyThreads()
	{
		using Bitmap source = WorkloadInputs.CreatePhoto(200, 150, 9);
		ulong reference = Draw(source);
		TestInputs.OnThreads(16, t =>
		{
			for (int i = 0; i < 20; i++)
			{
				Assert.Equal(reference, Draw(source));
			}
		});

		static ulong Draw(Bitmap source)
		{
			using Bitmap target = new(120, 90, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(target))
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.DrawImage(source, new Rectangle(0, 0, 120, 90));
			}

			return WorkloadInputs.HashPixels(target);
		}
	}

	private static ulong DrawWithClone(TextureBrush shared, WrapMode mode)
	{
		using TextureBrush brush = (TextureBrush)shared.Clone();
		brush.WrapMode = mode;
		brush.ScaleTransform(1.5f, 1.5f);
		using Bitmap bitmap = new(64, 64, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.FillRectangle(brush, 0, 0, 64, 64);
		}

		return WorkloadInputs.HashPixels(bitmap);
	}
}
