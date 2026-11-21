// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Cursive joining scripts ("Developing OpenType Fonts for Arabic Script"; Unicode chapter 9.2 rules R1-R7 with the
/// Joining_Type of ArabicShaping.txt): each joining letter gets the <c>isol</c>, <c>fina</c>, <c>medi</c> or
/// <c>init</c> feature from its neighbours (transparent characters skipped, the text around the run as context), then
/// <c>rlig</c>, <c>calt</c>, <c>liga</c>, <c>mset</c>, and GPOS <c>curs</c>, <c>mark</c>, <c>mkmk</c>.
/// </summary>
/// <remarks>
/// A font without joining-form lookups gets the Arabic Presentation Forms-B glyphs and lam-alef ligatures of its cmap
/// instead. Not implemented: the Syriac alaph forms <c>fin2</c>/<c>fin3</c>/<c>med2</c> (requested, but every alaph gets
/// the plain forms), Mongolian variation selectors and vertical forms.
/// </remarks>
internal sealed class ArabicShaper : ComplexShaper
{
	private const int StageForms = 1;

	/// <inheritdoc/>
	public override ShaperKind Kind => ShaperKind.Arabic;

	/// <inheritdoc/>
	public override (IReadOnlyList<FeatureRequest> Gsub, IReadOnlyList<FeatureRequest> Gpos) GetFeatures(UnicodeScript script)
		=> ([
				new(FeatureTags.Ccmp, 0), new(FeatureTags.Locl, 0),
				new(FeatureTags.Isol, StageForms, false), new(FeatureTags.Fina, StageForms + 1, false), new(FeatureTags.Fin2, StageForms + 2, false),
				new(FeatureTags.Fin3, StageForms + 3, false), new(FeatureTags.Medi, StageForms + 4, false), new(FeatureTags.Med2, StageForms + 5, false),
				new(FeatureTags.Init, StageForms + 6, false),
				new(FeatureTags.Rlig, 10), new(FeatureTags.Rclt, 11), new(FeatureTags.Calt, 11), new(FeatureTags.Liga, 12), new(FeatureTags.Mset, 13),
			],
			[new(FeatureTags.Curs, 0), new(FeatureTags.Mark, 0), new(FeatureTags.Mkmk, 0)]);

	/// <inheritdoc/>
	public override void Prepare(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		ReadOnlySpan<char> text = run.Text.Span;
		ShapePlan plan = run.Plan;
		uint[] formMasks = [plan.MaskOf(FeatureTags.Isol), plan.MaskOf(FeatureTags.Fina), plan.MaskOf(FeatureTags.Init), plan.MaskOf(FeatureTags.Medi)];
		bool hasForms = plan.LookupsOf(FeatureTags.Isol).Length + plan.LookupsOf(FeatureTags.Fina).Length
			+ plan.LookupsOf(FeatureTags.Init).Length + plan.LookupsOf(FeatureTags.Medi).Length > 0;

		// The joining type of the closest non-transparent character before the run.
		JoiningType previous = JoiningType.NonJoining;
		int previousIndex = -1;
		for (int k = run.Start; k > 0;)
		{
			int cp = UnicodeProperties.DecodeBefore(text, k, out int n);
			k -= n;
			JoiningType t = ShapingProperties.GetJoiningType(cp);
			if (t != JoiningType.Transparent)
			{
				previous = t;
				break;
			}
		}

		Span<byte> forms = b.Count <= 256 ? stackalloc byte[b.Count] : new byte[b.Count];
		forms.Clear();
		for (int i = 0; i < b.Count; i++)
		{
			JoiningType t = ShapingProperties.GetJoiningType(b[i].CodePoint);
			if (t == JoiningType.Transparent)
			{
				continue;
			}

			bool joinsPrevious = t is JoiningType.RightJoining or JoiningType.DualJoining or JoiningType.JoinCausing
				&& previous is JoiningType.LeftJoining or JoiningType.DualJoining or JoiningType.JoinCausing;
			if (joinsPrevious && previousIndex >= 0)
			{
				// The previous letter joins on its left: isolated becomes initial, final becomes medial.
				forms[previousIndex] = forms[previousIndex] switch
				{
					Form.Final => Form.Medial,
					Form.Isolated => Form.Initial,
					_ => forms[previousIndex],
				};
			}

			forms[i] = joinsPrevious ? Form.Final : Form.Isolated;
			previous = t;
			previousIndex = t is JoiningType.NonJoining or JoiningType.JoinCausing ? -1 : i;
			if (t == JoiningType.NonJoining)
			{
				forms[i] = Form.None;
			}
		}

		// The closest non-transparent character after the run may join the last letter on its left.
		if (previousIndex >= 0)
		{
			int end = run.Start + run.Length;
			for (int k = end; k < text.Length;)
			{
				int cp = UnicodeProperties.DecodeAt(text, k, out int n);
				k += n;
				JoiningType t = ShapingProperties.GetJoiningType(cp);
				if (t == JoiningType.Transparent)
				{
					continue;
				}

				if (t is JoiningType.RightJoining or JoiningType.DualJoining or JoiningType.JoinCausing
					&& previous is JoiningType.LeftJoining or JoiningType.DualJoining)
				{
					forms[previousIndex] = forms[previousIndex] == Form.Final ? Form.Medial : Form.Initial;
				}

				break;
			}
		}

		for (int i = 0; i < b.Count; i++)
		{
			JoiningType t = ShapingProperties.GetJoiningType(b[i].CodePoint);
			if (forms[i] == Form.None || t is JoiningType.JoinCausing or JoiningType.NonJoining or JoiningType.Transparent)
			{
				continue;
			}

			b[i].Mask |= formMasks[forms[i] - 1];
		}

		if (!hasForms)
		{
			ApplyPresentationForms(run, forms);
		}
	}

	/// <summary>Maps the letters to Arabic Presentation Forms-B (fonts without joining-form lookups).</summary>
	private static void ApplyPresentationForms(ShapingRun run, Span<byte> forms)
	{
		GlyphBuffer b = run.Buffer;
		for (int i = 0; i < b.Count; i++)
		{
			int cp = b[i].CodePoint;
			if (forms[i] == Form.None)
			{
				continue;
			}

			int form = forms[i] - 1;

			// Lam followed by alef (marks between them are kept after the ligature).
			if (cp == 0x0644 && i + 1 < b.Count && ArabicFallback.IsLigatingAlef(b[i + 1].CodePoint))
			{
				int ligature = run.GlyphOf(ArabicFallback.GetLamAlef(b[i + 1].CodePoint, form is 1 or 3));
				if (ligature != 0)
				{
					b[i].Glyph = ligature;
					b[i].GlyphClass = GdefTable.ClassLigature;
					b.MergeClusters(i, i + 2);
					b.RemoveAt(i + 1);
					forms.Slice(i + 2).CopyTo(forms.Slice(i + 1));
					continue;
				}
			}

			int presentation = ArabicFallback.GetPresentationForm(cp, form);
			int glyph = presentation == 0 ? 0 : run.GlyphOf(presentation);
			if (glyph != 0)
			{
				b[i].Glyph = glyph;
			}
		}
	}

	/// <summary>The joining forms, as stored per glyph (0: not a joining letter).</summary>
	private static class Form
	{
		public const byte None = 0;
		public const byte Isolated = 1;
		public const byte Final = 2;
		public const byte Initial = 3;
		public const byte Medial = 4;
	}
}
