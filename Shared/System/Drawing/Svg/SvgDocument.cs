// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Rendering;

namespace System.Drawing.Svg;

/// <summary>
/// A loaded SVG document that can be rendered to a <see cref="Graphics"/> or a <see cref="Bitmap"/>.
/// </summary>
/// <remarks>
/// The document is immutable after loading, so it can be rendered concurrently from several threads.
/// External resources are fetched only during loading, through <see cref="SvgLoadOptions.Resolver"/>.
/// Scripts are never executed.
/// </remarks>
public sealed class SvgDocument
{
	private SvgDocument(SvgDocumentModel model)
	{
		this.Model = model;
	}

	/// <summary>
	/// Gets the intrinsic size of the document in pixels, from the root <c>width</c>/<c>height</c>
	/// (falling back to the <c>viewBox</c>, then to 300 × 150 as browsers do).
	/// </summary>
	public SizeF Size => this.Model.IntrinsicSize;

	/// <summary>
	/// Gets the warnings collected while loading (skipped references, limits hit, unsupported features).
	/// Rendering adds its own warnings to <see cref="SvgRenderResult.Warnings"/>.
	/// </summary>
	public IReadOnlyList<SvgWarning> Warnings => this.Model.Warnings;

	internal SvgDocumentModel Model { get; }

	/// <summary>
	/// Loads an SVG document from a stream.
	/// </summary>
	/// <param name="stream">The stream with the SVG (XML) text.</param>
	/// <param name="options">The load options, or null for the safe defaults.</param>
	/// <returns>The loaded document.</returns>
	public static SvgDocument Load(Stream stream, SvgLoadOptions? options = null)
		=> new(SvgDocumentLoader.Load(stream, options ?? new SvgLoadOptions()));

	/// <summary>
	/// Loads an SVG document from a file. The file's directory becomes the base URI unless
	/// <see cref="SvgLoadOptions.BaseUri"/> is set.
	/// </summary>
	/// <param name="path">The path of the SVG file.</param>
	/// <param name="options">The load options, or null for the safe defaults.</param>
	/// <returns>The loaded document.</returns>
	public static SvgDocument Load(string path, SvgLoadOptions? options = null)
	{
		options ??= new SvgLoadOptions();
		options.BaseUri ??= new Uri(Path.GetFullPath(path));
		using var stream = File.OpenRead(path);
		return Load(stream, options);
	}

	/// <summary>
	/// Parses an SVG document from a string.
	/// </summary>
	/// <param name="svg">The SVG (XML) text.</param>
	/// <param name="options">The load options, or null for the safe defaults.</param>
	/// <returns>The loaded document.</returns>
	public static SvgDocument Parse(string svg, SvgLoadOptions? options = null)
	{
		using var stream = new MemoryStream(global::System.Text.Encoding.UTF8.GetBytes(svg));
		return Load(stream, options);
	}

	/// <summary>
	/// Loads an SVG document from a stream, resolving external resources asynchronously.
	/// </summary>
	/// <param name="stream">The stream with the SVG (XML) text.</param>
	/// <param name="options">The load options, or null for the safe defaults.</param>
	/// <param name="cancellationToken">A token to cancel the load.</param>
	/// <returns>The loaded document.</returns>
	public static async Task<SvgDocument> LoadAsync(Stream stream, SvgLoadOptions? options = null, CancellationToken cancellationToken = default)
		=> new(await SvgDocumentLoader.LoadAsync(stream, options ?? new SvgLoadOptions(), cancellationToken).ConfigureAwait(false));

	/// <summary>
	/// Renders the document into <paramref name="viewport"/> on <paramref name="graphics"/>.
	/// The document's viewBox and preserveAspectRatio map it into the viewport.
	/// </summary>
	/// <param name="graphics">The target. Its current transform and clip are honoured.</param>
	/// <param name="viewport">The destination rectangle, in the target's world coordinates.</param>
	/// <param name="options">The render options, or null for the defaults.</param>
	/// <returns>The render result with any warnings.</returns>
	public SvgRenderResult Render(Graphics graphics, RectangleF viewport, SvgRenderOptions? options = null)
	{
		if (graphics == null)
		{
			throw new ArgumentNullException(nameof(graphics));
		}

		return SvgRenderer.Render(this.Model, graphics, viewport, options ?? new SvgRenderOptions());
	}

	/// <summary>
	/// Renders the document to a new 32bpp ARGB bitmap.
	/// </summary>
	/// <param name="width">The bitmap width, or 0 to derive it from <paramref name="height"/> and the aspect ratio (or from <see cref="Size"/>).</param>
	/// <param name="height">The bitmap height, or 0 to derive it from <paramref name="width"/> and the aspect ratio (or from <see cref="Size"/>).</param>
	/// <param name="options">The render options, or null for the defaults.</param>
	/// <returns>The rendered bitmap. The caller disposes it.</returns>
	public Bitmap ToBitmap(int width = 0, int height = 0, SvgRenderOptions? options = null)
	{
		options ??= new SvgRenderOptions();
		SizeF size = this.Size;
		if (width <= 0 && height <= 0)
		{
			width = Math.Max(1, (int)Math.Ceiling(size.Width));
			height = Math.Max(1, (int)Math.Ceiling(size.Height));
		}
		else if (width <= 0)
		{
			width = size.Height > 0 ? Math.Max(1, (int)Math.Round(height * size.Width / size.Height)) : height;
		}
		else if (height <= 0)
		{
			height = size.Width > 0 ? Math.Max(1, (int)Math.Round(width * size.Height / size.Width)) : width;
		}

		var bitmap = new Bitmap(width, height, Imaging.PixelFormat.Format32bppArgb);
		try
		{
			using (var graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(options.Background);
				this.Render(graphics, new RectangleF(0, 0, width, height), options);
			}

			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}
}
