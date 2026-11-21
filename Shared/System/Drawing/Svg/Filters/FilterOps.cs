// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Svg.Filters;

/// <summary>feComposite operators.</summary>
internal enum FilterCompositeOperator : byte
{
	Over,
	In,
	Out,
	Atop,
	Xor,
	Lighter,
	Arithmetic,
}

/// <summary>feBlend modes (Compositing and Blending Level 1).</summary>
internal enum FilterBlendMode : byte
{
	Normal,
	Multiply,
	Screen,
	Overlay,
	Darken,
	Lighten,
	ColorDodge,
	ColorBurn,
	HardLight,
	SoftLight,
	Difference,
	Exclusion,
	Hue,
	Saturation,
	Color,
	Luminosity,
}

/// <summary>feFuncX types.</summary>
internal enum FilterTransferType : byte
{
	Identity,
	Table,
	Discrete,
	Linear,
	Gamma,
}

/// <summary>Edge modes of feConvolveMatrix and feGaussianBlur.</summary>
internal enum FilterEdgeMode : byte
{
	None,
	Duplicate,
	Wrap,
}

/// <summary>A component transfer function (feFuncR/G/B/A).</summary>
/// <param name="Type">The function type.</param>
/// <param name="Table">The table values (table, discrete).</param>
/// <param name="Slope">The slope (linear).</param>
/// <param name="Intercept">The intercept (linear).</param>
/// <param name="Amplitude">The amplitude (gamma).</param>
/// <param name="Exponent">The exponent (gamma).</param>
/// <param name="Offset">The offset (gamma).</param>
internal sealed record FilterTransferFunction(
	FilterTransferType Type,
	float[] Table,
	float Slope = 1f,
	float Intercept = 0f,
	float Amplitude = 1f,
	float Exponent = 1f,
	float Offset = 0f)
{
	/// <summary>The identity function.</summary>
	public static readonly FilterTransferFunction Identity = new(FilterTransferType.Identity, Array.Empty<float>());

	/// <summary>Gets a value indicating whether the function leaves every value unchanged.</summary>
	public bool IsIdentity => this.Type == FilterTransferType.Identity
		|| ((this.Type == FilterTransferType.Table || this.Type == FilterTransferType.Discrete) && this.Table.Length == 0);

	/// <summary>Evaluates the function for a value in 0..1 (the result is not clamped).</summary>
	public float Evaluate(float c)
	{
		switch (this.Type)
		{
			case FilterTransferType.Table:
			{
				float[] v = this.Table;
				int n = v.Length - 1;
				if (n < 0)
				{
					return c;
				}

				if (n == 0)
				{
					return v[0];
				}

				if (c >= 1f)
				{
					return v[n];
				}

				if (c <= 0f)
				{
					return v[0];
				}

				int k = (int)(c * n);
				if (k >= n)
				{
					k = n - 1;
				}

				return v[k] + (((c * n) - k) * (v[k + 1] - v[k]));
			}

			case FilterTransferType.Discrete:
			{
				float[] v = this.Table;
				int n = v.Length;
				if (n == 0)
				{
					return c;
				}

				if (c >= 1f)
				{
					return v[n - 1];
				}

				int k = c <= 0f ? 0 : (int)(c * n);
				return v[Math.Min(k, n - 1)];
			}

			case FilterTransferType.Linear:
				return (this.Slope * c) + this.Intercept;
			case FilterTransferType.Gamma:
				return (this.Amplitude * (float)Math.Pow(c, this.Exponent)) + this.Offset;
			default:
				return c;
		}
	}
}

/// <summary>
/// The pixel operations of the simple filter primitives. All buffers have the same size; the operations write only
/// inside the given rectangle (the primitive subregion in pixels) and read their inputs at the same coordinates.
/// Buffers hold premultiplied RGBA floats.
/// </summary>
internal static class FilterOps
{
	/// <summary>Copies the pixels of <paramref name="rect"/> from <paramref name="src"/> to <paramref name="dst"/>.</summary>
	public static void Copy(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect)
	{
		int width = src.Width;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			int o = ((y * width) + rect.Left) * 4;
			Array.Copy(src.Data, o, dst.Data, o, rect.Width * 4);
		}
	}

	/// <summary>Fills <paramref name="rect"/> with one premultiplied color.</summary>
	public static void Fill(SvgPixelBuffer dst, Rectangle rect, float r, float g, float b, float a)
	{
		float[] d = dst.Data;
		int width = dst.Width;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				d[o] = r;
				d[o + 1] = g;
				d[o + 2] = b;
				d[o + 3] = a;
			}
		}
	}

	/// <summary>Builds the SourceAlpha image: black with the alpha of <paramref name="src"/>.</summary>
	public static void AlphaOnly(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect)
	{
		int width = src.Width;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			int o = ((y * width) + rect.Left) * 4;
			ReadOnlySpan<Vector4> s = MemoryMarshal.Cast<float, Vector4>(src.Data.AsSpan(o, rect.Width * 4));
			Span<Vector4> d = MemoryMarshal.Cast<float, Vector4>(dst.Data.AsSpan(o, rect.Width * 4));
			for (int x = 0; x < s.Length; x++)
			{
				d[x] = new Vector4(0f, 0f, 0f, s[x].W);
			}
		}
	}

	/// <summary>
	/// feOffset: shifts <paramref name="src"/> by (<paramref name="dx"/>, <paramref name="dy"/>) device pixels.
	/// Whole-pixel offsets are copied exactly; fractional ones are interpolated bilinearly.
	/// </summary>
	public static void Offset(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, float dx, float dy)
	{
		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;
		int height = src.Height;
		int ix = (int)Math.Round(dx);
		int iy = (int)Math.Round(dy);
		if (Math.Abs(dx - ix) < 1e-3f && Math.Abs(dy - iy) < 1e-3f)
		{
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				int sy = y - iy;
				Span<float> row = d.AsSpan(((y * width) + rect.Left) * 4, rect.Width * 4);
				if (sy < 0 || sy >= height)
				{
					row.Clear();
					continue;
				}

				// Destination columns whose source column x - ix is inside the image; transparent elsewhere.
				int from = Math.Max(rect.Left, ix);
				int to = Math.Min(rect.Right, width + ix);
				if (from >= to)
				{
					row.Clear();
					continue;
				}

				row.Slice(0, (from - rect.Left) * 4).Clear();
				s.AsSpan(((sy * width) + (from - ix)) * 4, (to - from) * 4).CopyTo(row.Slice((from - rect.Left) * 4));
				row.Slice((to - rect.Left) * 4).Clear();
			}

			return;
		}

		// Source position of destination pixel x is x - dx: split into integer part and weight.
		int fx = (int)Math.Floor(-dx);
		int fy = (int)Math.Floor(-dy);
		float wx = -dx - fx;
		float wy = -dy - fy;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int y0 = y + fy;
			int o = ((y * width) + rect.Left) * 4;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				int x0 = x + fx;
				for (int c = 0; c < 4; c++)
				{
					float p00 = Sample(s, width, height, x0, y0, c);
					float p10 = Sample(s, width, height, x0 + 1, y0, c);
					float p01 = Sample(s, width, height, x0, y0 + 1, c);
					float p11 = Sample(s, width, height, x0 + 1, y0 + 1, c);
					float top = p00 + ((p10 - p00) * wx);
					float bottom = p01 + ((p11 - p01) * wx);
					d[o + c] = top + ((bottom - top) * wy);
				}
			}
		});
	}

	/// <summary>feTile: fills <paramref name="rect"/> with copies of the <paramref name="tile"/> area of <paramref name="src"/>.</summary>
	public static void Tile(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, Rectangle tile)
	{
		if (tile.Width <= 0 || tile.Height <= 0)
		{
			Fill(dst, rect, 0f, 0f, 0f, 0f);
			return;
		}

		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int sy = tile.Top + Mod(y - tile.Top, tile.Height);
			int o = ((y * width) + rect.Left) * 4;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				int sx = tile.Left + Mod(x - tile.Left, tile.Width);
				int so = ((sy * width) + sx) * 4;
				d[o] = s[so];
				d[o + 1] = s[so + 1];
				d[o + 2] = s[so + 2];
				d[o + 3] = s[so + 3];
			}
		});
	}

	/// <summary>Composites <paramref name="top"/> over <paramref name="dst"/> in place (feMerge).</summary>
	public static void Over(SvgPixelBuffer top, SvgPixelBuffer dst, Rectangle rect)
	{
		float[] s = top.Data;
		float[] d = dst.Data;
		int width = top.Width;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, OverRow);

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		void OverRow(int y)
		{
			int o = ((y * width) + rect.Left) * 4;
			ReadOnlySpan<Vector4> sv = MemoryMarshal.Cast<float, Vector4>(s.AsSpan(o, rect.Width * 4));
			Span<Vector4> dv = MemoryMarshal.Cast<float, Vector4>(d.AsSpan(o, rect.Width * 4));
			for (int x = 0; x < sv.Length; x++)
			{
				Vector4 c = sv[x];
				if (c.W == 0f && c.X == 0f && c.Y == 0f && c.Z == 0f)
				{
					continue;
				}

				dv[x] = c + (dv[x] * (1f - c.W));
			}
		}
	}

	/// <summary>feComposite: combines <paramref name="a"/> (in) and <paramref name="b"/> (in2).</summary>
	public static void Composite(SvgPixelBuffer a, SvgPixelBuffer b, SvgPixelBuffer dst, Rectangle rect, FilterCompositeOperator op, float k1, float k2, float k3, float k4)
	{
		float[] sa = a.Data;
		float[] sb = b.Data;
		float[] d = dst.Data;
		int width = a.Width;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				float aa = sa[o + 3];
				float ab = sb[o + 3];
				float fa;
				float fb;
				switch (op)
				{
					case FilterCompositeOperator.Over:
						fa = 1f;
						fb = 1f - aa;
						break;
					case FilterCompositeOperator.In:
						fa = ab;
						fb = 0f;
						break;
					case FilterCompositeOperator.Out:
						fa = 1f - ab;
						fb = 0f;
						break;
					case FilterCompositeOperator.Atop:
						fa = ab;
						fb = 1f - aa;
						break;
					case FilterCompositeOperator.Xor:
						fa = 1f - ab;
						fb = 1f - aa;
						break;
					case FilterCompositeOperator.Lighter:
						fa = 1f;
						fb = 1f;
						break;
					default:
					{
						float ra = Clamp01((k1 * aa * ab) + (k2 * aa) + (k3 * ab) + k4);
						for (int c = 0; c < 3; c++)
						{
							float v = (k1 * sa[o + c] * sb[o + c]) + (k2 * sa[o + c]) + (k3 * sb[o + c]) + k4;
							d[o + c] = v < 0f ? 0f : v > ra ? ra : v;
						}

						d[o + 3] = ra;
						continue;
					}
				}

				float alpha = (aa * fa) + (ab * fb);
				if (alpha > 1f)
				{
					// Only "lighter" can exceed 1.
					d[o] = Math.Min(1f, (sa[o] * fa) + (sb[o] * fb));
					d[o + 1] = Math.Min(1f, (sa[o + 1] * fa) + (sb[o + 1] * fb));
					d[o + 2] = Math.Min(1f, (sa[o + 2] * fa) + (sb[o + 2] * fb));
					d[o + 3] = 1f;
					continue;
				}

				d[o] = (sa[o] * fa) + (sb[o] * fb);
				d[o + 1] = (sa[o + 1] * fa) + (sb[o + 1] * fb);
				d[o + 2] = (sa[o + 2] * fa) + (sb[o + 2] * fb);
				d[o + 3] = alpha;
			}
		});
	}

	/// <summary>feBlend: blends source <paramref name="cs"/> (in) with backdrop <paramref name="cb"/> (in2), then source-over.</summary>
	public static void Blend(SvgPixelBuffer cs, SvgPixelBuffer cb, SvgPixelBuffer dst, Rectangle rect, FilterBlendMode mode)
	{
		float[] s = cs.Data;
		float[] b = cb.Data;
		float[] d = dst.Data;
		int width = cs.Width;
		bool separable = mode < FilterBlendMode.Hue;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				float aS = s[o + 3];
				float aB = b[o + 3];
				float ao = aS + aB - (aS * aB);
				float both = aS * aB;
				if (both <= 0f)
				{
					// No overlap: plain source-over of whichever is present.
					d[o] = s[o] + (b[o] * (1f - aS));
					d[o + 1] = s[o + 1] + (b[o + 1] * (1f - aS));
					d[o + 2] = s[o + 2] + (b[o + 2] * (1f - aS));
					d[o + 3] = ao;
					continue;
				}

				float invS = 1f / aS;
				float invB = 1f / aB;
				float sr = Clamp01(s[o] * invS);
				float sg = Clamp01(s[o + 1] * invS);
				float sb = Clamp01(s[o + 2] * invS);
				float br = Clamp01(b[o] * invB);
				float bg = Clamp01(b[o + 1] * invB);
				float bb = Clamp01(b[o + 2] * invB);
				float mr;
				float mg;
				float mb;
				if (separable)
				{
					mr = BlendChannel(mode, br, sr);
					mg = BlendChannel(mode, bg, sg);
					mb = BlendChannel(mode, bb, sb);
				}
				else
				{
					BlendNonSeparable(mode, br, bg, bb, sr, sg, sb, out mr, out mg, out mb);
				}

				float ks = 1f - aB;
				float kb = 1f - aS;
				d[o] = Clamp(((s[o] * ks) + (b[o] * kb) + (both * mr)), ao);
				d[o + 1] = Clamp(((s[o + 1] * ks) + (b[o + 1] * kb) + (both * mg)), ao);
				d[o + 2] = Clamp(((s[o + 2] * ks) + (b[o + 2] * kb) + (both * mb)), ao);
				d[o + 3] = ao;
			}
		});
	}

	/// <summary>feColorMatrix: applies a 4×5 row-major matrix to the unpremultiplied colors.</summary>
	public static void ColorMatrix(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, float[] m)
	{
		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;

		// Columns of the matrix (the factors of r, g, b, a) and the offsets.
		var cr = new Vector4(m[0], m[5], m[10], m[15]);
		var cg = new Vector4(m[1], m[6], m[11], m[16]);
		var cb = new Vector4(m[2], m[7], m[12], m[17]);
		var ca = new Vector4(m[3], m[8], m[13], m[18]);
		var ct = new Vector4(m[4], m[9], m[14], m[19]);

		// The result for transparent black, shared by every empty pixel.
		Vector4 zero = Premultiply(Vector4.Clamp(ct, Vector4.Zero, Vector4.One));
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, ColorMatrixRow);

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		void ColorMatrixRow(int y)
		{
			int o = ((y * width) + rect.Left) * 4;
			ReadOnlySpan<Vector4> sv = MemoryMarshal.Cast<float, Vector4>(s.AsSpan(o, rect.Width * 4));
			Span<Vector4> dv = MemoryMarshal.Cast<float, Vector4>(d.AsSpan(o, rect.Width * 4));
			for (int x = 0; x < sv.Length; x++)
			{
				Vector4 c = sv[x];
				float a = c.W;
				if (!(a > 0f))
				{
					dv[x] = zero;
					continue;
				}

				float inv = 1f / a;
				Vector4 v = (cr * (c.X * inv)) + (cg * (c.Y * inv)) + (cb * (c.Z * inv)) + (ca * a) + ct;
				dv[x] = Premultiply(Vector4.Clamp(v, Vector4.Zero, Vector4.One));
			}
		}
	}

	private static Vector4 Premultiply(Vector4 c) => new(c.X * c.W, c.Y * c.W, c.Z * c.W, c.W);

	/// <summary>feComponentTransfer: applies the four transfer functions to the unpremultiplied colors.</summary>
	public static void ComponentTransfer(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, FilterTransferFunction fr, FilterTransferFunction fg, FilterTransferFunction fb, FilterTransferFunction fa)
	{
		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;
		bool ir = fr.IsIdentity;
		bool ig = fg.IsIdentity;
		bool ib = fb.IsIdentity;
		bool ia = fa.IsIdentity;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				float a = Clamp01(s[o + 3]);
				float r = 0f;
				float g = 0f;
				float b = 0f;
				if (a > 0f)
				{
					float inv = 1f / a;
					r = Clamp01(s[o] * inv);
					g = Clamp01(s[o + 1] * inv);
					b = Clamp01(s[o + 2] * inv);
				}

				float na = ia ? a : Clamp01(fa.Evaluate(a));
				d[o] = (ir ? r : Clamp01(fr.Evaluate(r))) * na;
				d[o + 1] = (ig ? g : Clamp01(fg.Evaluate(g))) * na;
				d[o + 2] = (ib ? b : Clamp01(fb.Evaluate(b))) * na;
				d[o + 3] = na;
			}
		});
	}

	/// <summary>Returns the feColorMatrix matrix for type="saturate".</summary>
	public static float[] SaturateMatrix(float s) => new[]
	{
		0.213f + (0.787f * s), 0.715f - (0.715f * s), 0.072f - (0.072f * s), 0f, 0f,
		0.213f - (0.213f * s), 0.715f + (0.285f * s), 0.072f - (0.072f * s), 0f, 0f,
		0.213f - (0.213f * s), 0.715f - (0.715f * s), 0.072f + (0.928f * s), 0f, 0f,
		0f, 0f, 0f, 1f, 0f,
	};

	/// <summary>Returns the feColorMatrix matrix for type="hueRotate" (angle in degrees).</summary>
	public static float[] HueRotateMatrix(float degrees)
	{
		double rad = degrees * Math.PI / 180.0;
		float c = (float)Math.Cos(rad);
		float s = (float)Math.Sin(rad);
		return new[]
		{
			0.213f + (c * 0.787f) - (s * 0.213f), 0.715f - (c * 0.715f) - (s * 0.715f), 0.072f - (c * 0.072f) + (s * 0.928f), 0f, 0f,
			0.213f - (c * 0.213f) + (s * 0.143f), 0.715f + (c * 0.285f) + (s * 0.140f), 0.072f - (c * 0.072f) - (s * 0.283f), 0f, 0f,
			0.213f - (c * 0.213f) - (s * 0.787f), 0.715f - (c * 0.715f) + (s * 0.715f), 0.072f + (c * 0.928f) + (s * 0.072f), 0f, 0f,
			0f, 0f, 0f, 1f, 0f,
		};
	}

	/// <summary>Returns the feColorMatrix matrix for type="luminanceToAlpha".</summary>
	public static float[] LuminanceToAlphaMatrix() => new[]
	{
		0f, 0f, 0f, 0f, 0f,
		0f, 0f, 0f, 0f, 0f,
		0f, 0f, 0f, 0f, 0f,
		0.2126f, 0.7152f, 0.0722f, 0f, 0f,
	};

	/// <summary>Returns the 4×5 identity matrix.</summary>
	public static float[] IdentityMatrix() => new[]
	{
		1f, 0f, 0f, 0f, 0f,
		0f, 1f, 0f, 0f, 0f,
		0f, 0f, 1f, 0f, 0f,
		0f, 0f, 0f, 1f, 0f,
	};

	/// <summary>Clamps every channel inside <paramref name="rect"/> to 0..1 and the colors to at most alpha.</summary>
	public static void ClampPremultiplied(SvgPixelBuffer buffer, Rectangle rect)
	{
		float[] d = buffer.Data;
		int width = buffer.Width;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				float a = Clamp01(d[o + 3]);
				d[o] = Clamp(d[o], a);
				d[o + 1] = Clamp(d[o + 1], a);
				d[o + 2] = Clamp(d[o + 2], a);
				d[o + 3] = a;
			}
		}
	}

	/// <summary>Clamps to 0..1 (NaN gives 0).</summary>
	public static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;

	/// <summary>Euclidean modulo.</summary>
	public static int Mod(int a, int n)
	{
		int r = a % n;
		return r < 0 ? r + n : r;
	}

	private static float Clamp(float v, float max) => v > 0f ? (v < max ? v : max) : 0f;

	private static float Sample(float[] s, int width, int height, int x, int y, int c)
		=> x < 0 || y < 0 || x >= width || y >= height ? 0f : s[(((y * width) + x) * 4) + c];

	private static float BlendChannel(FilterBlendMode mode, float cb, float cs)
	{
		switch (mode)
		{
			case FilterBlendMode.Multiply:
				return cb * cs;
			case FilterBlendMode.Screen:
				return cb + cs - (cb * cs);
			case FilterBlendMode.Overlay:
				return HardLight(cs, cb);
			case FilterBlendMode.Darken:
				return Math.Min(cb, cs);
			case FilterBlendMode.Lighten:
				return Math.Max(cb, cs);
			case FilterBlendMode.ColorDodge:
				return cb <= 0f ? 0f : cs >= 1f ? 1f : Math.Min(1f, cb / (1f - cs));
			case FilterBlendMode.ColorBurn:
				return cb >= 1f ? 1f : cs <= 0f ? 0f : 1f - Math.Min(1f, (1f - cb) / cs);
			case FilterBlendMode.HardLight:
				return HardLight(cb, cs);
			case FilterBlendMode.SoftLight:
				if (cs <= 0.5f)
				{
					return cb - ((1f - (2f * cs)) * cb * (1f - cb));
				}
				else
				{
					float dd = cb <= 0.25f ? ((((16f * cb) - 12f) * cb) + 4f) * cb : (float)Math.Sqrt(cb);
					return cb + (((2f * cs) - 1f) * (dd - cb));
				}

			case FilterBlendMode.Difference:
				return Math.Abs(cb - cs);
			case FilterBlendMode.Exclusion:
				return cb + cs - (2f * cb * cs);
			default:
				return cs;
		}
	}

	private static float HardLight(float cb, float cs)
		=> cs <= 0.5f ? cb * 2f * cs : (cb + ((2f * cs) - 1f)) - (cb * ((2f * cs) - 1f));

	private static void BlendNonSeparable(FilterBlendMode mode, float br, float bg, float bb, float sr, float sg, float sb, out float r, out float g, out float b)
	{
		switch (mode)
		{
			case FilterBlendMode.Hue:
				SetSat(sr, sg, sb, Sat(br, bg, bb), out r, out g, out b);
				SetLum(r, g, b, Lum(br, bg, bb), out r, out g, out b);
				break;
			case FilterBlendMode.Saturation:
				SetSat(br, bg, bb, Sat(sr, sg, sb), out r, out g, out b);
				SetLum(r, g, b, Lum(br, bg, bb), out r, out g, out b);
				break;
			case FilterBlendMode.Color:
				SetLum(sr, sg, sb, Lum(br, bg, bb), out r, out g, out b);
				break;
			default:
				SetLum(br, bg, bb, Lum(sr, sg, sb), out r, out g, out b);
				break;
		}
	}

	private static float Lum(float r, float g, float b) => (0.3f * r) + (0.59f * g) + (0.11f * b);

	private static float Sat(float r, float g, float b) => Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));

	private static void SetLum(float r, float g, float b, float l, out float or, out float og, out float ob)
	{
		float d = l - Lum(r, g, b);
		r += d;
		g += d;
		b += d;

		// ClipColor
		float lum = Lum(r, g, b);
		float n = Math.Min(r, Math.Min(g, b));
		float x = Math.Max(r, Math.Max(g, b));
		if (n < 0f && lum - n > 0f)
		{
			float k = lum / (lum - n);
			r = lum + ((r - lum) * k);
			g = lum + ((g - lum) * k);
			b = lum + ((b - lum) * k);
		}

		if (x > 1f && x - lum > 0f)
		{
			float k = (1f - lum) / (x - lum);
			r = lum + ((r - lum) * k);
			g = lum + ((g - lum) * k);
			b = lum + ((b - lum) * k);
		}

		or = r;
		og = g;
		ob = b;
	}

	private static void SetSat(float r, float g, float b, float s, out float or, out float og, out float ob)
	{
		float max = Math.Max(r, Math.Max(g, b));
		float min = Math.Min(r, Math.Min(g, b));
		float range = max - min;
		if (range <= 0f)
		{
			or = og = ob = 0f;
			return;
		}

		or = (r - min) * s / range;
		og = (g - min) * s / range;
		ob = (b - min) * s / range;
	}
}
