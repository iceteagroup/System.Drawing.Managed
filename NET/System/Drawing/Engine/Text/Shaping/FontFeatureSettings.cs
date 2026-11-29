// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Text.OpenType;
using System.Globalization;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// OpenType features turned on or off by the text (CSS <c>font-feature-settings</c>): each a tag and a value, 0 to turn
/// a feature off (one the shaper applies by default, such as <c>liga</c> or <c>kern</c>), 1 or more to turn it on.
/// </summary>
/// <remarks>
/// Instances are interned by value (<see cref="Parse"/>), so that shape plans can be cached per settings with
/// <see cref="Id"/>. A value above 1 turns the feature on like 1 (alternate substitutions use their first alternate).
/// </remarks>
internal sealed class FontFeatureSettings
{
	private static readonly ConcurrentDictionary<string, FontFeatureSettings> Interned = new(StringComparer.Ordinal);
	private static int nextId;

	private FontFeatureSettings((uint Tag, int Value)[] settings, string key)
	{
		this.Settings = settings;
		this.Key = key;
		this.Id = Interlocked.Increment(ref nextId);
	}

	/// <summary>Gets the settings, the last one of a tag only, in tag order.</summary>
	public (uint Tag, int Value)[] Settings { get; }

	/// <summary>Gets the identity of the settings (equal settings have the same id).</summary>
	public int Id { get; }

	/// <summary>Gets the normalized text of the settings.</summary>
	public string Key { get; }

	/// <summary>
	/// Parses a CSS <c>font-feature-settings</c> value (<c>normal</c>, or a comma separated list of a quoted four-letter
	/// tag with an optional value: an integer, <c>on</c> or <c>off</c>); returns null for <c>normal</c>, an empty or an
	/// invalid value (which CSS ignores).
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The settings, or null.</returns>
	public static FontFeatureSettings? Parse(string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || value!.Trim().Equals("normal", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		var settings = new SortedDictionary<uint, int>();
		foreach (string part in value.Split(','))
		{
			string item = part.Trim();
			if (item.Length < 6 || item[0] is not ('"' or '\'') || item[5] != item[0])
			{
				return null;
			}

			string tag = item.Substring(1, 4);
			if (tag.Any(c => c < 0x20 || c > 0x7E))
			{
				return null;
			}

			string rest = item.Substring(6).Trim();
			int v;
			if (rest.Length == 0 || rest.Equals("on", StringComparison.OrdinalIgnoreCase))
			{
				v = 1;
			}
			else if (rest.Equals("off", StringComparison.OrdinalIgnoreCase))
			{
				v = 0;
			}
			else if (!int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out v))
			{
				return null;
			}

			settings[Tags.Make(tag)] = v;
		}

		string key = string.Join(",", settings.Select(s => s.Key.ToString("X8", CultureInfo.InvariantCulture) + "=" + s.Value.ToString(CultureInfo.InvariantCulture)));
		return Interned.GetOrAdd(key, k => new FontFeatureSettings(settings.Select(s => (s.Key, s.Value)).ToArray(), k));
	}

	/// <summary>
	/// Returns <paramref name="settings"/> with <paramref name="defaults"/> added for the tags it does not set (the
	/// settings of the text win), or <paramref name="settings"/> when there are no defaults.
	/// </summary>
	/// <param name="settings">The settings of the text, or null.</param>
	/// <param name="defaults">The settings implied by other properties (letter spacing turns ligatures off).</param>
	/// <returns>The combined settings, or null.</returns>
	public static FontFeatureSettings? Combine(FontFeatureSettings? settings, params (uint Tag, int Value)[] defaults)
	{
		if (defaults.Length == 0)
		{
			return settings;
		}

		var all = new SortedDictionary<uint, int>();
		foreach ((uint tag, int value) in defaults)
		{
			all[tag] = value;
		}

		foreach ((uint tag, int value) in settings?.Settings ?? [])
		{
			all[tag] = value;
		}

		string key = string.Join(",", all.Select(s => s.Key.ToString("X8", CultureInfo.InvariantCulture) + "=" + s.Value.ToString(CultureInfo.InvariantCulture)));
		return Interned.GetOrAdd(key, k => new FontFeatureSettings(all.Select(s => (s.Key, s.Value)).ToArray(), k));
	}

	/// <summary>Returns the value set for <paramref name="tag"/>, or null when it is not set.</summary>
	/// <param name="tag">The feature tag.</param>
	/// <returns>The value, or null.</returns>
	public int? ValueOf(uint tag)
	{
		foreach ((uint t, int v) in this.Settings)
		{
			if (t == tag)
			{
				return v;
			}
		}

		return null;
	}

	/// <summary>
	/// Applies the settings to the features a shaper asks for: removes the features set to 0 and adds those set to 1 or
	/// more that are not asked for, at <paramref name="stage"/> (the stage of the default features).
	/// </summary>
	/// <param name="features">The features of one table.</param>
	/// <param name="stage">The stage to add features at.</param>
	/// <returns>The features.</returns>
	public IReadOnlyList<FeatureRequest> Apply(IReadOnlyList<FeatureRequest> features, int stage)
	{
		var result = new List<FeatureRequest>(features.Count + this.Settings.Length);
		foreach (FeatureRequest f in features)
		{
			if (this.ValueOf(f.Tag) is not 0)
			{
				result.Add(f);
			}
		}

		foreach ((uint tag, int value) in this.Settings)
		{
			if (value > 0 && !result.Exists(f => f.Tag == tag))
			{
				result.Add(new FeatureRequest(tag, stage));
			}
		}

		return result;
	}

	/// <inheritdoc/>
	public override string ToString() => this.Key;
}
