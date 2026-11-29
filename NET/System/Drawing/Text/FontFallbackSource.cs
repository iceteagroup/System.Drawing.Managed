// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Text;

/// <summary>
/// GDI+-like font fallback over the installed fonts: the fonts for each script in the text (in order of appearance,
/// from <see cref="FontScriptMap"/>), then the generic list and the wide-coverage last-resort fonts. Fonts that are
/// not installed are skipped. One instance per style (the fallback faces keep the bold and italic style).
/// </summary>
internal sealed class FontFallbackSource : IFallbackFontSource
{
	/// <summary>The most fallback chains cached per style.</summary>
	private const int MaxChains = 1024;

	private static readonly FontFallbackSource[] ByStyle =
	[
		new(FontStyleFlags.Regular),
		new(FontStyleFlags.Bold),
		new(FontStyleFlags.Italic),
		new(FontStyleFlags.Bold | FontStyleFlags.Italic),
	];

	/// <summary>The standard (serif) font of Chromium on Windows.</summary>
	private static readonly string[] ChromiumStandardFont = ["Times New Roman"];

	// Changed by Invalidate: part of the cache key, so a chain built while fonts were being registered is never used.
	private static int generation;

	private readonly FontStyleFlags style;
	private readonly ConcurrentDictionary<ChainKey, FallbackChain> chains = new();
	private EmojiFaces? emojiFaces;

	private FontFallbackSource(FontStyleFlags style) => this.style = style;

	/// <summary>
	/// Drops the cached fallback chains of every style: called when fonts or aliases are registered
	/// (<see cref="FontRegistry"/>), so that the next text sees them.
	/// </summary>
	public static void Invalidate()
	{
		Interlocked.Increment(ref generation);
		foreach (FontFallbackSource source in ByStyle)
		{
			source.chains.Clear();
		}
	}

	/// <summary>Returns the fallback source for a style.</summary>
	/// <param name="style">The style (bold and italic are used).</param>
	/// <returns>The source.</returns>
	public static FontFallbackSource Get(FontStyle style)
		=> ByStyle[(int)(style & (FontStyle.Bold | FontStyle.Italic))];

	/// <inheritdoc/>
	public IReadOnlyList<LayoutFace> GetFallbackChain(ReadOnlySpan<char> text, LayoutFace primary, bool chromiumWindows = false)
	{
		// The scripts of the text in order of appearance, as the cache key.
		Span<byte> scripts = stackalloc byte[16];
		int count = 0;

		// Chromium on Windows: the kinds of common characters it has fonts for, one bit each (part of the key too).
		uint commonKinds = 0;
		for (int i = 0; i < text.Length;)
		{
			int cp = UnicodeProperties.DecodeAt(text, i, out int n);
			i += n;
			if (cp < 0x80)
			{
				if (chromiumWindows)
				{
					commonKinds |= 1u << FontScriptMap.GetChromiumWindowsCommonKind(cp);
				}

				continue;
			}

			ScriptClass script = ScriptClassMap.Get(UnicodeProperties.GetScript(cp));
			if (script is ScriptClass.Common or ScriptClass.Inherited or ScriptClass.Unknown)
			{
				if (chromiumWindows)
				{
					commonKinds |= 1u << FontScriptMap.GetChromiumWindowsCommonKind(cp);
				}

				continue;
			}

			// A character of a script takes the fonts of its script (half-width kana: Yu Gothic), but for the
			// supplementary ideographs, which have their own fonts.
			if (chromiumWindows && cp >= 0x20000)
			{
				commonKinds |= 1u << FontScriptMap.GetChromiumWindowsCommonKind(cp);
			}

			// ScriptClass values are 0..255 (the generator in tools/Engine/U checks it).
			byte b = (byte)script;
			if (scripts.Slice(0, count).IndexOf(b) < 0 && count < scripts.Length)
			{
				scripts[count++] = b;
			}
		}

		// The scripts (at most 16, in order of appearance) packed into two words: no allocation per call.
		ulong low = 0;
		ulong high = 0;
		for (int i = 0; i < count; i++)
		{
			if (i < 8)
			{
				low |= (ulong)scripts[i] << (i * 8);
			}
			else
			{
				high |= (ulong)scripts[i] << ((i - 8) * 8);
			}
		}

		commonKinds &= ~1u;
		var key = new ChainKey(primary.Face.Id, low, high, count, Volatile.Read(ref generation), chromiumWindows, commonKinds);
		if (this.chains.TryGetValue(key, out FallbackChain? chain))
		{
			return chain;
		}

		var names = new List<string>();
		string primaryName = primary.Face.FamilyName;
		if (chromiumWindows)
		{
			// Chromium on Windows: first its standard font (Blink tries the default family before the platform fallback:
			// Hebrew, Arabic, Armenian and superscripts in a font without them, and Latin in Marlett or Segoe MDL2
			// Assets, are drawn with Times New Roman), then the fonts its fallback takes for the scripts (measured with
			// its platform fonts per node) and for the common characters by their kind, before the lists below. The
			// layout asks for the chain of each character (Chromium picks the font per character).
			AddNames(names, ChromiumStandardFont, primaryName);
			for (byte kind = 1; kind < 32; kind++)
			{
				if ((commonKinds & (1u << kind)) != 0)
				{
					AddNames(names, FontScriptMap.GetChromiumWindowsCommonFonts(kind), primaryName);
				}
			}

			foreach (byte s in scripts.Slice(0, count))
			{
				AddNames(names, FontScriptMap.GetChromiumWindowsList((ScriptClass)s), primaryName);
			}
		}

		foreach (byte s in scripts.Slice(0, count))
		{
			AddNames(names, FontScriptMap.GetSharedFallbackList((ScriptClass)s), primaryName);
		}

		AddNames(names, FontScriptMap.GetSharedFallbackList(ScriptClass.Common), primaryName);
		AddNames(names, FontScriptMap.LastResort, primaryName);

		// The families registered by the application come last (FontRegistry).
		AddNames(names, FontRegistry.RegisteredFamilyNames, primaryName);

		// The faces are matched, not loaded: the layout loads a face when it has a character the text needs
		// (FallbackChain). Loading them all here read every font file of the chain into memory at the first text with a
		// character outside ASCII (with hundreds of registered fonts, hundreds of megabytes).
		var matches = new List<FontMatch>(names.Count);
		foreach (string name in names)
		{
			FontMatch? match = InstalledFonts.Index.Match(FontRegistry.ApplyAlias(name), this.style);
			if (match is not null && !matches.Contains(match))
			{
				matches.Add(match);
			}
		}

		chain = new FallbackChain(matches.ToArray(), primary.Face, InstalledFonts.GetLayoutFace);

		// Bounded: the keys include the primary face, and faces of private font collections come and go.
		if (this.chains.Count >= MaxChains)
		{
			this.chains.Clear();
		}

		this.chains.TryAdd(key, chain);
		return chain;
	}

	/// <inheritdoc/>
	public IReadOnlyList<LayoutFace> GetEmojiFaces(LayoutFace primary)
	{
		int current = Volatile.Read(ref generation);
		EmojiFaces? cached = this.emojiFaces;
		if (cached is null || cached.Generation != current)
		{
			// Bitmap-only color fonts (CBDT, sbix) are not in the family index (GDI+ does not list them): the faces are
			// looked up by family name, upright first. The emoji keep their regular style.
			IReadOnlyList<FontFaceInfo> installed = InstalledFonts.Index.Faces;
			var faces = new List<LayoutFace>();
			foreach (string name in FontScriptMap.Emoji)
			{
				FontFaceInfo? info = null;
				foreach (FontFaceInfo f in installed)
				{
					if (name.Equals(f.FamilyName, StringComparison.OrdinalIgnoreCase) && (info is null || (info.IsItalic && !f.IsItalic)))
					{
						info = f;
					}
				}

				LayoutFace? face = info is null ? null : InstalledFonts.GetLayoutFace(new FontMatch(info, false, false));
				if (face is not null && face.Face.HasColorGlyphs && !faces.Contains(face))
				{
					faces.Add(face);
				}
			}

			cached = new EmojiFaces(faces.ToArray(), current);
			this.emojiFaces = cached;
		}

		LayoutFace[] list = cached.Faces;
		return Array.IndexOf(list, primary) < 0 ? list : Array.FindAll(list, f => f != primary);
	}

	private static void AddNames(List<string> names, string[] candidates, string primaryName)
	{
		foreach (string candidate in candidates)
		{
			// The map is public and configurable: skip null names instead of failing the text layout.
			if (candidate is not null
				&& !primaryName.Equals(candidate, StringComparison.OrdinalIgnoreCase)
				&& !names.Contains(candidate, StringComparer.OrdinalIgnoreCase))
			{
				names.Add(candidate);
			}
		}
	}

	/// <summary>The cache key of a fallback chain: the primary face and the scripts of the text.</summary>
	private readonly record struct ChainKey(long FaceId, ulong Low, ulong High, int Count, int Generation, bool ChromiumWindows, uint CommonKinds);

	/// <summary>The installed color emoji faces, built for one generation of the registered fonts.</summary>
	private sealed record EmojiFaces(LayoutFace[] Faces, int Generation);
}
