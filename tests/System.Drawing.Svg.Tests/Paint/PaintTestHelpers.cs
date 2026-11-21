// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;
using System.Numerics;
using Xunit;

namespace System.Drawing.Svg.Tests.Paint;

/// <summary>Builds paint server elements by hand and evaluates them.</summary>
internal sealed class PaintTestHelpers
{
	public PaintTestHelpers()
	{
		this.Model = new SvgDocumentModel(new SvgLoadOptions());
		this.Root = new SvgElement("svg", SvgNames.SvgNamespace, this.Model);
		this.Model.Root = this.Root;
	}

	public SvgDocumentModel Model { get; }

	public SvgElement Root { get; }

	public List<(SvgWarningKind Kind, string Message)> Warnings { get; } = new();

	public SvgElement Element(string name, string? id = null, params (string Name, string Value)[] attributes)
	{
		var element = new SvgElement(name, SvgNames.SvgNamespace, this.Model);
		if (id is not null)
		{
			element.SetAttribute("id", id);
			this.Model.RegisterId(id, element);
		}

		foreach ((string n, string v) in attributes)
		{
			element.SetAttribute(n, v);
		}

		this.Root.AppendChild(element);
		return element;
	}

	public SvgElement Linear(string? id, params (string Name, string Value)[] attributes) => this.Element("linearGradient", id, attributes);

	public SvgElement Radial(string? id, params (string Name, string Value)[] attributes) => this.Element("radialGradient", id, attributes);

	public static SvgElement Stop(SvgElement gradient, string offset, Color color, float opacity = 1f)
	{
		var stop = new SvgElement("stop", SvgNames.SvgNamespace, gradient.Document);
		stop.SetAttribute("offset", offset);
		stop.Style = ComputedStyle.Initial with { StopColor = color, StopOpacity = opacity };
		gradient.AppendChild(stop);
		return stop;
	}

	public SvgPaintContext Context(
		RectangleF bbox,
		Rectangle? bounds = null,
		Matrix3x2? userToDevice = null,
		float opacity = 1f,
		SvgLengthContext? lengths = null,
		Func<SvgElement, Matrix3x2, Size, SvgPixelBuffer?>? renderContent = null)
		=> new(
			bbox,
			userToDevice ?? Matrix3x2.Identity,
			bounds ?? Rectangle.Ceiling(bbox),
			opacity,
			lengths ?? new SvgLengthContext(200f, 100f, 16f, 16f),
			renderContent ?? ((_, _, _) => null),
			(kind, message, _) => this.Warnings.Add((kind, message)));

	/// <summary>Returns the straight (un-premultiplied) color of a buffer pixel as floats 0..1.</summary>
	public static (float R, float G, float B, float A) Pixel(SvgPixelBuffer buffer, int x, int y)
	{
		int o = ((y * buffer.Width) + x) * 4;
		float a = buffer.Data[o + 3];
		if (a <= 0f)
		{
			return (0f, 0f, 0f, 0f);
		}

		return (buffer.Data[o] / a, buffer.Data[o + 1] / a, buffer.Data[o + 2] / a, a);
	}

	/// <summary>Returns the premultiplied components of a buffer pixel.</summary>
	public static (float R, float G, float B, float A) Premultiplied(SvgPixelBuffer buffer, int x, int y)
	{
		int o = ((y * buffer.Width) + x) * 4;
		return (buffer.Data[o], buffer.Data[o + 1], buffer.Data[o + 2], buffer.Data[o + 3]);
	}

	public static void AssertPixel(SvgPixelBuffer buffer, int x, int y, float r, float g, float b, float a = 1f, float tolerance = 0.006f)
	{
		(float pr, float pg, float pb, float pa) = Pixel(buffer, x, y);
		bool ok = Math.Abs(pr - r) <= tolerance && Math.Abs(pg - g) <= tolerance && Math.Abs(pb - b) <= tolerance && Math.Abs(pa - a) <= tolerance;
		Assert.True(ok, $"Pixel ({x},{y}) was ({pr:0.###}, {pg:0.###}, {pb:0.###}, {pa:0.###}), expected ({r:0.###}, {g:0.###}, {b:0.###}, {a:0.###}).");
	}

	/// <summary>
	/// A fake pattern content renderer: returns a tile split into quadrants, red (top left), lime (top right),
	/// blue (bottom left) and white (bottom right), and records its arguments.
	/// </summary>
	public sealed class QuadrantTileRenderer
	{
		public List<(SvgElement Element, Matrix3x2 Transform, Size Size)> Calls { get; } = new();

		public SvgPixelBuffer? Render(SvgElement element, Matrix3x2 transform, Size size)
		{
			this.Calls.Add((element, transform, size));
			var tile = new SvgPixelBuffer(size.Width, size.Height);
			for (int y = 0; y < size.Height; y++)
			{
				for (int x = 0; x < size.Width; x++)
				{
					bool right = x >= size.Width / 2;
					bool bottom = y >= size.Height / 2;
					int o = ((y * size.Width) + x) * 4;
					(float r, float g, float b) = (right, bottom) switch
					{
						(false, false) => (1f, 0f, 0f),
						(true, false) => (0f, 1f, 0f),
						(false, true) => (0f, 0f, 1f),
						_ => (1f, 1f, 1f),
					};
					tile.Data[o] = r;
					tile.Data[o + 1] = g;
					tile.Data[o + 2] = b;
					tile.Data[o + 3] = 1f;
				}
			}

			return tile;
		}
	}
}
