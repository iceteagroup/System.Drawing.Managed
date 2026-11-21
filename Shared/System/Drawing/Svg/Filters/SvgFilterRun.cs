// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// One application of a filter to one element: parses the primitives, resolves inputs and subregions, and runs them.
/// </summary>
/// <remarks>
/// <para>Error handling (an "invalid" filter makes <see cref="Run"/> return null, so the element is not rendered):</para>
/// <list type="bullet">
/// <item>Unknown elements among the primitives, unknown keywords (mode, operator, type, edgeMode, channel selectors,
/// stitchTiles), unparsable numbers, a non-positive or non-integer order, a target outside the kernel, negative
/// diffuseConstant/specularConstant/baseFrequency/numOctaves make the filter invalid (SVG 1.1 "in error").</item>
/// <item>Where Filter Effects 1 defines a fallback it is used instead: stdDeviation or radius ≤ 0 pass the input
/// through; a values or kernelMatrix list of the wrong length passes the input through; a zero divisor or a
/// non-positive kernelUnitLength uses the default.</item>
/// <item>A primitive subregion with zero or negative width or height gives a transparent result.</item>
/// <item>A filter without primitives gives a transparent result.</item>
/// </list>
/// </remarks>
internal sealed class SvgFilterRun
{
	// Standard input keywords are encoded as negative input indices.
	private const int InSourceGraphic = -1;
	private const int InSourceAlpha = -2;
	private const int InBackgroundImage = -3;
	private const int InBackgroundAlpha = -4;
	private const int InFillPaint = -5;
	private const int InStrokePaint = -6;

	/// <summary>The maximum feConvolveMatrix order per dimension.</summary>
	private const int MaxKernelOrder = 64;

	/// <summary>The maximum kernel step in pixels (kernelUnitLength).</summary>
	private const int MaxKernelStep = 4096;

	/// <summary>The maximum numOctaves evaluated (more octaves cannot change an 8-bit result).</summary>
	private const int MaxOctaves = 24;

	private readonly SvgElement filter;
	private readonly SvgFilterContext context;
	private readonly int width;
	private readonly int height;
	private readonly float scaleX;
	private readonly float scaleY;
	private readonly List<SvgPixelBuffer> rented = new();
	private readonly List<FilterImage> images = new();
	private SvgFilterChain chain = null!;
	private bool obbPrimitives;
	private RectangleF region;
	private Rectangle regionPixels;
	private bool invalid;
	private FilterImage? sourceGraphic;
	private FilterImage? sourceAlpha;
	private FilterImage? backgroundImage;
	private FilterImage? backgroundAlpha;
	private FilterImage? fillPaint;
	private FilterImage? strokePaint;
	private FilterImage? transparentInput;

	/// <summary>Initializes a run.</summary>
	public SvgFilterRun(SvgElement filter, SvgFilterContext context)
	{
		this.filter = filter;
		this.context = context;
		this.width = context.SourceGraphic.Width;
		this.height = context.SourceGraphic.Height;
		Matrix3x2 m = context.UserToDevice;
		this.scaleX = (float)Math.Sqrt((m.M11 * m.M11) + (m.M12 * m.M12));
		this.scaleY = (float)Math.Sqrt((m.M21 * m.M21) + (m.M22 * m.M22));
	}

	private RectangleF Bbox => this.context.ObjectBoundingBox;

	/// <summary>Runs the filter. Returns the result (premultiplied sRGB) or null for an invalid filter.</summary>
	public SvgPixelBuffer? Run()
	{
		SvgPixelBuffer? output = null;
		try
		{
			output = this.RunCore();
			return output;
		}
		finally
		{
			// Every intermediate buffer goes back to the pool; the output belongs to the caller.
			foreach (FilterImage image in this.images)
			{
				image.ReleaseConverted();
			}

			foreach (SvgPixelBuffer buffer in this.rented)
			{
				if (!ReferenceEquals(buffer, output))
				{
					buffer.Release();
				}
			}
		}
	}

	private SvgPixelBuffer? RunCore()
	{
		this.chain = SvgFilterChain.Resolve(this.filter, this.context.Warn);
		if (this.chain.ComputeRegion(this.Bbox, this.context.Lengths, this.context.Warn) is not RectangleF r)
		{
			return null;
		}

		this.region = r;
		this.obbPrimitives = this.chain.PrimitiveUnitsObjectBoundingBox;
		if (this.chain.GetAttribute("primitiveUnits") is { } pu && FilterValueParser.TrimSvg(pu) is var put && put != "userSpaceOnUse" && put != "objectBoundingBox")
		{
			this.Warn(SvgWarningKind.InvalidValue, $"Invalid primitiveUnits '{pu}'.", this.chain.Filter);
		}

		this.regionPixels = Rectangle.Intersect(this.ToPixels(r), new Rectangle(0, 0, this.width, this.height));

		List<Node>? nodes = this.ParseNodes();
		if (nodes is null)
		{
			return null;
		}

		if (nodes.Count == 0)
		{
			return SvgPixelBuffer.Rent(this.width, this.height);
		}

		// Only the primary filter primitive tree (rooted at the last primitive) contributes.
		int last = nodes.Count - 1;
		var reachable = new bool[nodes.Count];
		var lastUse = new int[nodes.Count];
		reachable[last] = true;
		for (int i = last; i >= 0; i--)
		{
			if (!reachable[i])
			{
				continue;
			}

			foreach (int input in nodes[i].Inputs)
			{
				if (input >= 0)
				{
					reachable[input] = true;
					lastUse[input] = Math.Max(lastUse[input], i);
				}
			}
		}

		var results = new FilterImage?[nodes.Count];
		for (int i = 0; i < nodes.Count; i++)
		{
			if (!reachable[i])
			{
				continue;
			}

			Node node = nodes[i];
			var inputs = new FilterImage[node.Inputs.Length];
			for (int k = 0; k < inputs.Length; k++)
			{
				int index = node.Inputs[k];
				inputs[k] = index >= 0 ? results[index]! : this.StandardInput(index, node.Element);
			}

			// A primitive that is the last reader of its only input may write its result over it (see Execute).
			FilterImage? reusable = inputs.Length == 1 && node.Inputs[0] >= 0 && lastUse[node.Inputs[0]] == i ? inputs[0] : null;
			FilterImage? result = this.Execute(node, inputs, reusable);
			if (this.invalid || result is null)
			{
				return null;
			}

			results[i] = result;

			// Release intermediate buffers that are no longer needed.
			foreach (int input in node.Inputs)
			{
				if (input >= 0 && lastUse[input] == i && results[input] is { } done)
				{
					results[input] = null;
					done.ReleaseConverted();
					if (!done.BufferTaken)
					{
						done.Buffer.Release();
					}
				}
			}
		}

		FilterImage final = results[last]!;

		// The last result is handed over as it is (it is zero outside its subregion) when no conversion is needed or
		// the caller converts it.
		if (!final.Linear || final.Neutral || final.Pixels.Width <= 0 || final.Pixels.Height <= 0 || this.context.AllowLinearOutput)
		{
			SvgPixelBuffer handed = final.Buffer;
			handed.IsLinear = final.Linear && !final.Neutral && final.Pixels.Width > 0 && final.Pixels.Height > 0;
			return handed;
		}

		// Only now: a full-size buffer rented up front was held through the whole run for nothing when the last result
		// is handed over (the usual case).
		var output = SvgPixelBuffer.Rent(this.width, this.height);

		if (final.Pixels.Width > 0 && final.Pixels.Height > 0)
		{
			if (final.Linear && !final.Neutral)
			{
				FilterColorSpace.Convert(final.Buffer, output, final.Pixels, toLinear: false);
			}
			else
			{
				FilterOps.Copy(final.Buffer, output, final.Pixels);
			}
		}

		return output;
	}

	/// <summary>Rents a transparent buffer of the filter size, released when the run ends.</summary>
	private SvgPixelBuffer Rent(bool clear = true)
	{
		SvgPixelBuffer buffer = SvgPixelBuffer.Rent(this.width, this.height, clear);
		this.rented.Add(buffer);
		return buffer;
	}

	private FilterImage Track(FilterImage image)
	{
		this.images.Add(image);
		return image;
	}

	/// <summary>
	/// Returns how far, in device pixels, an input pixel can move or spread through the whole primitive chain (the sum
	/// over all primitives, a safe bound), or null when the result is not a local function of the input pixels (tiles,
	/// images, noise, lighting, convolution, displacement, background or paint inputs, blur edge modes): only then may
	/// the caller render the source over the visible area plus this margin instead of the whole filter region.
	/// </summary>
	public int? EstimateReach()
	{
		this.chain = SvgFilterChain.Resolve(this.filter, null);
		this.obbPrimitives = this.chain.PrimitiveUnitsObjectBoundingBox;
		float unit = this.obbPrimitives ? Math.Max(this.Bbox.Width, this.Bbox.Height) : 1f;
		float scale = Math.Max(this.scaleX, this.scaleY) * unit;
		if (!(scale >= 0f) || float.IsInfinity(scale))
		{
			return null;
		}

		double reach = 0;
		foreach (SvgElement child in this.chain.PrimitiveSource.ChildElements)
		{
			if (!SvgFilterChain.IsPrimitiveCandidate(child))
			{
				continue;
			}

			foreach (string input in new[] { child.GetAttribute("in"), child.GetAttribute("in2") }.Concat(child.ChildElements.Select(n => n.GetAttribute("in"))).OfType<string>())
			{
				string keyword = FilterValueParser.TrimSvg(input);
				if (keyword is "BackgroundImage" or "BackgroundAlpha" or "FillPaint" or "StrokePaint")
				{
					return null;
				}
			}

			switch (child.LocalName)
			{
				case "feFlood":
				case "feMerge":
				case "feBlend":
				case "feComposite":
				case "feColorMatrix":
				case "feComponentTransfer":
					break;
				case "feGaussianBlur":
				{
					(float sx, float sy) = this.NumberPair(child, "stdDeviation", 0f);
					if (this.EdgeMode(child, "none") != FilterEdgeMode.None)
					{
						return null;
					}

					reach += (3.0 * Math.Max(Math.Abs(sx), Math.Abs(sy)) * scale) + 3.0;
					break;
				}

				case "feOffset":
					reach += (Math.Max(Math.Abs(this.Number(child, "dx", 0f)), Math.Abs(this.Number(child, "dy", 0f))) * scale) + 2.0;
					break;
				case "feDropShadow":
				{
					(float sx, float sy) = this.NumberPair(child, "stdDeviation", 2f);
					float offset = Math.Max(Math.Abs(this.Number(child, "dx", 2f)), Math.Abs(this.Number(child, "dy", 2f)));
					reach += (((3.0 * Math.Max(Math.Abs(sx), Math.Abs(sy))) + offset) * scale) + 5.0;
					break;
				}

				case "feMorphology":
				{
					(float rx, float ry) = this.NumberPair(child, "radius", 0f);
					reach += (Math.Max(Math.Abs(rx), Math.Abs(ry)) * scale) + 2.0;
					break;
				}

				default:
					return null;
			}
		}

		return this.invalid || double.IsNaN(reach) || reach > 1 << 20 ? null : (int)Math.Ceiling(reach);
	}

	private static bool IsLinear(SvgElement element) => element.Style.ColorInterpolationFilters == SvgColorInterpolation.LinearRgb;

	private static RectangleF Union(RectangleF a, RectangleF b)
	{
		if (a.Width <= 0f || a.Height <= 0f)
		{
			return b;
		}

		if (b.Width <= 0f || b.Height <= 0f)
		{
			return a;
		}

		return RectangleF.Union(a, b);
	}

	private void Warn(SvgWarningKind kind, string message, SvgElement? element) => this.context.Warn?.Invoke(kind, message, element);

	private void Fail(string message, SvgElement element)
	{
		this.invalid = true;
		this.Warn(SvgWarningKind.InvalidValue, message + " The filter is not applied.", element);
	}

	// ---- Parsing ------------------------------------------------------------------------------

	private List<Node>? ParseNodes()
	{
		var nodes = new List<Node>();
		var named = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (SvgElement child in this.chain.PrimitiveSource.ChildElements)
		{
			if (!SvgFilterChain.IsPrimitiveCandidate(child))
			{
				continue;
			}

			int previous = nodes.Count - 1;
			int[] inputs;
			switch (child.LocalName)
			{
				case "feFlood":
				case "feImage":
				case "feTurbulence":
					inputs = Array.Empty<int>();
					break;
				case "feBlend":
				case "feComposite":
				case "feDisplacementMap":
					inputs = new[] { this.ResolveInput(child.GetAttribute("in"), named, previous), this.ResolveInput(child.GetAttribute("in2"), named, previous) };
					break;
				case "feMerge":
				{
					var list = new List<int>();
					foreach (SvgElement mergeNode in child.ChildElements)
					{
						if (mergeNode.Is("feMergeNode"))
						{
							list.Add(this.ResolveInput(mergeNode.GetAttribute("in"), named, previous));
						}
					}

					inputs = list.ToArray();
					break;
				}

				case "feGaussianBlur":
				case "feOffset":
				case "feColorMatrix":
				case "feComponentTransfer":
				case "feMorphology":
				case "feTile":
				case "feConvolveMatrix":
				case "feDiffuseLighting":
				case "feSpecularLighting":
				case "feDropShadow":
					inputs = new[] { this.ResolveInput(child.GetAttribute("in"), named, previous) };
					break;
				default:
					this.Warn(SvgWarningKind.Unsupported, $"Unknown filter primitive <{child.LocalName}>; the filter is not applied.", child);
					return null;
			}

			nodes.Add(new Node(child, inputs));
			if (child.GetAttribute("result") is { } result && FilterValueParser.TrimSvg(result) is { Length: > 0 } name)
			{
				named[name] = nodes.Count - 1;
			}
		}

		return nodes;
	}

	private int ResolveInput(string? text, Dictionary<string, int> named, int previous)
	{
		int fallback = previous >= 0 ? previous : InSourceGraphic;
		if (text is null)
		{
			return fallback;
		}

		string name = FilterValueParser.TrimSvg(text);
		switch (name)
		{
			case "SourceGraphic":
				return InSourceGraphic;
			case "SourceAlpha":
				return InSourceAlpha;
			case "BackgroundImage":
				return InBackgroundImage;
			case "BackgroundAlpha":
				return InBackgroundAlpha;
			case "FillPaint":
				return InFillPaint;
			case "StrokePaint":
				return InStrokePaint;
		}

		// References to missing or later results are treated as if no input was given.
		return named.TryGetValue(name, out int index) ? index : fallback;
	}

	// ---- Inputs ---------------------------------------------------------------------------------

	private FilterImage StandardInput(int keyword, SvgElement element)
	{
		switch (keyword)
		{
			case InSourceGraphic:
				return this.SourceGraphic();
			case InSourceAlpha:
				if (this.sourceAlpha is null)
				{
					SvgPixelBuffer alpha;
					if (this.context.SourceAlpha is { } provider)
					{
						alpha = provider(this.regionPixels);
						this.rented.Add(alpha);
					}
					else
					{
						FilterImage source = this.SourceGraphic();
						alpha = this.Rent();
						FilterOps.AlphaOnly(source.Buffer, alpha, this.regionPixels);
					}

					this.sourceAlpha = this.Track(new FilterImage(alpha, false, this.regionPixels, this.region) { Neutral = true });
				}

				return this.sourceAlpha;
			case InBackgroundImage:
				return this.backgroundImage ??= this.ExternalInput(this.context.RenderBackground?.Invoke());
			case InBackgroundAlpha:
				if (this.backgroundAlpha is null)
				{
					FilterImage background = this.StandardInput(InBackgroundImage, element);
					var alpha = this.Rent();
					FilterOps.AlphaOnly(background.Buffer, alpha, this.regionPixels);
					this.backgroundAlpha = this.Track(new FilterImage(alpha, false, this.regionPixels, this.region) { Neutral = true });
				}

				return this.backgroundAlpha;
			case InFillPaint:
				return this.fillPaint ??= this.ExternalInput(this.context.RenderPaint?.Invoke(false));
			default:
				return this.strokePaint ??= this.ExternalInput(this.context.RenderPaint?.Invoke(true));
		}
	}

	/// <summary>Wraps an input rendered by the caller (BackgroundImage, FillPaint, StrokePaint), clipped to the filter region; null is transparent black.</summary>
	private FilterImage ExternalInput(SvgPixelBuffer? buffer)
	{
		if (buffer is null || buffer.Width != this.width || buffer.Height != this.height)
		{
			return this.transparentInput ??= this.Track(new FilterImage(this.Rent(), false, this.regionPixels, this.region) { Neutral = true });
		}

		var clipped = this.Rent();
		FilterOps.Copy(buffer, clipped, this.regionPixels);
		return this.Track(new FilterImage(clipped, false, this.regionPixels, this.region));
	}

	private FilterImage SourceGraphic()
	{
		if (this.sourceGraphic is null)
		{
			SvgPixelBuffer source = this.context.SourceGraphic;
			if (this.regionPixels != new Rectangle(0, 0, this.width, this.height))
			{
				// The filter region is a hard clip on the inputs.
				var clipped = this.Rent();
				FilterOps.Copy(source, clipped, this.regionPixels);
				source = clipped;
			}

			this.sourceGraphic = this.Track(new FilterImage(source, false, this.regionPixels, this.region));
			if (this.context.SourceGraphicLinear is { } linear)
			{
				Rectangle pixels = this.regionPixels;
				this.sourceGraphic.LinearProvider = () => linear(pixels);
			}
		}

		return this.sourceGraphic;
	}

	// ---- Geometry -------------------------------------------------------------------------------

	/// <summary>Returns the pixels that a user-space rectangle touches (its device bounds, rounded outwards).</summary>
	private Rectangle ToPixels(RectangleF user)
	{
		if (!(user.Width > 0f) || !(user.Height > 0f))
		{
			return Rectangle.Empty;
		}

		Matrix3x2 m = this.context.UserToDevice;
		Vector2 p0 = Vector2.Transform(new Vector2(user.Left, user.Top), m);
		Vector2 p1 = Vector2.Transform(new Vector2(user.Right, user.Top), m);
		Vector2 p2 = Vector2.Transform(new Vector2(user.Left, user.Bottom), m);
		Vector2 p3 = Vector2.Transform(new Vector2(user.Right, user.Bottom), m);
		float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
		float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
		float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
		float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
		const float Epsilon = 0.01f;
		const float Limit = 1 << 28;
		if (float.IsNaN(minX + maxX + minY + maxY))
		{
			return Rectangle.Empty;
		}

		int x0 = (int)Math.Floor(Math.Max(-Limit, minX + Epsilon));
		int y0 = (int)Math.Floor(Math.Max(-Limit, minY + Epsilon));
		int x1 = (int)Math.Ceiling(Math.Min(Limit, maxX - Epsilon));
		int y1 = (int)Math.Ceiling(Math.Min(Limit, maxY - Epsilon));
		return x1 > x0 && y1 > y0 ? new Rectangle(x0, y0, x1 - x0, y1 - y0) : Rectangle.Empty;
	}

	/// <summary>
	/// Computes the primitive subregion in user space (Filter Effects 1 §9.4), clipped to the filter region.
	/// <paramref name="unclipped"/> receives the subregion before clipping (empty when its size is not positive).
	/// </summary>
	private RectangleF Subregion(Node node, FilterImage[] inputs, out RectangleF unclipped)
	{
		unclipped = RectangleF.Empty;
		SvgElement e = node.Element;
		RectangleF defaults;
		bool useRegion = inputs.Length == 0 || e.LocalName == "feTile";
		if (!useRegion)
		{
			foreach (int input in node.Inputs)
			{
				if (input < 0)
				{
					useRegion = true;
					break;
				}
			}
		}

		if (useRegion)
		{
			defaults = this.region;
		}
		else
		{
			defaults = RectangleF.Empty;
			foreach (FilterImage input in inputs)
			{
				defaults = Union(defaults, input.Region);
			}
		}

		float x = this.SubregionValue(e, "x", SvgLengthAxis.Horizontal, defaults.X, position: true);
		float y = this.SubregionValue(e, "y", SvgLengthAxis.Vertical, defaults.Y, position: true);
		float w = this.SubregionValue(e, "width", SvgLengthAxis.Horizontal, defaults.Width, position: false);
		float h = this.SubregionValue(e, "height", SvgLengthAxis.Vertical, defaults.Height, position: false);
		if (!(w > 0f) || !(h > 0f))
		{
			return RectangleF.Empty;
		}

		unclipped = new RectangleF(x, y, w, h);
		RectangleF sub = RectangleF.Intersect(unclipped, this.region);
		return sub.Width > 0f && sub.Height > 0f ? sub : RectangleF.Empty;
	}

	private float SubregionValue(SvgElement e, string name, SvgLengthAxis axis, float fallback, bool position)
	{
		string? text = e.GetAttribute(name);
		if (text is null)
		{
			return fallback;
		}

		if (!FilterValueParser.TryParseLength(text, out SvgLength length))
		{
			this.Fail($"Invalid {name} '{text}' on <{e.LocalName}>.", e);
			return fallback;
		}

		if (this.obbPrimitives)
		{
			RectangleF bbox = this.Bbox;
			float f = SvgFilterChain.Fraction(length);
			bool horizontal = axis == SvgLengthAxis.Horizontal;
			float size = horizontal ? bbox.Width : bbox.Height;
			return position ? (horizontal ? bbox.X : bbox.Y) + (f * size) : f * size;
		}

		return FilterValueParser.Resolve(length, this.context.Lengths, axis);
	}

	/// <summary>Converts a horizontal length in primitive units to device pixels.</summary>
	private float ToDeviceX(float value) => value * (this.obbPrimitives ? this.Bbox.Width : 1f) * this.scaleX;

	/// <summary>Converts a vertical length in primitive units to device pixels.</summary>
	private float ToDeviceY(float value) => value * (this.obbPrimitives ? this.Bbox.Height : 1f) * this.scaleY;

	/// <summary>Converts a point in primitive units to user space.</summary>
	private Vector2 PrimitivePointToUser(float x, float y)
		=> this.obbPrimitives ? new Vector2(this.Bbox.X + (x * this.Bbox.Width), this.Bbox.Y + (y * this.Bbox.Height)) : new Vector2(x, y);

	// ---- Attribute helpers ----------------------------------------------------------------------

	private float Number(SvgElement e, string name, float fallback)
	{
		string? text = e.GetAttribute(name);
		if (text is null)
		{
			return fallback;
		}

		if (FilterValueParser.TryParseNumber(text, out float value))
		{
			return value;
		}

		this.Fail($"Invalid {name} '{text}' on <{e.LocalName}>.", e);
		return fallback;
	}

	private (float X, float Y) NumberPair(SvgElement e, string name, float fallback)
	{
		string? text = e.GetAttribute(name);
		if (text is null)
		{
			return (fallback, fallback);
		}

		if (FilterValueParser.TryParseNumberOptionalNumber(text, out float a, out float b))
		{
			return (a, b);
		}

		this.Fail($"Invalid {name} '{text}' on <{e.LocalName}>.", e);
		return (fallback, fallback);
	}

	private string Keyword(SvgElement e, string name, string fallback, params string[] allowed)
	{
		string? text = e.GetAttribute(name);
		if (text is null)
		{
			return fallback;
		}

		string value = FilterValueParser.TrimSvg(text);
		foreach (string candidate in allowed)
		{
			if (candidate == value)
			{
				return value;
			}
		}

		this.Fail($"Invalid {name} '{text}' on <{e.LocalName}>.", e);
		return fallback;
	}

	private FilterEdgeMode EdgeMode(SvgElement e, string fallback)
		=> this.Keyword(e, "edgeMode", fallback, "duplicate", "wrap", "none") switch
		{
			"duplicate" => FilterEdgeMode.Duplicate,
			"wrap" => FilterEdgeMode.Wrap,
			_ => FilterEdgeMode.None,
		};

	// ---- Execution ------------------------------------------------------------------------------

	private FilterImage? Execute(Node node, FilterImage[] inputs, FilterImage? reusable)
	{
		SvgElement e = node.Element;
		RectangleF sub = this.Subregion(node, inputs, out RectangleF unclipped);
		if (this.invalid)
		{
			return null;
		}

		Rectangle px = Rectangle.Intersect(this.ToPixels(sub), this.regionPixels);
		if (px.Width <= 0 || px.Height <= 0)
		{
			px = Rectangle.Empty;
		}

		bool linear = IsLinear(e);
		// Primitives that write every pixel of their subregion skip clearing a buffer they cover completely.
		bool overwrites = px.Width == this.width && px.Height == this.height && px.X == 0 && px.Y == 0
			&& e.LocalName is "feFlood" or "feOffset" or "feColorMatrix" or "feGaussianBlur";
		SvgPixelBuffer dst;
		if (overwrites && reusable != null && e.LocalName == "feColorMatrix")
		{
			// A colour matrix reads each pixel before it writes it and covers the whole buffer: when nothing reads its
			// input afterwards, the result is computed in place (one full-size float buffer less at the peak).
			reusable.BufferTaken = true;
			dst = reusable.Buffer;
		}
		else
		{
			dst = this.Rent(clear: !overwrites);
		}

		var result = this.Track(new FilterImage(dst, linear, px, sub));

		switch (e.LocalName)
		{
			case "feFlood":
			{
				(float r, float g, float b, float a) = FilterColorSpace.Premultiplied(SvgTint.Apply(e.Style.FloodColor, this.context.Tint), e.Style.FloodOpacity, linear: false);
				FilterOps.Fill(dst, px, r, g, b, a);
				result.Linear = false;
				break;
			}

			case "feOffset":
			{
				float dx = this.Number(e, "dx", 0f);
				float dy = this.Number(e, "dy", 0f);
				Vector2 user = this.obbPrimitives ? new Vector2(dx * this.Bbox.Width, dy * this.Bbox.Height) : new Vector2(dx, dy);
				Vector2 device = Vector2.TransformNormal(user, this.context.UserToDevice);
				FilterImage input = inputs[0];
				FilterOps.Offset(input.Buffer, dst, px, device.X, device.Y);
				result.Linear = input.Linear;
				result.Neutral = input.Neutral;
				break;
			}

			case "feGaussianBlur":
				this.GaussianBlur(e, inputs[0], result, linear);
				break;
			case "feMerge":
				foreach (FilterImage input in inputs)
				{
					FilterOps.Over(input.Get(linear), dst, px);
				}

				break;
			case "feBlend":
			{
				FilterBlendMode mode = this.Keyword(e, "mode", "normal", "normal", "multiply", "screen", "overlay", "darken", "lighten", "color-dodge", "color-burn", "hard-light", "soft-light", "difference", "exclusion", "hue", "saturation", "color", "luminosity") switch
				{
					"multiply" => FilterBlendMode.Multiply,
					"screen" => FilterBlendMode.Screen,
					"overlay" => FilterBlendMode.Overlay,
					"darken" => FilterBlendMode.Darken,
					"lighten" => FilterBlendMode.Lighten,
					"color-dodge" => FilterBlendMode.ColorDodge,
					"color-burn" => FilterBlendMode.ColorBurn,
					"hard-light" => FilterBlendMode.HardLight,
					"soft-light" => FilterBlendMode.SoftLight,
					"difference" => FilterBlendMode.Difference,
					"exclusion" => FilterBlendMode.Exclusion,
					"hue" => FilterBlendMode.Hue,
					"saturation" => FilterBlendMode.Saturation,
					"color" => FilterBlendMode.Color,
					"luminosity" => FilterBlendMode.Luminosity,
					_ => FilterBlendMode.Normal,
				};
				if (!this.invalid)
				{
					FilterOps.Blend(inputs[0].Get(linear), inputs[1].Get(linear), dst, px, mode);
				}

				break;
			}

			case "feComposite":
			{
				FilterCompositeOperator op = this.Keyword(e, "operator", "over", "over", "in", "out", "atop", "xor", "lighter", "arithmetic") switch
				{
					"in" => FilterCompositeOperator.In,
					"out" => FilterCompositeOperator.Out,
					"atop" => FilterCompositeOperator.Atop,
					"xor" => FilterCompositeOperator.Xor,
					"lighter" => FilterCompositeOperator.Lighter,
					"arithmetic" => FilterCompositeOperator.Arithmetic,
					_ => FilterCompositeOperator.Over,
				};
				float k1 = 0f;
				float k2 = 0f;
				float k3 = 0f;
				float k4 = 0f;
				if (op == FilterCompositeOperator.Arithmetic)
				{
					k1 = this.Number(e, "k1", 0f);
					k2 = this.Number(e, "k2", 0f);
					k3 = this.Number(e, "k3", 0f);
					k4 = this.Number(e, "k4", 0f);
				}

				if (!this.invalid)
				{
					FilterOps.Composite(inputs[0].Get(linear), inputs[1].Get(linear), dst, px, op, k1, k2, k3, k4);
				}

				break;
			}

			case "feColorMatrix":
				this.ColorMatrix(e, inputs[0], result, linear);
				break;
			case "feComponentTransfer":
				this.ComponentTransfer(e, inputs[0], result, linear);
				break;
			case "feMorphology":
				this.Morphology(e, inputs[0], result, linear);
				break;
			case "feTile":
			{
				FilterImage input = inputs[0];
				FilterOps.Tile(input.Buffer, dst, px, input.Pixels);
				result.Linear = input.Linear;
				result.Neutral = input.Neutral;
				break;
			}

			case "feImage":
				this.Image(e, result, unclipped);
				break;
			case "feConvolveMatrix":
				this.ConvolveMatrix(e, inputs[0], result, linear);
				break;
			case "feDisplacementMap":
				this.DisplacementMap(e, inputs[0], inputs[1], result, linear);
				break;
			case "feTurbulence":
				this.Turbulence(e, result, linear);
				break;
			case "feDiffuseLighting":
			case "feSpecularLighting":
				this.Lighting(e, inputs[0], result, linear, e.LocalName == "feSpecularLighting");
				break;
			case "feDropShadow":
				this.DropShadow(e, inputs[0], result, linear);
				break;
		}

		return this.invalid ? null : result;
	}

	private void PassThrough(FilterImage input, FilterImage result)
	{
		FilterOps.Copy(input.Buffer, result.Buffer, result.Pixels);
		result.Linear = input.Linear;
		result.Neutral = input.Neutral;
	}

	private void GaussianBlur(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		(float sx, float sy) = this.NumberPair(e, "stdDeviation", 0f);
		FilterEdgeMode edgeMode = this.EdgeMode(e, "none");
		if (this.invalid)
		{
			return;
		}

		float dx = sx > 0f ? this.ToDeviceX(sx) : 0f;
		float dy = sy > 0f ? this.ToDeviceY(sy) : 0f;
		if (!(dx > 0f) && !(dy > 0f))
		{
			this.PassThrough(input, result);
			return;
		}

		float max = this.context.MaxBlurDeviation;
		if (max > 0f && (dx > max || dy > max))
		{
			this.Warn(SvgWarningKind.LimitExceeded, $"Blur deviation limited to {max.ToString(global::System.Globalization.CultureInfo.InvariantCulture)} pixels.", e);
			dx = Math.Min(dx, max);
			dy = Math.Min(dy, max);
		}

		FilterBlur.GaussianBlur(input.Get(linear), result.Buffer, result.Pixels, input.Pixels, dx, dy, edgeMode, input.Neutral);
		result.Neutral = input.Neutral;
	}

	private void ColorMatrix(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		string type = this.Keyword(e, "type", "matrix", "matrix", "saturate", "hueRotate", "luminanceToAlpha");
		if (this.invalid)
		{
			return;
		}

		float[]? values = null;
		if (e.GetAttribute("values") is { } text)
		{
			values = FilterValueParser.ParseNumberList(text);
			if (values is null)
			{
				this.Fail($"Invalid values '{text}' on <feColorMatrix>.", e);
				return;
			}
		}

		float[]? matrix;
		switch (type)
		{
			case "saturate":
				matrix = values is null ? null : values.Length == 1 ? FilterOps.SaturateMatrix(values[0]) : Mismatch();
				break;
			case "hueRotate":
				matrix = values is null ? null : values.Length == 1 ? FilterOps.HueRotateMatrix(values[0]) : Mismatch();
				break;
			case "luminanceToAlpha":
				matrix = FilterOps.LuminanceToAlphaMatrix();
				break;
			default:
				matrix = values is null ? null : values.Length == 20 ? values : Mismatch();
				break;
		}

		if (matrix is null)
		{
			// Identity (default values or a list of the wrong length): the input passes through.
			this.PassThrough(input, result);
			return;
		}

		FilterOps.ColorMatrix(input.Get(linear), result.Buffer, result.Pixels, matrix);

		float[]? Mismatch()
		{
			this.Warn(SvgWarningKind.InvalidValue, "feColorMatrix values has the wrong number of entries; the input passes through.", e);
			return null;
		}
	}

	private void ComponentTransfer(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		FilterTransferFunction r = FilterTransferFunction.Identity;
		FilterTransferFunction g = FilterTransferFunction.Identity;
		FilterTransferFunction b = FilterTransferFunction.Identity;
		FilterTransferFunction a = FilterTransferFunction.Identity;
		foreach (SvgElement child in e.ChildElements)
		{
			if (!child.IsSvg)
			{
				continue;
			}

			switch (child.LocalName)
			{
				case "feFuncR":
					r = this.TransferFunction(child);
					break;
				case "feFuncG":
					g = this.TransferFunction(child);
					break;
				case "feFuncB":
					b = this.TransferFunction(child);
					break;
				case "feFuncA":
					a = this.TransferFunction(child);
					break;
			}
		}

		if (this.invalid)
		{
			return;
		}

		if (r.IsIdentity && g.IsIdentity && b.IsIdentity && a.IsIdentity)
		{
			this.PassThrough(input, result);
			return;
		}

		FilterOps.ComponentTransfer(input.Get(linear), result.Buffer, result.Pixels, r, g, b, a);
	}

	private FilterTransferFunction TransferFunction(SvgElement f)
	{
		string type = this.Keyword(f, "type", "identity", "identity", "table", "discrete", "linear", "gamma");
		float[] table = Array.Empty<float>();
		if (f.GetAttribute("tableValues") is { } text)
		{
			float[]? list = FilterValueParser.ParseNumberList(text);
			if (list is null)
			{
				this.Fail($"Invalid tableValues '{text}' on <{f.LocalName}>.", f);
			}
			else
			{
				table = list;
			}
		}

		return type switch
		{
			"table" => new FilterTransferFunction(FilterTransferType.Table, table),
			"discrete" => new FilterTransferFunction(FilterTransferType.Discrete, table),
			"linear" => new FilterTransferFunction(FilterTransferType.Linear, table, Slope: this.Number(f, "slope", 1f), Intercept: this.Number(f, "intercept", 0f)),
			"gamma" => new FilterTransferFunction(FilterTransferType.Gamma, table, Amplitude: this.Number(f, "amplitude", 1f), Exponent: this.Number(f, "exponent", 1f), Offset: this.Number(f, "offset", 0f)),
			_ => FilterTransferFunction.Identity,
		};
	}

	private void Morphology(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		bool dilate = this.Keyword(e, "operator", "erode", "erode", "dilate") == "dilate";
		(float rx, float ry) = this.NumberPair(e, "radius", 0f);
		if (this.invalid)
		{
			return;
		}

		if (!(rx > 0f) && !(ry > 0f))
		{
			this.PassThrough(input, result);
			return;
		}

		int irx = rx > 0f ? (int)Math.Min(1 << 20, Math.Floor(this.ToDeviceX(rx) + 0.5f)) : 0;
		int iry = ry > 0f ? (int)Math.Min(1 << 20, Math.Floor(this.ToDeviceY(ry) + 0.5f)) : 0;
		if (irx == 0 && iry == 0)
		{
			this.PassThrough(input, result);
			return;
		}

		FilterBlur.Morphology(input.Get(linear), result.Buffer, result.Pixels, irx, iry, dilate);
		result.Neutral = input.Neutral;
	}

	/// <summary>
	/// feImage: the image is fitted (preserveAspectRatio) into the whole primitive subregion, as specified by x, y,
	/// width and height, and only then clipped to the filter region.
	/// </summary>
	private void Image(SvgElement e, FilterImage result, RectangleF subregion)
	{
		result.Linear = false;
		string? href = e.Href;
		if (href is null || FilterValueParser.TrimSvg(href).Length == 0 || result.Pixels.Width <= 0)
		{
			return;
		}

		href = FilterValueParser.TrimSvg(href);
		SvgPixelBuffer? image = this.context.RenderImageWithAspectRatio is { } withAspect
			? withAspect(href, subregion, e.GetAttribute("preserveAspectRatio"))
			: this.context.RenderImage?.Invoke(href, subregion);
		if (image is null || image.Width != this.width || image.Height != this.height)
		{
			this.Warn(SvgWarningKind.BrokenReference, $"feImage '{href}' could not be rendered.", e);
			return;
		}

		FilterOps.Copy(image, result.Buffer, result.Pixels);
	}

	private void ConvolveMatrix(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		int orderX = 3;
		int orderY = 3;
		if (e.GetAttribute("order") is { } orderText)
		{
			if (!FilterValueParser.TryParseNumberOptionalNumber(orderText, out float ox, out float oy) || ox < 1f || oy < 1f)
			{
				this.Fail($"Invalid order '{orderText}' on <feConvolveMatrix>.", e);
				return;
			}

			if (ox > MaxKernelOrder || oy > MaxKernelOrder)
			{
				this.Warn(SvgWarningKind.LimitExceeded, $"feConvolveMatrix order '{orderText}' is too large; the input passes through.", e);
				this.PassThrough(input, result);
				return;
			}

			orderX = (int)ox;
			orderY = (int)oy;
		}

		float[]? kernel = e.GetAttribute("kernelMatrix") is { } kernelText ? FilterValueParser.ParseNumberList(kernelText) : null;
		int targetX = (int)Math.Floor(this.Number(e, "targetX", orderX / 2));
		int targetY = (int)Math.Floor(this.Number(e, "targetY", orderY / 2));
		float bias = this.Number(e, "bias", 0f);
		float divisor = this.Number(e, "divisor", 0f);
		FilterEdgeMode edgeMode = this.EdgeMode(e, "duplicate");
		bool preserveAlpha = this.Keyword(e, "preserveAlpha", "false", "false", "true") == "true";
		(float kx, float ky) = this.NumberPair(e, "kernelUnitLength", 0f);
		if (this.invalid)
		{
			return;
		}

		if (targetX < 0 || targetX >= orderX || targetY < 0 || targetY >= orderY)
		{
			this.Fail("feConvolveMatrix target is outside the kernel.", e);
			return;
		}

		if (kernel is null || kernel.Length != orderX * orderY)
		{
			this.Warn(SvgWarningKind.InvalidValue, "feConvolveMatrix kernelMatrix is missing or has the wrong number of entries; the input passes through.", e);
			this.PassThrough(input, result);
			return;
		}

		if (divisor == 0f)
		{
			foreach (float k in kernel)
			{
				divisor += k;
			}

			if (divisor == 0f)
			{
				divisor = 1f;
			}
		}

		// kernelUnitLength: the distance between kernel cells in primitive units (one device pixel when absent or not positive).
		int stepX = kx > 0f ? (int)Math.Max(1, Math.Min(MaxKernelStep, Math.Round(this.ToDeviceX(kx)))) : 1;
		int stepY = ky > 0f ? (int)Math.Max(1, Math.Min(MaxKernelStep, Math.Round(this.ToDeviceY(ky)))) : 1;
		FilterConvolve.ConvolveMatrix(input.Get(linear), result.Buffer, result.Pixels, input.Pixels, orderX, orderY, kernel, divisor, bias, targetX, targetY, edgeMode, preserveAlpha, stepX, stepY);
	}

	private void DisplacementMap(SvgElement e, FilterImage input, FilterImage map, FilterImage result, bool linear)
	{
		float scale = this.Number(e, "scale", 0f);
		int xChannel = Channel(this.Keyword(e, "xChannelSelector", "A", "R", "G", "B", "A"));
		int yChannel = Channel(this.Keyword(e, "yChannelSelector", "A", "R", "G", "B", "A"));
		if (this.invalid)
		{
			return;
		}

		// The map is read in the operating color space; the displaced image keeps its own space.
		FilterConvolve.DisplacementMap(input.Buffer, map.Get(linear), result.Buffer, result.Pixels, this.ToDeviceX(scale), this.ToDeviceY(scale), xChannel, yChannel);
		result.Linear = input.Linear;
		result.Neutral = input.Neutral;

		static int Channel(string c) => c switch
		{
			"R" => 0,
			"G" => 1,
			"B" => 2,
			_ => 3,
		};
	}

	private void Turbulence(SvgElement e, FilterImage result, bool linear)
	{
		(float fx, float fy) = this.NumberPair(e, "baseFrequency", 0f);
		float octaves = this.Number(e, "numOctaves", 1f);
		float seed = this.Number(e, "seed", 0f);
		bool stitch = this.Keyword(e, "stitchTiles", "noStitch", "stitch", "noStitch") == "stitch";
		bool fractal = this.Keyword(e, "type", "turbulence", "fractalNoise", "turbulence") == "fractalNoise";
		if (this.invalid)
		{
			return;
		}

		if (fx < 0f || fy < 0f || octaves < 0f)
		{
			this.Fail("feTurbulence baseFrequency and numOctaves must not be negative.", e);
			return;
		}

		if (result.Pixels.Width <= 0 || !Matrix3x2.Invert(this.context.UserToDevice, out Matrix3x2 deviceToUser))
		{
			return;
		}

		var noise = new FilterTurbulence((long)Math.Truncate(seed));
		var settings = new TurbulenceSettings(fx, fy, (int)Math.Min(MaxOctaves, octaves), fractal, stitch, result.Region);
		noise.Render(result.Buffer, result.Pixels, deviceToUser, settings);
		result.Linear = linear;
	}

	private void Lighting(SvgElement e, FilterImage input, FilterImage result, bool linear, bool specular)
	{
		float surfaceScale = this.Number(e, "surfaceScale", 1f);
		float constant = specular ? this.Number(e, "specularConstant", 1f) : this.Number(e, "diffuseConstant", 1f);
		float exponent = specular ? this.Number(e, "specularExponent", 1f) : 1f;
		(float kx, float ky) = this.NumberPair(e, "kernelUnitLength", 0f);
		if (this.invalid)
		{
			return;
		}

		if (constant < 0f)
		{
			this.Fail($"<{e.LocalName}> lighting constant must not be negative.", e);
			return;
		}

		exponent = Math.Max(1f, Math.Min(128f, exponent));

		SvgElement? lightElement = null;
		foreach (SvgElement child in e.ChildElements)
		{
			if (child.Is("feDistantLight") || child.Is("fePointLight") || child.Is("feSpotLight"))
			{
				lightElement = child;
				break;
			}
		}

		if (lightElement is null)
		{
			this.Warn(SvgWarningKind.InvalidValue, $"<{e.LocalName}> has no light source; the result is transparent.", e);
			return;
		}

		float zScale = (float)Math.Sqrt(this.scaleX * this.scaleY);
		float zUnits = this.obbPrimitives ? (float)Math.Sqrt(((this.Bbox.Width * this.Bbox.Width) + (this.Bbox.Height * this.Bbox.Height)) / 2.0) : 1f;
		FilterLight light;
		switch (lightElement.LocalName)
		{
			case "feDistantLight":
				light = new FilterLight(FilterLightKind.Distant, Azimuth: this.Number(lightElement, "azimuth", 0f), Elevation: this.Number(lightElement, "elevation", 0f));
				break;
			case "fePointLight":
				light = new FilterLight(FilterLightKind.Point, Position: this.LightPoint(lightElement, "x", "y", "z", zScale * zUnits));
				break;
			default:
			{
				float? cone = lightElement.HasAttribute("limitingConeAngle") ? this.Number(lightElement, "limitingConeAngle", 90f) : null;
				light = new FilterLight(
					FilterLightKind.Spot,
					Position: this.LightPoint(lightElement, "x", "y", "z", zScale * zUnits),
					PointsAt: this.LightPoint(lightElement, "pointsAtX", "pointsAtY", "pointsAtZ", zScale * zUnits),
					SpotExponent: this.Number(lightElement, "specularExponent", 1f),
					ConeAngle: cone);
				break;
			}
		}

		if (this.invalid)
		{
			return;
		}

		Color color = SvgTint.Apply(e.Style.LightingColor, this.context.Tint);
		var lightColor = new Vector3(color.R / 255f, color.G / 255f, color.B / 255f);
		if (linear)
		{
			lightColor = new Vector3(FilterColorSpace.ToLinear(lightColor.X), FilterColorSpace.ToLinear(lightColor.Y), FilterColorSpace.ToLinear(lightColor.Z));
		}

		int stepX = kx > 0f ? (int)Math.Max(1, Math.Min(MaxKernelStep, Math.Round(this.ToDeviceX(kx)))) : 1;
		int stepY = ky > 0f ? (int)Math.Max(1, Math.Min(MaxKernelStep, Math.Round(this.ToDeviceY(ky)))) : 1;
		FilterLighting.Render(input.Get(linear), result.Buffer, result.Pixels, light, lightColor, surfaceScale * zScale, constant, exponent, specular, stepX, stepY);
	}

	private Vector3 LightPoint(SvgElement light, string xName, string yName, string zName, float zFactor)
	{
		Vector2 user = this.PrimitivePointToUser(this.Number(light, xName, 0f), this.Number(light, yName, 0f));
		Vector2 device = Vector2.Transform(user, this.context.UserToDevice);
		return new Vector3(device.X, device.Y, this.Number(light, zName, 0f) * zFactor);
	}

	private void DropShadow(SvgElement e, FilterImage input, FilterImage result, bool linear)
	{
		(float sx, float sy) = this.NumberPair(e, "stdDeviation", 2f);
		float dx = this.Number(e, "dx", 2f);
		float dy = this.Number(e, "dy", 2f);
		if (this.invalid)
		{
			return;
		}

		SvgPixelBuffer source = input.Get(linear);
		var alpha = this.Rent();
		FilterOps.AlphaOnly(source, alpha, input.Pixels);

		var blurred = alpha;
		float bx = sx > 0f ? Math.Min(this.ToDeviceX(sx), this.context.MaxBlurDeviation) : 0f;
		float by = sy > 0f ? Math.Min(this.ToDeviceY(sy), this.context.MaxBlurDeviation) : 0f;
		if (bx > 0f || by > 0f)
		{
			blurred = this.Rent();
			FilterBlur.GaussianBlur(alpha, blurred, this.regionPixels, this.regionPixels, bx, by, FilterEdgeMode.None, alphaOnly: true);
		}

		Vector2 user = this.obbPrimitives ? new Vector2(dx * this.Bbox.Width, dy * this.Bbox.Height) : new Vector2(dx, dy);
		Vector2 device = Vector2.TransformNormal(user, this.context.UserToDevice);
		SvgPixelBuffer dst = result.Buffer;
		FilterOps.Offset(blurred, dst, result.Pixels, device.X, device.Y);

		(float r, float g, float b, float a) = FilterColorSpace.Premultiplied(SvgTint.Apply(e.Style.FloodColor, this.context.Tint), e.Style.FloodOpacity, linear);
		float[] d = dst.Data;
		Rectangle px = result.Pixels;
		for (int y = px.Top; y < px.Bottom; y++)
		{
			int o = ((y * this.width) + px.Left) * 4;
			int end = o + (px.Width * 4);
			for (; o < end; o += 4)
			{
				float k = d[o + 3];
				d[o] = r * k;
				d[o + 1] = g * k;
				d[o + 2] = b * k;
				d[o + 3] = a * k;
			}
		}

		FilterOps.Over(source, dst, px);
	}

	/// <summary>A parsed filter primitive.</summary>
	private sealed class Node
	{
		public Node(SvgElement element, int[] inputs)
		{
			this.Element = element;
			this.Inputs = inputs;
		}

		public SvgElement Element { get; }

		/// <summary>Gets the inputs: node indices, or negative keyword codes.</summary>
		public int[] Inputs { get; }
	}

	/// <summary>A primitive result (or standard input) with its color space and subregion.</summary>
	private sealed class FilterImage
	{
		private SvgPixelBuffer? converted;

		public FilterImage(SvgPixelBuffer buffer, bool linear, Rectangle pixels, RectangleF region)
		{
			this.Buffer = buffer;
			this.Linear = linear;
			this.Pixels = pixels;
			this.Region = region;
		}

		/// <summary>Gets the pixels (zero outside <see cref="Pixels"/>).</summary>
		public SvgPixelBuffer Buffer { get; }

		/// <summary>Gets or sets a value indicating whether the colors are linearRGB (false: sRGB).</summary>
		public bool Linear { get; set; }

		/// <summary>Gets or sets a value indicating whether the colors are all black, so the color space does not matter.</summary>
		public bool Neutral { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether a later primitive took <see cref="Buffer"/> over for its result (an
		/// in-place colour matrix): the buffer is then that result's, not this image's to give back.
		/// </summary>
		public bool BufferTaken { get; set; }

		/// <summary>Gets the subregion in pixels.</summary>
		public Rectangle Pixels { get; }

		/// <summary>Gets the subregion in user space.</summary>
		public RectangleF Region { get; }

		/// <summary>Gets or sets a provider of the linearRGB copy (instead of converting <see cref="Buffer"/>).</summary>
		public Func<SvgPixelBuffer>? LinearProvider { get; set; }

		/// <summary>Returns the converted copy (if any) to the pool.</summary>
		public void ReleaseConverted()
		{
			this.converted?.Release();
			this.converted = null;
		}

		/// <summary>Returns the pixels in the requested color space (converted once and cached).</summary>
		public SvgPixelBuffer Get(bool linear)
		{
			if (this.Neutral || linear == this.Linear || this.Pixels.Width <= 0)
			{
				return this.Buffer;
			}

			if (this.converted is null)
			{
				if (linear && this.LinearProvider is { } provider)
				{
					this.converted = provider();
					return this.converted;
				}

				this.converted = SvgPixelBuffer.Rent(this.Buffer.Width, this.Buffer.Height);
				FilterColorSpace.Convert(this.Buffer, this.converted, this.Pixels, linear);
			}

			return this.converted;
		}
	}
}
