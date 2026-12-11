// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// Limits that protect the loader and renderer against hostile or runaway input.
/// When a limit is reached, the offending part is skipped and a warning is recorded.
/// </summary>
public sealed class SvgLimits
{
	/// <summary>Gets or sets the maximum input size in bytes. Default 32 MB.</summary>
	public long MaxInputBytes { get; set; } = 32L * 1024 * 1024;

	/// <summary>Gets or sets the maximum number of characters produced by internal entity expansion. Default 1,000,000.</summary>
	public long MaxEntityExpansion { get; set; } = 1_000_000;

	/// <summary>Gets or sets the maximum number of elements. Default 200,000.</summary>
	public int MaxElements { get; set; } = 200_000;

	/// <summary>Gets or sets the maximum element nesting depth. Default 256.</summary>
	public int MaxDepth { get; set; } = 256;

	/// <summary>Gets or sets the maximum number of element instances created by <c>&lt;use&gt;</c>. Default 100,000.</summary>
	public int MaxUseInstances { get; set; } = 100_000;

	/// <summary>
	/// Gets or sets the maximum number of reference instances of one render: every marker placed, pattern tile rendered,
	/// clip path or mask built and nested SVG image drawn counts one, however deeply they are nested. Default 100,000.
	/// </summary>
	public int MaxReferenceInstances { get; set; } = 100_000;

	/// <summary>
	/// Gets or sets the maximum number of elements rendered (or measured) by one render, counting every visit of an
	/// element: those of marker, pattern, mask, clip path and <c>&lt;use&gt;</c> instances included. Default 2,000,000.
	/// </summary>
	public int MaxRenderedElements { get; set; } = 2_000_000;

	/// <summary>Gets or sets the maximum number of external resources fetched per document. Default 256.</summary>
	public int MaxExternalResources { get; set; } = 256;

	/// <summary>Gets or sets the maximum pixels of the output and of any offscreen layer. Default 64 megapixels.</summary>
	public long MaxPixels { get; set; } = 64L * 1024 * 1024;

	/// <summary>
	/// Gets or sets the maximum total pixels of all the offscreen layers (opacity groups, masks, patterns, filters, clip
	/// layers) that one render creates, bounding the work of many large layers. Default 4 gigapixels.
	/// </summary>
	public long MaxLayerPixels { get; set; } = 4L * 1024 * 1024 * 1024;

	/// <summary>Gets or sets the maximum filter blur standard deviation in device pixels. Default 512.</summary>
	public float MaxBlurDeviation { get; set; } = 512f;

	/// <summary>Gets or sets the maximum number of characters laid out in one text element. Default 100,000.</summary>
	public int MaxTextLength { get; set; } = 100_000;
}
