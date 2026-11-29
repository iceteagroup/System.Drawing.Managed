// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// The features of a face for one script and shaper, resolved to lookups (OpenType "Features and lookups": the
/// script and default language system of the font, lookups applied in lookup list order within a stage). Immutable;
/// cached per face.
/// </summary>
internal sealed class ShapePlan
{
	/// <summary>The feature bit shared by every global feature.</summary>
	public const uint GlobalBit = 1;

	/// <summary>The most probe results a plan keeps (bounded by the glyph pairs of a font).</summary>
	private const int MaxProbes = 8192;

	private static readonly ConditionalWeakTable<OpenTypeFace, Dictionary<(long Key, int Features), ShapePlan>> Cache = new();

	private readonly uint[] featureTags;
	private readonly uint[] featureMasks;
	private readonly Dictionary<uint, int[]> featureLookups;
	private readonly ConcurrentDictionary<ulong, bool> probes = new();

	private ShapePlan(OpenTypeFace face, ShaperKind shaper, uint[] scriptTags, IReadOnlyList<FeatureRequest> gsubFeatures, IReadOnlyList<FeatureRequest> gposFeatures)
	{
		this.Shaper = shaper;
		this.Gdef = face.Gdef;
		this.Gsub = face.Gsub;
		this.Gpos = face.Gpos;

		// Bits: 0 for the global features, then one per masked feature.
		var tags = new List<uint>();
		var masks = new List<uint>();
		uint nextBit = 2;
		foreach (FeatureRequest f in gsubFeatures.Concat(gposFeatures))
		{
			if (!f.Global && !tags.Contains(f.Tag) && nextBit != 0)
			{
				tags.Add(f.Tag);
				masks.Add(nextBit);
				nextBit <<= 1;
			}
		}

		this.featureTags = tags.ToArray();
		this.featureMasks = masks.ToArray();
		this.featureLookups = new Dictionary<uint, int[]>();

		this.GsubStages = this.Build(this.Gsub, scriptTags, gsubFeatures, out uint gsubScript);
		this.GposStages = this.Build(this.Gpos, scriptTags, gposFeatures, out uint gposScript);
		this.GsubScript = gsubScript;
		this.GposScript = gposScript;
		this.IndicV2 = ScriptShaping.IsIndicV2(gsubScript);
	}

	/// <summary>Gets the shaper.</summary>
	public ShaperKind Shaper { get; }

	/// <summary>Gets the GSUB table, if any.</summary>
	public GsubTable? Gsub { get; }

	/// <summary>Gets the GPOS table, if any.</summary>
	public GposTable? Gpos { get; }

	/// <summary>Gets the GDEF table, if any.</summary>
	public GdefTable? Gdef { get; }

	/// <summary>Gets the GSUB script tag used (0 when the font has none of the script's tags nor <c>DFLT</c>).</summary>
	public uint GsubScript { get; }

	/// <summary>Gets the GPOS script tag used.</summary>
	public uint GposScript { get; }

	/// <summary>Gets a value indicating whether the GSUB script is an Indic version 2 tag.</summary>
	public bool IndicV2 { get; }

	/// <summary>Gets the GSUB stages.</summary>
	public ShapeStage[] GsubStages { get; }

	/// <summary>Gets the GPOS stages.</summary>
	public ShapeStage[] GposStages { get; }

	/// <summary>
	/// Gets a value indicating whether GPOS has kerning (the <c>kern</c> feature) for the script and language of the
	/// plan; when it has none, browsers kern with the <c>kern</c> table (HarfBuzz).
	/// </summary>
	public bool HasGposKerning { get; private set; }

	/// <summary>
	/// Returns the plan of <paramref name="face"/> for <paramref name="key"/> (script, shaper, options), building it from
	/// the shaper's features the first time.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="key">The cache key of the script, shaper and options.</param>
	/// <param name="shaper">The shaper.</param>
	/// <param name="script">The script.</param>
	/// <param name="kerning">Whether the plan applies the <c>kern</c> feature.</param>
	/// <param name="scriptTags">The script tags to use instead of the script's, or null.</param>
	/// <param name="browserFeatures">
	/// Whether the default shaper also applies the features browsers turn on by default for horizontal text: the
	/// standard and contextual ligatures (<c>liga</c>, <c>clig</c>, <c>calt</c>, <c>rclt</c>).
	/// </param>
	/// <param name="features">The features the text turns on or off (CSS <c>font-feature-settings</c>), or null.</param>
	/// <returns>The plan.</returns>
	public static ShapePlan Get(OpenTypeFace face, long key, ComplexShaper shaper, UnicodeScript script, bool kerning, uint[]? scriptTags, bool browserFeatures = false, FontFeatureSettings? features = null)
	{
		Dictionary<(long Key, int Features), ShapePlan> plans = Cache.GetValue(face, static _ => new Dictionary<(long Key, int Features), ShapePlan>());
		var cacheKey = (key, features?.Id ?? 0);
		lock (plans)
		{
			if (plans.TryGetValue(cacheKey, out ShapePlan? plan))
			{
				return plan;
			}
		}

		uint[] tags = scriptTags ?? ScriptShaping.GetScriptTags(script);
		if (tags.Length == 0 && shaper.Kind == ShaperKind.Default)
		{
			tags = [Tags.LatinScript];
		}

		(IReadOnlyList<FeatureRequest> gsub, IReadOnlyList<FeatureRequest> gpos) = shaper.GetFeatures(script);
		if (kerning)
		{
			gpos = [.. gpos, new FeatureRequest(Tags.KernFeature, 0)];
		}

		if (browserFeatures && shaper.Kind == ShaperKind.Default)
		{
			gsub = [.. gsub, new FeatureRequest(FeatureTags.Rclt, 1), new FeatureRequest(FeatureTags.Calt, 1), new FeatureRequest(FeatureTags.Clig, 1), new FeatureRequest(FeatureTags.Liga, 1)];

			// HarfBuzz's horizontal positioning features besides kern: cursive attachment and distances (Segoe UI Emoji
			// kerns its Latin letters with dist: "AVAVAV To Ty WA LT Yo P. r," is 192.45 px at 16 px in Chromium).
			gpos = [.. gpos, new FeatureRequest(FeatureTags.Curs, 0), new FeatureRequest(FeatureTags.Dist, 0)];
		}

		if (features is not null)
		{
			// The features the text turns on join the stage of the ligatures (or the last stage); those it turns off are
			// left out.
			int Stage(IReadOnlyList<FeatureRequest> list)
			{
				foreach (FeatureRequest f in list)
				{
					if (f.Tag == FeatureTags.Liga)
					{
						return f.Stage;
					}
				}

				return list.Count == 0 ? 0 : list.Max(f => f.Stage);
			}

			gsub = features.Apply(gsub, Stage(gsub));
			gpos = features.Apply(gpos, Stage(gpos));
		}

		var created = new ShapePlan(face, shaper.Kind, tags, gsub, gpos);
		lock (plans)
		{
			// The keys of a face are few (bounded by the scripts, shapers, options and the feature settings in use).
			plans.TryAdd(cacheKey, created);
			return plans[cacheKey];
		}
	}

	/// <summary>Returns the bit of a masked feature (0 when the plan has no such masked feature).</summary>
	public uint MaskOf(uint tag)
	{
		for (int i = 0; i < this.featureTags.Length; i++)
		{
			if (this.featureTags[i] == tag)
			{
				return this.featureMasks[i];
			}
		}

		return 0;
	}

	/// <summary>Returns a cached result of probing <paramref name="feature"/> on a glyph pair, if any.</summary>
	public bool TryGetProbe(uint feature, int first, int second, out bool result)
		=> this.probes.TryGetValue(ProbeKey(feature, first, second), out result);

	/// <summary>Caches the result of probing <paramref name="feature"/> on a glyph pair (until the cache is full).</summary>
	public void SetProbe(uint feature, int first, int second, bool result)
	{
		if (this.probes.Count < MaxProbes)
		{
			this.probes.TryAdd(ProbeKey(feature, first, second), result);
		}
	}

	/// <summary>Returns the GSUB lookups of feature <paramref name="tag"/> (empty when the font has none).</summary>
	public int[] LookupsOf(uint tag) => this.featureLookups.TryGetValue(tag, out int[]? lookups) ? lookups : [];

	private static ulong ProbeKey(uint feature, int first, int second) => ((ulong)feature << 32) | ((ulong)(first & 0xFFFF) << 16) | (uint)(second & 0xFFFF);

	private ShapeStage[] Build(LayoutTable? table, uint[] scriptTags, IReadOnlyList<FeatureRequest> features, out uint script)
	{
		script = 0;
		if (table is null || features.Count == 0)
		{
			return [];
		}

		int langSys = -1;
		try
		{
			foreach (uint tag in scriptTags.Append(Tags.DefaultScript))
			{
				int scriptTable = table.FindScriptTable(tag);
				if (scriptTable >= 0)
				{
					langSys = table.FindLanguageSystem(scriptTable, 0);
					script = tag;
					break;
				}
			}

			if (langSys < 0)
			{
				return [];
			}

			var stages = new List<ShapeStage>();
			var lookups = new List<int>();
			foreach (IGrouping<int, FeatureRequest> stage in features.GroupBy(f => f.Stage).OrderBy(g => g.Key))
			{
				var byLookup = new SortedDictionary<int, uint>();
				foreach (FeatureRequest f in stage)
				{
					lookups.Clear();
					if (!table.AddFeatureLookups(langSys, f.Tag, lookups))
					{
						continue;
					}

					uint bit = f.Global ? GlobalBit : this.MaskOf(f.Tag);
					if (bit == 0)
					{
						continue;
					}

					if (table is GsubTable)
					{
						this.featureLookups[f.Tag] = lookups.Distinct().Order().ToArray();
					}
					else if (f.Tag == Tags.KernFeature && lookups.Count > 0)
					{
						this.HasGposKerning = true;
					}

					foreach (int lookup in lookups)
					{
						byLookup[lookup] = byLookup.TryGetValue(lookup, out uint m) ? m | bit : bit;
					}
				}

				if (byLookup.Count > 0)
				{
					stages.Add(new ShapeStage(stage.Key, byLookup.Keys.ToArray(), byLookup.Values.ToArray()));
				}
			}

			return stages.ToArray();
		}
		catch (InvalidDataException)
		{
			// A malformed script or feature list: no features.
			return [];
		}
	}
}
