// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Filters;

/// <summary>
/// A premultiplied RGBA image with float channels in 0..1, used for compositing layers, masks and filters.
/// Channel order R, G, B, A per pixel, rows top to bottom, no padding.
/// </summary>
internal sealed class SvgPixelBuffer
{
	private float[]? data;
	private Action<float[]>? fill;
	private bool pooled;

	public SvgPixelBuffer(int width, int height)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		this.Width = width;
		this.Height = height;
		this.data = new float[width * height * 4];
	}

	private SvgPixelBuffer(int width, int height, float[]? data, Action<float[]>? fill)
	{
		this.Width = width;
		this.Height = height;
		this.data = data;
		this.fill = fill;
		this.pooled = true;
	}

	public int Width { get; }

	public int Height { get; }

	/// <summary>Gets the pixels: premultiplied R, G, B, A floats (0..1), exactly <see cref="Width"/> × <see cref="Height"/> × 4.</summary>
	public float[] Data => this.data ?? this.Materialize();

	/// <summary>
	/// Gets or sets a value indicating whether the colours are linearRGB instead of sRGB (a filter result handed over
	/// without the final conversion, see <see cref="SvgFilterContext.AllowLinearOutput"/>).
	/// </summary>
	public bool IsLinear { get; set; }

	/// <summary>
	/// Returns a buffer whose pixels are produced by <paramref name="fill"/> (which writes every value) the first time
	/// <see cref="Data"/> is read, in rented storage; nothing is computed when nobody reads them.
	/// </summary>
	public static SvgPixelBuffer Lazy(int width, int height, Action<float[]> fill)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		_ = checked(width * height * 4);
		return new SvgPixelBuffer(width, height, null, fill);
	}

	/// <summary>
	/// Returns a new transparent buffer. <see cref="Release"/> marks it unused; its storage is collected like any other
	/// object.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="clear">Ignored: a new buffer is always transparent.</param>
	public static SvgPixelBuffer Rent(int width, int height, bool clear = true)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		_ = clear;
		return new SvgPixelBuffer(width, height, new float[checked(width * height * 4)], null);
	}

	/// <summary>Marks a <see cref="Rent"/>ed buffer as no longer used; it must not be used afterwards.</summary>
	public void Release() => this.pooled = false;

	private float[] Materialize()
	{
		int length = this.Width * this.Height * 4;
		float[] array = new float[length];
		this.fill!(array);
		this.fill = null;
		this.data = array;
		return array;
	}
}
