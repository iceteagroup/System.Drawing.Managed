// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Rendering;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;
using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Xunit;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>
/// Test-only document builder and render helpers. The XML loader and CSS cascade (workstream A) are not available
/// to this workstream, so documents are built here from a tiny XML subset: SvgElements are created by hand,
/// presentation attributes and the "style" attribute are copied into <see cref="SvgElement.Specified"/> (plus the
/// UA rules the renderer depends on), and <see cref="StyleResolver.ResolveAll"/> computes the styles.
/// Text layout and filters (workstreams F and G) are replaced by fakes.
/// </summary>
internal static class RenderTestHelpers
{
	private static readonly HashSet<string> OverflowHidden = new() { "symbol", "image", "marker", "pattern", "foreignObject" };

	private static readonly HashSet<string> DisplayNone = new()
	{
		"clipPath", "defs", "filter", "linearGradient", "marker", "mask", "metadata", "pattern", "radialGradient", "script", "style", "symbol", "title", "desc",
	};

	/// <summary>Services with fakes for the stages that are not merged yet (text layout, filters).</summary>
	public static SvgRenderServices Services { get; } = new SvgRenderServices
	{
		LayoutText = FakeTextLayout,
		GetFilterRegion = FakeFilterRegion,
		ApplyFilter = FakeApplyFilter,
	};

	/// <summary>Builds a document model from SVG markup (namespace optional).</summary>
	public static SvgDocumentModel Load(string svg, SvgLoadOptions? options = null)
	{
		var model = new SvgDocumentModel(options ?? new SvgLoadOptions());
		XElement xroot = XElement.Parse(svg, LoadOptions.PreserveWhitespace);
		model.Root = Build(model, xroot, isRoot: true);
		StyleResolver.ResolveAll(model, StyleDefaults.Default);
		float w = ParseSize(model.Root.GetAttribute("width")) ?? 300f;
		float h = ParseSize(model.Root.GetAttribute("height")) ?? 150f;
		RectangleF? vb = SvgGeometryParser.ParseViewBox(model.Root.GetAttribute("viewBox"));
		if (model.Root.GetAttribute("width") == null && model.Root.GetAttribute("height") == null && vb is { } v)
		{
			w = v.Width;
			h = v.Height;
		}

		model.IntrinsicSize = new SizeF(w, h);
		model.HasDefiniteSize = ParseSize(model.Root.GetAttribute("width")) != null && ParseSize(model.Root.GetAttribute("height")) != null;
		return model;

		static float? ParseSize(string? text) => text != null && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : null;
	}

	/// <summary>Renders a document into a new transparent bitmap of the given size.</summary>
	public static (Bitmap Bitmap, SvgRenderResult Result) Render(SvgDocumentModel model, int width, int height, SvgRenderOptions? options = null, SvgRenderServices? services = null)
	{
		var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		SvgRenderResult result = SvgRenderer.Render(model, g, new RectangleF(0, 0, width, height), options ?? new SvgRenderOptions(), services ?? Services);
		return (bitmap, result);
	}

	/// <summary>
	/// Runs an action on another thread and returns its result (or throws its exception). The tests assert on what the
	/// work did (warnings, cancellation observed), not on how long it took; the wait of five minutes is only a backstop
	/// against a render that does not stop.
	/// </summary>
	public static T WithBackstop<T>(Func<T> action)
	{
		Task<T> task = Task.Run(action);
		if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(TimeSpan.FromMinutes(5)))
		{
			Assert.Fail("The render did not stop.");
		}

		return task.GetAwaiter().GetResult();
	}

	/// <summary>Loads and renders markup, asserting that no warning was produced unless allowed.</summary>
	public static Bitmap RenderSvg(string svg, int width, int height, bool allowWarnings = false, SvgLoadOptions? loadOptions = null, SvgRenderServices? services = null)
	{
		(Bitmap bitmap, SvgRenderResult result) = Render(Load(svg, loadOptions), width, height, null, services);
		if (!allowWarnings)
		{
			Assert.True(result.Warnings.Count == 0, "Unexpected warnings: " + string.Join("; ", result.Warnings));
		}

		return bitmap;
	}

	/// <summary>Asserts a pixel color within a tolerance per channel.</summary>
	public static void AssertPixel(Bitmap bitmap, int x, int y, Color expected, int tolerance = 2)
	{
		Color actual = bitmap.GetPixel(x, y);
		bool ok = Math.Abs(actual.A - expected.A) <= tolerance
			&& (expected.A == 0 || (Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance && Math.Abs(actual.B - expected.B) <= tolerance));
		Assert.True(ok, $"Pixel ({x},{y}): expected {Describe(expected)}, got {Describe(actual)}");
	}

	/// <summary>Asserts that a pixel is fully transparent.</summary>
	public static void AssertClear(Bitmap bitmap, int x, int y) => AssertPixel(bitmap, x, y, Color.FromArgb(0, 0, 0, 0), 2);

	public static string Describe(Color c) => $"ARGB({c.A},{c.R},{c.G},{c.B})";

	/// <summary>Opaque color from components (compared by ARGB, not by name).</summary>
	public static Color Rgb(int r, int g, int b) => Color.FromArgb(255, r, g, b);

	private static SvgElement Build(SvgDocumentModel model, XElement x, bool isRoot)
	{
		var element = new SvgElement(x.Name.LocalName, x.Name.NamespaceName.Length == 0 ? SvgNames.SvgNamespace : x.Name.NamespaceName, model);
		foreach (XAttribute a in x.Attributes())
		{
			if (a.IsNamespaceDeclaration)
			{
				continue;
			}

			string name = a.Name.NamespaceName == SvgNames.XLinkNamespace ? "xlink:" + a.Name.LocalName
				: a.Name.NamespaceName == SvgNames.XmlNamespace ? "xml:" + a.Name.LocalName
				: a.Name.LocalName;
			element.SetAttribute(name, a.Value);
		}

		if (element.Id is { } id)
		{
			model.RegisterId(id, element);
		}

		// UA sheet
		if ((element.LocalName == "svg" && !isRoot) || OverflowHidden.Contains(element.LocalName))
		{
			element.Specified["overflow"] = "hidden";
		}

		if (DisplayNone.Contains(element.LocalName))
		{
			element.Specified["display"] = "none";
		}

		foreach (KeyValuePair<string, string> attribute in element.Attributes)
		{
			if (SvgProperties.IsPresentationAttribute(attribute.Key))
			{
				element.Specified[attribute.Key] = attribute.Value;
			}
		}

		if (element.GetAttribute("style") is { } style)
		{
			foreach (string declaration in style.Split(';'))
			{
				int colon = declaration.IndexOf(':');
				if (colon > 0)
				{
					element.Specified[declaration.Substring(0, colon).Trim()] = declaration.Substring(colon + 1).Trim();
				}
			}
		}

		foreach (XNode node in x.Nodes())
		{
			if (node is XElement child)
			{
				element.AppendChild(Build(model, child, isRoot: false));
			}
			else if (node is XText text)
			{
				element.AppendChild(new SvgTextNode(text.Value));
			}
		}

		return element;
	}

	/// <summary>
	/// Fake text layout: one run per text element, a rectangle from (x, y - 10) of width 10 per character and height 10.
	/// </summary>
	private static IReadOnlyList<SvgTextRun> FakeTextLayout(SvgElement text, SvgTextLayoutContext context)
	{
		float x = float.Parse(text.GetAttribute("x") ?? "0", CultureInfo.InvariantCulture);
		float y = float.Parse(text.GetAttribute("y") ?? "0", CultureInfo.InvariantCulture);
		int length = text.GetTextContent().Trim().Length;
		var path = new SvgPath();
		path.MoveTo(new Vector2(x, y - 10));
		path.LineTo(new Vector2(x + (10 * length), y - 10));
		path.LineTo(new Vector2(x + (10 * length), y));
		path.LineTo(new Vector2(x, y));
		path.Close();
		return [new SvgTextRun(text, text.Style, path, null, null)];
	}

	/// <summary>Fake filter region: the bbox inflated by 10% on each side (the spec default), in user space.</summary>
	private static RectangleF? FakeFilterRegion(SvgElement filter, in SvgFilterContext context)
	{
		RectangleF b = context.ObjectBoundingBox;
		return new RectangleF(b.X - (0.1f * b.Width), b.Y - (0.1f * b.Height), b.Width * 1.2f, b.Height * 1.2f);
	}

	/// <summary>
	/// Fake filter: a filter with attribute data-test="invert" swaps red and blue of the source;
	/// data-test="invalid" makes the filter invalid; "flood" fills the region with opaque green.
	/// </summary>
	private static SvgPixelBuffer? FakeApplyFilter(SvgElement filter, in SvgFilterContext context)
	{
		string mode = filter.GetAttribute("data-test") ?? "invert";
		SvgPixelBuffer source = context.SourceGraphic;
		var result = new SvgPixelBuffer(source.Width, source.Height);
		switch (mode)
		{
			case "invalid":
				return null;
			case "flood":
				for (int i = 0; i < result.Data.Length; i += 4)
				{
					result.Data[i + 1] = 1f;
					result.Data[i + 3] = 1f;
				}

				return result;
			default:
				for (int i = 0; i < result.Data.Length; i += 4)
				{
					result.Data[i] = source.Data[i + 2];
					result.Data[i + 1] = source.Data[i + 1];
					result.Data[i + 2] = source.Data[i];
					result.Data[i + 3] = source.Data[i + 3];
				}

				return result;
		}
	}
}
