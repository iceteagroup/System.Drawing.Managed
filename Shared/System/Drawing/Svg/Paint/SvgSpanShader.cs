// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using System.Drawing.Svg.Filters;
using System.Runtime.CompilerServices;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// An SVG paint server evaluated by the engine compositor: it produces premultiplied device spans
/// (<see cref="IPaintSource"/>) and the shape's coverage, clip and blending come from the normal fill and stroke
/// pipeline, so painting a gradient or a pattern needs no offscreen layer.
/// </summary>
/// <remarks>
/// The shader maps device pixels to paint space with a matrix fixed when it is created (the element's user space to
/// the device pixels of the surface it is drawn on), whatever world transform the graphics has when it fills. Pixels
/// are sampled at their centre plus <see cref="PixelOffset"/> - 0.5, as the paint servers' float path does.
/// </remarks>
internal abstract class SvgSpanShader : IPaintSource
{
	/// <summary>Gets or sets the pixel centre offset the compositor asks for (0.5 for pixel centres).</summary>
	public float PixelOffset { get; set; } = 0.5f;

	/// <inheritdoc/>
	public abstract bool IsOpaque { get; }

	/// <inheritdoc/>
	public abstract void GetSpan(int x, int y, Span<uint> destination);

	/// <summary>Packs premultiplied float channels (0..1) into 0xAARRGGBB.</summary>
	internal static uint Pack(float r, float g, float b, float a) => SvgSpanShaderPack.Pack(r, g, b, a);
}

/// <summary>A brush whose paint is an <see cref="SvgSpanShader"/>, for the engine fill and stroke pipeline.</summary>
internal sealed class SvgShaderBrush : Brush
{
	private readonly SvgSpanShader shader;

	/// <summary>Initializes a new instance of the <see cref="SvgShaderBrush"/> class.</summary>
	/// <param name="shader">The shader.</param>
	public SvgShaderBrush(SvgSpanShader shader)
	{
		this.shader = shader;
	}

	/// <inheritdoc/>
	public override object Clone() => new SvgShaderBrush(this.shader);

	/// <inheritdoc/>
	internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
	{
		solidArgb = 0;
		this.shader.PixelOffset = pixelOffset;
		return this.shader;
	}
}

/// <summary>One premultiplied colour.</summary>
internal sealed class SvgSolidShader : SvgSpanShader
{
	private readonly uint color;

	/// <summary>Initializes a new instance of the <see cref="SvgSolidShader"/> class.</summary>
	/// <param name="color">The straight colour.</param>
	/// <param name="opacity">The opacity multiplied into it.</param>
	public SvgSolidShader(Color color, float opacity)
	{
		float a = color.A / 255f * Math.Min(1f, Math.Max(0f, opacity));
		this.color = Pack(color.R / 255f * a, color.G / 255f * a, color.B / 255f * a, a);
	}

	/// <inheritdoc/>
	public override bool IsOpaque => (this.color >> 24) == 255;

	/// <inheritdoc/>
	public override void GetSpan(int x, int y, Span<uint> destination) => destination.Fill(this.color);
}

/// <summary>
/// The colours of a gradient sampled at <see cref="Size"/> + 1 evenly spaced parameters, premultiplied, with the
/// opacity folded in. Hard stops (equal offsets) stay hard: the parameter of each pixel is rounded to the nearest
/// sample, so a stop moves by at most half a sample.
/// </summary>
internal sealed class SvgGradientLut
{
	/// <summary>The number of intervals of the table.</summary>
	public const int Size = 2048;

	/// <summary>Initializes a new instance of the <see cref="SvgGradientLut"/> class.</summary>
	/// <param name="table">The exact colour table.</param>
	/// <param name="offsets">The stop offsets.</param>
	/// <param name="opacity">The opacity the table was built with.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public SvgGradientLut(SvgGradientColorTable table, float[] offsets, float opacity)
	{
		this.Opacity = opacity;
		this.Colors = new uint[Size + 1];
		var px = new float[4];
		bool opaque = true;
		for (int i = 0; i <= Size; i++)
		{
			table.Write(i / (double)Size, px, 0);
			uint c = Pack(px);
			this.Colors[i] = c;
			opaque &= (c >> 24) == 255;
		}

		// Hard stops: the samples on either side of an offset shared by two stops take the exact colour of their side.
		for (int s = 0; s + 1 < offsets.Length; s++)
		{
			if (offsets[s] == offsets[s + 1] && offsets[s] > 0f && offsets[s] < 1f)
			{
				int i = (int)Math.Round(offsets[s] * Size);
				if (i > 0 && i < Size)
				{
					table.Write(MathCompat.BitDecrement((double)offsets[s]), px, 0);
					this.Colors[i - 1] = Pack(px);
					table.Write(offsets[s], px, 0);
					this.Colors[i] = Pack(px);
				}
			}
		}

		this.IsOpaque = opaque;
	}

	/// <summary>Gets the opacity the table was built with.</summary>
	public float Opacity { get; }

	/// <summary>Gets the premultiplied colours.</summary>
	public uint[] Colors { get; }

	/// <summary>Gets a value indicating whether every colour is opaque.</summary>
	public bool IsOpaque { get; }

	private static uint Pack(float[] px) => SvgSpanShaderPack.Pack(px[0], px[1], px[2], px[3]);
}

/// <summary>Access to <see cref="SvgSpanShader.Pack"/> for the helpers that are not shaders.</summary>
internal static class SvgSpanShaderPack
{
	/// <summary>Packs premultiplied float channels (0..1) into 0xAARRGGBB.</summary>
	public static uint Pack(float r, float g, float b, float a)
	{
		uint alpha = ToByte(a);
		uint red = Math.Min(alpha, ToByte(r));
		uint green = Math.Min(alpha, ToByte(g));
		uint blue = Math.Min(alpha, ToByte(b));
		return (alpha << 24) | (red << 16) | (green << 8) | blue;
	}

	private static uint ToByte(float v) => v <= 0f ? 0u : v >= 1f ? 255u : (uint)(int)((v * 255f) + 0.5f);
}

/// <summary>A linear gradient: the parameter is affine in device space.</summary>
internal sealed class SvgLinearGradientShader : SvgSpanShader
{
	private readonly double tx;
	private readonly double ty;
	private readonly double t0;
	private readonly SvgSpreadMethod spread;
	private readonly SvgGradientLut lut;

	/// <summary>Initializes a new instance of the <see cref="SvgLinearGradientShader"/> class.</summary>
	public SvgLinearGradientShader(Matrix3x2 inverse, float x1, float y1, double ux, double uy, SvgSpreadMethod spread, SvgGradientLut lut)
	{
		// g = device * inverse; t = (g - p1) · u, with u = d / |d|².
		this.tx = (inverse.M11 * ux) + (inverse.M12 * uy);
		this.ty = (inverse.M21 * ux) + (inverse.M22 * uy);
		this.t0 = ((inverse.M31 - x1) * ux) + ((inverse.M32 - y1) * uy);
		this.spread = spread;
		this.lut = lut;
	}

	/// <inheritdoc/>
	public override bool IsOpaque => this.lut.IsOpaque;

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public override void GetSpan(int x, int y, Span<uint> destination)
	{
		uint[] colors = this.lut.Colors;
		double py = y + (double)this.PixelOffset;
		double px = x + (double)this.PixelOffset;
		double t = (this.tx * px) + (this.ty * py) + this.t0;
		double step = this.tx;
		const double n = SvgGradientLut.Size;
		if (this.spread == SvgSpreadMethod.Pad)
		{
			// Fixed point: the table index advances linearly along the span.
			double index = (t * n) + 0.5;
			double di = step * n;
			for (int i = 0; i < destination.Length; i++, index += di)
			{
				destination[i] = colors[index <= 0.0 ? 0 : index >= n ? SvgGradientLut.Size : (int)index];
			}

			return;
		}

		for (int i = 0; i < destination.Length; i++, t += step)
		{
			destination[i] = colors[(int)((SvgGradient.ApplySpread(t, this.spread) * n) + 0.5)];
		}
	}
}

/// <summary>A two-circle radial gradient with a focal circle (SVG 1.1 / SVG 2 <c>fr</c>) and spreadMethod.</summary>
internal sealed class SvgRadialGradientShader : SvgSpanShader
{
	private readonly Matrix3x2 inverse;
	private readonly double fx;
	private readonly double fy;
	private readonly double fr;
	private readonly double cdx;
	private readonly double cdy;
	private readonly double dr;
	private readonly double a;
	private readonly SvgSpreadMethod spread;
	private readonly SvgGradientLut lut;

	/// <summary>Initializes a new instance of the <see cref="SvgRadialGradientShader"/> class.</summary>
	public SvgRadialGradientShader(Matrix3x2 inverse, float fx, float fy, float fr, float cx, float cy, float r, SvgSpreadMethod spread, SvgGradientLut lut)
	{
		this.inverse = inverse;
		this.fx = fx;
		this.fy = fy;
		this.fr = fr;
		this.cdx = (double)cx - fx;
		this.cdy = (double)cy - fy;
		this.dr = (double)r - fr;
		this.a = (this.cdx * this.cdx) + (this.cdy * this.cdy) - (this.dr * this.dr);
		this.spread = spread;
		this.lut = lut;
	}

	/// <inheritdoc/>
	public override bool IsOpaque => false;

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public override void GetSpan(int x, int y, Span<uint> destination)
	{
		uint[] colors = this.lut.Colors;
		Matrix3x2 m = this.inverse;
		double py = y + (double)this.PixelOffset;
		double px0 = x + (double)this.PixelOffset;
		double gx = (px0 * m.M11) + (py * m.M21) + m.M31 - this.fx;
		double gy = (px0 * m.M12) + (py * m.M22) + m.M32 - this.fy;
		double a = this.a;
		bool linear = Math.Abs(a) < 1e-9 * Math.Max(1.0, this.dr * this.dr);
		double invA = linear ? 0.0 : 1.0 / a;
		double frdr = this.fr * this.dr;
		double fr2 = this.fr * this.fr;
		const double n = SvgGradientLut.Size;
		for (int i = 0; i < destination.Length; i++, gx += m.M11, gy += m.M12)
		{
			// |p - c(t)| = r(t) with c(t) = f + t·(c - f), r(t) = fr + t·(r - fr):
			// a·t² − 2·b·t + c = 0 with a = |cd|² − dr², b = pd·cd + fr·dr, c = |pd|² − fr².
			double b = (gx * this.cdx) + (gy * this.cdy) + frdr;
			double c = (gx * gx) + (gy * gy) - fr2;
			double t;
			if (linear)
			{
				if (b == 0.0)
				{
					destination[i] = 0;
					continue;
				}

				t = c / (2.0 * b);
				if (this.fr + (t * this.dr) < 0.0)
				{
					destination[i] = 0;
					continue;
				}
			}
			else
			{
				double disc = (b * b) - (a * c);
				if (disc < 0.0)
				{
					destination[i] = 0;
					continue;
				}

				double sq = Math.Sqrt(disc);
				double t1 = (b + sq) * invA;
				double t2 = (b - sq) * invA;
				double hi = Math.Max(t1, t2);
				double lo = Math.Min(t1, t2);
				if (this.fr + (hi * this.dr) >= 0.0)
				{
					t = hi;
				}
				else if (this.fr + (lo * this.dr) >= 0.0)
				{
					t = lo;
				}
				else
				{
					destination[i] = 0;
					continue;
				}
			}

			t = SvgGradient.ApplySpread(t, this.spread);
			destination[i] = colors[(int)((t * n) + 0.5)];
		}
	}
}

/// <summary>A pattern tile (premultiplied, opacity folded in) sampled bilinearly with wrap-around.</summary>
internal sealed class SvgPatternShader : SvgSpanShader
{
	private readonly uint[] tile;
	private readonly int tw;
	private readonly int th;
	private readonly Matrix3x2 inverse;
	private readonly double x;
	private readonly double y;
	private readonly double w;
	private readonly double h;
	private readonly double kx;
	private readonly double ky;

	/// <summary>Initializes a new instance of the <see cref="SvgPatternShader"/> class.</summary>
	public SvgPatternShader(SvgPixelBuffer tile, Matrix3x2 inverse, float x, float y, float w, float h, float kx, float ky, float opacity)
	{
		this.tw = tile.Width;
		this.th = tile.Height;
		this.tile = new uint[this.tw * this.th];
		float k = Math.Min(1f, Math.Max(0f, opacity));
		float[] src = tile.Data;
		for (int i = 0, o = 0; i < this.tile.Length; i++, o += 4)
		{
			this.tile[i] = Pack(src[o] * k, src[o + 1] * k, src[o + 2] * k, src[o + 3] * k);
		}

		this.inverse = inverse;
		this.x = x;
		this.y = y;
		this.w = w;
		this.h = h;
		this.kx = kx;
		this.ky = ky;
	}

	/// <inheritdoc/>
	public override bool IsOpaque => false;

	/// <inheritdoc/>
	public override void GetSpan(int x, int y, Span<uint> destination)
	{
		uint[] src = this.tile;
		int tw = this.tw;
		int th = this.th;
		Matrix3x2 m = this.inverse;
		double py = y + (double)this.PixelOffset;
		double px0 = x + (double)this.PixelOffset;
		double qx = (px0 * m.M11) + (py * m.M21) + m.M31 - this.x;
		double qy = (px0 * m.M12) + (py * m.M22) + m.M32 - this.y;
		for (int i = 0; i < destination.Length; i++, qx += m.M11, qy += m.M12)
		{
			// Position inside the tile (modulo the tile size), in tile pixels; pixel centres sit at +0.5.
			double u = qx - (this.w * Math.Floor(qx / this.w));
			double v = qy - (this.h * Math.Floor(qy / this.h));
			double sx = (u * this.kx) - 0.5;
			double sy = (v * this.ky) - 0.5;
			int x0 = (int)Math.Floor(sx);
			int y0 = (int)Math.Floor(sy);
			int fx = (int)((sx - x0) * 256.0);
			int fy = (int)((sy - y0) * 256.0);
			x0 = Wrap(x0, tw);
			y0 = Wrap(y0, th);
			int x1 = x0 + 1 == tw ? 0 : x0 + 1;
			int y1 = y0 + 1 == th ? 0 : y0 + 1;
			uint ca = src[(y0 * tw) + x0];
			uint cb = src[(y0 * tw) + x1];
			uint cc = src[(y1 * tw) + x0];
			uint cd = src[(y1 * tw) + x1];
			if (ca == cb && ca == cc && ca == cd)
			{
				destination[i] = ca;
				continue;
			}

			int wa = (256 - fx) * (256 - fy);
			int wb = fx * (256 - fy);
			int wc = (256 - fx) * fy;
			int wd = fx * fy;
			destination[i] = Mix(ca, cb, cc, cd, wa, wb, wc, wd, 24)
				| Mix(ca, cb, cc, cd, wa, wb, wc, wd, 16)
				| Mix(ca, cb, cc, cd, wa, wb, wc, wd, 8)
				| Mix(ca, cb, cc, cd, wa, wb, wc, wd, 0);
		}
	}

	private static uint Mix(uint a, uint b, uint c, uint d, int wa, int wb, int wc, int wd, int shift)
	{
		long sum = ((long)((a >> shift) & 0xFF) * wa) + ((long)((b >> shift) & 0xFF) * wb) + ((long)((c >> shift) & 0xFF) * wc) + ((long)((d >> shift) & 0xFF) * wd);
		return (uint)((sum + 32768) >> 16) << shift;
	}

	private static int Wrap(int i, int n)
	{
		int r = i % n;
		return r < 0 ? r + n : r;
	}
}
