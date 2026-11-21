// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// The kind of external resource requested from an <see cref="ISvgResourceResolver"/>.
/// </summary>
public enum SvgResourceKind
{
	/// <summary>A raster image (<c>&lt;image&gt;</c>, <c>&lt;feImage&gt;</c>).</summary>
	Image,

	/// <summary>An SVG document (external <c>&lt;use&gt;</c>, <c>&lt;image&gt;</c> of an SVG, paint servers).</summary>
	SvgDocument,

	/// <summary>A font (<c>@font-face</c>).</summary>
	Font,

	/// <summary>A CSS style sheet (<c>@import</c>, <c>&lt;?xml-stylesheet?&gt;</c>).</summary>
	StyleSheet,
}

/// <summary>
/// A request for an external resource.
/// </summary>
public sealed class SvgResourceRequest
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SvgResourceRequest"/> class.
	/// </summary>
	/// <param name="uri">The absolute URI of the resource.</param>
	/// <param name="kind">The kind of resource.</param>
	/// <param name="documentUri">The URI of the document making the request, if known.</param>
	public SvgResourceRequest(Uri uri, SvgResourceKind kind, Uri? documentUri)
	{
		this.Uri = uri;
		this.Kind = kind;
		this.DocumentUri = documentUri;
	}

	/// <summary>Gets the URI, already resolved against the document's base URI.</summary>
	public Uri Uri { get; }

	/// <summary>Gets the kind of resource.</summary>
	public SvgResourceKind Kind { get; }

	/// <summary>Gets the URI of the requesting document (for nested documents), if known.</summary>
	public Uri? DocumentUri { get; }
}

/// <summary>
/// Resolves external resources referenced by an SVG document. This is where the host application's
/// security policy lives: return null to deny a request.
/// </summary>
public interface ISvgResourceResolver
{
	/// <summary>
	/// Returns a stream with the resource, or null to deny the request or when it is not found.
	/// The caller disposes the stream.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The resource stream, or null.</returns>
	Stream? Resolve(SvgResourceRequest request);

}

/// <summary>
/// An <see cref="ISvgResourceResolver"/> that can also resolve asynchronously, used by <see cref="SvgDocument.LoadAsync"/>.
/// Resolvers that only implement <see cref="ISvgResourceResolver"/> are called synchronously.
/// </summary>
public interface ISvgAsyncResourceResolver : ISvgResourceResolver
{
	/// <summary>
	/// Asynchronous version of <see cref="ISvgResourceResolver.Resolve"/>.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to cancel the request.</param>
	/// <returns>The resource stream, or null.</returns>
	Task<Stream?> ResolveAsync(SvgResourceRequest request, CancellationToken cancellationToken);
}
