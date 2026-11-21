// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Tests.Filters;

/// <summary>Builds filter elements, buffers and contexts for the filter tests.</summary>
internal sealed class FilterTestHelper
{
	public FilterTestHelper()
	{
		this.Model = new SvgDocumentModel(new SvgLoadOptions());
		this.Root = new SvgElement("svg", SvgNames.SvgNamespace, this.Model);
		this.Model.Root = this.Root;
	}

	public SvgDocumentModel Model { get; }

	public SvgElement Root { get; }

	public List<(SvgWarningKind Kind, string Message)> Warnings { get; } = new();

	/// <summary>The sRGB style (no color space conversion), handy for exact value checks.</summary>
	public static ComputedStyle Srgb { get; } = ComputedStyle.Initial with { ColorInterpolationFilters = SvgColorInterpolation.SRgb };

	/// <summary>Creates a filter element under the root (registered by id when given).</summary>
	public SvgElement Filter(params (string Name, string Value)[] attributes)
	{
		SvgElement filter = this.Element("filter", attributes);
		this.Root.AppendChild(filter);
		if (filter.Id is { } id)
		{
			this.Model.RegisterId(id, filter);
		}

		return filter;
	}

	/// <summary>Creates an element and appends it to <paramref name="parent"/>, with the sRGB style by default.</summary>
	public SvgElement Add(SvgElement parent, string name, params (string Name, string Value)[] attributes)
	{
		SvgElement element = this.Element(name, attributes);
		element.Style = Srgb;
		parent.AppendChild(element);
		return element;
	}

	public SvgElement Element(string name, params (string Name, string Value)[] attributes)
	{
		var element = new SvgElement(name, SvgNames.SvgNamespace, this.Model);
		foreach ((string n, string v) in attributes)
		{
			element.SetAttribute(n, v);
		}

		return element;
	}

	/// <summary>A context with an identity transform; the bounding box defaults to the whole buffer.</summary>
	public SvgFilterContext Context(SvgPixelBuffer source, Matrix3x2? userToDevice = null, RectangleF? bbox = null, Func<string, RectangleF, SvgPixelBuffer?>? renderImage = null, float maxBlur = 512f)
		=> new(
			source,
			userToDevice ?? Matrix3x2.Identity,
			bbox ?? new RectangleF(0, 0, source.Width, source.Height),
			new SvgLengthContext(200f, 100f, 16f, 16f),
			renderImage ?? ((_, _) => null),
			maxBlur,
			(kind, message, _) => this.Warnings.Add((kind, message)));

	/// <summary>A context whose filter region is the whole buffer (userSpaceOnUse filter units must be set on the filter).</summary>
	public static SvgPixelBuffer Buffer(int width, int height) => new(width, height);

	public static void Set(SvgPixelBuffer buffer, int x, int y, float r, float g, float b, float a)
	{
		int o = ((y * buffer.Width) + x) * 4;
		buffer.Data[o] = r;
		buffer.Data[o + 1] = g;
		buffer.Data[o + 2] = b;
		buffer.Data[o + 3] = a;
	}

	public static void FillRect(SvgPixelBuffer buffer, Rectangle rect, float r, float g, float b, float a)
	{
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			for (int x = rect.Left; x < rect.Right; x++)
			{
				Set(buffer, x, y, r, g, b, a);
			}
		}
	}

	public static (float R, float G, float B, float A) Get(SvgPixelBuffer buffer, int x, int y)
	{
		int o = ((y * buffer.Width) + x) * 4;
		return (buffer.Data[o], buffer.Data[o + 1], buffer.Data[o + 2], buffer.Data[o + 3]);
	}

	public static float SumAlpha(SvgPixelBuffer buffer)
	{
		double sum = 0;
		for (int i = 3; i < buffer.Data.Length; i += 4)
		{
			sum += buffer.Data[i];
		}

		return (float)sum;
	}

	/// <summary>A filter in user space units covering the whole buffer, so pixels map 1:1.</summary>
	public SvgElement FullFilter(int width, int height, params (string Name, string Value)[] extra)
	{
		var attributes = new List<(string, string)>
		{
			("filterUnits", "userSpaceOnUse"),
			("x", "0"),
			("y", "0"),
			("width", width.ToString(global::System.Globalization.CultureInfo.InvariantCulture)),
			("height", height.ToString(global::System.Globalization.CultureInfo.InvariantCulture)),
		};
		attributes.AddRange(extra);
		return this.Filter(attributes.ToArray());
	}
}
