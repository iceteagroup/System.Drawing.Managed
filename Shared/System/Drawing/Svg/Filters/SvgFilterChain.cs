// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// A &lt;filter&gt; element with its href chain: attributes not set on the element are inherited from the referenced
/// filter (recursively), and so are the primitives when the element has none (SVG 1.1 §15.5).
/// </summary>
internal sealed class SvgFilterChain
{
	/// <summary>The maximum length of an href chain.</summary>
	public const int MaxChainLength = 32;

	private readonly List<SvgElement> elements;

	private SvgFilterChain(List<SvgElement> elements, SvgElement primitiveSource)
	{
		this.elements = elements;
		this.PrimitiveSource = primitiveSource;
	}

	/// <summary>Gets the filter element whose children are the primitives.</summary>
	public SvgElement PrimitiveSource { get; }

	/// <summary>Gets the filter element that was referenced.</summary>
	public SvgElement Filter => this.elements[0];

	/// <summary>Gets a value indicating whether primitiveUnits is objectBoundingBox.</summary>
	public bool PrimitiveUnitsObjectBoundingBox => this.GetAttribute("primitiveUnits") is { } v && FilterValueParser.TrimSvg(v) == "objectBoundingBox";

	/// <summary>Resolves the href chain of <paramref name="filter"/>.</summary>
	public static SvgFilterChain Resolve(SvgElement filter, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		var elements = new List<SvgElement> { filter };
		SvgElement current = filter;
		while (current.Href is { } href)
		{
			string reference = FilterValueParser.TrimSvg(href);
			if (!reference.StartsWith("#", StringComparison.Ordinal))
			{
				warn?.Invoke(SvgWarningKind.Unsupported, $"Filter href '{reference}' to an external document is not supported.", current);
				break;
			}

			SvgElement? target = current.Document.GetElementById(reference.Substring(1));
			if (target is null || !target.Is("filter"))
			{
				warn?.Invoke(SvgWarningKind.BrokenReference, $"Filter href '{reference}' does not reference a filter element.", current);
				break;
			}

			if (elements.Contains(target) || elements.Count >= MaxChainLength)
			{
				warn?.Invoke(SvgWarningKind.Cycle, $"Filter href chain at '{reference}' is cyclic or too long.", current);
				break;
			}

			elements.Add(target);
			current = target;
		}

		SvgElement source = filter;
		foreach (SvgElement element in elements)
		{
			if (HasPrimitives(element))
			{
				source = element;
				break;
			}
		}

		return new SvgFilterChain(elements, source);
	}

	/// <summary>Returns true when the element is a filter primitive (or an unknown element that is not descriptive).</summary>
	public static bool IsPrimitiveCandidate(SvgElement child)
	{
		if (!child.IsSvg)
		{
			return false;
		}

		switch (child.LocalName)
		{
			case "desc":
			case "title":
			case "metadata":
			case "script":
			case "animate":
			case "set":
			case "animateColor":
			case "animateMotion":
			case "animateTransform":
				return false;
			default:
				return true;
		}
	}

	/// <summary>Returns the attribute from the first element in the chain that has it.</summary>
	public string? GetAttribute(string name)
	{
		foreach (SvgElement element in this.elements)
		{
			if (element.GetAttribute(name) is { } value)
			{
				return value;
			}
		}

		return null;
	}

	/// <summary>
	/// Computes the filter region in user space; null when it is empty or the bounding box units can't be used.
	/// </summary>
	public RectangleF? ComputeRegion(RectangleF bbox, in SvgLengthContext lengths, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		bool obb = true;
		if (this.GetAttribute("filterUnits") is { } unitsText)
		{
			string units = FilterValueParser.TrimSvg(unitsText);
			if (units == "userSpaceOnUse")
			{
				obb = false;
			}
			else if (units != "objectBoundingBox")
			{
				warn?.Invoke(SvgWarningKind.InvalidValue, $"Invalid filterUnits '{unitsText}'.", this.Filter);
			}
		}

		SvgLength x = this.LengthAttribute("x", new SvgLength(-10f, SvgLengthUnit.Percent), warn);
		SvgLength y = this.LengthAttribute("y", new SvgLength(-10f, SvgLengthUnit.Percent), warn);
		SvgLength w = this.LengthAttribute("width", new SvgLength(120f, SvgLengthUnit.Percent), warn);
		SvgLength h = this.LengthAttribute("height", new SvgLength(120f, SvgLengthUnit.Percent), warn);

		RectangleF region;
		if (obb)
		{
			if (!(bbox.Width > 0f) || !(bbox.Height > 0f))
			{
				return null;
			}

			region = new RectangleF(
				bbox.X + (Fraction(x) * bbox.Width),
				bbox.Y + (Fraction(y) * bbox.Height),
				Fraction(w) * bbox.Width,
				Fraction(h) * bbox.Height);
		}
		else
		{
			region = new RectangleF(
				FilterValueParser.Resolve(x, lengths, SvgLengthAxis.Horizontal),
				FilterValueParser.Resolve(y, lengths, SvgLengthAxis.Vertical),
				FilterValueParser.Resolve(w, lengths, SvgLengthAxis.Horizontal),
				FilterValueParser.Resolve(h, lengths, SvgLengthAxis.Vertical));
		}

		if (!(region.Width > 0f) || !(region.Height > 0f) || float.IsInfinity(region.Width) || float.IsInfinity(region.Height))
		{
			return null;
		}

		return region;
	}

	/// <summary>Converts a length used in objectBoundingBox units to a fraction of the box.</summary>
	public static float Fraction(SvgLength length) => length.Unit == SvgLengthUnit.Percent ? length.Value / 100f : length.Value;

	private static bool HasPrimitives(SvgElement element)
	{
		foreach (SvgElement child in element.ChildElements)
		{
			if (IsPrimitiveCandidate(child))
			{
				return true;
			}
		}

		return false;
	}

	private SvgLength LengthAttribute(string name, SvgLength fallback, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		string? text = this.GetAttribute(name);
		if (text is null)
		{
			return fallback;
		}

		if (FilterValueParser.TryParseLength(text, out SvgLength length))
		{
			return length;
		}

		warn?.Invoke(SvgWarningKind.InvalidValue, $"Invalid filter {name} '{text}'.", this.Filter);
		return fallback;
	}
}
