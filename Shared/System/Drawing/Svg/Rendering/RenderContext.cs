// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// State shared by one render call: options, services, warnings, limits and counters, and the renderer modules.
/// Never shared between renders, so rendering the same document concurrently is safe.
/// </summary>
internal sealed class RenderContext
{
	private readonly HashSet<SvgElement> activeReferences = new();
	private readonly HashSet<string> warningKeys = new(StringComparer.Ordinal);
	private readonly Stack<SvgPath> scratchPaths = new();
	private readonly bool defaultShapeBuilder;
	private bool useLimitWarned;
	private bool instanceLimitWarned;
	private bool elementLimitWarned;
	private bool layerLimitWarned;
	private long layerPixels;

	public RenderContext(SvgDocumentModel document, SvgRenderOptions options, SvgRenderServices services)
	{
		this.Document = document;
		this.Options = options;
		this.Services = services;
		this.Limits = document.Options.Limits ?? new SvgLimits();
		this.StyleDefaults = new StyleDefaults(options.DefaultFontSize, options.CurrentColor, [options.DefaultFontFamily]);
		this.RootFontSize = document.Root?.Style.FontSize ?? options.DefaultFontSize;
		this.Languages = ConditionalProcessing.GetUserLanguages(document.Options.Languages);
		this.defaultShapeBuilder = services.BuildShape == SvgRenderServices.Default.BuildShape;
		this.WarnAction = this.Warn;
		this.Tint = options.TintColor;

		this.Elements = new ElementRenderer(this);
		this.Shapes = new ShapePainter(this);
		this.Markers = new MarkerRenderer(this);
		this.Layers = new LayerCompositor(this);
		this.ClipMasks = new ClipMaskBuilder(this);
		this.Images = new ImageRenderer(this);
		this.Uses = new UseInstantiator(this);
		this.Texts = new TextPainter(this);
	}

	/// <summary>Gets the document being rendered (the outermost one; elements carry their own <see cref="SvgElement.Document"/>).</summary>
	public SvgDocumentModel Document { get; }

	/// <summary>Gets the render options.</summary>
	public SvgRenderOptions Options { get; }

	/// <summary>
	/// Gets or sets the tint applied to the paints being resolved (<see cref="SvgRenderOptions.TintColor"/>), or
	/// <see cref="Color.Empty"/>. It is cleared while mask content renders, whose luminance must not change.
	/// </summary>
	public Color Tint { get; set; }

	/// <summary>Gets the pipeline services.</summary>
	public SvgRenderServices Services { get; }

	/// <summary>Gets the limits of the document.</summary>
	public SvgLimits Limits { get; }

	/// <summary>Gets the defaults for recomputing styles of shadow instances.</summary>
	public StyleDefaults StyleDefaults { get; }

	/// <summary>Gets <see cref="Warn"/> as a delegate (one per render instead of one per use).</summary>
	public Action<SvgWarningKind, string, SvgElement?> WarnAction { get; }

	/// <summary>Gets the root element's font size (for rem).</summary>
	public float RootFontSize { get; }

	/// <summary>Gets the user languages for systemLanguage (lower case).</summary>
	public IReadOnlyList<string> Languages { get; }

	/// <summary>Gets the warnings collected so far.</summary>
	public List<SvgWarning> Warnings { get; } = new();

	/// <summary>Gets or sets the root viewport (in the caller's world coordinates).</summary>
	public RectangleF RootViewport { get; set; }

	/// <summary>Gets or sets the current recursion depth (nested references), guarded against stack overflows.</summary>
	public int Depth { get; set; }

	/// <summary>Gets the traversal module.</summary>
	public ElementRenderer Elements { get; }

	/// <summary>Gets the shape painting module.</summary>
	public ShapePainter Shapes { get; }

	/// <summary>Gets the marker module.</summary>
	public MarkerRenderer Markers { get; }

	/// <summary>Gets the layer compositing module.</summary>
	public LayerCompositor Layers { get; }

	/// <summary>Gets the clip-path / mask module.</summary>
	public ClipMaskBuilder ClipMasks { get; }

	/// <summary>Gets the image module.</summary>
	public ImageRenderer Images { get; }

	/// <summary>Gets the &lt;use&gt; module.</summary>
	public UseInstantiator Uses { get; }

	/// <summary>Gets the direct engine drawing of this render (fills and strokes without GDI+ objects).</summary>
	public EngineDrawing Engine { get; } = new();

	/// <summary>Gets the gradients resolved during this render (href chains and stops), by element.</summary>
	public Dictionary<SvgElement, Paint.SvgGradient?> Gradients { get; } = new();

	/// <summary>Gets the text module.</summary>
	public TextPainter Texts { get; }

	/// <summary>Gets the maximum nesting of references (use, markers, patterns, masks, nested documents).</summary>
	public int MaxDepth => Math.Max(16, Math.Min(this.Limits.MaxDepth, 512));

	/// <summary>Adds a warning (exact duplicates are dropped).</summary>
	public void Warn(SvgWarningKind kind, string message, SvgElement? element = null)
	{
		string? id = element?.Id ?? element?.LocalName;
		string key = ((int)kind).ToString(global::System.Globalization.CultureInfo.InvariantCulture) + "|" + id + "|" + message;
		if (this.warningKeys.Add(key))
		{
			this.Warnings.Add(new SvgWarning(kind, message, id));
		}
	}

	/// <summary>
	/// Marks <paramref name="element"/> as being instantiated (use target, marker, pattern, mask, clipPath, filter).
	/// Returns false (with a <see cref="SvgWarningKind.Cycle"/> warning) when it already is, i.e. on a reference cycle,
	/// or when the nesting is too deep.
	/// </summary>
	public bool Enter(SvgElement element)
	{
		if (this.Depth >= this.MaxDepth)
		{
			this.NoteStackRejection();
			this.Warn(SvgWarningKind.LimitExceeded, "References are nested too deeply; the content was skipped.", element);
			return false;
		}

		if (!this.activeReferences.Add(element))
		{
			this.NoteStackRejection();
			this.Warn(SvgWarningKind.Cycle, "A reference cycle was detected and broken.", element);
			return false;
		}

		this.Depth++;
		return true;
	}

	/// <summary>
	/// Gets the number of references rejected so far because of the active reference stack (a cycle, or nesting that is too
	/// deep). Such a rejection depends on which references are being instantiated, not only on the content that is rendered:
	/// a result produced while it changed is only valid for the stack it was rendered in, so it must not be reused.
	/// </summary>
	public int StackRejections { get; private set; }

	/// <summary>Records a rejection that depends on the active reference stack (see <see cref="StackRejections"/>).</summary>
	public void NoteStackRejection() => this.StackRejections++;

	/// <summary>
	/// Gets the number of times a work limit (<see cref="SvgLimits"/>) refused content so far. Everything rendered after the
	/// first is degraded, so a result produced while it changed must not be reused.
	/// </summary>
	public int LimitRejections { get; private set; }

	/// <summary>Ends an <see cref="Enter"/>.</summary>
	public void Exit(SvgElement element)
	{
		this.activeReferences.Remove(element);
		this.Depth--;
	}

	/// <summary>Returns true while <paramref name="element"/> is being instantiated.</summary>
	public bool IsActive(SvgElement element) => this.activeReferences.Contains(element);

	/// <summary>
	/// Counts one element instantiated by &lt;use&gt;. Returns false once <see cref="SvgLimits.MaxUseInstances"/> is exceeded.
	/// </summary>
	public bool CountUseInstance(SvgElement element)
	{
		this.UseInstances++;
		if (this.UseInstances <= this.Limits.MaxUseInstances)
		{
			return true;
		}

		this.LimitRejections++;

		if (!this.useLimitWarned)
		{
			this.useLimitWarned = true;
			this.Warn(SvgWarningKind.LimitExceeded, "The maximum number of <use> instances was reached; further instances were skipped.", element);
		}

		return false;
	}

	/// <summary>Throws <see cref="OperationCanceledException"/> when <see cref="SvgRenderOptions.CancellationToken"/> is cancelled.</summary>
	public void ThrowIfCancelled() => this.Options.CancellationToken.ThrowIfCancellationRequested();

	/// <summary>Gets the number of elements instantiated by &lt;use&gt; so far.</summary>
	public int UseInstances { get; private set; }

	/// <summary>Gets the number of marker, pattern tile, clip path, mask and nested image instances so far.</summary>
	public int ReferenceInstances { get; private set; }

	/// <summary>Gets the number of element visits so far.</summary>
	public int RenderedElements { get; private set; }

	/// <summary>
	/// Counts one marker, pattern tile, clip path, mask or nested image instance, whatever the nesting (the global
	/// budget that bounds chained references). Returns false once <see cref="SvgLimits.MaxReferenceInstances"/> is exceeded.
	/// </summary>
	public bool CountReferenceInstance(SvgElement element)
	{
		this.ThrowIfCancelled();
		if (this.ReferenceInstances < int.MaxValue)
		{
			this.ReferenceInstances++;
		}

		if (this.ReferenceInstances <= this.Limits.MaxReferenceInstances)
		{
			return true;
		}

		this.LimitRejections++;

		if (!this.instanceLimitWarned)
		{
			this.instanceLimitWarned = true;
			this.Warn(SvgWarningKind.LimitExceeded, "The maximum number of reference instances (markers, patterns, masks, clip paths, images) was reached; further instances were skipped.", element);
		}

		return false;
	}

	/// <summary>
	/// Counts the pixels of one offscreen layer about to be created. Returns false once <see cref="SvgLimits.MaxLayerPixels"/>
	/// is exceeded.
	/// </summary>
	public bool CountLayerPixels(long pixels, SvgElement? element)
	{
		this.layerPixels += pixels;
		if (this.layerPixels <= this.Limits.MaxLayerPixels)
		{
			return true;
		}

		this.LimitRejections++;

		if (!this.layerLimitWarned)
		{
			this.layerLimitWarned = true;
			this.Warn(SvgWarningKind.LimitExceeded, "The maximum total size of offscreen layers (MaxLayerPixels) was reached; further layers were skipped.", element);
		}

		return false;
	}

	/// <summary>
	/// Counts one element visit. Returns false once <see cref="SvgLimits.MaxRenderedElements"/> is exceeded.
	/// </summary>
	public bool CountElement(SvgElement element)
	{
		this.ThrowIfCancelled();
		if (this.RenderedElements < int.MaxValue)
		{
			this.RenderedElements++;
		}

		if (this.RenderedElements <= this.Limits.MaxRenderedElements)
		{
			return true;
		}

		this.LimitRejections++;

		if (!this.elementLimitWarned)
		{
			this.elementLimitWarned = true;
			this.Warn(SvgWarningKind.LimitExceeded, "The maximum number of rendered elements was reached; further elements were skipped.", element);
		}

		return false;
	}

	/// <summary>The length context of an element in the current viewport.</summary>
	public SvgLengthContext Lengths(in RenderState state, ComputedStyle style)
		=> new SvgLengthContext(state.ViewportWidth, state.ViewportHeight, style.FontSize, this.RootFontSize, this.Options.Dpi);

	/// <summary>
	/// Builds the geometry of a shape element (<see cref="SvgRenderServices.BuildShape"/>) for immediate use: with the
	/// real shape builder, into a scratch path of this render (<paramref name="rented"/> is then true and the caller
	/// gives the path back with <see cref="ReturnPath"/> as soon as it is done with it, keeping no reference).
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="lengths">The length context.</param>
	/// <param name="rented">Whether the path is a rented scratch path.</param>
	/// <returns>The geometry, or null when the shape is disabled or not a shape.</returns>
	public SvgPath? BuildShape(SvgElement element, in SvgLengthContext lengths, out bool rented)
	{
		if (!this.defaultShapeBuilder)
		{
			rented = false;
			return this.Services.BuildShape(element, lengths);
		}

		SvgPath path = this.RentPath();
		if (SvgShapeBuilder.Build(element, lengths, path))
		{
			rented = true;
			return path;
		}

		this.ReturnPath(path);
		rented = false;
		return null;
	}

	/// <summary>
	/// Returns an empty scratch path. Shapes are drawn one at a time but nest (markers, patterns, masks and clip paths
	/// render other shapes while a shape is being painted), so the scratch paths form a stack: their arrays are reused
	/// by every shape of the render, and are dropped with it.
	/// </summary>
	/// <returns>The path.</returns>
	public SvgPath RentPath() => this.scratchPaths.Count > 0 ? this.scratchPaths.Pop() : new SvgPath();

	/// <summary>Gives back a path of <see cref="RentPath"/>; it must not be used afterwards.</summary>
	/// <param name="path">The path.</param>
	public void ReturnPath(SvgPath path)
	{
		path.Reset();
		this.scratchPaths.Push(path);
	}

	/// <summary>Converts a length to user units.</summary>
	public float Resolve(SvgLength length, in SvgLengthContext lengths, SvgLengthAxis axis)
	{
		float value = this.Services.ResolveLength(length, lengths, axis);
		return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
	}

	/// <summary>
	/// Reads a length attribute in user units. Returns <paramref name="fallback"/> when absent; when invalid,
	/// also adds an <see cref="SvgWarningKind.InvalidValue"/> warning.
	/// </summary>
	public float GetLength(SvgElement element, string name, in SvgLengthContext lengths, SvgLengthAxis axis, float fallback)
	{
		SvgLength? length = this.GetLengthValue(element, name);
		return length is { } l ? this.Resolve(l, lengths, axis) : fallback;
	}

	/// <summary>Reads a length attribute as written, or null when absent or invalid (with a warning).</summary>
	public SvgLength? GetLengthValue(SvgElement element, string name)
	{
		string? text = element.GetAttribute(name);
		if (text == null)
		{
			return null;
		}

		if (this.Services.TryParseLength(text, out SvgLength length))
		{
			return length;
		}

		this.Warn(SvgWarningKind.InvalidValue, $"Invalid length in attribute {name}=\"{text}\".", element);
		return null;
	}

	/// <summary>Reads a number attribute, or null when absent or invalid (with a warning).</summary>
	public float? GetNumber(SvgElement element, string name)
	{
		string? text = element.GetAttribute(name);
		if (text == null)
		{
			return null;
		}

		if (this.Services.TryParseNumber(text, out float value) && !float.IsNaN(value) && !float.IsInfinity(value))
		{
			return value;
		}

		this.Warn(SvgWarningKind.InvalidValue, $"Invalid number in attribute {name}=\"{text}\".", element);
		return null;
	}

	/// <summary>Reads the <c>transform</c> attribute (or another transform list attribute); identity when absent or invalid.</summary>
	public Matrix3x2 GetTransform(SvgElement element, string name = "transform")
	{
		string? text = element.GetAttribute(name);
		if (text == null)
		{
			return Matrix3x2.Identity;
		}

		Matrix3x2? matrix = this.Services.ParseTransform(text);
		if (matrix == null)
		{
			this.Warn(SvgWarningKind.InvalidValue, $"Invalid transform list in attribute {name}.", element);
			return Matrix3x2.Identity;
		}

		return matrix.Value;
	}

	/// <summary>
	/// Resolves an IRI reference ("#id", "file.svg#id") made by <paramref name="from"/>: local ids in the element's
	/// document, external documents through <see cref="SvgDocumentModel.GetExternalDocument"/> (fetched at load time).
	/// Returns null when the reference is broken.
	/// </summary>
	public SvgElement? ResolveReference(SvgElement from, string? reference)
	{
		if (string.IsNullOrWhiteSpace(reference))
		{
			return null;
		}

		string text = reference!.Trim();
		if (text.StartsWith("#", StringComparison.Ordinal))
		{
			return from.Document.GetElementById(text.Substring(1));
		}

		if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		text = XmlBase.Apply(from, text);
		int hash = text.IndexOf('#');
		string url = hash >= 0 ? text.Substring(0, hash) : text;
		string? fragment = hash >= 0 ? text.Substring(hash + 1) : null;
		string? absolute = ResolveUrl(from.Document, url);
		if (absolute == null)
		{
			return null;
		}

		SvgDocumentModel? external = from.Document.GetExternalDocument(absolute);
		if (external == null)
		{
			return null;
		}

		return string.IsNullOrEmpty(fragment) ? external.Root : external.GetElementById(fragment!);
	}

	/// <summary>Resolves a URL against the document's base URI; returns the absolute URL without fragment, or null.</summary>
	public static string? ResolveUrl(SvgDocumentModel document, string url)
		=> SvgResourceLoader.TryResolveReference(document, url, out string key, out _) ? key : null;
}
