// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Text.OpenType;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>Stopwatch micro benchmarks; they print their numbers and stay well under a second each.</summary>
[Trait("Category", "Benchmark")]
public class FontBenchmarks
{
	private readonly ITestOutputHelper output;

	public FontBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void IndexAllInstalledFonts()
	{
		IReadOnlyList<string> dirs = FontDirectories.GetSystemDirectories();
		var sw = Stopwatch.StartNew();
		int files = FontDirectories.EnumerateFontFiles(dirs).Count();
		long enumerate = sw.ElapsedMilliseconds;
		sw.Restart();
		FontCollectionIndex index = SystemFonts.Build(dirs);
		long build = sw.ElapsedMilliseconds;
		sw.Restart();
		_ = index.Match("DejaVu Sans", FontStyleFlags.Bold);
		_ = index.Match("Liberation Serif", FontStyleFlags.Italic);
		long match = sw.ElapsedTicks * 1_000_000 / Stopwatch.Frequency;
		this.output.WriteLine($"Index: {files} files, {index.Faces.Count} faces, {index.FamilyNames.Count} families; enumerate {enumerate} ms, index {build} ms, first two matches {match} us");
	}

	[SkippableTheory]
	[InlineData("DejaVuSans.ttf")]
	[InlineData("Inter-Regular.otf")]
	public void Extract10000GlyphOutlines(string name)
	{
		string? path = TestFonts.Find(name);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var sw = Stopwatch.StartNew();
		OpenTypeFace face = FontFile.Load(path).GetFace(0);
		long load = sw.ElapsedTicks * 1000 / Stopwatch.Frequency;

		// Warm up the JIT on a few glyphs, then decode 10,000 outlines without the cache.
		for (int g = 0; g < 50; g++)
		{
			face.GetGlyphOutline(g);
		}

		sw.Restart();
		long points = 0;
		for (int i = 0; i < 10_000; i++)
		{
			points += face.GetGlyphOutline(i % face.GlyphCount).Points.Length;
		}

		double decode = sw.Elapsed.TotalMilliseconds;

		var cache = new GlyphOutlineCache();
		sw.Restart();
		for (int i = 0; i < 10_000; i++)
		{
			cache.Get(face, i % 400, 16, out _);
		}

		double cached = sw.Elapsed.TotalMilliseconds;

		sw.Restart();
		int sum = 0;
		for (int i = 0; i < 1_000_000; i++)
		{
			sum += face.GetGlyphIndex(32 + (i % 0x2000));
		}

		double cmap = sw.Elapsed.TotalMilliseconds;
		this.output.WriteLine($"{name}: load {load} ms; 10,000 outlines {decode:0.0} ms ({points} points, {10_000 / decode * 1000:0} glyphs/s); 10,000 cached (400 distinct, 16 px) {cached:0.0} ms; 1M cmap lookups {cmap:0.0} ms");
		Assert.True(points > 0 && sum > 0);
	}
}
