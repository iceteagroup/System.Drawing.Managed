// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Text.Unicode;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>Stopwatch micro benchmarks (well under a second each); they print their numbers.</summary>
[Trait("Category", "Benchmark")]
public class UnicodeBenchmarks
{
	private readonly ITestOutputHelper output;

	/// <summary>Initializes the benchmarks.</summary>
	public UnicodeBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void BidiOnMixedArabicEnglishParagraph()
	{
		string text = MixedParagraph(10_000);
		int[] map = new int[text.Length];
		BidiText.Create(text, BidiParagraphDirection.Auto).GetVisualOrder(0, text.Length, map); // warm up

		const int Iterations = 5;
		var sw = Stopwatch.StartNew();
		for (int i = 0; i < Iterations; i++)
		{
			BidiText bidi = BidiText.Create(text, BidiParagraphDirection.Auto);
			bidi.GetVisualOrder(0, text.Length, map);
		}

		sw.Stop();
		double ms = sw.Elapsed.TotalMilliseconds / Iterations;
		this.output.WriteLine($"Bidi (resolve + reorder) of a {text.Length}-character Arabic/English paragraph: {ms:F3} ms ({text.Length / ms / 1000:F1} M chars/s)");
	}

	[Fact]
	public void LineBreaksOver100KB()
	{
		var sb = new StringBuilder();
		while (sb.Length < 100 * 1024)
		{
			sb.Append("The quick brown fox (\u201Cjumps\u201D) over 12,345.67 lazy dogs; \u4E00\u4E8C\u4E09\u3002 ");
		}

		string text = sb.ToString(0, 100 * 1024);
		var breaks = new LineBreakKind[text.Length + 1];
		LineBreaker.GetBreakOpportunities(text, breaks); // warm up

		const int Iterations = 5;
		var sw = Stopwatch.StartNew();
		for (int i = 0; i < Iterations; i++)
		{
			LineBreaker.GetBreakOpportunities(text, breaks);
		}

		sw.Stop();
		double ms = sw.Elapsed.TotalMilliseconds / Iterations;
		this.output.WriteLine($"Line break opportunities over {text.Length} chars: {ms:F3} ms ({text.Length / ms / 1000:F1} M chars/s)");

		var boundaries = new bool[text.Length + 1];
		sw.Restart();
		for (int i = 0; i < Iterations; i++)
		{
			TextSegmenter.GetGraphemeClusterBoundaries(text, boundaries);
		}

		this.output.WriteLine($"Grapheme clusters over {text.Length} chars: {sw.Elapsed.TotalMilliseconds / Iterations:F3} ms");
		sw.Restart();
		for (int i = 0; i < Iterations; i++)
		{
			TextSegmenter.GetWordBoundaries(text, boundaries);
		}

		this.output.WriteLine($"Word boundaries over {text.Length} chars: {sw.Elapsed.TotalMilliseconds / Iterations:F3} ms");
		sw.Restart();
		for (int i = 0; i < Iterations; i++)
		{
			ScriptRuns.Get(text);
		}

		this.output.WriteLine($"Script runs over {text.Length} chars: {sw.Elapsed.TotalMilliseconds / Iterations:F3} ms");
	}

	private static string MixedParagraph(int length)
	{
		string[] words =
		{
			"hello", "world", "\u0645\u0631\u062D\u0628\u0627", "\u0628\u0627\u0644\u0639\u0627\u0644\u0645", "(test)", "123",
			"\u0661\u0662\u0663", "[\u0646\u0635]", "System.Drawing", "\u0643\u062A\u0627\u0628,", "3.14", "\u00AB\u0642\u0648\u0644\u00BB",
		};
		var random = new Random(42);
		var sb = new StringBuilder(length + 32);
		while (sb.Length < length)
		{
			sb.Append(words[random.Next(words.Length)]).Append(' ');
		}

		return sb.ToString(0, length);
	}
}
