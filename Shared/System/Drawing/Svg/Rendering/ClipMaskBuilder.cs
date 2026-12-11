// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Builds antialiased coverage masks for <c>clip-path</c> (SVG 1.1 §14.3, CSS Masking 1) and luminance masks for
/// <c>mask</c> (SVG 1.1 §14.4), over a layer's pixel grid.
/// </summary>
/// <remarks>
/// Mask luminance: the mask content is converted with the SVG 1.1 luminance coefficients
/// (0.2125 R + 0.7154 G + 0.0721 B) and multiplied by its alpha. The channels are taken in sRGB, unless the mask
/// element's <c>color-interpolation</c> is <c>linearRGB</c>, in which case they are linearized first. This follows
/// CSS Masking 1 (whose initial color-interpolation is sRGB) and matches browsers; SVG 1.1's text implies linearRGB
/// only through the same property.
/// </remarks>
internal sealed class ClipMaskBuilder
{
	/// <summary>The red luminance coefficient.</summary>
	internal const float LumR = 0.2125f;

	/// <summary>The green luminance coefficient.</summary>
	internal const float LumG = 0.7154f;

	/// <summary>The blue luminance coefficient.</summary>
	internal const float LumB = 0.0721f;

	private readonly RenderContext context;

	public ClipMaskBuilder(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>
	/// Renders coverage: <paramref name="draw"/> paints opaque white on a transparent layer over <paramref name="bounds"/>;
	/// it receives the layer surface and <paramref name="transform"/> adjusted to the layer. Returns one alpha per pixel,
	/// in rented storage that the caller gives back with <see cref="SvgArrays.ReturnExact"/>.
	/// </summary>
	public float[] RenderCoverage(Rectangle bounds, Matrix3x2 transform, Action<RenderSurface, Matrix3x2> draw)
	{
		using var layer = new SvgLayer(bounds.Width, bounds.Height);
		using (Graphics graphics = Graphics.FromImage(layer.Bitmap))
		{
			draw(new RenderSurface(graphics), transform * Matrix3x2.CreateTranslation(-bounds.X, -bounds.Y));
		}

		return layer.ReadAlpha();
	}

	/// <summary>
	/// Returns true when the clip path is a single rectangle that maps to an axis-aligned rectangle; <paramref name="rect"/>
	/// is then that rectangle in the user space of <paramref name="state"/>.
	/// </summary>
	public bool TryGetRectangle(SvgElement clipPath, SvgElement element, ComputedStyle style, in RenderState state, out RectangleF rect)
	{
		rect = default;
		if (clipPath.Style.ClipPath != null || !MatrixMath.IsAxisAligned(state.Transform) || this.context.IsActive(clipPath))
		{
			return false;
		}

		SvgElement? only = null;
		foreach (SvgElement child in clipPath.ChildElements)
		{
			ElementKind kind = ElementRenderer.Classify(child);
			if (kind == ElementKind.None || child.Style.Display == SvgDisplay.None || !ConditionalProcessing.Evaluate(child, this.context.Languages))
			{
				continue;
			}

			if (only != null || !child.Is("rect"))
			{
				return false;
			}

			only = child;
		}

		if (only == null || only.Style.Visibility != SvgVisibility.Visible || only.Style.ClipPath != null || HasRadius(only, "rx") || HasRadius(only, "ry"))
		{
			return false;
		}

		Matrix3x2 transform = this.context.GetTransform(only) * this.GetClipTransform(clipPath, element, style, state, out bool valid);
		if (!valid || !MatrixMath.IsAxisAligned(transform))
		{
			return false;
		}

		SvgLengthContext lengths = this.context.Lengths(state, only.Style);
		Geometry.SvgPath? path = this.context.BuildShape(only, lengths, out bool rented);
		if (path == null || path.IsEmpty)
		{
			// A disabled rect clips everything away: not a plain rectangle case.
			if (rented)
			{
				this.context.ReturnPath(path!);
			}

			return false;
		}

		rect = MatrixMath.TransformBounds(this.context.Services.GetPathBounds(path, null), transform);
		if (rented)
		{
			this.context.ReturnPath(path);
		}

		return true;

		static bool HasRadius(SvgElement e, string name)
		{
			string? v = e.GetAttribute(name);
			return v != null && v.Trim() != "0" && v.Trim() != "auto";
		}
	}

	/// <summary>
	/// The coverage of a clip path over <paramref name="bounds"/> (pixels of the surface of <paramref name="state"/>),
	/// or null when nothing may be rendered (reference cycle, empty bounding box with objectBoundingBox units). The array
	/// is pooled: the caller gives it back with <see cref="SvgArrays.ReturnExact"/>.
	/// </summary>
	public float[]? BuildClipCoverage(SvgElement clipPath, SvgElement element, ComputedStyle style, in RenderState state, Rectangle bounds, RectangleF? bbox)
	{
		if (!this.context.CountReferenceInstance(clipPath) || !this.context.Enter(clipPath))
		{
			return null;
		}

		try
		{
			Matrix3x2 clipTransform = this.GetClipTransform(clipPath, element, style, state, bbox, out bool valid);
			if (!valid)
			{
				return null;
			}

			Matrix3x2 contentTransform = clipTransform * state.Transform;
			int count = bounds.Width * bounds.Height;
			var separate = new List<SvgElement>();
			RenderState baseState = state with
			{
				Mode = RenderMode.Clip,
				Bounds = null,
				InShadow = false,
				Context = null,
				OpacityFactor = 1f,
				UseTarget = null,
			};

			float[] coverage = this.RenderCoverage(bounds, contentTransform, (surface, transform) =>
			{
				RenderState s = baseState with { Surface = surface, Transform = transform, ClipBounds = new Rectangle(0, 0, bounds.Width, bounds.Height) };
				foreach (SvgElement child in clipPath.ChildElements)
				{
					if (child.Style.ClipPath != null)
					{
						separate.Add(child);
						continue;
					}

					this.context.Elements.Render(child, child.Style, s);
				}
			});

			// Children with their own clip-path: coverage(child) × coverage(child's clip-path), united with the rest.
			foreach (SvgElement child in separate)
			{
				SvgElement? childClip = this.context.ResolveReference(child, child.Style.ClipPath!.Url);
				float[] childCoverage = this.RenderCoverage(bounds, contentTransform, (surface, transform) =>
				{
					RenderState s = baseState with { Surface = surface, Transform = transform, ClipBounds = new Rectangle(0, 0, bounds.Width, bounds.Height) };
					this.context.Elements.Render(child, child.Style, s);
				});

				if (childClip != null && childClip.Is("clipPath"))
				{
					RenderState childState = state with { Transform = this.context.GetTransform(child) * contentTransform };
					RectangleF? childBBox = this.context.Elements.GetObjectBBox(child, child.Style, childState);
					float[]? nested = this.BuildClipCoverage(childClip, child, child.Style, childState, bounds, childBBox);
					if (nested == null)
					{
						SvgArrays.ReturnExact(childCoverage);
						continue;
					}

					Multiply(childCoverage, nested);
					SvgArrays.ReturnExact(nested);
				}

				for (int i = 0; i < count; i++)
				{
					coverage[i] = coverage[i] + (childCoverage[i] * (1f - coverage[i]));
				}

				SvgArrays.ReturnExact(childCoverage);
			}

			// clip-path on the clipPath element itself intersects (in the referencing element's user space).
			if (clipPath.Style.ClipPath is { } own)
			{
				SvgElement? ownClip = this.context.ResolveReference(clipPath, own.Url);
				if (ownClip != null && ownClip.Is("clipPath"))
				{
					float[]? nested = this.BuildClipCoverage(ownClip, element, style, state, bounds, bbox);
					if (nested == null)
					{
						SvgArrays.ReturnExact(coverage);
						return null;
					}

					Multiply(coverage, nested);
					SvgArrays.ReturnExact(nested);
				}
			}

			return coverage;
		}
		finally
		{
			this.context.Exit(clipPath);
		}
	}

	/// <summary>
	/// The mask values (luminance × alpha × mask region) over <paramref name="bounds"/>, or null when nothing may be rendered.
	/// The array is pooled: the caller gives it back with <see cref="SvgArrays.ReturnExact"/>.
	/// </summary>
	public float[]? BuildMask(SvgElement mask, SvgElement element, ComputedStyle style, in RenderState state, Rectangle bounds, RectangleF? bbox)
	{
		if (!this.context.CountReferenceInstance(mask) || !this.context.Enter(mask))
		{
			return null;
		}

		try
		{
			bool objectUnits = mask.GetAttribute("maskUnits")?.Trim() != "userSpaceOnUse";
			bool contentObjectUnits = mask.GetAttribute("maskContentUnits")?.Trim() == "objectBoundingBox";
			if ((objectUnits || contentObjectUnits) && (bbox is not { } box || !(box.Width > 0) || !(box.Height > 0)))
			{
				return null;
			}

			RectangleF region = this.GetRegion(mask, objectUnits, bbox ?? RectangleF.Empty, this.context.Lengths(state, style), -0.1f, -0.1f, 1.2f, 1.2f);
			if (!(region.Width > 0) || !(region.Height > 0))
			{
				return null;
			}

			Matrix3x2 contentTransform = (contentObjectUnits ? MatrixMath.BoxToUser(bbox!.Value) : Matrix3x2.Identity) * state.Transform;
			RenderState contentState = state with
			{
				Transform = contentTransform,
				InShadow = false,
				Context = null,
				OpacityFactor = 1f,
				UseTarget = null,
			};

			// The mask content stays in its 8-bit layer: the luminance is computed from the bytes with the arithmetic of
			// their float copy, which is never made (it was a full-size float buffer per mask).
			using SvgLayer content = this.context.Layers.RenderToLayer(bounds, contentState, s => this.RenderMaskContent(mask, s));
			float[] values = this.RenderCoverage(bounds, state.Transform, (surface, transform) =>
			{
				surface.SetTransform(transform);
				surface.SetAntialias(true);
				using var white = new SolidBrush(Color.White);
				surface.Graphics.FillRectangle(white, region);
			});

			content.ApplyLuminance(values, mask.Style.ColorInterpolation == SvgColorInterpolation.LinearRgb);
			return values;
		}
		finally
		{
			this.context.Exit(mask);
		}
	}

	/// <summary>
	/// Renders the content of a mask without the tint (<see cref="SvgRenderOptions.TintColor"/>): its luminance defines
	/// the mask, which a tint would change.
	/// </summary>
	private void RenderMaskContent(SvgElement mask, RenderState state)
	{
		Color tint = this.context.Tint;
		this.context.Tint = Color.Empty;
		try
		{
			this.context.Elements.RenderChildren(mask, mask.Style, state);
		}
		finally
		{
			this.context.Tint = tint;
		}
	}

	/// <summary>
	/// Reads x/y/width/height of a mask / clip-like region: fractions (or percentages) of <paramref name="bbox"/> with
	/// objectBoundingBox units, lengths in user space otherwise. Defaults are fractions of the box or of the viewport.
	/// </summary>
	public RectangleF GetRegion(SvgElement element, bool objectUnits, RectangleF bbox, in SvgLengthContext lengths, float defaultX, float defaultY, float defaultWidth, float defaultHeight)
	{
		if (objectUnits)
		{
			float fx = this.Fraction(element, "x", defaultX);
			float fy = this.Fraction(element, "y", defaultY);
			float fw = this.Fraction(element, "width", defaultWidth);
			float fh = this.Fraction(element, "height", defaultHeight);
			return new RectangleF(bbox.X + (fx * bbox.Width), bbox.Y + (fy * bbox.Height), fw * bbox.Width, fh * bbox.Height);
		}

		float x = this.context.GetLength(element, "x", lengths, SvgLengthAxis.Horizontal, defaultX * lengths.ViewportWidth);
		float y = this.context.GetLength(element, "y", lengths, SvgLengthAxis.Vertical, defaultY * lengths.ViewportHeight);
		float w = this.context.GetLength(element, "width", lengths, SvgLengthAxis.Horizontal, defaultWidth * lengths.ViewportWidth);
		float h = this.context.GetLength(element, "height", lengths, SvgLengthAxis.Vertical, defaultHeight * lengths.ViewportHeight);
		return new RectangleF(x, y, w, h);
	}

	/// <summary>Reads an attribute as a fraction: numbers as is, percentages / 100.</summary>
	public float Fraction(SvgElement element, string name, float fallback)
	{
		SvgLength? length = this.context.GetLengthValue(element, name);
		if (length is not { } l)
		{
			return fallback;
		}

		return l.Unit switch
		{
			SvgLengthUnit.Percent => l.Value / 100f,
			SvgLengthUnit.Number or SvgLengthUnit.Px => l.Value,
			_ => this.context.Resolve(l, new SvgLengthContext(1, 1, 16, 16, this.context.Options.Dpi), SvgLengthAxis.Other),
		};
	}

	/// <summary>sRGB → linear RGB transfer function.</summary>
	public static float ToLinear(float c)
	{
		c = Clamp01(c);
		return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);
	}

	private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

	private static void Multiply(float[] target, float[] factor)
	{
		int n = Math.Min(target.Length, factor.Length);
		for (int i = 0; i < n; i++)
		{
			target[i] *= factor[i];
		}
	}

	/// <summary>The transform of clip path content to the referencing element's user space (transform attribute, units).</summary>
	private Matrix3x2 GetClipTransform(SvgElement clipPath, SvgElement element, ComputedStyle style, in RenderState state, out bool valid)
	{
		bool objectUnits = clipPath.GetAttribute("clipPathUnits")?.Trim() == "objectBoundingBox";
		RectangleF? bbox = objectUnits ? this.context.Elements.GetObjectBBox(element, style, state) : null;
		return this.GetClipTransform(clipPath, element, style, state, bbox, out valid);
	}

	private Matrix3x2 GetClipTransform(SvgElement clipPath, SvgElement element, ComputedStyle style, in RenderState state, RectangleF? bbox, out bool valid)
	{
		Matrix3x2 transform = this.context.GetTransform(clipPath);
		valid = true;
		if (clipPath.GetAttribute("clipPathUnits")?.Trim() == "objectBoundingBox")
		{
			if (bbox is not { } box || !(box.Width > 0) || !(box.Height > 0))
			{
				valid = false;
				return transform;
			}

			transform = MatrixMath.BoxToUser(box) * transform;
		}

		return transform;
	}
}
