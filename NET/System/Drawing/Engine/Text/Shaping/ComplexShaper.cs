// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>A script shaping model: the features it asks for and its work before, between and after the lookups.</summary>
internal abstract class ComplexShaper
{
	/// <summary>Gets the shaper kind.</summary>
	public abstract ShaperKind Kind { get; }

	/// <summary>Gets the GSUB stage number before which <see cref="Pause"/> runs, or <see cref="int.MaxValue"/>.</summary>
	public virtual int PauseStage => int.MaxValue;

	/// <summary>Returns the GSUB and GPOS features of <paramref name="script"/>.</summary>
	public abstract (IReadOnlyList<FeatureRequest> Gsub, IReadOnlyList<FeatureRequest> Gpos) GetFeatures(UnicodeScript script);

	/// <summary>Prepares the buffer after the character to glyph mapping: clusters, reordering, feature masks.</summary>
	public virtual void Prepare(ShapingRun run)
	{
	}

	/// <summary>Called before the first GSUB stage whose number is at least <see cref="PauseStage"/> (once per run).</summary>
	public virtual void Pause(ShapingRun run)
	{
	}

	/// <summary>Called after the GSUB stages, before the glyphs get their advances.</summary>
	public virtual void AfterSubstitution(ShapingRun run)
	{
	}
}
