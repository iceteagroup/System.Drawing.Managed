// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>
/// Resolves the face names of logical fonts to installed families for one playback (the lookups are cached per
/// instance, never globally): the face if installed, else a substitute chosen by name and PitchAndFamily. Dingbat
/// faces (Wingdings, Webdings...) resolve only when installed.
/// </summary>
internal sealed class MetafileFontResolver
{
	private readonly Dictionary<string, FontFamily?> familyCache = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Resolves <see cref="WmfFont.Family"/> and <see cref="WmfFont.SymbolKind"/> once.</summary>
	/// <param name="font">The logical font.</param>
	public void Resolve(WmfFont font)
	{
		if (font.Resolved)
		{
			return;
		}

		font.Resolved = true;
		font.SymbolKind = WmfFonts.GetSymbolKind(font.Face, font.CharSet);
		if (font.SymbolKind == WmfSymbolKind.Dingbats)
		{
			font.Family = this.FindFamily(font.Face);
			return;
		}

		font.Family = this.Substitute(font.Face, font.PitchAndFamily);
	}

	/// <summary>Returns the installed family for a face name, or the best substitute.</summary>
	/// <param name="face">The face name.</param>
	/// <param name="pitchAndFamily">The PitchAndFamily byte (0 when unknown).</param>
	/// <returns>The family.</returns>
	public FontFamily Substitute(string face, int pitchAndFamily)
	{
		foreach (string name in WmfFonts.Candidates(face, pitchAndFamily))
		{
			if (this.FindFamily(name) is FontFamily family)
			{
				return family;
			}
		}

		return FontFamily.GenericSansSerif;
	}

	/// <summary>Returns the installed family with a name, or <c>null</c>.</summary>
	/// <param name="name">The family name.</param>
	/// <returns>The family.</returns>
	public FontFamily? FindFamily(string name)
	{
		if (!this.familyCache.TryGetValue(name, out FontFamily? family))
		{
			family = Array.Find(FontFamily.Families, f => f.CanonicalName.Equals(name, StringComparison.OrdinalIgnoreCase) || f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			this.familyCache[name] = family;
		}

		return family;
	}
}
