// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;
using System.Globalization;

namespace System.Drawing
{
	/// <summary>
	/// Defines a group of type faces having a similar basic design and certain variations in styles.
	/// This class cannot be inherited.
	/// </summary>
	public sealed class FontFamily : MarshalByRefObject, IDisposable
	{
		private const int NeutralLanguage = 0;

		// The last localized name of Name, for its language: a reference read and written whole (Graphics on other threads).
		private LocalizedName? localizedName;

		// The installed families of the font index version, one reference read and written whole: a multi-word struct
		// would tear under concurrent readers and writers.
		private static InstalledFamilies? installedFamilies;
		private static readonly uint WeightAxis = Tags.Make("wght");

		private readonly LayoutFace?[] layoutFaces = new LayoutFace?[4];
		private GdiFontMetrics?[]? metrics;

		/// <summary>
		/// Initializes a new instance of the <see cref="FontFamily"/> class.
		/// </summary>
		/// <param name="name">The name of the new <see cref="FontFamily"/>.</param>
		public FontFamily(string? name)
			: this(name, (FontCollection?)null)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FontFamily"/> class.
		/// </summary>
		/// <param name="name">The name of the new <see cref="FontFamily"/>.</param>
		/// <param name="fontCollection">The <see cref="FontCollection"/> that contains this <see cref="FontFamily"/>.</param>
		public FontFamily(string? name, FontCollection? fontCollection)
			: this(name, fontCollection?.Index, false)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FontFamily"/> class from the specified
		/// generic font family.
		/// </summary>
		/// <param name="genericFamily">The <see cref="GenericFontFamilies" /> from which to
		/// create the new <see cref="FontFamily" />.</param>
		public FontFamily(GenericFontFamilies genericFamily)
			: this(GetName(genericFamily), true)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FontFamily"/> class for a family of the installed fonts,
		/// falling back to a metric-compatible family or the default family (Arial, else Liberation Sans) when
		/// <paramref name="name"/> is not installed.
		/// </summary>
		/// <param name="name">The name of the family.</param>
		/// <param name="createDefaultOnFail">Whether to fall back instead of throwing.</param>
		internal FontFamily(string? name, bool createDefaultOnFail)
			: this(name, null, createDefaultOnFail)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FontFamily"/> class for a family known to exist in
		/// <paramref name="index"/>.
		/// </summary>
		/// <param name="name">The family name, as the font spells it.</param>
		/// <param name="index">The collection.</param>
		internal FontFamily(string name, FontCollectionIndex index)
		{
			this.CanonicalName = name;
			this.Index = index;
		}

		private FontFamily(string? name, FontCollectionIndex? index, bool createDefaultOnFail)
		{
			Arguments.ThrowIfNull(name, nameof(name));

			// Aliases (FontRegistry.AddAlias) apply to the installed fonts, before the metric-compatible substitutes.
			string? resolved = index is null ? FontRegistry.ResolveInstalled(name) : Resolve(index, name);
			index ??= InstalledFonts.Index;
			if (resolved is null && createDefaultOnFail)
			{
				// Prefer an installed metric-compatible family (e.g. "Times New Roman" -> "Liberation Serif")
				// so that generic serif and monospace families keep their design and their faces.
				index = InstalledFonts.Index;
				foreach (string substitute in GetMetricCompatibleNames(name))
				{
					resolved = Resolve(index, substitute);
					if (resolved is not null)
					{
						break;
					}
				}

				// Otherwise the default sans-serif family: Microsoft Sans Serif, as GDI+ (Wisej QA #3106), else Arial, else
				// Liberation Sans (metric compatible with Arial, embedded
				// in the library when the system has no Arial), then any installed family: an unknown name never fails here,
				// like the GDI+ substitution of a default family.
				resolved ??= ResolveDefault(index) ?? (index.FamilyNames.Count > 0 ? index.FamilyNames[0] : null);
			}

			if (resolved is null)
			{
				throw new ArgumentException("Font family not found.", nameof(name));
			}

			this.CanonicalName = resolved;
			this.Index = index;
		}

		/// <summary>
		/// Returns an array that contains all the <see cref="FontFamily"/> objects available for the specified graphics
		/// context: the same as <see cref="Families"/>.
		/// </summary>
		/// <param name="graphics">The <see cref="Graphics"/> (not used: the installed fonts are the same for every graphics).</param>
		/// <returns>The font families.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		[Obsolete("FontFamily.GetFamilies has been deprecated. Use Families instead.")]
		public static FontFamily[] GetFamilies(Graphics graphics)
		{
			Arguments.ThrowIfNull(graphics);
			return Families;
		}

		/// <summary>
		/// Gets an array that contains all the <see cref="FontFamily"/> objects associated with the current graphics context.
		/// </summary>
		/// <remarks>Fonts registered with <see cref="FontRegistry"/> are included as soon as they are registered.</remarks>
		public static FontFamily[] Families
		{
			get
			{
				int version = InstalledFonts.Index.Version;
				InstalledFamilies? entry = Volatile.Read(ref installedFamilies);
				if (entry is null || entry.Version != version)
				{
					entry = new InstalledFamilies(new InstalledFontCollection().Families, version);
					Volatile.Write(ref installedFamilies, entry);
				}

				return (FontFamily[])entry.Families.Clone();
			}
		}

		/// <summary>
		/// Gets a generic monospace <see cref="FontFamily"/>.
		/// </summary>
		public static FontFamily GenericMonospace => new(GenericFontFamilies.Monospace);

		/// <summary>
		/// Gets a generic sans serif <see cref="FontFamily"/> object.
		/// </summary>
		public static FontFamily GenericSansSerif => new(GenericFontFamilies.SansSerif);

		/// <summary>
		/// Gets a generic serif <see cref="FontFamily"/>.
		/// </summary>
		public static FontFamily GenericSerif => new(GenericFontFamilies.Serif);

		/// <summary>
		/// Gets the name of this <see cref="FontFamily"/> in the language of <see cref="CultureInfo.CurrentUICulture"/>
		/// when the font has a name in that language, else its English name, as System.Drawing.Common (GDI+) does: under
		/// ko-KR, Malgun Gothic is named "맑은 고딕".
		/// </summary>
		public string Name
		{
			get
			{
				int language = CultureInfo.CurrentUICulture.LCID;
				LocalizedName? cached = Volatile.Read(ref this.localizedName);
				if (cached is not null && cached.Language == language)
				{
					return cached.Name;
				}

				string name = this.GetName(language);
				Volatile.Write(ref this.localizedName, new LocalizedName(language, name));
				return name;
			}
		}

		/// <summary>
		/// Gets the name the family was resolved to in its collection (the name lookups, equality and caches use), which
		/// does not depend on the culture.
		/// </summary>
		internal string CanonicalName { get; }

		private sealed record LocalizedName(int Language, string Name);

		/// <summary>The families of <see cref="Families"/> for one version of the font index (the array is never changed).</summary>
		private sealed record InstalledFamilies(FontFamily[] Families, int Version);

		/// <summary>
		/// Gets the collection the family belongs to.
		/// </summary>
		internal FontCollectionIndex Index { get; }

		/// <summary>
		/// Returns the cell ascent, in design units, of the <see cref="FontFamily"/> of the specified style.
		/// </summary>
		/// <param name="style">A <see cref="FontStyle"/> that contains style information for the font.</param>
		/// <returns>The cell ascent for this <see cref="FontFamily"/> that uses the specified <see cref="FontStyle"/>.</returns>
		public int GetCellAscent(FontStyle style)
			=> this.GetMetrics(style).CellAscent;

		/// <summary>
		/// Returns the cell descent, in design units, of the <see cref="FontFamily"/> of the specified style.
		/// </summary>
		/// <param name="style">A <see cref="FontStyle"/> that contains style information for the font.</param>
		/// <returns>The cell descent for this <see cref="FontFamily"/> that uses the specified <see cref="FontStyle"/>.</returns>
		public int GetCellDescent(FontStyle style)
			=> this.GetMetrics(style).CellDescent;

		/// <summary>
		/// Returns the height, in design units, of the <see cref="FontFamily"/> of the specified style.
		/// </summary>
		/// <param name="style">A <see cref="FontStyle"/> that contains style information for the font.</param>
		/// <returns>The height for this <see cref="FontFamily"/> that uses the specified <see cref="FontStyle"/>.</returns>
		public int GetEmHeight(FontStyle style)
			=> this.GetMetrics(style).EmHeight;

		/// <summary>
		/// Returns the line spacing, in design units, of the <see cref="FontFamily"/> of the specified style.
		/// The line spacing is the vertical distance between the base lines of two consecutive lines of text.
		/// </summary>
		/// <param name="style">The <see cref="FontStyle" /> to apply.</param>
		/// <returns>The distance between two consecutive lines of text.</returns>
		public int GetLineSpacing(FontStyle style)
			=> this.GetMetrics(style).LineSpacing;

		/// <summary>
		/// Returns the name, in the specified language, of this <see cref="FontFamily"/>.
		/// </summary>
		/// <param name="language">The language in which the name is returned.</param>
		/// <returns>
		/// A <see cref="string"/> that represents the name, in the specified language,
		/// of this <see cref="FontFamily"/>.
		/// </returns>
		public string GetName(int language)
		{
			// GDI+ returns the name in the requested language when the font has one, else the English name.
			if (language == NeutralLanguage)
			{
				return this.CanonicalName;
			}

			// A family whose name is not one of the file's family names (a named instance of a variable font, named from
			// the instance) has no localized names. The name table comes from the index (read when the fonts were indexed),
			// not from the loaded face: Name (the current UI language) on every family of a font list or dialog loaded
			// every font file whole (566 installed fonts: 560 MB).
			NameTable? names = this.Index.Match(this.CanonicalName, FontStyleFlags.Regular)?.Face.Names;
			if (names is null || !names.GetAllNames(NameIds.FamilyName).Contains(this.CanonicalName, StringComparer.OrdinalIgnoreCase))
			{
				return this.CanonicalName;
			}

			string? localized = names.GetName(NameIds.FamilyName, language);
			return localized is null || localized.Length == 0 ? this.CanonicalName : localized;
		}

		/// <summary>
		/// Indicates whether the specified <see cref="FontStyle" /> enumeration is available.
		/// </summary>
		/// <returns><see langword="true" /> if the specified <see cref="FontStyle" /> is available; otherwise, <see langword="false" />.</returns>
		/// <param name="style">The <see cref="FontStyle" /> to test.</param>
		/// <remarks>
		/// Like GDI+, bold and italic are simulated when the family has no matching face, so any style is
		/// available as long as the family has at least one face.
		/// </remarks>
		public bool IsStyleAvailable(FontStyle style)
			=> this.Index.FindFamily(this.CanonicalName).Count > 0;

		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			if (obj == this)
			{
				return true;
			}

			return obj is FontFamily family
				&& ReferenceEquals(family.Index, this.Index)
				&& string.Equals(family.CanonicalName, this.CanonicalName, StringComparison.OrdinalIgnoreCase);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
			=> StringComparer.OrdinalIgnoreCase.GetHashCode(this.CanonicalName);

		/// <inheritdoc/>
		public override string ToString()
			=> string.Format(CultureInfo.CurrentCulture, "[{0}: Name={1}]", this.GetType().Name, this.Name);

		/// <inheritdoc/>
		public void Dispose()
		{
		}

		/// <summary>
		/// Returns the face used to draw this family in <paramref name="style"/> (bold and italic only), with the
		/// styles GDI+ simulates when the family has no face for them.
		/// </summary>
		/// <remarks>
		/// When the family has no face for the style, the face of an installed metric-compatible family is used
		/// instead of a simulation (e.g. a regular-only "Arial" -> "Liberation Sans Bold"), so that the layout does not
		/// change.
		/// </remarks>
		/// <param name="style">The style.</param>
		/// <returns>The face.</returns>
		internal LayoutFace GetLayoutFace(FontStyle style)
		{
			int key = (int)(style & (FontStyle.Bold | FontStyle.Italic));
			LayoutFace? face = this.layoutFaces[key];
			if (face is null)
			{
				face = this.ResolveLayoutFace((FontStyleFlags)key);
				this.layoutFaces[key] = face;
			}

			return face;
		}

		/// <summary>
		/// Returns the GDI metrics of the face of <see cref="GetLayoutFace"/>, from the font index when it has them, without
		/// loading the face: GetEmHeight or Font.Height on every family of a font list loaded every face.
		/// </summary>
		/// <param name="style">The style.</param>
		/// <returns>The metrics.</returns>
		internal GdiFontMetrics GetMetrics(FontStyle style)
		{
			int key = (int)(style & (FontStyle.Bold | FontStyle.Italic));
			if (this.layoutFaces[key] is { } face)
			{
				return face.Metrics;
			}

			GdiFontMetrics?[] cache = this.metrics ??= new GdiFontMetrics?[4];
			if (cache[key] is { } cached)
			{
				return cached;
			}

			GdiFontMetrics result = this.MatchLayoutFace((FontStyleFlags)key)?.Face.Metrics ?? this.GetLayoutFace(style).Metrics;
			cache[key] = result;
			return result;
		}

		/// <summary>
		/// Returns the face used to draw this family at a CSS weight: a variable font at that weight, else the face of the
		/// family CSS font matching selects, with bold simulated for 600 and more when that face is lighter.
		/// </summary>
		/// <param name="style">The style; its bold flag is not used.</param>
		/// <param name="weight">The weight, 1 to 1000.</param>
		/// <returns>The face.</returns>
		internal LayoutFace GetLayoutFace(FontStyle style, int weight)
		{
			FontStyleFlags flags = (FontStyleFlags)(style & FontStyle.Italic);
			FontMatch? match = this.Index.Match(this.CanonicalName, flags, weight);
			if (match is not null && !match.Face.IsVariable && (match.SimulateBold || match.SimulateItalic))
			{
				foreach (string substitute in GetMetricCompatibleNames(this.CanonicalName))
				{
					FontMatch? candidate = InstalledFonts.Index.Match(substitute, flags, weight);
					if (candidate is { SimulateBold: false, SimulateItalic: false })
					{
						match = candidate;
						break;
					}
				}
			}

			LayoutFace? face = match is null ? null : InstalledFonts.GetLayoutFace(match);
			if (face is { SimulateBold: true, Face.Fvar: { } fvar } && fvar.Axes.Any(a => a.Tag == WeightAxis && a.Max >= FontCollectionIndex.BoldWeight))
			{
				// The axis reaches the weight that no named instance has.
				face = InstalledFonts.GetLayoutFace(match! with { SimulateBold = false });
			}

			if (face is null)
			{
				// The font file cannot be loaded: the default font, as without a weight.
				return this.GetLayoutFace(weight >= FontCollectionIndex.BoldWeight ? style | FontStyle.Bold : style & ~FontStyle.Bold);
			}

			return FontVariationSettings.FromWeight(weight).Apply(face);
		}

		/// <summary>Returns the weight of the face of <see cref="GetLayoutFace(FontStyle)"/>, 700 when its bold is simulated.</summary>
		/// <param name="style">The style.</param>
		/// <returns>The weight.</returns>
		internal int GetWeight(FontStyle style)
		{
			bool bold = (style & FontStyle.Bold) != 0;
			return this.MatchLayoutFace((FontStyleFlags)(style & (FontStyle.Bold | FontStyle.Italic))) is not { } match ? (bold ? 700 : 400)
				: match.SimulateBold ? 700
				: MathCompat.Clamp(match.Face.Weight, 1, 1000);
		}

		private LayoutFace ResolveLayoutFace(FontStyleFlags style)
		{
			FontMatch? match = this.MatchLayoutFace(style);
			LayoutFace? face = match is null ? null : InstalledFonts.GetLayoutFace(match);
			if (face is null)
			{
				// The font file cannot be loaded (removed or malformed since it was indexed): use the default font.
				match = InstalledFonts.Index.Match("Arial", style)
					?? InstalledFonts.Index.Match(InstalledFonts.EmbeddedFamily, style)
					?? InstalledFonts.Index.MatchWithFallback("Arial", style);
				face = match is null ? null : InstalledFonts.GetLayoutFace(match);
			}

			return face ?? throw new ArgumentException("Font family not found.");
		}

		// The face drawing the family in style: a metric-compatible family's face rather than a simulated style.
		private FontMatch? MatchLayoutFace(FontStyleFlags style)
		{
			FontMatch? match = this.Index.Match(this.CanonicalName, style);
			if (match is not null && (match.SimulateBold || match.SimulateItalic))
			{
				foreach (string substitute in GetMetricCompatibleNames(this.CanonicalName))
				{
					FontMatch? candidate = InstalledFonts.Index.Match(substitute, style);
					if (candidate is { SimulateBold: false, SimulateItalic: false })
					{
						match = candidate;
						break;
					}
				}
			}

			return match;
		}

		/// <summary>
		/// Returns the canonical name of the family <paramref name="name"/> in <paramref name="index"/>, or null.
		/// </summary>
		internal static string? Resolve(FontCollectionIndex index, string name)
		{
			IReadOnlyList<FontFaceInfo> faces = index.FindFamily(name);
			if (faces.Count == 0)
			{
				return null;
			}

			string trimmed = name.Trim();
			foreach (FontFaceInfo face in faces)
			{
				if (string.Equals(face.FamilyName, trimmed, StringComparison.OrdinalIgnoreCase))
				{
					return face.FamilyName;
				}
			}

			// A localized, typographic or full name: the family is known by its English legacy name.
			return faces[0].FamilyName;
		}

		/// <summary>
		/// Returns the default family of <paramref name="index"/>: Arial, else Liberation Sans (embedded when the system
		/// has no Arial), or <see langword="null"/> when the index has neither.
		/// </summary>
		internal static string? ResolveDefault(FontCollectionIndex index)
			=> Resolve(index, "Microsoft Sans Serif") ?? Resolve(index, "Arial") ?? Resolve(index, InstalledFonts.EmbeddedFamily);

		/// <summary>
		/// Returns the names of the families that are metric-compatible with <paramref name="name"/>.
		/// </summary>
		internal static string[] GetMetricCompatibleNames(string name)
			=> name.Trim().ToLowerInvariant() switch
			{
				"arial" or "helvetica" => ["Liberation Sans", "Arimo"],
				"times new roman" or "times" => ["Liberation Serif", "Tinos"],
				"courier new" or "courier" => ["Liberation Mono", "Cousine"],
				"calibri" => ["Carlito"],
				"cambria" => ["Caladea"],
				_ => [],
			};

		private static string GetName(GenericFontFamilies generic)
			=> generic switch
			{
				GenericFontFamilies.Serif => "Times New Roman",
				GenericFontFamilies.SansSerif => "Microsoft Sans Serif",
				_ => "Courier New",
			};
	}
}
