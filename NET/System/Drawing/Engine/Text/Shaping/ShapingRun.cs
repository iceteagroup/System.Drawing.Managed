// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The state of one run being shaped, as the shapers see it.</summary>
internal sealed class ShapingRun
{
	/// <summary>Initializes a new instance of the <see cref="ShapingRun"/> class.</summary>
	/// <param name="buffer">The glyph buffer.</param>
	/// <param name="engine">The lookup engine.</param>
	/// <param name="probe">A scratch buffer for <see cref="LookupEngine.WouldSubstitute"/>.</param>
	public ShapingRun(GlyphBuffer buffer, LookupEngine engine, GlyphBuffer probe)
	{
		this.Buffer = buffer;
		this.Engine = engine;
		this.Probe = probe;
	}

	/// <summary>Gets the glyph buffer.</summary>
	public GlyphBuffer Buffer { get; }

	/// <summary>Gets the lookup engine.</summary>
	public LookupEngine Engine { get; }

	/// <summary>Gets the probe buffer.</summary>
	public GlyphBuffer Probe { get; }

	/// <summary>Gets or sets the face.</summary>
	public OpenTypeFace Face { get; set; } = null!;

	/// <summary>Gets or sets the plan.</summary>
	public ShapePlan Plan { get; set; } = null!;

	/// <summary>Gets or sets the script.</summary>
	public UnicodeScript Script { get; set; }

	/// <summary>Gets or sets the whole text (the run is a part of it; the rest is context).</summary>
	public ReadOnlyMemory<char> Text { get; set; }

	/// <summary>Gets or sets the index of the run in the text.</summary>
	public int Start { get; set; }

	/// <summary>Gets or sets the length of the run.</summary>
	public int Length { get; set; }

	/// <summary>Returns the glyph of <paramref name="codePoint"/> in the face (0 when missing).</summary>
	public int GlyphOf(int codePoint) => this.Face.GetGlyphIndex(codePoint);

	/// <summary>
	/// Returns whether a GSUB feature would substitute <paramref name="glyphs"/>; with <paramref name="ignoreContext"/>
	/// chaining rules match their input only (see <see cref="LookupEngine.WouldSubstitute"/>).
	/// </summary>
	public bool WouldSubstitute(uint feature, ReadOnlySpan<int> glyphs, bool ignoreContext = false)
	{
		int[] lookups = this.Plan.LookupsOf(feature);
		if (lookups.Length == 0 || this.Plan.Gsub is not { } gsub)
		{
			return false;
		}

		// Glyph pairs (the Indic and USE form probes) are cached in the plan: the result depends on the font only.
		// (The tags are ASCII: the high bit keys the probes without context apart.)
		uint key = ignoreContext ? feature | 0x80000000u : feature;
		if (glyphs.Length == 2 && this.Plan.TryGetProbe(key, glyphs[0], glyphs[1], out bool cached))
		{
			return cached;
		}

		bool result = this.Engine.WouldSubstitute(gsub, lookups, this.Probe, glyphs, ignoreContext);
		if (glyphs.Length == 2)
		{
			this.Plan.SetProbe(key, glyphs[0], glyphs[1], result);
		}

		return result;
	}

	/// <summary>Returns a glyph info for <paramref name="codePoint"/> at <paramref name="cluster"/> (used to insert glyphs).</summary>
	public GlyphInfo MakeGlyph(int codePoint, int cluster, uint mask)
	{
		int glyph = this.GlyphOf(codePoint);
		return new GlyphInfo
		{
			Glyph = glyph,
			CodePoint = codePoint,
			Cluster = cluster,
			Mask = mask,
			GlyphClass = TextShaper.ClassOf(this.Plan.Gdef, glyph, codePoint),
		};
	}
}
