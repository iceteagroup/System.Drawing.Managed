// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>The official UAX #14 and UAX #29 conformance files.</summary>
public class SegmentationConformanceTests
{
	private readonly ITestOutputHelper output;

	/// <summary>Initializes the tests.</summary>
	public SegmentationConformanceTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	/// <summary>A parsed test line: the UTF-16 text and whether there is a boundary before each code unit (and at the end).</summary>
	private sealed record Case(string Line, string Text, bool?[] Expected);

	[UnicodeConformanceFact("auxiliary/LineBreakTest.txt")]
	public void LineBreakTest()
	{
		this.Run("auxiliary/LineBreakTest.txt", text =>
		{
			var breaks = new LineBreakKind[text.Length + 1];
			LineBreaker.GetBreakOpportunities(text, breaks);
			return breaks.Select(b => b != LineBreakKind.None).ToArray();
		});
	}

	[UnicodeConformanceFact("auxiliary/GraphemeBreakTest.txt")]
	public void GraphemeBreakTest()
	{
		this.Run("auxiliary/GraphemeBreakTest.txt", text => Boundaries(text, TextSegmenter.GetGraphemeClusterBoundaries));
	}

	[UnicodeConformanceFact("auxiliary/WordBreakTest.txt")]
	public void WordBreakTest()
	{
		this.Run("auxiliary/WordBreakTest.txt", text => Boundaries(text, TextSegmenter.GetWordBoundaries));
	}

	private delegate void BoundaryFunc(ReadOnlySpan<char> text, Span<bool> boundaries);

	private static bool[] Boundaries(string text, BoundaryFunc func)
	{
		var result = new bool[text.Length + 1];
		func(text, result);
		return result;
	}

	private void Run(string file, Func<string, bool[]> compute)
	{
		string path = UnicodeTestData.TryGet(file, out _)!;
		var failures = new List<string>();
		int cases = 0;
		foreach (string line in UnicodeTestData.DataLines(path))
		{
			Case c = Parse(line);
			cases++;
			bool[] actual = compute(c.Text);
			for (int i = 0; i < c.Expected.Length; i++)
			{
				if (c.Expected[i] is bool e && actual[i] != e)
				{
					failures.Add($"{line}  -> at code unit {i}: got {(actual[i] ? "\u00F7" : "\u00D7")}");
					break;
				}
			}
		}

		this.output.WriteLine($"{file}: {cases - failures.Count}/{cases} passed (UCD {UnicodeTables.UnicodeVersion})");
		foreach (string f in failures.Take(40))
		{
			this.output.WriteLine(f);
		}

		Assert.True(failures.Count == 0, $"{failures.Count} of {cases} {file} cases failed; first: {failures.FirstOrDefault()}");
	}

	private static Case Parse(string line)
	{
		var sb = new StringBuilder();
		var expected = new List<bool?>();
		foreach (string token in line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
		{
			if (token == "\u00F7" || token == "\u00D7")
			{
				while (expected.Count < sb.Length)
				{
					expected.Add(null); // inside a surrogate pair
				}

				expected.Add(token == "\u00F7");
			}
			else
			{
				sb.Append(char.ConvertFromUtf32(int.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
			}
		}

		return new Case(line, sb.ToString(), expected.ToArray());
	}
}
