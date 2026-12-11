// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// Options for rendering an <see cref="SvgDocument"/>.
/// </summary>
public sealed class SvgRenderOptions
{
	/// <summary>
	/// Gets or sets the resolution used for absolute units (in, cm, mm, pt, pc). The CSS default is 96.
	/// </summary>
	public float Dpi { get; set; } = 96f;

	/// <summary>
	/// Gets or sets the font family used when none of the requested families is available.
	/// </summary>
	public string DefaultFontFamily { get; set; } = "Arial";

	/// <summary>
	/// Gets or sets the default font size in pixels (the CSS "medium" size).
	/// </summary>
	public float DefaultFontSize { get; set; } = 16f;

	/// <summary>
	/// Gets or sets the background used by <see cref="SvgDocument.ToBitmap"/>. Transparent by default.
	/// </summary>
	public Color Background { get; set; } = Color.Transparent;

	/// <summary>
	/// Gets or sets a value indicating whether shapes are antialiased. Default true.
	/// </summary>
	public bool Antialias { get; set; } = true;

	/// <summary>
	/// Gets or sets the color used for <c>currentColor</c> on the root element. Default black.
	/// </summary>
	public Color CurrentColor { get; set; } = Color.Black;

	/// <summary>
	/// Gets or sets the tint: when it is not <see cref="Color.Empty"/> (the default, which keeps the original colours),
	/// every paint is drawn with the red, green and blue of the tint and its own alpha.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The tint applies where paints are resolved, so it costs no extra layer or rendering pass: solid fills and strokes,
	/// text, markers, gradient stops (each stop becomes the tint with the stop's alpha), pattern content, flood-color,
	/// lighting-color and <c>currentColor</c> (which then equals the tint). Each paint keeps its own alpha, multiplied as
	/// usual by fill-opacity, stroke-opacity, opacity and group opacity; antialiasing is unchanged. Embedded raster
	/// <c>&lt;image&gt;</c> elements become the tint with the alpha of the image (a silhouette); embedded SVG images are
	/// tinted like the rest of the document.
	/// </para>
	/// <para>
	/// Only the red, green and blue of the tint are used; its alpha is ignored (use opacity or image attributes for
	/// translucency). Mask content is not tinted, because its luminance defines the mask; filter primitives that compute
	/// new colours from their inputs (for example feColorMatrix) work on the tinted input.
	/// </para>
	/// </remarks>
	public Color TintColor { get; set; } = Color.Empty;

	/// <summary>
	/// Gets or sets a token that cancels the render. It is checked at every element boundary (and at every marker,
	/// pattern, mask and clip path instance), so a hostile or huge document can be abandoned: the render then throws
	/// <see cref="OperationCanceledException"/> and the target keeps what was drawn so far. Default
	/// <see cref="CancellationToken.None"/>.
	/// </summary>
	/// <remarks>
	/// Cancellation complements <see cref="SvgLimits"/>, which bound the amount of work; neither limits time directly,
	/// so pass a token from a <see cref="CancellationTokenSource"/> with a timeout to bound the time too.
	/// </remarks>
	public CancellationToken CancellationToken { get; set; }
}
