// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Text.Layout;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Variation axis values set by the text (CSS <c>font-variation-settings</c>): each an axis tag and a value in the
/// axis' design units. Applied to a variable face, they replace the values of the face's instance for those axes
/// (clamped to each axis' range); faces without the axes are left as they are.
/// </summary>
/// <remarks>Instances are interned by value (<see cref="Parse"/>); the varied faces are cached per face and settings.</remarks>
internal sealed class FontVariationSettings
{
	private static readonly ConcurrentDictionary<string, FontVariationSettings> Interned = new(StringComparer.Ordinal);
	private static readonly ConditionalWeakTable<LayoutFace, ConcurrentDictionary<FontVariationSettings, LayoutFace>> Varied = new();

	private static readonly ConcurrentDictionary<int, FontVariationSettings> Weights = new();

	private FontVariationSettings((uint Tag, float Value)[] settings, string key)
	{
		this.Settings = settings;
		this.Key = key;
	}

	/// <summary>Gets the settings, the last one of a tag only, in tag order.</summary>
	public (uint Tag, float Value)[] Settings { get; }

	/// <summary>Gets the normalized text of the settings.</summary>
	public string Key { get; }

	/// <summary>
	/// Parses a CSS <c>font-variation-settings</c> value (<c>normal</c>, or a comma separated list of a quoted four-letter
	/// tag and a number); returns null for <c>normal</c>, an empty or an invalid value (which CSS ignores).
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The settings, or null.</returns>
	public static FontVariationSettings? Parse(string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || value!.Trim().Equals("normal", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		var settings = new SortedDictionary<uint, float>();
		foreach (string part in value.Split(','))
		{
			string item = part.Trim();
			if (item.Length < 7 || item[0] is not ('"' or '\'') || item[5] != item[0]
				|| !float.TryParse(item.Substring(6).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || !MathCompat.IsFinite(v))
			{
				return null;
			}

			settings[Tags.Make(item.Substring(1, 4))] = v;
		}

		string key = string.Join(",", settings.Select(s => s.Key.ToString("X8", CultureInfo.InvariantCulture) + "=" + s.Value.ToString("R", CultureInfo.InvariantCulture)));
		return Interned.GetOrAdd(key, k => new FontVariationSettings(settings.Select(s => (s.Key, s.Value)).ToArray(), k));
	}

	/// <summary>
	/// Returns <paramref name="face"/> with the settings applied: a face of the same font at the coordinates of its
	/// instance with the set axes replaced, or <paramref name="face"/> itself when it has none of the axes or the
	/// coordinates do not change.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <returns>The varied face.</returns>
	public LayoutFace Apply(LayoutFace face)
	{
		if (face.Face.Fvar is not { Axes.Count: > 0 } fvar || face.Face.OutlineFormat is not (OutlineFormat.TrueType or OutlineFormat.Cff2))
		{
			return face;
		}

		return Varied.GetValue(face, static _ => new ConcurrentDictionary<FontVariationSettings, LayoutFace>()).GetOrAdd(this, settings => settings.Create(face, fvar));
	}

	/// <summary>Returns the settings of a <c>wght</c> axis value.</summary>
	/// <param name="weight">The weight.</param>
	/// <returns>The settings.</returns>
	public static FontVariationSettings FromWeight(int weight)
		=> Weights.GetOrAdd(weight, static w => Parse("\"wght\" " + w.ToString(CultureInfo.InvariantCulture))!);

	/// <inheritdoc/>
	public override string ToString() => this.Key;

	private LayoutFace Create(LayoutFace face, FvarTable fvar)
	{
		OpenTypeFace source = face.Face;
		float[] design = new float[fvar.Axes.Count];
		bool changed = false;
		for (int a = 0; a < design.Length; a++)
		{
			VariationAxis axis = fvar.Axes[a];
			float current = source.Design is { } d && a < d.Length ? d[a] : axis.Default;
			float value = current;
			foreach ((uint tag, float v) in this.Settings)
			{
				if (tag == axis.Tag)
				{
					value = Math.Min(Math.Max(v, Math.Min(axis.Min, axis.Max)), Math.Max(axis.Min, axis.Max));
				}
			}

			design[a] = value;
			changed |= value != current;
		}

		if (!changed)
		{
			return face;
		}

		try
		{
			return new LayoutFace(new OpenTypeFace(source.File, source.DirectoryOffset, source.FaceIndex, design), face.SimulateBold, face.SimulateItalic);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
		{
			return face;
		}
	}
}
