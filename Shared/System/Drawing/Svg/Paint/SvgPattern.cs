// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// A pattern with its href inheritance resolved (attributes, and children from the first element in the chain
/// that has any). Built from the DOM per use; immutable.
/// </summary>
internal sealed class SvgPattern
{
	/// <summary>The largest tile rendered, in pixels; larger tiles are rendered at a lower resolution.</summary>
	public const int MaxTilePixels = 2048 * 2048;

	/// <summary>The largest tile side, in pixels.</summary>
	public const int MaxTileSide = 8192;

	private static readonly SvgPaintLength Zero = new(new SvgLength(0f), 16f);

	private SvgPattern(SvgElement element)
	{
		this.Element = element;
	}

	/// <summary>Gets the referenced pattern element.</summary>
	public SvgElement Element { get; }

	/// <summary>Gets the element whose children form the tile content, or null when no pattern in the chain has children.</summary>
	public SvgElement? ContentElement { get; private set; }

	/// <summary>Gets a value indicating whether patternUnits is userSpaceOnUse (default objectBoundingBox).</summary>
	public bool UserSpaceUnits { get; private set; }

	/// <summary>Gets a value indicating whether patternContentUnits is objectBoundingBox (default userSpaceOnUse).</summary>
	public bool ObjectBoundingBoxContent { get; private set; }

	/// <summary>Gets the patternTransform.</summary>
	public Matrix3x2 PatternTransform { get; private set; } = Matrix3x2.Identity;

	/// <summary>Gets x.</summary>
	public SvgPaintLength X { get; private set; } = Zero;

	/// <summary>Gets y.</summary>
	public SvgPaintLength Y { get; private set; } = Zero;

	/// <summary>Gets width.</summary>
	public SvgPaintLength Width { get; private set; } = Zero;

	/// <summary>Gets height.</summary>
	public SvgPaintLength Height { get; private set; } = Zero;

	/// <summary>Gets the viewBox, or null.</summary>
	public RectangleF? ViewBox { get; private set; }

	/// <summary>Gets preserveAspectRatio.</summary>
	public SvgPreserveAspectRatio AspectRatio { get; private set; } = SvgPreserveAspectRatio.Default;

	/// <summary>Resolves a pattern element with its href chain. Returns null for other elements.</summary>
	public static SvgPattern? Resolve(SvgElement element, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		if (!SvgPaintReferences.IsPattern(element))
		{
			return null;
		}

		List<SvgElement> chain = SvgPaintReferences.BuildChain(element, SvgPaintReferences.IsPattern, warn);
		var pattern = new SvgPattern(element);
		bool unitsFound = false;
		bool contentUnitsFound = false;
		bool transformFound = false;
		bool viewBoxFound = false;
		bool aspectFound = false;
		SvgPaintLength? x = null;
		SvgPaintLength? y = null;
		SvgPaintLength? width = null;
		SvgPaintLength? height = null;
		foreach (SvgElement e in chain)
		{
			if (!unitsFound && e.GetAttribute("patternUnits")?.Trim() is "userSpaceOnUse" or "objectBoundingBox")
			{
				pattern.UserSpaceUnits = e.GetAttribute("patternUnits")!.Trim() == "userSpaceOnUse";
				unitsFound = true;
			}

			if (!contentUnitsFound && e.GetAttribute("patternContentUnits")?.Trim() is "userSpaceOnUse" or "objectBoundingBox")
			{
				pattern.ObjectBoundingBoxContent = e.GetAttribute("patternContentUnits")!.Trim() == "objectBoundingBox";
				contentUnitsFound = true;
			}

			if (!transformFound && e.GetAttribute("patternTransform") is { } text && SvgGeometryParser.ParseTransform(text) is { } transform)
			{
				pattern.PatternTransform = transform;
				transformFound = true;
			}

			if (!viewBoxFound && SvgGeometryParser.ParseViewBox(e.GetAttribute("viewBox")) is { } viewBox)
			{
				pattern.ViewBox = viewBox;
				viewBoxFound = true;
			}

			if (!aspectFound && e.GetAttribute("preserveAspectRatio") is { } aspect)
			{
				pattern.AspectRatio = SvgGeometryParser.ParsePreserveAspectRatio(aspect);
				aspectFound = true;
			}

			x ??= ReadLength(e, "x");
			y ??= ReadLength(e, "y");
			width ??= ReadLength(e, "width");
			height ??= ReadLength(e, "height");
			if (pattern.ContentElement is null && HasChildElements(e))
			{
				pattern.ContentElement = e;
			}
		}

		pattern.X = x ?? Zero;
		pattern.Y = y ?? Zero;
		pattern.Width = width ?? Zero;
		pattern.Height = height ?? Zero;
		return pattern;
	}

	/// <summary>
	/// Returns true when the tile size is known to be zero or negative (pattern disabled) without a length context.
	/// </summary>
	public bool IsStaticallyDisabled() => !(this.Width.Length.Value > 0f) || !(this.Height.Length.Value > 0f);

	/// <summary>Renders the pattern over <paramref name="context"/>'s device bounds. See <see cref="SvgPaintServer.Render"/>.</summary>
	public SvgPixelBuffer? Render(in SvgPaintContext context)
	{
		Rectangle bounds = context.DeviceBounds;
		if (!this.PrepareTile(context, out Tile t))
		{
			return null;
		}

		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return new SvgPixelBuffer(Math.Max(0, bounds.Width), Math.Max(0, bounds.Height));
		}

		SvgPixelBuffer? tile = t.Render(context);
		if (tile is null)
		{
			return null;
		}

		var buffer = new SvgPixelBuffer(bounds.Width, bounds.Height);
		var sampler = new TileSampler(tile, buffer, bounds, t.Inverse, t.X, t.Y, t.W, t.H, t.Kx, t.Ky, Math.Min(1f, Math.Max(0f, context.Opacity)));
		SvgPaintPixels.ForRows(bounds.Height, bounds.Width, sampler.Row);
		return buffer;
	}

	/// <summary>
	/// Returns an engine paint source for the pattern (its tile rendered once, sampled bilinearly with wrap-around,
	/// <see cref="SvgPaintContext.Opacity"/> included), or null when the pattern cannot paint.
	/// </summary>
	public SvgSpanShader? CreateShader(in SvgPaintContext context)
	{
		if (!this.PrepareTile(context, out Tile t) || t.Render(context) is not { } tile)
		{
			return null;
		}

		return new SvgPatternShader(tile, t.Inverse, t.X, t.Y, t.W, t.H, t.Kx, t.Ky, context.Opacity);
	}

	/// <summary>Resolves the tile geometry (shared by the float and the span paths).</summary>
	private bool PrepareTile(in SvgPaintContext context, out Tile tile)
	{
		tile = default;
		if (this.ContentElement is null || this.IsStaticallyDisabled())
		{
			return false;
		}

		RectangleF bbox = context.ObjectBoundingBox;
		bool bboxValid = bbox.Width > 0f && bbox.Height > 0f;
		SvgLengthContext lengths = context.Lengths;

		// The tile rectangle in pattern space (the referencing element's user space before patternTransform).
		float x;
		float y;
		float w;
		float h;
		if (this.UserSpaceUnits)
		{
			x = this.X.Resolve(true, lengths, SvgLengthAxis.Horizontal);
			y = this.Y.Resolve(true, lengths, SvgLengthAxis.Vertical);
			w = this.Width.Resolve(true, lengths, SvgLengthAxis.Horizontal);
			h = this.Height.Resolve(true, lengths, SvgLengthAxis.Vertical);
		}
		else
		{
			if (!bboxValid)
			{
				return false;
			}

			x = bbox.X + (this.X.Resolve(false, lengths, SvgLengthAxis.Horizontal) * bbox.Width);
			y = bbox.Y + (this.Y.Resolve(false, lengths, SvgLengthAxis.Vertical) * bbox.Height);
			w = this.Width.Resolve(false, lengths, SvgLengthAxis.Horizontal) * bbox.Width;
			h = this.Height.Resolve(false, lengths, SvgLengthAxis.Vertical) * bbox.Height;
		}

		if (!(w > 0f) || !(h > 0f) || float.IsInfinity(w) || float.IsInfinity(h))
		{
			return false;
		}

		// Content space → tile space (origin at the tile's top/left corner).
		Matrix3x2 contentToTile;
		if (this.ViewBox is { } viewBox)
		{
			contentToTile = this.AspectRatio.GetTransform(viewBox, new RectangleF(0f, 0f, w, h));
		}
		else if (this.ObjectBoundingBoxContent)
		{
			if (!bboxValid)
			{
				return false;
			}

			contentToTile = Matrix3x2.CreateScale(bbox.Width, bbox.Height);
		}
		else
		{
			contentToTile = Matrix3x2.Identity;
		}

		// Pattern space → device; the tile is rendered at the device scale of its axes.
		Matrix3x2 toDevice = this.PatternTransform * context.UserToDevice;
		if (!Matrix3x2.Invert(toDevice, out Matrix3x2 inverse))
		{
			return false;
		}

		double scaleX = Math.Sqrt((toDevice.M11 * toDevice.M11) + (toDevice.M12 * toDevice.M12));
		double scaleY = Math.Sqrt((toDevice.M21 * toDevice.M21) + (toDevice.M22 * toDevice.M22));
		double tileW = Math.Max(1.0, Math.Ceiling((w * scaleX) - 1e-6));
		double tileH = Math.Max(1.0, Math.Ceiling((h * scaleY) - 1e-6));
		double reduce = 1.0;
		if (tileW * tileH > MaxTilePixels)
		{
			reduce = Math.Sqrt(MaxTilePixels / (tileW * tileH));
		}

		reduce = Math.Min(reduce, Math.Min(MaxTileSide / tileW, MaxTileSide / tileH));
		if (reduce < 1.0)
		{
			tileW = Math.Max(1.0, Math.Floor(tileW * reduce));
			tileH = Math.Max(1.0, Math.Floor(tileH * reduce));
		}

		var tileSize = new Size((int)tileW, (int)tileH);
		float kx = (float)(tileSize.Width / (double)w);
		float ky = (float)(tileSize.Height / (double)h);
		tile = new Tile
		{
			Content = this.ContentElement,
			ContentToPixels = contentToTile * Matrix3x2.CreateScale(kx, ky),
			Size = tileSize,
			Inverse = inverse,
			X = x,
			Y = y,
			W = w,
			H = h,
			Kx = kx,
			Ky = ky,
		};
		return true;
	}

	private static SvgPaintLength? ReadLength(SvgElement element, string name)
		=> SvgLength.TryParse(element.GetAttribute(name), out SvgLength length) ? new SvgPaintLength(length, element.Style.FontSize) : null;

	private static bool HasChildElements(SvgElement element)
	{
		foreach (SvgNode node in element.Children)
		{
			if (node is SvgElement)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Fills device pixels by mapping them into pattern space and sampling the tile bilinearly with wrap-around.</summary>
	/// <summary>The resolved tile of a pattern (see <see cref="PrepareTile"/>).</summary>
	private struct Tile
	{
		public SvgElement Content;
		public Matrix3x2 ContentToPixels;
		public Size Size;
		public Matrix3x2 Inverse;
		public float X;
		public float Y;
		public float W;
		public float H;
		public float Kx;
		public float Ky;

		/// <summary>Renders the tile content; null when it cannot be rendered.</summary>
		public readonly SvgPixelBuffer? Render(in SvgPaintContext context)
		{
			SvgPixelBuffer? tile = context.RenderContent(this.Content, this.ContentToPixels, this.Size);
			return tile is null || tile.Width != this.Size.Width || tile.Height != this.Size.Height ? null : tile;
		}
	}

	private sealed class TileSampler
	{
		private readonly SvgPixelBuffer tile;
		private readonly SvgPixelBuffer buffer;
		private readonly Rectangle bounds;
		private readonly Matrix3x2 inverse;
		private readonly double x;
		private readonly double y;
		private readonly double w;
		private readonly double h;
		private readonly double kx;
		private readonly double ky;
		private readonly float opacity;

		public TileSampler(SvgPixelBuffer tile, SvgPixelBuffer buffer, Rectangle bounds, Matrix3x2 inverse, float x, float y, float w, float h, float kx, float ky, float opacity)
		{
			this.tile = tile;
			this.buffer = buffer;
			this.bounds = bounds;
			this.inverse = inverse;
			this.x = x;
			this.y = y;
			this.w = w;
			this.h = h;
			this.kx = kx;
			this.ky = ky;
			this.opacity = opacity;
		}

		public void Row(int row)
		{
			float[] src = this.tile.Data;
			float[] dst = this.buffer.Data;
			int tw = this.tile.Width;
			int th = this.tile.Height;
			int width = this.bounds.Width;
			Matrix3x2 m = this.inverse;
			double py = this.bounds.Y + row + 0.5;
			double px0 = this.bounds.X + 0.5;
			double qx = (px0 * m.M11) + (py * m.M21) + m.M31 - this.x;
			double qy = (px0 * m.M12) + (py * m.M22) + m.M32 - this.y;
			float k = this.opacity;
			int o = row * width * 4;
			for (int i = 0; i < width; i++, o += 4, qx += m.M11, qy += m.M12)
			{
				// Position inside the tile (modulo the tile size), in tile pixels; pixel centres sit at +0.5.
				double u = qx - (this.w * Math.Floor(qx / this.w));
				double v = qy - (this.h * Math.Floor(qy / this.h));
				double sx = (u * this.kx) - 0.5;
				double sy = (v * this.ky) - 0.5;
				int x0 = (int)Math.Floor(sx);
				int y0 = (int)Math.Floor(sy);
				float fx = (float)(sx - x0);
				float fy = (float)(sy - y0);
				x0 = Wrap(x0, tw);
				y0 = Wrap(y0, th);
				int x1 = x0 + 1 == tw ? 0 : x0 + 1;
				int y1 = y0 + 1 == th ? 0 : y0 + 1;
				int a = ((y0 * tw) + x0) * 4;
				int b = ((y0 * tw) + x1) * 4;
				int c = ((y1 * tw) + x0) * 4;
				int d = ((y1 * tw) + x1) * 4;
				float wa = (1f - fx) * (1f - fy);
				float wb = fx * (1f - fy);
				float wc = (1f - fx) * fy;
				float wd = fx * fy;
				dst[o] = ((src[a] * wa) + (src[b] * wb) + (src[c] * wc) + (src[d] * wd)) * k;
				dst[o + 1] = ((src[a + 1] * wa) + (src[b + 1] * wb) + (src[c + 1] * wc) + (src[d + 1] * wd)) * k;
				dst[o + 2] = ((src[a + 2] * wa) + (src[b + 2] * wb) + (src[c + 2] * wc) + (src[d + 2] * wd)) * k;
				dst[o + 3] = ((src[a + 3] * wa) + (src[b + 3] * wb) + (src[c + 3] * wc) + (src[d + 3] * wd)) * k;
			}
		}

		private static int Wrap(int i, int n)
		{
			int r = i % n;
			return r < 0 ? r + n : r;
		}
	}
}
