// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Renders &lt;image&gt; (SVG 1.1 §5.7): raster images (PNG, JPEG, GIF, BMP through SDM <see cref="Bitmap"/>) and
/// SVG documents (rendered as nested documents, without scripts, using only resources fetched at load time),
/// from <c>data:</c> URIs or resources fetched by the loader. Also serves &lt;feImage&gt;.
/// </summary>
internal sealed class ImageRenderer : IDisposable
{
	private readonly RenderContext context;
	private readonly Dictionary<string, ImageSource?> cache = new(StringComparer.Ordinal);

	public ImageRenderer(RenderContext context)
	{
		this.context = context;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ImageSource? source in this.cache.Values)
		{
			source?.Bitmap?.Dispose();
		}

		this.cache.Clear();
	}

	/// <summary>Renders (or measures) an image element.</summary>
	public void Render(SvgElement element, ComputedStyle style, in RenderState state)
	{
		if (state.Mode == RenderMode.Clip)
		{
			return;
		}

		SvgLengthContext lengths = this.context.Lengths(state, style);
		float x = this.context.GetLength(element, "x", lengths, SvgLengthAxis.Horizontal, 0f);
		float y = this.context.GetLength(element, "y", lengths, SvgLengthAxis.Vertical, 0f);
		float width = this.GetSize(element, "width", lengths, SvgLengthAxis.Horizontal);
		float height = this.GetSize(element, "height", lengths, SvgLengthAxis.Vertical);

		ImageSource? source = null;
		if (float.IsNaN(width) || float.IsNaN(height) || state.Mode == RenderMode.Paint)
		{
			source = this.Load(element, element.Href);
			if (source == null)
			{
				return;
			}

			// SVG 2 "auto" sizing: the intrinsic size, keeping the aspect ratio when one side is given.
			SizeF intrinsic = source.Size;
			if (float.IsNaN(width) && float.IsNaN(height))
			{
				width = intrinsic.Width;
				height = intrinsic.Height;
			}
			else if (float.IsNaN(width))
			{
				width = intrinsic.Height > 0 ? height * intrinsic.Width / intrinsic.Height : 0f;
			}
			else if (float.IsNaN(height))
			{
				height = intrinsic.Width > 0 ? width * intrinsic.Height / intrinsic.Width : 0f;
			}
		}

		if (!(width > 0f) || !(height > 0f))
		{
			return;
		}

		var viewport = new RectangleF(x, y, width, height);
		if (state.Mode == RenderMode.ObjectBBox)
		{
			state.Bounds!.Add(MatrixMath.TransformBounds(viewport, state.Transform));
			return;
		}

		if (style.Visibility != SvgVisibility.Visible)
		{
			return;
		}

		if (state.Mode == RenderMode.DeviceBounds)
		{
			state.Bounds!.Add(MatrixMath.TransformBounds(viewport, state.Transform));
			return;
		}

		SvgPreserveAspectRatio par = this.context.Services.ParsePreserveAspectRatio(element.GetAttribute("preserveAspectRatio"));
		this.Draw(source!, viewport, par, style, state, style.Overflow != SvgOverflow.Visible || par.Slice);
	}

	/// <summary>
	/// Renders an &lt;feImage&gt; reference over a filter's pixel grid: "#id" renders the element in the filtered
	/// element's user space; a URL renders the image into <paramref name="subregion"/> with the feImage's
	/// preserveAspectRatio text (null = xMidYMid meet).
	/// </summary>
	public SvgPixelBuffer? RenderFilterImage(SvgElement filtered, string href, RectangleF subregion, string? preserveAspectRatio, in RenderState state, Matrix3x2 userToDevice, int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			return null;
		}

		RenderState gridState = state with
		{
			Mode = RenderMode.Paint,
			Transform = userToDevice,
			Bounds = null,
			InShadow = false,
			OpacityFactor = 1f,
			UseTarget = null,
		};
		var grid = new Rectangle(0, 0, width, height);

		string reference = href.Trim();
		if (reference.StartsWith("#", StringComparison.Ordinal))
		{
			SvgElement? target = this.context.ResolveReference(filtered, reference);
			if (target == null || !this.context.Enter(target))
			{
				return null;
			}

			try
			{
				return this.context.Layers.RenderToBuffer(grid, gridState, s => this.context.Elements.Render(target, target.Style, s));
			}
			finally
			{
				this.context.Exit(target);
			}
		}

		ImageSource? source = this.Load(filtered, reference);
		if (source == null)
		{
			return null;
		}

		SvgPreserveAspectRatio par = preserveAspectRatio == null
			? SvgPreserveAspectRatio.Default
			: this.context.Services.ParsePreserveAspectRatio(preserveAspectRatio);
		return this.context.Layers.RenderToBuffer(grid, gridState, s => this.Draw(source, subregion, par, filtered.Style, s, clip: true));
	}

	private void Draw(ImageSource source, RectangleF viewport, SvgPreserveAspectRatio par, ComputedStyle style, in RenderState state, bool clip)
	{
		var imageBox = new RectangleF(0, 0, source.Size.Width, source.Size.Height);
		if (!(imageBox.Width > 0) || !(imageBox.Height > 0))
		{
			return;
		}

		if (source.Document != null)
		{
			this.DrawDocument(source.Document, viewport, par, state);
			return;
		}

		Matrix3x2 imageToUser = this.context.Services.ViewBoxTransform(par, imageBox, viewport);
		float opacity = state.OpacityFactor;
		Color tint = this.context.Tint;
		Bitmap bitmap = source.Bitmap!;
		void Content(RenderState s)
		{
			RenderSurface surface = s.Surface!;
			surface.SetTransform(imageToUser * s.Transform);
			Graphics g = surface.Graphics;
			g.InterpolationMode = style.ImageSmoothing ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
			g.CompositingMode = CompositingMode.SourceOver;
			using var attributes = new ImageAttributes();
			attributes.SetWrapMode(WrapMode.TileFlipXY);
			if (!tint.IsEmpty)
			{
				// A tinted raster is a silhouette: the red, green and blue of the tint with the alpha of the image.
				var matrix = new ColorMatrix
				{
					Matrix00 = 0f,
					Matrix11 = 0f,
					Matrix22 = 0f,
					Matrix33 = opacity,
					Matrix40 = tint.R / 255f,
					Matrix41 = tint.G / 255f,
					Matrix42 = tint.B / 255f,
				};
				attributes.SetColorMatrix(matrix);
			}
			else if (opacity < 1f)
			{
				var matrix = new ColorMatrix { Matrix33 = opacity };
				attributes.SetColorMatrix(matrix);
			}

			PointF[] destination = [new PointF(0, 0), new PointF(imageBox.Width, 0), new PointF(0, imageBox.Height)];
			g.DrawImage(bitmap, destination, imageBox, GraphicsUnit.Pixel, attributes);
		}

		if (clip)
		{
			this.context.Layers.ClipToRect(viewport, state, Content);
		}
		else
		{
			Content(state);
		}
	}

	private void DrawDocument(SvgDocumentModel document, RectangleF viewport, SvgPreserveAspectRatio par, in RenderState state)
	{
		SvgElement? root = document.Root;
		if (root == null || !this.context.CountReferenceInstance(root) || !this.context.Enter(root))
		{
			return;
		}

		try
		{
			RenderState documentState = state with
			{
				DocumentRoot = root,
				DocumentViewport = viewport,
				DocumentPreserveAspectRatio = par,
				InShadow = false,
				Context = null,
				UseTarget = null,
				ViewportWidth = viewport.Width,
				ViewportHeight = viewport.Height,
			};

			if (state.OpacityFactor < 1f)
			{
				// The folded opacity applies to the whole image: composite it as a group.
				float opacity = state.OpacityFactor;
				RectangleF device = MatrixMath.TransformBounds(viewport, state.Transform);
				Rectangle bounds = MatrixMath.Intersect(MatrixMath.RoundOut(device), state.ClipBounds);
				if (bounds.IsEmpty || !this.context.Layers.CheckLayerSize(bounds, root))
				{
					return;
				}

				using SvgLayer layer = this.context.Layers.RenderToLayer(bounds, documentState with { OpacityFactor = 1f }, s => this.context.Elements.Render(root, root.Style, s));
				layer.Multiply(opacity);
				layer.Composite(state.Surface!, bounds);

				return;
			}

			this.context.Elements.Render(root, root.Style, documentState);
		}
		finally
		{
			this.context.Exit(root);
		}
	}

	private float GetSize(SvgElement element, string name, in SvgLengthContext lengths, SvgLengthAxis axis)
	{
		string? text = element.GetAttribute(name);
		if (text == null || text.Trim() == "auto")
		{
			return float.NaN;
		}

		return this.context.GetLength(element, name, lengths, axis, 0f);
	}

	/// <summary>Loads (and caches for this render) the image an href points to, or null with a warning.</summary>
	private ImageSource? Load(SvgElement element, string? href)
	{
		if (string.IsNullOrWhiteSpace(href))
		{
			return null;
		}

		string reference = XmlBase.Apply(element, href!).Trim();
		if (this.cache.TryGetValue(reference, out ImageSource? cached))
		{
			return cached;
		}

		ImageSource? source = this.LoadUncached(element, reference);
		this.cache[reference] = source;
		if (source == null)
		{
			this.context.Warn(SvgWarningKind.BrokenReference, $"The image \"{Shorten(reference)}\" could not be loaded.", element);
		}

		return source;
	}

	private ImageSource? LoadUncached(SvgElement element, string reference)
	{
		long maxBytes = this.context.Limits.MaxInputBytes;
		byte[]? bytes;
		string mediaType = string.Empty;
		string? documentUrl = null;

		if (reference.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
		{
			if (DataUri.Parse(reference, maxBytes) is not { } dataUri)
			{
				return null;
			}

			mediaType = dataUri.MediaType;
			bytes = dataUri.Data;
		}
		else
		{
			documentUrl = RenderContext.ResolveUrl(element.Document, reference);
			if (documentUrl == null)
			{
				return null;
			}

			SvgDocumentModel? external = element.Document.GetExternalDocument(documentUrl);
			if (external != null)
			{
				return new ImageSource(null, external, external.IntrinsicSize);
			}

			bytes = element.Document.GetExternalResource(documentUrl);
		}

		if (bytes == null || bytes.Length == 0)
		{
			return null;
		}

		if (mediaType == "image/svg+xml" || LooksLikeXml(bytes))
		{
			try
			{
				using var stream = new MemoryStream(bytes, writable: false);
				var options = new SvgLoadOptions
				{
					BaseUri = element.Document.BaseUri,
					Resolver = null,
					Limits = this.context.Limits,
					Languages = element.Document.Options.Languages,
				};

				SvgDocumentModel nested = this.context.Services.LoadNestedDocument(stream, options, element.Document.BaseUri ?? new Uri("about:blank"));
				return nested.Root == null ? null : new ImageSource(null, nested, nested.IntrinsicSize);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				this.context.Warn(SvgWarningKind.InvalidValue, "An embedded SVG image could not be parsed: " + ex.Message, element);
				return null;
			}
		}

		// The header is checked before the decode: the decoder's own limit is far above MaxPixels.
		if (RasterHeaderProbe.TryGetDimensions(bytes, out long declaredWidth, out long declaredHeight) && RasterHeaderProbe.ExceedsPixels(declaredWidth, declaredHeight, this.context.Limits.MaxPixels))
		{
			this.context.Warn(SvgWarningKind.LimitExceeded, "An image exceeds MaxPixels and was skipped.", element);
			return null;
		}

		try
		{
			var bitmap = new Bitmap(new MemoryStream(bytes, writable: false));
			if ((long)bitmap.Width * bitmap.Height > this.context.Limits.MaxPixels)
			{
				bitmap.Dispose();
				this.context.Warn(SvgWarningKind.LimitExceeded, "An image exceeds MaxPixels and was skipped.", element);
				return null;
			}

			// Browsers apply the PNG gAMA chunk; System.Drawing (like GDI+) loads the stored samples.
			if (PngGamma.ReadFileGamma(bytes) is { } gamma && PngGamma.Correct(bitmap, gamma) is { } corrected)
			{
				bitmap.Dispose();
				bitmap = corrected;
			}

			return new ImageSource(bitmap, null, new SizeF(bitmap.Width, bitmap.Height));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}
	}

	private static bool LooksLikeXml(byte[] bytes)
	{
		int i = 0;
		if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
		{
			i = 3;
		}

		while (i < bytes.Length && (bytes[i] == ' ' || bytes[i] == '\t' || bytes[i] == '\r' || bytes[i] == '\n'))
		{
			i++;
		}

		return i < bytes.Length && bytes[i] == '<';
	}

	private static string Shorten(string reference) => reference.Length > 64 ? reference.Substring(0, 64) + "…" : reference;

	/// <summary>A decoded image: a raster bitmap or an SVG document.</summary>
	private sealed record ImageSource(Bitmap? Bitmap, SvgDocumentModel? Document, SizeF Size);
}
