// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Common structure of GSUB and GPOS (OpenType 1.9 "OpenType Layout Common Table Formats"): script list, language
/// systems, feature list, lookup list (extension lookups resolved), coverage and class definition tables.
/// </summary>
internal abstract class LayoutTable
{
	private readonly int scriptList;
	private readonly int featureList;
	private readonly int lookupList;
	private readonly int extensionType;
	private readonly LayoutLookup?[] lookups;
	private readonly ulong[]?[] glyphSets;

	/// <summary>Initializes a new instance of the <see cref="LayoutTable"/> class.</summary>
	/// <remarks>Initializes the table and validates its header.</remarks>
	protected LayoutTable(FontBytes table, int extensionType)
	{
		this.Data = table;
		ReadOnlySpan<byte> d = this.Data;
		int major = BigEndian.U16(d, 0);
		if (major != 1)
		{
			throw BigEndian.Invalid("Unsupported layout table version.");
		}

		this.scriptList = BigEndian.U16(d, 4);
		this.featureList = BigEndian.U16(d, 6);
		this.lookupList = BigEndian.U16(d, 8);
		this.extensionType = extensionType;
		int count = this.lookupList == 0 ? 0 : BigEndian.U16(d, this.lookupList);
		this.lookups = new LayoutLookup?[Math.Min(count, FontLimits.MaxLookups)];
		this.glyphSets = new ulong[]?[this.lookups.Length];
	}

	/// <summary>Gets the raw table (the bytes of the font, not a copy).</summary>
	internal FontBytes Data { get; }

	/// <summary>Gets the number of lookups.</summary>
	public int LookupCount => this.lookups.Length;

	/// <summary>Returns the script tags of the script list.</summary>
	public IReadOnlyList<uint> GetScriptTags()
	{
		var result = new List<uint>();
		if (this.scriptList == 0)
		{
			return result;
		}

		ReadOnlySpan<byte> d = this.Data;
		int count = BigEndian.U16(d, this.scriptList);
		for (int i = 0; i < count; i++)
		{
			result.Add(BigEndian.U32(d, this.scriptList + 2 + (6 * i)));
		}

		return result;
	}

	/// <summary>Returns the feature tags of the feature list (with duplicates, in list order).</summary>
	public IReadOnlyList<uint> GetFeatureTags()
	{
		var result = new List<uint>();
		if (this.featureList == 0)
		{
			return result;
		}

		ReadOnlySpan<byte> d = this.Data;
		int count = BigEndian.U16(d, this.featureList);
		for (int i = 0; i < count; i++)
		{
			result.Add(BigEndian.U32(d, this.featureList + 2 + (6 * i)));
		}

		return result;
	}

	/// <summary>
	/// Returns the lookup indices (sorted, distinct) of feature <paramref name="feature"/> for the given script and
	/// language system. A missing script falls back to <c>DFLT</c>, then <c>latn</c>, then the first script; a missing
	/// language system falls back to the script's default language system.
	/// </summary>
	public int[] GetFeatureLookups(uint feature, uint script = Tags.DefaultScript, uint language = 0)
	{
		if (this.scriptList == 0 || this.featureList == 0)
		{
			return [];
		}

		ReadOnlySpan<byte> d = this.Data;
		int scriptOffset = this.FindScript(script);
		if (scriptOffset < 0)
		{
			return [];
		}

		int langSys = this.FindLangSys(scriptOffset, language);
		if (langSys < 0)
		{
			return [];
		}

		var result = new SortedSet<int>();
		int budget = FontLimits.MaxLayoutOperations;
		int required = BigEndian.U16(d, langSys + 2);
		int featureCount = BigEndian.U16(d, langSys + 4);
		int totalFeatures = BigEndian.U16(d, this.featureList);
		for (int i = -1; i < featureCount; i++)
		{
			int featureIndex = i < 0 ? required : BigEndian.U16(d, langSys + 6 + (2 * i));
			if (featureIndex == 0xFFFF || featureIndex >= totalFeatures)
			{
				continue;
			}

			int record = this.featureList + 2 + (6 * featureIndex);
			if (BigEndian.U32(d, record) != feature)
			{
				continue;
			}

			int featureTable = this.featureList + BigEndian.U16(d, record + 4);
			int lookupCount = BigEndian.U16(d, featureTable + 2);
			for (int k = 0; k < lookupCount; k++)
			{
				if (--budget < 0)
				{
					throw BigEndian.Invalid("Too many feature lookups.");
				}

				int index = BigEndian.U16(d, featureTable + 4 + (2 * k));
				if (index < this.lookups.Length)
				{
					result.Add(index);
				}
			}
		}

		return result.ToArray();
	}

	/// <summary>Returns the offset of the script table tagged exactly <paramref name="script"/>, or -1.</summary>
	internal int FindScriptTable(uint script)
	{
		if (this.scriptList == 0)
		{
			return -1;
		}

		ReadOnlySpan<byte> d = this.Data;
		int count = BigEndian.U16(d, this.scriptList);
		for (int i = 0; i < count; i++)
		{
			int r = this.scriptList + 2 + (6 * i);
			if (BigEndian.U32(d, r) == script)
			{
				return this.scriptList + BigEndian.U16(d, r + 4);
			}
		}

		return -1;
	}

	/// <summary>
	/// Returns the offset of the language system <paramref name="language"/> (0: the default one) of the script table at
	/// <paramref name="scriptTable"/>, falling back to the default language system; -1 when there is none.
	/// </summary>
	internal int FindLanguageSystem(int scriptTable, uint language) => scriptTable < 0 ? -1 : this.FindLangSys(scriptTable, language);

	/// <summary>
	/// Adds the lookup indices of the feature <paramref name="feature"/> of the language system at <paramref name="langSys"/>
	/// to <paramref name="output"/> (unsorted, possibly with duplicates). The required feature counts when its tag matches.
	/// </summary>
	/// <returns>Whether the language system has the feature.</returns>
	internal bool AddFeatureLookups(int langSys, uint feature, List<int> output)
	{
		if (langSys < 0 || this.featureList == 0)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.Data;
		int required = BigEndian.U16(d, langSys + 2);
		int featureCount = BigEndian.U16(d, langSys + 4);
		int totalFeatures = BigEndian.U16(d, this.featureList);
		bool found = false;
		for (int i = -1; i < featureCount; i++)
		{
			int featureIndex = i < 0 ? required : BigEndian.U16(d, langSys + 6 + (2 * i));
			if (featureIndex == 0xFFFF || featureIndex >= totalFeatures)
			{
				continue;
			}

			int record = this.featureList + 2 + (6 * featureIndex);
			if (BigEndian.U32(d, record) != feature)
			{
				continue;
			}

			found = true;
			int featureTable = this.featureList + BigEndian.U16(d, record + 4);
			int lookupCount = Math.Min((int)BigEndian.U16(d, featureTable + 2), FontLimits.MaxLookups);
			for (int k = 0; k < lookupCount; k++)
			{
				int index = BigEndian.U16(d, featureTable + 4 + (2 * k));
				if (index < this.lookups.Length)
				{
					output.Add(index);
				}
			}
		}

		return found;
	}

	/// <summary>Returns the tag of the required feature of the language system at <paramref name="langSys"/>, or 0.</summary>
	internal uint GetRequiredFeature(int langSys)
	{
		if (langSys < 0 || this.featureList == 0)
		{
			return 0;
		}

		ReadOnlySpan<byte> d = this.Data;
		int required = BigEndian.U16(d, langSys + 2);
		return required == 0xFFFF || required >= BigEndian.U16(d, this.featureList) ? 0 : BigEndian.U32(d, this.featureList + 2 + (6 * required));
	}

	/// <summary>Returns lookup <paramref name="index"/> with extension subtables resolved.</summary>
	public LayoutLookup GetLookup(int index)
	{
		if ((uint)index >= (uint)this.lookups.Length)
		{
			throw BigEndian.Invalid("Lookup index out of range.");
		}

		if (Volatile.Read(ref this.lookups[index]) is LayoutLookup cached)
		{
			return cached;
		}

		ReadOnlySpan<byte> d = this.Data;
		int lookup = this.lookupList + BigEndian.U16(d, this.lookupList + 2 + (2 * index));
		int type = BigEndian.U16(d, lookup);
		int flags = BigEndian.U16(d, lookup + 2);
		int declared = BigEndian.U16(d, lookup + 4);
		int count = Math.Min(declared, FontLimits.MaxLookupSubtables);
		int markFilteringSet = (flags & LayoutLookup.UseMarkFilteringSet) != 0 ? BigEndian.U16(d, lookup + 6 + (2 * declared)) : -1;
		var subtables = new int[count];
		int resolvedType = type;
		for (int i = 0; i < count; i++)
		{
			int sub = lookup + BigEndian.U16(d, lookup + 6 + (2 * i));
			if (type == this.extensionType)
			{
				// Extension: format 1, extensionLookupType, 32-bit offset from the extension subtable.
				if (BigEndian.U16(d, sub) != 1)
				{
					throw BigEndian.Invalid("Invalid extension subtable.");
				}

				resolvedType = BigEndian.U16(d, sub + 2);
				long target = sub + (long)BigEndian.U32(d, sub + 4);
				if (resolvedType == this.extensionType || !BigEndian.InRange(d, target, 2))
				{
					throw BigEndian.Invalid("Invalid extension subtable.");
				}

				sub = (int)target;
			}

			subtables[i] = sub;
		}

		var result = new LayoutLookup(resolvedType, flags, subtables, markFilteringSet);
		Volatile.Write(ref this.lookups[index], result);
		return result;
	}

	/// <summary>
	/// Returns the glyphs a lookup can start at (the union of the first coverage table of its subtables) as a bit set
	/// indexed by glyph id, or null when it cannot tell (an unknown subtable format). Cached; a lookup whose subtables
	/// are malformed gets null, so the engine tries it on every glyph and the subtable code rejects it.
	/// </summary>
	internal ulong[]? GetLookupGlyphSet(int index)
	{
		if ((uint)index >= (uint)this.glyphSets.Length)
		{
			return null;
		}

		ulong[]? set = Volatile.Read(ref this.glyphSets[index]);
		if (set is not null)
		{
			return set.Length == 0 ? null : set;
		}

		set = this.BuildGlyphSet(index) ?? [];
		Volatile.Write(ref this.glyphSets[index], set);
		return set.Length == 0 ? null : set;
	}

	/// <summary>Returns the offset of the coverage table of the first input glyph of a subtable, or -1 when unknown.</summary>
	protected abstract int FirstCoverage(int lookupType, int subtable);

	private ulong[]? BuildGlyphSet(int index)
	{
		try
		{
			LayoutLookup lookup = this.GetLookup(index);
			ReadOnlySpan<byte> d = this.Data;
			var set = new ulong[1024];
			int max = 0;
			int budget = FontLimits.MaxLayoutOperations;
			foreach (int sub in lookup.Subtables)
			{
				int coverage = this.FirstCoverage(lookup.Type, sub);
				if (coverage < 0)
				{
					return null;
				}

				int format = BigEndian.U16(d, coverage);
				int count = BigEndian.U16(d, coverage + 2);
				for (int i = 0; i < count; i++)
				{
					if (format == 1)
					{
						int g = BigEndian.U16(d, coverage + 4 + (2 * i));
						set[g >> 6] |= 1UL << (g & 63);
						max = Math.Max(max, g);
						budget--;
					}
					else if (format == 2)
					{
						int r = coverage + 4 + (6 * i);
						int start = BigEndian.U16(d, r);
						int end = BigEndian.U16(d, r + 2);
						for (int g = start; g <= end; g++)
						{
							set[g >> 6] |= 1UL << (g & 63);
						}

						max = Math.Max(max, end);
						budget -= Math.Max(1, end - start + 1);
					}
					else
					{
						return null;
					}

					if (budget < 0)
					{
						return null;
					}
				}
			}

			// Only the words up to the largest covered glyph are kept (fonts rarely use all 65536 ids).
			Array.Resize(ref set, (max >> 6) + 1);
			return set;
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	/// <summary>Returns the offset of the first coverage of a contextual (5/7) or chained contextual (6/8) subtable.</summary>
	protected int ContextFirstCoverage(int sub, bool chained)
	{
		ReadOnlySpan<byte> d = this.Data;
		int format = BigEndian.U16(d, sub);
		if (format is 1 or 2)
		{
			return sub + BigEndian.U16(d, sub + 2);
		}

		if (format != 3)
		{
			return -1;
		}

		if (!chained)
		{
			return BigEndian.U16(d, sub + 2) == 0 ? -1 : sub + BigEndian.U16(d, sub + 6);
		}

		int backtrack = BigEndian.U16(d, sub + 2);
		int input = sub + 4 + (2 * backtrack);
		return BigEndian.U16(d, input) == 0 ? -1 : sub + BigEndian.U16(d, input + 2);
	}

	/// <summary>Returns the coverage index of <paramref name="glyph"/> in the coverage table at <paramref name="offset"/>, or -1.</summary>
	internal int Coverage(int offset, int glyph) => CoverageIndex(this.Data, offset, glyph);

	/// <summary>Returns the class of <paramref name="glyph"/> in the class definition at <paramref name="offset"/> (0 by default).</summary>
	internal int ClassOf(int offset, int glyph) => ClassIndex(this.Data, offset, glyph);

	/// <summary>Returns the coverage index of <paramref name="glyph"/> in the coverage table of <paramref name="d"/> at <paramref name="offset"/>, or -1.</summary>
	internal static int CoverageIndex(ReadOnlySpan<byte> d, int offset, int glyph)
	{
		int format = BigEndian.U16(d, offset);
		int count = BigEndian.U16(d, offset + 2);
		int lo = 0, hi = count - 1;
		if (format == 1)
		{
			while (lo <= hi)
			{
				int mid = (lo + hi) >> 1;
				int g = BigEndian.U16(d, offset + 4 + (2 * mid));
				if (glyph < g)
				{
					hi = mid - 1;
				}
				else if (glyph > g)
				{
					lo = mid + 1;
				}
				else
				{
					return mid;
				}
			}

			return -1;
		}

		if (format == 2)
		{
			while (lo <= hi)
			{
				int mid = (lo + hi) >> 1;
				int r = offset + 4 + (6 * mid);
				int start = BigEndian.U16(d, r);
				int end = BigEndian.U16(d, r + 2);
				if (glyph < start)
				{
					hi = mid - 1;
				}
				else if (glyph > end)
				{
					lo = mid + 1;
				}
				else
				{
					return BigEndian.U16(d, r + 4) + (glyph - start);
				}
			}

			return -1;
		}

		throw BigEndian.Invalid("Unknown coverage format.");
	}

	/// <summary>Returns the class of <paramref name="glyph"/> in the class definition of <paramref name="d"/> at <paramref name="offset"/> (0 by default).</summary>
	internal static int ClassIndex(ReadOnlySpan<byte> d, int offset, int glyph)
	{
		int format = BigEndian.U16(d, offset);
		if (format == 1)
		{
			int start = BigEndian.U16(d, offset + 2);
			int count = BigEndian.U16(d, offset + 4);
			int i = glyph - start;
			return i >= 0 && i < count ? BigEndian.U16(d, offset + 6 + (2 * i)) : 0;
		}

		if (format == 2)
		{
			int count = BigEndian.U16(d, offset + 2);
			int lo = 0, hi = count - 1;
			while (lo <= hi)
			{
				int mid = (lo + hi) >> 1;
				int r = offset + 4 + (6 * mid);
				int start = BigEndian.U16(d, r);
				int end = BigEndian.U16(d, r + 2);
				if (glyph < start)
				{
					hi = mid - 1;
				}
				else if (glyph > end)
				{
					lo = mid + 1;
				}
				else
				{
					return BigEndian.U16(d, r + 4);
				}
			}

			return 0;
		}

		throw BigEndian.Invalid("Unknown class definition format.");
	}

	private int FindScript(uint script)
	{
		ReadOnlySpan<byte> d = this.Data;
		int count = BigEndian.U16(d, this.scriptList);
		if (count == 0)
		{
			return -1;
		}

		int found = -1;
		foreach (uint wanted in new[] { script, Tags.DefaultScript, Tags.LatinScript })
		{
			for (int i = 0; i < count && found < 0; i++)
			{
				if (BigEndian.U32(d, this.scriptList + 2 + (6 * i)) == wanted)
				{
					found = i;
				}
			}

			if (found >= 0)
			{
				break;
			}
		}

		if (found < 0)
		{
			found = 0;
		}

		return this.scriptList + BigEndian.U16(d, this.scriptList + 6 + (6 * found));
	}

	private int FindLangSys(int script, uint language)
	{
		ReadOnlySpan<byte> d = this.Data;
		int defaultLangSys = BigEndian.U16(d, script);
		int count = BigEndian.U16(d, script + 2);
		if (language != 0)
		{
			for (int i = 0; i < count; i++)
			{
				int r = script + 4 + (6 * i);
				if (BigEndian.U32(d, r) == language)
				{
					return script + BigEndian.U16(d, r + 4);
				}
			}
		}

		if (defaultLangSys != 0)
		{
			return script + defaultLangSys;
		}

		return count > 0 ? script + BigEndian.U16(d, script + 8) : -1;
	}
}
