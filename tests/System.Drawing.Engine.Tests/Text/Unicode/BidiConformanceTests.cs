// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>The official UAX #9 conformance files BidiTest.txt and BidiCharacterTest.txt.</summary>
public class BidiConformanceTests
{
	private readonly ITestOutputHelper output;

	/// <summary>Initializes the tests.</summary>
	public BidiConformanceTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[UnicodeConformanceFact("BidiTest.txt")]
	public void BidiTest()
	{
		string path = UnicodeTestData.TryGet("BidiTest.txt", out _)!;
		string[] levels = Array.Empty<string>();
		int[] reorder = Array.Empty<int>();
		int cases = 0;
		var failures = new List<string>();
		foreach (string line in UnicodeTestData.DataLines(path))
		{
			if (line.StartsWith("@Levels:", StringComparison.Ordinal))
			{
				levels = line.Substring(8).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				continue;
			}

			if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
			{
				reorder = line.Substring(9).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
				continue;
			}

			string[] parts = line.Split(';');
			BidiClass[] classes = parts[0].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<BidiClass>).ToArray();
			int bitset = int.Parse(parts[1].Trim(), CultureInfo.InvariantCulture);
			foreach ((int bit, BidiParagraphDirection direction) in new[] { (1, BidiParagraphDirection.Auto), (2, BidiParagraphDirection.LeftToRight), (4, BidiParagraphDirection.RightToLeft) })
			{
				if ((bitset & bit) == 0)
				{
					continue;
				}

				cases++;
				BidiText bidi = BidiText.CreateFromClasses(classes, direction);
				string? error = Check(bidi, levels, reorder);
				if (error != null)
				{
					failures.Add($"{parts[0]} ({direction}): {error}");
				}
			}
		}

		this.Report("BidiTest.txt", cases, failures);
	}

	[UnicodeConformanceFact("BidiCharacterTest.txt")]
	public void BidiCharacterTest()
	{
		string path = UnicodeTestData.TryGet("BidiCharacterTest.txt", out _)!;
		int cases = 0;
		var failures = new List<string>();
		foreach (string line in UnicodeTestData.DataLines(path))
		{
			string[] f = line.Split(';');
			int[] cps = f[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
			var direction = f[1] switch { "0" => BidiParagraphDirection.LeftToRight, "1" => BidiParagraphDirection.RightToLeft, _ => BidiParagraphDirection.Auto };
			int paragraphLevel = int.Parse(f[2], CultureInfo.InvariantCulture);
			string[] levels = f[3].Split(' ', StringSplitOptions.RemoveEmptyEntries);
			int[] reorder = f[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

			// Build UTF-16 text and map code units back to code point indices.
			var sb = new StringBuilder();
			var unitToCp = new List<int>();
			var cpToUnit = new int[cps.Length];
			for (int i = 0; i < cps.Length; i++)
			{
				cpToUnit[i] = sb.Length;
				string s = char.ConvertFromUtf32(cps[i]);
				sb.Append(s);
				foreach (char unused in s)
				{
					unitToCp.Add(i);
				}
			}

			cases++;
			BidiText bidi = BidiText.Create(sb.ToString(), direction);
			string? error = null;
			if (bidi.Paragraphs[0].Level != paragraphLevel)
			{
				error = $"paragraph level {bidi.Paragraphs[0].Level}, expected {paragraphLevel}";
			}

			error ??= CheckText(bidi, cpToUnit, unitToCp, levels, reorder);
			if (error != null)
			{
				failures.Add($"{f[0]};{f[1]}: {error}");
			}
		}

		this.Report("BidiCharacterTest.txt", cases, failures);
	}

	private static string? Check(BidiText bidi, string[] levels, int[] reorder)
	{
		int n = bidi.Length;
		byte[] lineLevels = new byte[n];
		bidi.GetLineLevels(0, n, lineLevels);
		for (int i = 0; i < n; i++)
		{
			if (levels[i] == "x")
			{
				if (!bidi.IsRemoved(i))
				{
					return $"position {i} should be removed by X9";
				}
			}
			else if (lineLevels[i].ToString(CultureInfo.InvariantCulture) != levels[i])
			{
				return $"levels {string.Join(" ", lineLevels)}, expected {string.Join(" ", levels)}";
			}
		}

		int[] map = new int[n];
		bidi.GetVisualOrder(0, n, map);
		int[] visible = map.Where(i => !bidi.IsRemoved(i)).ToArray();
		if (!visible.SequenceEqual(reorder))
		{
			return $"order {string.Join(" ", visible)}, expected {string.Join(" ", reorder)}";
		}

		return null;
	}

	private static string? CheckText(BidiText bidi, int[] cpToUnit, List<int> unitToCp, string[] levels, int[] reorder)
	{
		int n = bidi.Length;
		byte[] lineLevels = new byte[n];
		bidi.GetLineLevels(0, n, lineLevels);
		for (int i = 0; i < cpToUnit.Length; i++)
		{
			int u = cpToUnit[i];
			if (levels[i] == "x")
			{
				if (!bidi.IsRemoved(u))
				{
					return $"code point {i} should be removed by X9";
				}
			}
			else if (lineLevels[u].ToString(CultureInfo.InvariantCulture) != levels[i])
			{
				return $"level of {i} is {lineLevels[u]}, expected {levels[i]}";
			}
		}

		int[] map = new int[n];
		bidi.GetVisualOrder(0, n, map);
		var visible = new List<int>();
		for (int v = 0; v < n; v++)
		{
			int u = map[v];
			int cp = unitToCp[u];
			if (bidi.IsRemoved(u) || cpToUnit[cp] != u)
			{
				continue;
			}

			visible.Add(cp);
		}

		if (!visible.SequenceEqual(reorder))
		{
			return $"order {string.Join(" ", visible)}, expected {string.Join(" ", reorder)}";
		}

		return null;
	}

	private void Report(string file, int cases, List<string> failures)
	{
		this.output.WriteLine($"{file}: {cases - failures.Count}/{cases} passed (UCD {UnicodeTables.UnicodeVersion})");
		foreach (string f in failures.Take(30))
		{
			this.output.WriteLine(f);
		}

		Assert.True(failures.Count == 0, $"{failures.Count} of {cases} {file} cases failed; first: {failures.FirstOrDefault()}");
	}
}
