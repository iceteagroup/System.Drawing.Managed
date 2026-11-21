// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Hebrew ("Developing OpenType Fonts for Hebrew Script"): the default features plus, for fonts that cannot position
/// marks (no GPOS <c>mark</c> lookups), the composition of a letter and its point into an Alphabetic Presentation
/// Forms character (U+FB1D-FB4E, the canonical compositions of UnicodeData.txt) when the font maps it.
/// </summary>
internal sealed class HebrewShaper : DefaultShaper
{
	/// <inheritdoc/>
	public override ShaperKind Kind => ShaperKind.Hebrew;

	/// <inheritdoc/>
	public override void Prepare(ShapingRun run)
	{
		if (HasGposMark(run))
		{
			return;
		}

		GlyphBuffer b = run.Buffer;
		for (int i = 0; i + 1 < b.Count; i++)
		{
			int composed = Compose(b[i].CodePoint, b[i + 1].CodePoint);
			if (composed == 0)
			{
				continue;
			}

			int glyph = run.GlyphOf(composed);
			if (glyph == 0)
			{
				continue;
			}

			b[i].Glyph = glyph;
			b[i].CodePoint = composed;
			b[i].GlyphClass = GdefTable.ClassBase;
			b.RemoveAt(i + 1);
			i--;
		}
	}

	/// <summary>Returns the presentation form of letter <paramref name="a"/> with point <paramref name="b"/>, or 0.</summary>
	internal static int Compose(int a, int b)
	{
		switch (b)
		{
			case 0x05BC:
				// Dagesh or mapiq: FB30-FB4A, without the letters that have no such form.
				if (a is >= 0x05D0 and <= 0x05EA && a is not (0x05D7 or 0x05DD or 0x05DF or 0x05E2 or 0x05E5))
				{
					return 0xFB30 + (a - 0x05D0);
				}

				return a switch
				{
					0xFB2A => 0xFB2C,
					0xFB2B => 0xFB2D,
					_ => 0,
				};
			case 0x05C1:
				return a switch { 0x05E9 => 0xFB2A, 0xFB49 => 0xFB2C, _ => 0 };
			case 0x05C2:
				return a switch { 0x05E9 => 0xFB2B, 0xFB49 => 0xFB2D, _ => 0 };
			case 0x05B7:
				return a switch { 0x05D0 => 0xFB2E, 0x05F2 => 0xFB1F, _ => 0 };
			case 0x05B8:
				return a == 0x05D0 ? 0xFB2F : 0;
			case 0x05B4:
				return a == 0x05D9 ? 0xFB1D : 0;
			case 0x05B9:
				return a == 0x05D5 ? 0xFB4B : 0;
			case 0x05BF:
				return a switch { 0x05D1 => 0xFB4C, 0x05DB => 0xFB4D, 0x05E4 => 0xFB4E, _ => 0 };
			default:
				return 0;
		}
	}

	private static bool HasGposMark(ShapingRun run)
	{
		foreach (ShapeStage stage in run.Plan.GposStages)
		{
			if (stage.Lookups.Length > 0)
			{
				return true;
			}
		}

		return false;
	}
}
