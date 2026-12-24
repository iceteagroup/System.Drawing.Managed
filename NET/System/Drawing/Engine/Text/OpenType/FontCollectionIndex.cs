// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A set of indexed faces with GDI-like family and style matching: the font list behind
/// <c>InstalledFontCollection</c> (<see cref="SystemFonts"/>) and <c>PrivateFontCollection</c>
/// (<see cref="PrivateFontStore"/>).
/// </summary>
internal class FontCollectionIndex
{
	/// <summary>The weight from which CSS simulates bold when the family has no such face.</summary>
	public const int BoldWeight = 600;

	private readonly object sync = new();
	private readonly List<FontFaceInfo> faces = new();

	// Immutable snapshots, replaced (not changed) when faces are added: lookups read them without locking.
	private volatile NameMaps? maps;
	private volatile string[]? families;
	private int version;

	/// <summary>Gets a number that changes each time faces are added (for caches of the family list).</summary>
	public int Version => Volatile.Read(ref this.version);

	/// <summary>Gets a snapshot of the indexed faces.</summary>
	public IReadOnlyList<FontFaceInfo> Faces
	{
		get
		{
			lock (this.sync)
			{
				return this.faces.ToArray();
			}
		}
	}

	/// <summary>
	/// Gets the family names (legacy name ID 1, English), distinct and sorted case-insensitively, of the faces with
	/// outlines (GDI+ does not list bitmap-only fonts).
	/// </summary>
	public IReadOnlyList<string> FamilyNames
	{
		get
		{
			string[]? result = this.families;
			if (result is not null)
			{
				return result;
			}

			lock (this.sync)
			{
				if (this.families is null)
				{
					var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
					foreach (FontFaceInfo f in this.faces)
					{
						if (f.OutlineFormat != OutlineFormat.None && f.FamilyName.Length > 0)
						{
							set.Add(f.FamilyName);
						}
					}

					this.families = set.ToArray();
				}

				return this.families;
			}
		}
	}

	/// <summary>Returns whether a family named <paramref name="familyName"/> exists (any language, any name kind GDI accepts).</summary>
	public bool ContainsFamily(string familyName) => this.FindFamily(familyName).Count > 0;

	/// <summary>
	/// Returns the faces of <paramref name="familyName"/>: legacy family names (ID 1, all languages) first, then
	/// typographic (ID 16) and WWS (ID 21) family names, then full names (ID 4), all case-insensitive.
	/// </summary>
	// GDI+ parity: unverified (whether GDI+ FontFamily accepts typographic/full names; GDI's CreateFont accepts full names)
	public IReadOnlyList<FontFaceInfo> FindFamily(string familyName)
	{
		Arguments.ThrowIfNull(familyName);
		string key = familyName.Trim();
		NameMaps names = this.maps ?? this.BuildMaps();
		if (names.ByFamily.TryGetValue(key, out FontFaceInfo[]? list) || names.ByTypographicFamily.TryGetValue(key, out list) || names.ByFullName.TryGetValue(key, out list))
		{
			return list;
		}

		return [];
	}

	/// <summary>
	/// Chooses the face of <paramref name="familyName"/> for <paramref name="style"/> like GDI does, or returns
	/// <see langword="null"/> when the family does not exist.
	/// </summary>
	/// <remarks>
	/// The face whose italic flag matches wins first (a missing italic is simulated with a shear, a missing upright
	/// face falls back to the italic one), then the closest weight to 700 (bold) or 400 (regular), preferring heavier
	/// faces for bold and lighter ones for regular on ties. Bold is simulated when bold is requested and the chosen
	/// face is not bold.
	/// </remarks>
	// GDI+ parity: unverified (GDI's mapper penalties for bold-italic requests in families with only Bold and Italic)
	public FontMatch? Match(string familyName, FontStyleFlags style)
	{
		IReadOnlyList<FontFaceInfo> candidates = this.FindFamily(familyName);
		if (candidates.Count == 0)
		{
			return null;
		}

		// A full-name match ("Arial Bold") selects exactly that face.
		foreach (FontFaceInfo f in candidates)
		{
			if (!ContainsName(f.FamilyNames, familyName) && !ContainsName(f.TypographicFamilyNames, familyName) && !ContainsName(f.WwsFamilyNames, familyName) && ContainsName(f.FullNames, familyName))
			{
				return Simulate(f, style);
			}
		}

		bool wantBold = (style & FontStyleFlags.Bold) != 0;
		bool wantItalic = (style & FontStyleFlags.Italic) != 0;
		int target = wantBold ? 700 : 400;
		FontFaceInfo? best = null;
		long bestScore = long.MaxValue;
		foreach (FontFaceInfo f in candidates)
		{
			long score = (f.IsItalic == wantItalic ? 0 : 100_000)
				+ (Math.Abs(f.Weight - target) * 10)
				+ (wantBold ? (f.Weight < target ? 5 : 0) : (f.Weight > target ? 5 : 0))
				+ (Math.Abs(f.WidthClass - 5) * 10_000);
			if (score < bestScore)
			{
				bestScore = score;
				best = f;
			}
		}

		return Simulate(best!, style);
	}

	/// <summary>
	/// Chooses the face of <paramref name="familyName"/> for a CSS <c>font-weight</c>, or returns <see langword="null"/>
	/// when the family does not exist. The faces of the typographic family count too: the weights other than regular and
	/// bold are GDI families of their own (Segoe UI Semibold, of the typographic family Segoe UI).
	/// </summary>
	/// <param name="familyName">The family.</param>
	/// <param name="style">The style; its bold flag is not used.</param>
	/// <param name="weight">The weight, 1 to 1000.</param>
	/// <returns>The face; bold is simulated for a weight of 600 or more when the face is lighter.</returns>
	public FontMatch? Match(string familyName, FontStyleFlags style, int weight)
	{
		IReadOnlyList<FontFaceInfo> family = this.FindFamily(familyName);
		if (family.Count == 0)
		{
			return null;
		}

		NameMaps names = this.maps ?? this.BuildMaps();
		IEnumerable<FontFaceInfo> candidates = names.ByTypographicFamily.TryGetValue(familyName.Trim(), out FontFaceInfo[]? typographic)
			? family.Union(typographic)
			: family;
		bool wantItalic = (style & FontStyleFlags.Italic) != 0;
		FontFaceInfo? best = null;
		int bestScore = int.MaxValue;
		foreach (FontFaceInfo f in candidates)
		{
			int score = (f.IsItalic == wantItalic ? 0 : 1_000_000) + (Math.Abs(f.WidthClass - 5) * 10_000) + GetWeightDistance(f.Weight, weight);
			if (score < bestScore)
			{
				bestScore = score;
				best = f;
			}
		}

		return new FontMatch(best!, weight >= BoldWeight && best!.Weight < BoldWeight, wantItalic && !best!.IsItalic);
	}

	/// <summary>
	/// Returns how far a face is from a weight in the order of CSS font matching (CSS Fonts 4, 5.2): from 400 to 500 the
	/// weights up to 500, then the lighter ones, then the heavier; below 400 the lighter ones first; above 500 the heavier.
	/// </summary>
	private static int GetWeightDistance(int weight, int desired)
	{
		int distance = Math.Abs(weight - desired);
		if (distance == 0)
		{
			return 0;
		}

		return desired is >= 400 and <= 500
			? weight > desired && weight <= 500 ? distance : weight < desired ? 1000 + distance : 2000 + distance
			: weight < desired == desired < 400 ? distance : 1000 + distance;
	}

	/// <summary>Adds faces to the index.</summary>
	public void Add(IEnumerable<FontFaceInfo> newFaces)
	{
		lock (this.sync)
		{
			this.faces.AddRange(newFaces);
			this.maps = null;
			this.families = null;
			Interlocked.Increment(ref this.version);
		}
	}

	/// <summary>
	/// Returns the family names to try for a generic family on this OS: the GDI+ name first, then metric-compatible or
	/// common installed alternatives.
	/// </summary>
	public static IReadOnlyList<string> GetGenericFamilyCandidates(GenericFamily generic)
	{
		bool mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
		return generic switch
		{
			GenericFamily.Serif => mac
				? ["Times New Roman", "Times", "Liberation Serif", "Tinos", "DejaVu Serif"]
				: ["Times New Roman", "Liberation Serif", "Tinos", "DejaVu Serif", "Noto Serif", "FreeSerif", "Caladea", "Times"],
			GenericFamily.Monospace => mac
				? ["Courier New", "Courier", "Menlo", "Liberation Mono", "Cousine", "DejaVu Sans Mono"]
				: ["Courier New", "Liberation Mono", "Cousine", "DejaVu Sans Mono", "Noto Sans Mono", "FreeMono", "Courier"],
			_ => mac
				? ["Microsoft Sans Serif", "Arial", "Helvetica", "Liberation Sans", "Arimo", "DejaVu Sans"]
				: ["Microsoft Sans Serif", "Arial", "Liberation Sans", "Arimo", "DejaVu Sans", "Noto Sans", "FreeSans", "Carlito"],
		};
	}

	/// <summary>
	/// Returns the metric-compatible substitutes of a well-known Windows family (e.g. Arial → Liberation Sans, Arimo).
	/// </summary>
	public static IReadOnlyList<string> GetSubstitutes(string familyName)
		=> familyName.Trim().ToLowerInvariant() switch
		{
			"arial" or "helvetica" or "microsoft sans serif" or "ms sans serif" or "tahoma" or "verdana" or "segoe ui" => ["Liberation Sans", "Arimo", "Arial", "DejaVu Sans"],
			"times new roman" or "times" or "ms serif" or "georgia" => ["Liberation Serif", "Tinos", "Times New Roman", "DejaVu Serif"],
			"courier new" or "courier" or "consolas" or "lucida console" => ["Liberation Mono", "Cousine", "Courier New", "DejaVu Sans Mono"],
			"calibri" => ["Carlito"],
			"cambria" => ["Caladea"],
			_ => [],
		};

	/// <summary>Returns the first installed family of <see cref="GetGenericFamilyCandidates"/>, or <see langword="null"/>.</summary>
	public string? ResolveGenericFamily(GenericFamily generic)
	{
		foreach (string name in GetGenericFamilyCandidates(generic))
		{
			if (this.FindFamily(name).Count > 0)
			{
				return this.FindFamily(name)[0].FamilyName;
			}
		}

		// Last resort: any family whose faces look like the generic kind (PANOSE / fixed pitch), else the first family.
		foreach (FontFaceInfo f in this.Faces)
		{
			if (f.OutlineFormat == OutlineFormat.None || f.IsSymbol)
			{
				continue;
			}

			bool mono = f.IsFixedPitch;
			bool serif = f.Panose[0] == 2 && f.Panose[1] is >= 2 and <= 10;
			if ((generic == GenericFamily.Monospace && mono) || (generic == GenericFamily.Serif && serif && !mono) || (generic == GenericFamily.SansSerif && !serif && !mono))
			{
				return f.FamilyName;
			}
		}

		return this.FamilyNames.Count > 0 ? this.FamilyNames[0] : null;
	}

	/// <summary>
	/// Resolves a request like the GDI+ <c>Font</c> constructor: the family itself, else a metric-compatible
	/// substitute, else the generic sans serif family. Returns <see langword="null"/> only for an empty index.
	/// </summary>
	// GDI+ parity: verified (Wisej QA #3106: GDI+ Font("Unknown", ...) falls back to Microsoft Sans Serif on Windows)
	public FontMatch? MatchWithFallback(string familyName, FontStyleFlags style)
	{
		FontMatch? match = this.Match(familyName, style);
		if (match is not null)
		{
			return match;
		}

		foreach (string substitute in GetSubstitutes(familyName))
		{
			match = this.Match(substitute, style);
			if (match is not null)
			{
				return match;
			}
		}

		string? generic = this.ResolveGenericFamily(GenericFamily.SansSerif);
		return generic is null ? null : this.Match(generic, style);
	}

	private static FontMatch Simulate(FontFaceInfo face, FontStyleFlags style)
		=> new(face, (style & FontStyleFlags.Bold) != 0 && !face.IsBold, (style & FontStyleFlags.Italic) != 0 && !face.IsItalic);

	private static bool ContainsName(IReadOnlyList<string> names, string name)
	{
		foreach (string n in names)
		{
			if (n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Builds (under the lock) and publishes the name maps of the current faces.</summary>
	private NameMaps BuildMaps()
	{
		lock (this.sync)
		{
			if (this.maps is { } existing)
			{
				return existing;
			}

			var family = new Dictionary<string, List<FontFaceInfo>>(StringComparer.OrdinalIgnoreCase);
			var typographic = new Dictionary<string, List<FontFaceInfo>>(StringComparer.OrdinalIgnoreCase);
			var full = new Dictionary<string, List<FontFaceInfo>>(StringComparer.OrdinalIgnoreCase);
			foreach (FontFaceInfo f in this.faces)
			{
				AddAll(family, f.FamilyNames.Count > 0 ? f.FamilyNames : [f.FamilyName], f);
				AddAll(typographic, f.TypographicFamilyNames, f);
				AddAll(typographic, f.WwsFamilyNames, f);
				AddAll(full, f.FullNames, f);
			}

			var result = new NameMaps(Freeze(family), Freeze(typographic), Freeze(full));
			this.maps = result;
			return result;
		}
	}

	/// <summary>Keeps the faces with outlines (what lookups return) as read-only arrays.</summary>
	private static Dictionary<string, FontFaceInfo[]> Freeze(Dictionary<string, List<FontFaceInfo>> map)
	{
		var result = new Dictionary<string, FontFaceInfo[]>(map.Count, StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, List<FontFaceInfo>> entry in map)
		{
			// A name whose faces are all bitmap-only still matches (and finds nothing), as before.
			result[entry.Key] = entry.Value.FindAll(x => x.OutlineFormat != OutlineFormat.None).ToArray();
		}

		return result;
	}

	private static void AddAll(Dictionary<string, List<FontFaceInfo>> map, IReadOnlyList<string> names, FontFaceInfo face)
	{
		foreach (string name in names)
		{
			string key = name.Trim();
			if (key.Length == 0)
			{
				continue;
			}

			if (!map.TryGetValue(key, out List<FontFaceInfo>? list))
			{
				map[key] = list = new List<FontFaceInfo>();
			}

			if (!list.Contains(face))
			{
				list.Add(face);
			}
		}
	}

	/// <summary>The family, typographic family and full name maps of one set of faces (never changed once built).</summary>
	private sealed record NameMaps(
		Dictionary<string, FontFaceInfo[]> ByFamily,
		Dictionary<string, FontFaceInfo[]> ByTypographicFamily,
		Dictionary<string, FontFaceInfo[]> ByFullName);
}
