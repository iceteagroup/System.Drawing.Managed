// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// The default shaper: <c>ccmp</c>, <c>locl</c> and <c>rlig</c> substitutions and mark attachment (<c>mark</c>,
/// <c>mkmk</c>). GDI+ DrawString applies no optional ligatures (<c>liga</c>) and no kerning, so neither is here.
/// </summary>
internal class DefaultShaper : ComplexShaper
{
	/// <inheritdoc/>
	public override ShaperKind Kind => ShaperKind.Default;

	/// <inheritdoc/>
	public override (IReadOnlyList<FeatureRequest> Gsub, IReadOnlyList<FeatureRequest> Gpos) GetFeatures(UnicodeScript script)
		=> ([new(FeatureTags.Ccmp, 0), new(FeatureTags.Locl, 0), new(FeatureTags.Rlig, 1)],
			[new(FeatureTags.Mark, 0), new(FeatureTags.Mkmk, 0)]);
}
