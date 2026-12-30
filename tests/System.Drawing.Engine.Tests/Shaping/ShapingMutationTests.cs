// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Text.Unicode;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>
/// Randomized mutations (fixed seeds) of the GSUB, GPOS and GDEF tables of real fonts: shaping never throws and every
/// run finishes within a bounded time.
/// </summary>
public class ShapingMutationTests
{
	private static readonly (string Text, UnicodeScript Script, bool Rtl)[] Samples =
	[
		("\u0628\u0650\u0633\u0652\u0645\u0650 \u0627\u0644\u0644\u0651\u064E\u0647\u0650 \u0644\u0627", UnicodeScript.Arabic, true),
		("\u0939\u093F\u0928\u094D\u0926\u0940 \u0930\u094D\u0915\u093F \u0915\u094D\u0937 \u094D\u0902", UnicodeScript.Devanagari, false),
		("\u0995\u09CB \u09B0\u09CD\u0995\u09C7", UnicodeScript.Bengali, false),
		("\u0D15\u0D4D\u0D30\u0D46 \u0D2E\u0D32", UnicodeScript.Malayalam, false),
		("\u05E9\u05B8\u05C1\u05DC\u05D5\u05B9\u05DD", UnicodeScript.Hebrew, true),
		("\u1A00\u1A17\u1A18 \u1A01", UnicodeScript.Buginese, false),
		("e\u0301a\u0308\u0323", UnicodeScript.Latin, false),
	];

	private readonly ITestOutputHelper output;

	public ShapingMutationTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[SkippableTheory]
	[InlineData("FreeSerif.ttf", 120)]
	[InlineData("DejaVuSans.ttf", 150)]
	[InlineData("FreeSans.ttf", 80)]
	public void MutatedLayoutTablesNeverThrowOrHang(string font, int iterations)
	{
		string? path = TestFonts.Find(font);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		var probe = new OpenTypeFace(original);
		var ranges = new List<(int Offset, int Length)>();
		foreach (uint tag in new[] { Tags.Gsub, Tags.Gpos, Tags.Gdef })
		{
			if (probe.Directory.TryGet(tag, out TableRecord r))
			{
				ranges.Add((r.Offset, r.Length));
			}
		}

		Assert.NotEmpty(ranges);
		var random = new Random(font.Length * 7919);
		TextShaper shaper = TextShaper.Rent();
		long worst = 0;
		try
		{
			for (int n = 0; n < iterations; n++)
			{
				byte[] data = (byte[])original.Clone();
				int mutations = 1 + random.Next(64);
				for (int m = 0; m < mutations; m++)
				{
					(int offset, int length) = ranges[random.Next(ranges.Count)];

					// Bias towards the headers and lists at the start of the tables, where offsets and counts live.
					int at = offset + (random.Next(4) == 0 ? random.Next(length) : random.Next(Math.Min(length, 4096)));
					data[at] = random.Next(3) switch
					{
						0 => (byte)random.Next(256),
						1 => 0xFF,
						_ => 0,
					};
				}

				var face = new OpenTypeFace(data);
				var watch = Stopwatch.StartNew();
				foreach ((string text, UnicodeScript script, bool rtl) in Samples)
				{
					shaper.Shape(face, text.AsMemory(), 0, text.Length, [], script, TextShaper.GetShaperKind(script, true), rtl);
					Assert.True(shaper.GlyphCount <= (text.Length * ShapingLimits.GrowthFactor) + ShapingLimits.GrowthMargin + text.Length);
				}

				worst = Math.Max(worst, watch.ElapsedMilliseconds);
				Assert.True(watch.ElapsedMilliseconds < 5000, $"iteration {n} took {watch.ElapsedMilliseconds} ms");
			}
		}
		finally
		{
			TextShaper.Return(shaper);
		}

		this.output.WriteLine($"{font}: {iterations} mutated fonts, slowest {worst} ms for all samples");
	}
}
