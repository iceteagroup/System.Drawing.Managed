// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Memory;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The Unicode Line Breaking Algorithm (UAX #14, revision 57 for Unicode 18.0) on UTF-16 text. Characters of class SA
/// (Thai, Lao, Khmer, Myanmar) resolve to AL or CM per LB1 and get break opportunities at the word boundaries of
/// <see cref="DictionaryWordBreaker"/>.
/// </summary>
internal static class LineBreaker
{
	private const byte FlagPi = 1;
	private const byte FlagPf = 2;
	private const byte FlagEastAsian = 4;
	private const byte FlagPictographicUnassigned = 8;
	private const byte FlagDottedCircle = 16;
	private const byte FlagEndsWithZwj = 32;

	/// <summary>
	/// Computes the break opportunities of <paramref name="text"/>: <paramref name="breaks"/>[i] is the opportunity
	/// before code unit i, for i in 0..text.Length (the last entry is the end of the text). Positions inside a surrogate
	/// pair or a combining sequence are <see cref="LineBreakKind.None"/>.
	/// </summary>
	public static void GetBreakOpportunities(ReadOnlySpan<char> text, Span<LineBreakKind> breaks, LineBreakTailoring? tailoring = null)
	{
		if (breaks.Length < text.Length + 1)
		{
			throw new ArgumentException("The break array must be one longer than the text.", nameof(breaks));
		}

		breaks.Slice(0, text.Length + 1).Clear();
		if (text.Length == 0)
		{
			return;
		}

		tailoring ??= LineBreakTailoring.Default;
		bool tailored = tailoring.GetType() != typeof(LineBreakTailoring);

		// One unit per character after LB9 (a base with its absorbed CM/ZWJ); at most one per code unit.
		LineBreakClass[] classPool = LargeArrayPool<LineBreakClass>.Rent(text.Length);
		byte[] flagPool = LargeArrayPool<byte>.Rent(text.Length);
		int[] offsetPool = LargeArrayPool<int>.Rent(text.Length);
		try
		{
			Span<LineBreakClass> cls = classPool.AsSpan(0, text.Length);
			Span<byte> flags = flagPool.AsSpan(0, text.Length);
			Span<int> offsets = offsetPool.AsSpan(0, text.Length);
			int count = 0;
			LineBreakClass lastBase = LineBreakClass.BK;
			bool complexContext = false;
			for (int i = 0; i < text.Length;)
			{
				int cp = UnicodeProperties.DecodeAt(text, i, out int n);
				byte packed = UnicodeTables.GetLineBreak(cp);
				var c = (LineBreakClass)(packed & 0x3F);
				if (tailored)
				{
					c = tailoring.ResolveClass(cp, c);
				}

				byte gcEaw = UnicodeTables.GetGcEaw(cp);
				var gc = (UnicodeCategory)(gcEaw & 0x1F);

				// LB1.
				switch (c)
				{
					case LineBreakClass.AI:
					case LineBreakClass.SG:
					case LineBreakClass.XX:
						c = LineBreakClass.AL;
						break;
					case LineBreakClass.SA:
						complexContext = true;
						c = gc is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark ? LineBreakClass.CM : LineBreakClass.AL;
						break;
					case LineBreakClass.CJ:
						c = LineBreakClass.NS;
						break;
				}

				// LB9: absorb CM/ZWJ into the preceding character unless it is BK, CR, LF, NL, SP or ZW.
				if ((c == LineBreakClass.CM || c == LineBreakClass.ZWJ) && count > 0 &&
					lastBase is not (LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.SP or LineBreakClass.ZW))
				{
					if (c == LineBreakClass.ZWJ)
					{
						flags[count - 1] |= FlagEndsWithZwj;
					}
					else
					{
						flags[count - 1] &= unchecked((byte)~FlagEndsWithZwj);
					}

					i += n;
					continue;
				}

				lastBase = c;
				byte f = 0;
				if (c is LineBreakClass.CM or LineBreakClass.ZWJ)
				{
					// LB10: as U+0041 (AL, Lu, Na, not pictographic); LB8a still applies after a ZWJ.
					if (c == LineBreakClass.ZWJ)
					{
						f |= FlagEndsWithZwj;
					}

					c = LineBreakClass.AL;
				}
				else
				{
					if (gc == UnicodeCategory.InitialQuotePunctuation)
					{
						f |= FlagPi;
					}
					else if (gc == UnicodeCategory.FinalQuotePunctuation)
					{
						f |= FlagPf;
					}

					var ea = (EastAsianWidth)(gcEaw >> 5);
					if (ea is EastAsianWidth.Fullwidth or EastAsianWidth.Wide or EastAsianWidth.Halfwidth)
					{
						f |= FlagEastAsian;
					}

					if ((packed & 0x80) != 0 && gc == UnicodeCategory.OtherNotAssigned)
					{
						f |= FlagPictographicUnassigned;
					}

					if (cp == 0x25CC)
					{
						f |= FlagDottedCircle;
					}
				}

				cls[count] = c;
				flags[count] = f;
				offsets[count] = i;
				count++;
				i += n;
			}

			cls = cls.Slice(0, count);
			flags = flags.Slice(0, count);
			int riRun = 0;
			for (int u = 1; u < count; u++)
			{
				riRun = cls[u - 1] == LineBreakClass.RI ? riRun + 1 : 0;
				LineBreakKind kind = Decide(cls, flags, u, riRun);
				if (tailored && kind != LineBreakKind.Mandatory)
				{
					kind = tailoring.AdjustBreak(cls[u - 1], cls[u], kind);
				}

				breaks[offsets[u]] = kind;
			}

			// LB1: the word boundaries of Thai, Lao, Khmer and Myanmar text (SA), from their dictionaries.
			if (complexContext)
			{
				DictionaryWordBreaker.AddBreakOpportunities(text, breaks);
			}

			// LB3.
			breaks[text.Length] = LineBreakKind.Mandatory;
		}
		finally
		{
			LargeArrayPool<LineBreakClass>.Return(classPool);
			LargeArrayPool<byte>.Return(flagPool);
			LargeArrayPool<int>.Return(offsetPool);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int PreviousNonSpace(ReadOnlySpan<LineBreakClass> cls, int index)
	{
		while (index >= 0 && cls[index] == LineBreakClass.SP)
		{
			index--;
		}

		return index;
	}

	private static bool IsAksaraLike(ReadOnlySpan<LineBreakClass> cls, ReadOnlySpan<byte> flags, int index)
	{
		return cls[index] is LineBreakClass.AK or LineBreakClass.AS || (flags[index] & FlagDottedCircle) != 0;
	}

	/// <summary>Rules LB4-LB31 at the boundary before unit <paramref name="u"/>.</summary>
	/// <param name="cls">The effective classes of the units.</param>
	/// <param name="flags">The unit flags.</param>
	/// <param name="u">The unit after the boundary (at least 1).</param>
	/// <param name="riRun">The number of consecutive RI units ending just before the boundary.</param>
	private static LineBreakKind Decide(ReadOnlySpan<LineBreakClass> cls, ReadOnlySpan<byte> flags, int u, int riRun)
	{
		LineBreakClass b = cls[u - 1];
		LineBreakClass a = cls[u];
		int count = cls.Length;

		// LB4, LB5.
		if (b == LineBreakClass.BK)
		{
			return LineBreakKind.Mandatory;
		}

		if (b == LineBreakClass.CR)
		{
			return a == LineBreakClass.LF ? LineBreakKind.None : LineBreakKind.Mandatory;
		}

		if (b is LineBreakClass.LF or LineBreakClass.NL)
		{
			return LineBreakKind.Mandatory;
		}

		// LB6, LB7.
		if (a is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.SP or LineBreakClass.ZW)
		{
			return LineBreakKind.None;
		}

		// LB8.
		int j = PreviousNonSpace(cls, u - 1);
		if (j >= 0 && cls[j] == LineBreakClass.ZW)
		{
			return LineBreakKind.Allowed;
		}

		// LB8a.
		if ((flags[u - 1] & FlagEndsWithZwj) != 0)
		{
			return LineBreakKind.None;
		}

		// LB11, LB12, LB12a.
		if (a == LineBreakClass.WJ || b == LineBreakClass.WJ || b == LineBreakClass.GL)
		{
			return LineBreakKind.None;
		}

		if (a == LineBreakClass.GL && b is not (LineBreakClass.SP or LineBreakClass.HY or LineBreakClass.HH))
		{
			return LineBreakKind.None;
		}

		// LB13.
		if (a is LineBreakClass.CL or LineBreakClass.CP or LineBreakClass.EX or LineBreakClass.SY)
		{
			return LineBreakKind.None;
		}

		// LB14 (j is the last non-space unit before the boundary).
		if (j >= 0 && cls[j] == LineBreakClass.OP)
		{
			return LineBreakKind.None;
		}

		// LB15a.
		if (j >= 0 && cls[j] == LineBreakClass.QU && (flags[j] & FlagPi) != 0 &&
			(j == 0 || cls[j - 1] is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.OP
				or LineBreakClass.QU or LineBreakClass.GL or LineBreakClass.SP or LineBreakClass.ZW))
		{
			return LineBreakKind.None;
		}

		// LB15b.
		if (a == LineBreakClass.QU && (flags[u] & FlagPf) != 0 &&
			(u + 1 == count || cls[u + 1] is LineBreakClass.SP or LineBreakClass.GL or LineBreakClass.WJ or LineBreakClass.CL or LineBreakClass.QU
				or LineBreakClass.CP or LineBreakClass.EX or LineBreakClass.IS or LineBreakClass.SY or LineBreakClass.BK or LineBreakClass.CR
				or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.ZW))
		{
			return LineBreakKind.None;
		}

		// LB15c, LB15d.
		if (a == LineBreakClass.IS)
		{
			return b == LineBreakClass.SP && u + 1 < count && cls[u + 1] == LineBreakClass.NU ? LineBreakKind.Allowed : LineBreakKind.None;
		}

		// LB16, LB17.
		if (a == LineBreakClass.NS && j >= 0 && cls[j] is LineBreakClass.CL or LineBreakClass.CP)
		{
			return LineBreakKind.None;
		}

		if (a == LineBreakClass.B2 && j >= 0 && cls[j] == LineBreakClass.B2)
		{
			return LineBreakKind.None;
		}

		// LB18.
		if (b == LineBreakClass.SP)
		{
			return LineBreakKind.Allowed;
		}

		// LB19.
		if (a == LineBreakClass.QU && (flags[u] & FlagPi) == 0)
		{
			return LineBreakKind.None;
		}

		if (b == LineBreakClass.QU && (flags[u - 1] & FlagPf) == 0)
		{
			return LineBreakKind.None;
		}

		// LB19a.
		if (a == LineBreakClass.QU &&
			((flags[u - 1] & FlagEastAsian) == 0 || u + 1 == count || (flags[u + 1] & FlagEastAsian) == 0))
		{
			return LineBreakKind.None;
		}

		if (b == LineBreakClass.QU &&
			((flags[u] & FlagEastAsian) == 0 || u < 2 || (flags[u - 2] & FlagEastAsian) == 0))
		{
			return LineBreakKind.None;
		}

		// LB20.
		if (a == LineBreakClass.CB || b == LineBreakClass.CB)
		{
			return LineBreakKind.Allowed;
		}

		// LB20a.
		if (b is LineBreakClass.HY or LineBreakClass.HH && a is LineBreakClass.AL or LineBreakClass.HL &&
			(u < 2 || cls[u - 2] is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.SP
				or LineBreakClass.ZW or LineBreakClass.CB or LineBreakClass.GL))
		{
			return LineBreakKind.None;
		}

		// LB21.
		if (a is LineBreakClass.BA or LineBreakClass.HH or LineBreakClass.HY or LineBreakClass.NS || b == LineBreakClass.BB)
		{
			return LineBreakKind.None;
		}

		// LB21a.
		if (b is LineBreakClass.HY or LineBreakClass.HH && u >= 2 && cls[u - 2] == LineBreakClass.HL && a != LineBreakClass.HL)
		{
			return LineBreakKind.None;
		}

		// LB21b, LB22.
		if ((b == LineBreakClass.SY && a == LineBreakClass.HL) || a == LineBreakClass.IN)
		{
			return LineBreakKind.None;
		}

		bool bLetter = b is LineBreakClass.AL or LineBreakClass.HL;
		bool aLetter = a is LineBreakClass.AL or LineBreakClass.HL;

		// LB23, LB23a, LB24.
		if ((bLetter && a == LineBreakClass.NU) || (b == LineBreakClass.NU && aLetter))
		{
			return LineBreakKind.None;
		}

		if ((b == LineBreakClass.PR && a is LineBreakClass.ID or LineBreakClass.EB or LineBreakClass.EM) ||
			(b is LineBreakClass.ID or LineBreakClass.EB or LineBreakClass.EM && a == LineBreakClass.PO))
		{
			return LineBreakKind.None;
		}

		if ((b is LineBreakClass.PR or LineBreakClass.PO && aLetter) || (bLetter && a is LineBreakClass.PR or LineBreakClass.PO))
		{
			return LineBreakKind.None;
		}

		// LB25 (written out without regular expressions).
		if (a is LineBreakClass.PO or LineBreakClass.PR)
		{
			int k = u - 1;
			if (cls[k] is LineBreakClass.CL or LineBreakClass.CP)
			{
				k--;
			}

			while (k >= 0 && cls[k] is LineBreakClass.SY or LineBreakClass.IS)
			{
				k--;
			}

			if (k >= 0 && cls[k] == LineBreakClass.NU)
			{
				return LineBreakKind.None;
			}
		}

		if (b is LineBreakClass.PO or LineBreakClass.PR)
		{
			if (a == LineBreakClass.NU)
			{
				return LineBreakKind.None;
			}

			if (a == LineBreakClass.OP && u + 1 < count &&
				(cls[u + 1] == LineBreakClass.NU || (cls[u + 1] == LineBreakClass.IS && u + 2 < count && cls[u + 2] == LineBreakClass.NU)))
			{
				return LineBreakKind.None;
			}
		}

		if (a == LineBreakClass.NU)
		{
			if (b is LineBreakClass.HY or LineBreakClass.IS)
			{
				return LineBreakKind.None;
			}

			int k = u - 1;
			while (k >= 0 && cls[k] is LineBreakClass.SY or LineBreakClass.IS)
			{
				k--;
			}

			if (k >= 0 && cls[k] == LineBreakClass.NU)
			{
				return LineBreakKind.None;
			}
		}

		// LB26, LB27.
		if ((b == LineBreakClass.JL && a is LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.H2 or LineBreakClass.H3) ||
			(b is LineBreakClass.JV or LineBreakClass.H2 && a is LineBreakClass.JV or LineBreakClass.JT) ||
			(b is LineBreakClass.JT or LineBreakClass.H3 && a == LineBreakClass.JT))
		{
			return LineBreakKind.None;
		}

		if ((b is LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT or LineBreakClass.H2 or LineBreakClass.H3 && a == LineBreakClass.PO) ||
			(b == LineBreakClass.PR && a is LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT or LineBreakClass.H2 or LineBreakClass.H3))
		{
			return LineBreakKind.None;
		}

		// LB28.
		if (bLetter && aLetter)
		{
			return LineBreakKind.None;
		}

		// LB28a.
		bool aAksara = IsAksaraLike(cls, flags, u);
		if (b == LineBreakClass.AP && aAksara)
		{
			return LineBreakKind.None;
		}

		bool bAksara = IsAksaraLike(cls, flags, u - 1);
		if (bAksara && a is LineBreakClass.VF or LineBreakClass.VI)
		{
			return LineBreakKind.None;
		}

		if (b == LineBreakClass.VI && u >= 2 && IsAksaraLike(cls, flags, u - 2) && (a == LineBreakClass.AK || (flags[u] & FlagDottedCircle) != 0))
		{
			return LineBreakKind.None;
		}

		if (bAksara && aAksara && u + 1 < count && cls[u + 1] == LineBreakClass.VF)
		{
			return LineBreakKind.None;
		}

		// LB29.
		if (b == LineBreakClass.IS && aLetter)
		{
			return LineBreakKind.None;
		}

		// LB30.
		if (b is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU && a == LineBreakClass.OP && (flags[u] & FlagEastAsian) == 0)
		{
			return LineBreakKind.None;
		}

		if (b == LineBreakClass.CP && (flags[u - 1] & FlagEastAsian) == 0 && a is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU)
		{
			return LineBreakKind.None;
		}

		// LB30a.
		if (b == LineBreakClass.RI && a == LineBreakClass.RI && (riRun & 1) == 1)
		{
			return LineBreakKind.None;
		}

		// LB30b.
		if (a == LineBreakClass.EM && (b == LineBreakClass.EB || (flags[u - 1] & FlagPictographicUnassigned) != 0))
		{
			return LineBreakKind.None;
		}

		// LB31.
		return LineBreakKind.Allowed;
	}
}
