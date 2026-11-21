// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// Splits text into script runs for font fallback and shaping, resolving Common and Inherited characters from their
/// context as UAX #24 section 5 recommends:
/// <list type="bullet">
/// <item>combining marks (Mn, Mc, Me) and Inherited characters never start a new run (section 5.2);</item>
/// <item>Script_Extensions narrow the run: a character continues a run when its scx set shares a script with the
/// scripts still possible for the run (section 5.3), so U+30FC continues Hiragana or Katakana but not Latin;</item>
/// <item>other Common characters (and unassigned ones) continue the preceding run, and leading ones take the script of
/// the first specific character (section 5.1);</item>
/// <item>a closing paired bracket takes the script of the run of its opening bracket, so "gamma (U+03B3) is" keeps both
/// parentheses with the enclosing text where the opening one was resolved (section 5.1).</item>
/// </list>
/// </summary>
internal static class ScriptRuns
{
	private const int MaxBracketDepth = 64;

	/// <summary>Returns the script runs of the text.</summary>
	public static ScriptRun[] Get(ReadOnlySpan<char> text)
	{
		var runs = new List<ScriptRun>();
		Get(text, runs);
		return runs.ToArray();
	}

	/// <summary>Appends the script runs of the text to <paramref name="runs"/>.</summary>
	public static void Get(ReadOnlySpan<char> text, List<ScriptRun> runs)
	{
		if (text.Length == 0)
		{
			return;
		}

		// The scripts the current run can still be (empty: any script, only Common characters so far).
		var candidates = new List<UnicodeScript>(8);
		var next = new List<UnicodeScript>(8);
		Span<int> bracketValue = stackalloc int[MaxBracketDepth];
		Span<int> bracketRun = stackalloc int[MaxBracketDepth];
		int depth = 0;
		int runStart = 0;
		int firstRun = runs.Count;

		for (int i = 0; i < text.Length;)
		{
			int cp = UnicodeProperties.DecodeAt(text, i, out int n);
			UnicodeScript script = UnicodeProperties.GetScript(cp);
			UnicodeCategory gc = UnicodeProperties.GetGeneralCategory(cp);
			if (gc is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark ||
				script == UnicodeScript.Inherited)
			{
				i += n;
				continue;
			}

			ReadOnlySpan<UnicodeScript> scx = UnicodeProperties.GetScriptExtensions(cp);
			bool common = scx.Length == 1 && scx[0] is UnicodeScript.Common or UnicodeScript.Unknown or UnicodeScript.Inherited;
			if (common)
			{
				BidiPairedBracketType bracket = UnicodeProperties.GetBidiPairedBracketType(cp);
				if (bracket == BidiPairedBracketType.Open)
				{
					if (depth < MaxBracketDepth)
					{
						bracketValue[depth] = CanonicalOpener(cp);
						bracketRun[depth] = runs.Count;
						depth++;
					}
				}
				else if (bracket == BidiPairedBracketType.Close)
				{
					int value = CanonicalOpener(UnicodeProperties.GetBidiPairedBracket(cp));
					for (int d = depth - 1; d >= 0; d--)
					{
						if (bracketValue[d] != value)
						{
							continue;
						}

						depth = d;
						int openerRun = bracketRun[d];
						if (openerRun < runs.Count && i > runStart)
						{
							// The opening bracket is in an earlier, finished run: end the current run and continue
							// with the script of the opener's run.
							UnicodeScript openerScript = runs[openerRun].Script;
							runs.Add(new ScriptRun(runStart, i - runStart, Resolve(candidates)));
							runStart = i;
							candidates.Clear();
							if (openerScript != UnicodeScript.Common)
							{
								candidates.Add(openerScript);
							}
						}

						break;
					}
				}

				i += n;
				continue;
			}

			if (candidates.Count == 0)
			{
				Start(candidates, script, scx);
			}
			else
			{
				next.Clear();
				foreach (UnicodeScript s in candidates)
				{
					if (Contains(scx, s))
					{
						next.Add(s);
					}
				}

				if (next.Count > 0)
				{
					(candidates, next) = (next, candidates);
				}
				else
				{
					runs.Add(new ScriptRun(runStart, i - runStart, Resolve(candidates)));
					runStart = i;
					Start(candidates, script, scx);
				}
			}

			i += n;
		}

		runs.Add(new ScriptRun(runStart, text.Length - runStart, Resolve(candidates)));

		// Merge neighbours that resolved to the same script (for example after a bracket).
		for (int r = runs.Count - 1; r > firstRun; r--)
		{
			if (runs[r].Script == runs[r - 1].Script)
			{
				runs[r - 1] = runs[r - 1] with { Length = runs[r - 1].Length + runs[r].Length };
				runs.RemoveAt(r);
			}
		}
	}

	/// <summary>Starts the candidates of a run: the character's own script first (when specific), then its extensions.</summary>
	private static void Start(List<UnicodeScript> candidates, UnicodeScript script, ReadOnlySpan<UnicodeScript> scx)
	{
		candidates.Clear();
		if (script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown))
		{
			candidates.Add(script);
		}

		foreach (UnicodeScript s in scx)
		{
			if (s != script)
			{
				candidates.Add(s);
			}
		}
	}

	private static bool Contains(ReadOnlySpan<UnicodeScript> set, UnicodeScript script)
	{
		foreach (UnicodeScript s in set)
		{
			if (s == script)
			{
				return true;
			}
		}

		return false;
	}

	private static int CanonicalOpener(int cp) => cp == 0x2329 ? 0x3008 : cp;

	/// <summary>The script of a finished run: the first remaining candidate, Common when there is none.</summary>
	private static UnicodeScript Resolve(List<UnicodeScript> candidates)
	{
		return candidates.Count == 0 ? UnicodeScript.Common : candidates[0];
	}
}
