// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Globalization;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Conditional processing attributes (SVG 1.1 §5.8): requiredFeatures, requiredExtensions, systemLanguage.
/// </summary>
internal static class ConditionalProcessing
{
	private const string FeaturePrefix = "http://www.w3.org/TR/SVG11/feature#";

	/// <summary>
	/// The SVG 1.1 feature strings of the static features this renderer supports. Features that need scripting,
	/// animation, DOM interfaces, events, hyperlinking, views, cursors or foreignObject are not listed.
	/// </summary>
	private static readonly HashSet<string> SupportedFeatures = new(StringComparer.Ordinal)
	{
		"SVG-static",
		"CoreAttribute",
		"Structure",
		"BasicStructure",
		"ContainerAttribute",
		"ConditionalProcessing",
		"Image",
		"Style",
		"ViewportAttribute",
		"Shape",
		"Text",
		"BasicText",
		"PaintAttribute",
		"BasicPaintAttribute",
		"OpacityAttribute",
		"GraphicsAttribute",
		"BasicGraphicsAttribute",
		"Marker",
		"Gradient",
		"Pattern",
		"Clip",
		"BasicClip",
		"Mask",
		"Filter",
		"BasicFilter",
		"XlinkAttribute",
		"ExternalResourcesRequired",
	};

	/// <summary>
	/// Returns true when the element's conditional attributes all evaluate to true. Absent attributes are true;
	/// present but empty ones are false.
	/// </summary>
	public static bool Evaluate(SvgElement element, IReadOnlyList<string> languages)
	{
		string? features = element.GetAttribute("requiredFeatures");
		if (features != null && !EvaluateFeatures(features))
		{
			return false;
		}

		string? extensions = element.GetAttribute("requiredExtensions");
		if (extensions != null)
		{
			// No extension is supported; an empty list is false too (SVG 1.1 §5.8.4).
			return false;
		}

		string? systemLanguage = element.GetAttribute("systemLanguage");
		if (systemLanguage != null && !EvaluateLanguage(systemLanguage, languages))
		{
			return false;
		}

		return true;
	}

	/// <summary>Returns true when every listed feature string is supported (and the list is not empty).</summary>
	public static bool EvaluateFeatures(string value)
	{
		string[] items = Split(value, ' ');
		if (items.Length == 0)
		{
			return false;
		}

		foreach (string item in items)
		{
			if (item.StartsWith(FeaturePrefix, StringComparison.Ordinal))
			{
				if (!SupportedFeatures.Contains(item.Substring(FeaturePrefix.Length)))
				{
					return false;
				}
			}
			else if (!string.Equals(item, "org.w3c.svg.static", StringComparison.Ordinal))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Returns true when one of the user languages matches one of the comma separated language tags: equal,
	/// or one is a prefix of the other followed by '-' ("en" matches "en-US" both ways). Case-insensitive.
	/// </summary>
	public static bool EvaluateLanguage(string value, IReadOnlyList<string> languages)
	{
		string[] tags = Split(value, ',');
		foreach (string tag in tags)
		{
			foreach (string language in languages)
			{
				if (Matches(tag, language) || Matches(language, tag))
				{
					return true;
				}
			}
		}

		return false;

		static bool Matches(string tag, string prefix)
			=> tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && (tag.Length == prefix.Length || tag[prefix.Length] == '-');
	}

	/// <summary>
	/// The user languages: the configured ones, or the current UI culture (its name and its neutral language).
	/// </summary>
	public static IReadOnlyList<string> GetUserLanguages(IReadOnlyList<string>? configured)
	{
		var result = new List<string>();
		if (configured != null)
		{
			foreach (string language in configured)
			{
				if (!string.IsNullOrWhiteSpace(language))
				{
					result.Add(language.Trim());
				}
			}
		}

		if (result.Count == 0)
		{
			CultureInfo culture = CultureInfo.CurrentUICulture;
			if (!string.IsNullOrEmpty(culture.Name))
			{
				result.Add(culture.Name);
			}

			string neutral = culture.TwoLetterISOLanguageName;
			if (!string.IsNullOrEmpty(neutral) && neutral != "iv" && !result.Contains(neutral))
			{
				result.Add(neutral);
			}

			if (result.Count == 0)
			{
				result.Add("en");
			}
		}

		return result;
	}

	private static string[] Split(string value, char separator)
	{
		string[] parts = separator == ' '
			? value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			: value.Split(separator);
		var list = new List<string>(parts.Length);
		foreach (string part in parts)
		{
			string trimmed = part.Trim();
			if (trimmed.Length > 0)
			{
				list.Add(trimmed);
			}
		}

		return list.ToArray();
	}
}
