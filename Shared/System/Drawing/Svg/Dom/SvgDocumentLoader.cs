// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// The load pipeline: XML → element tree → external resources → CSS cascade → computed styles → intrinsic size.
/// </summary>
internal static class SvgDocumentLoader
{
	public static SvgDocumentModel Load(Stream stream, SvgLoadOptions options)
	{
		SvgDocumentModel model = Parse(stream, options);
		SvgResourceLoader.FetchAll(model);
		Finish(model);
		return model;
	}

	public static async Task<SvgDocumentModel> LoadAsync(Stream stream, SvgLoadOptions options, CancellationToken cancellationToken)
	{
		SvgDocumentModel model = Parse(stream, options);
		await SvgResourceLoader.FetchAllAsync(model, cancellationToken).ConfigureAwait(false);
		Finish(model);
		return model;
	}

	/// <summary>
	/// Loads an external SVG document referenced by another one (external use, image, paint server).
	/// Called by <see cref="SvgResourceLoader"/>; nested documents share the options (resolver, limits).
	/// </summary>
	internal static SvgDocumentModel LoadNested(Stream stream, SvgLoadOptions options, Uri documentUri)
	{
		var nested = new SvgLoadOptions
		{
			BaseUri = documentUri,
			Resolver = options.Resolver,
			Limits = options.Limits,
			UserStyleSheet = options.UserStyleSheet,
			Languages = options.Languages,
		};

		SvgDocumentModel model = SvgXmlLoader.Parse(stream, nested);
		Finish(model);
		return model;
	}

	/// <summary>
	/// Like <see cref="LoadNested"/>, but runs <paramref name="fetchResources"/> on the parsed model before the
	/// cascade, so that the nested document's own external references (and @imports) are fetched with the
	/// parent's cycle detection and limits. Called by <see cref="SvgResourceLoader"/>; the task completes
	/// synchronously when <paramref name="fetchResources"/> does.
	/// </summary>
	internal static async Task<SvgDocumentModel> LoadNestedAsync(Stream stream, SvgLoadOptions options, Uri documentUri, Func<SvgDocumentModel, Task> fetchResources)
	{
		var nested = new SvgLoadOptions
		{
			BaseUri = documentUri,
			Resolver = options.Resolver,
			Limits = options.Limits,
			UserStyleSheet = options.UserStyleSheet,
			Languages = options.Languages,
		};

		SvgDocumentModel model = SvgXmlLoader.Parse(stream, nested);
		await fetchResources(model).ConfigureAwait(false);
		Finish(model);
		return model;
	}

	private static SvgDocumentModel Parse(Stream stream, SvgLoadOptions options)
	{
		if (stream == null)
		{
			throw new ArgumentNullException(nameof(stream));
		}

		return SvgXmlLoader.Parse(stream, options);
	}

	private static void Finish(SvgDocumentModel model)
	{
		if (model.ContainsScript)
		{
			model.Warn(SvgWarningKind.ContainsScript, "The document contains script, which is never executed. Dynamic content may be missing.");
		}

		CssCascade.Apply(model);
		StyleResolver.ResolveAll(model, StyleDefaults.Default);
		model.IntrinsicSize = ComputeIntrinsicSize(model);
		model.HasDefiniteSize = HasAbsoluteSize(model.Root);
	}

	/// <summary>True when the root has both width and height as absolute (non-percentage, non-auto) lengths.</summary>
	private static bool HasAbsoluteSize(SvgElement? root)
	{
		return root != null && IsAbsolute(root.GetAttribute("width")) && IsAbsolute(root.GetAttribute("height"));

		static bool IsAbsolute(string? text)
			=> text != null && SvgLength.TryParse(text, out SvgLength length) && length.Unit != SvgLengthUnit.Percent
				&& length.Unit is not (SvgLengthUnit.Vw or SvgLengthUnit.Vh or SvgLengthUnit.Vmin or SvgLengthUnit.Vmax) && length.Value > 0;
	}

	/// <summary>
	/// width/height of the root (absolute or relative to a 300×150 default viewport for %),
	/// falling back to the viewBox size (keeping its aspect ratio when only one side is given), then 300×150.
	/// </summary>
	private static SizeF ComputeIntrinsicSize(SvgDocumentModel model)
	{
		SvgElement? root = model.Root;
		if (root == null)
		{
			return new SizeF(300, 150);
		}

		const float defaultWidth = 300f, defaultHeight = 150f;
		var context = new SvgLengthContext(defaultWidth, defaultHeight, root.Style.FontSize, root.Style.FontSize);

		RectangleF? viewBox = Geometry.SvgGeometryParser.ParseViewBox(root.GetAttribute("viewBox"));
		float? width = ParseSize(root.GetAttribute("width"), context, SvgLengthAxis.Horizontal);
		float? height = ParseSize(root.GetAttribute("height"), context, SvgLengthAxis.Vertical);

		if (width == null && height == null && viewBox is { } vb)
		{
			return new SizeF(vb.Width, vb.Height);
		}

		if (width == null && viewBox is { } vbw && height is { } h)
		{
			width = h * vbw.Width / vbw.Height;
		}
		else if (height == null && viewBox is { } vbh && width is { } w)
		{
			height = w * vbh.Height / vbh.Width;
		}

		return new SizeF(width ?? defaultWidth, height ?? defaultHeight);

		static float? ParseSize(string? text, in SvgLengthContext context, SvgLengthAxis axis)
		{
			if (text == null || text.Trim() == "auto" || !SvgLength.TryParse(text, out SvgLength length) || length.Value < 0)
			{
				return null;
			}

			return length.ToUserUnits(context, axis);
		}
	}
}
