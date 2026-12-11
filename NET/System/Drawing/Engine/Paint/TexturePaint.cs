// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A texture brush (GDI+ <c>TextureBrush</c>) bound to a world-to-device transform, a pixel offset and an
/// interpolation mode. Create it with <see cref="TextureDescription.CreatePaint"/>.
/// </summary>
/// <remarks>
/// <para>
/// Sampling: the device pixel (x, y) samples brush space at the image of its centre (x + offset, y + offset).
/// Nearest neighbour takes the texel containing that point; bilinear interpolates the four texels around it (texel
/// centres at i + 0.5). Texture brushes have no interpolation mode of their own: GDI+ samples them with the Graphics
/// <c>InterpolationMode</c>, so the coordinator passes it. NearestNeighbor samples the nearest texel; every other mode
/// samples bilinearly. GDI+ parity: unverified (that the Graphics interpolation mode applies to texture brushes; and
/// Bicubic/HighQualityBicubic, approximated by bilinear here).
/// </para>
/// <para>
/// When the brush-to-device mapping is a translation by whole pixels (the usual case of an untransformed brush) every
/// pixel is exactly one texel and the texels are copied, whatever the interpolation mode and pixel offset: GDI+ draws
/// an untransformed texture crisp in both pixel offset modes. GDI+ parity: unverified (copy rule for fractional
/// translations, which here sample as described above).
/// </para>
/// <para>
/// Wrap: Tile repeats the texture, the flip modes mirror every other tile in x, y or both, and Clamp paints only the
/// single tile at the brush origin (transparent elsewhere; bilinear sampling fades to transparent across its edge).
/// </para>
/// </remarks>
internal sealed class TexturePaint : IPaintSource
{
	private uint[] texels = Array.Empty<uint>();

	// A palette texture: one byte per texel and 256 premultiplied colours (texels is then empty).
	private byte[]? indices;
	private uint[] palette = Array.Empty<uint>();
	private int width;
	private int height;
	private bool flipX;
	private bool flipY;
	private bool clamp;
	private bool bilinear;
	private PaintAffine toBrush;
	private double offset;
	private bool valid;

	// Integer translation fast path: texel = pixel + (shiftX, shiftY).
	private bool copy;
	private long shiftX;
	private long shiftY;

	/// <summary>Initializes a new instance of the <see cref="TexturePaint"/> class.</summary>
	public TexturePaint(TextureDescription description, Matrix3x2 worldToDevice, float pixelOffset, PaintInterpolationMode interpolation)
		=> this.Set(description, worldToDevice, pixelOffset, interpolation);

	/// <summary>Initializes a new instance of the <see cref="TexturePaint"/> class to be given a texture with
	/// <see cref="Set"/>.</summary>
	public TexturePaint()
	{
	}

	/// <summary>
	/// Makes this instance the paint of one fill, as the constructor does: a graphics keeps one instance for all its
	/// texture fills (thousands per frame for tiled or strip drawing) instead of making one per fill.
	/// </summary>
	public void Set(TextureDescription description, Matrix3x2 worldToDevice, float pixelOffset, PaintInterpolationMode interpolation)
	{
		Arguments.ThrowIfNull(description);
		PaintMath.ValidatePixelOffset(pixelOffset);
		this.texels = description.DirectTexels ?? Array.Empty<uint>();
		this.indices = description.Indices;
		this.palette = description.Palette ?? Array.Empty<uint>();
		this.width = description.Width;
		this.height = description.Height;
		this.flipX = description.WrapMode is PaintWrapMode.TileFlipX or PaintWrapMode.TileFlipXY;
		this.flipY = description.WrapMode is PaintWrapMode.TileFlipY or PaintWrapMode.TileFlipXY;
		this.clamp = description.WrapMode == PaintWrapMode.Clamp;
		this.bilinear = interpolation != PaintInterpolationMode.NearestNeighbor;
		this.offset = pixelOffset;
		this.IsOpaque = description.IsTextureOpaque && !this.clamp;

		PaintAffine toDevice = PaintAffine.From(description.Transform).Then(PaintAffine.From(worldToDevice));
		this.valid = toDevice.TryInvert(out this.toBrush);
		this.copy = false;
		this.shiftX = 0;
		this.shiftY = 0;
		if (this.valid && this.toBrush.M11 == 1 && this.toBrush.M12 == 0 && this.toBrush.M21 == 0 && this.toBrush.M22 == 1)
		{
			// Device pixel centre x + offset maps to x + offset + Dx; a whole-pixel translation leaves every pixel on
			// one texel. Snap within a small tolerance (float matrices).
			double sx = Math.Round(this.toBrush.Dx);
			double sy = Math.Round(this.toBrush.Dy);
			if (Math.Abs(this.toBrush.Dx - sx) < 1e-4 && Math.Abs(this.toBrush.Dy - sy) < 1e-4
				&& Math.Abs(sx) < 1e15 && Math.Abs(sy) < 1e15)
			{
				this.copy = true;
				this.shiftX = (long)sx;
				this.shiftY = (long)sy;
			}
		}
	}

	/// <inheritdoc/>
	public bool IsOpaque { get; private set; }

	/// <inheritdoc/>
	public void GetSpan(int x, int y, Span<uint> destination)
	{
		if (!this.valid)
		{
			destination.Clear();
		}
		else if (this.indices is not null)
		{
			this.IndexedSpan(x, y, destination);
		}
		else if (this.copy)
		{
			this.CopySpan(x, y, destination);
		}
		else if (this.bilinear)
		{
			this.BilinearSpan(x, y, destination);
		}
		else
		{
			this.NearestSpan(x, y, destination);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void CopySpan(int x, int y, Span<uint> destination)
	{
		int ty = PaintMath.WrapIndex(y + this.shiftY, this.height, this.flipY, this.clamp);
		if (ty < 0)
		{
			destination.Clear();
			return;
		}

		ReadOnlySpan<uint> row = this.texels.AsSpan(ty * this.width, this.width);
		long tx = x + this.shiftX;
		if (!this.flipX && !this.clamp)
		{
			// Runs of whole rows.
			int start = PaintMath.WrapIndex(tx, this.width, false, false);
			int i = 0;
			while (i < destination.Length)
			{
				int n = Math.Min(this.width - start, destination.Length - i);
				row.Slice(start, n).CopyTo(destination[i..]);
				i += n;
				start = 0;
			}

			return;
		}

		for (int i = 0; i < destination.Length; i++)
		{
			int ix = PaintMath.WrapIndex(tx + i, this.width, this.flipX, this.clamp);
			destination[i] = ix < 0 ? 0 : row[ix];
		}
	}

	// A palette texture: the same texels as CopySpan, NearestSpan and BilinearSpan take, each looked up in the palette.
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void IndexedSpan(int x, int y, Span<uint> destination)
	{
		byte[] tex = this.indices!;
		ref uint colors = ref ArrayCompat.GetDataReference(this.palette);
		int w = this.width, h = this.height;
		if (this.copy)
		{
			int ty = PaintMath.WrapIndex(y + this.shiftY, h, this.flipY, this.clamp);
			if (ty < 0)
			{
				destination.Clear();
				return;
			}

			ReadOnlySpan<byte> row = tex.AsSpan(ty * w, w);
			long tx = x + this.shiftX;
			if (!this.flipX && !this.clamp)
			{
				int at = PaintMath.WrapIndex(tx, w, false, false);
				for (int i = 0; i < destination.Length; i++)
				{
					destination[i] = Unsafe.Add(ref colors, row[at]);
					if (++at == w)
					{
						at = 0;
					}
				}

				return;
			}

			for (int i = 0; i < destination.Length; i++)
			{
				int ix = PaintMath.WrapIndex(tx + i, w, this.flipX, this.clamp);
				destination[i] = ix < 0 ? 0 : Unsafe.Add(ref colors, row[ix]);
			}

			return;
		}

		PaintAffine m = this.toBrush;
		double px = x + this.offset;
		double py = y + this.offset;
		if (!this.bilinear)
		{
			double bx = m.X(px, py) + 0.5 - this.offset;
			double by = m.Y(px, py) + 0.5 - this.offset;
			if (this.clamp)
			{
				for (int i = 0; i < destination.Length; i++)
				{
					destination[i] = this.Texel(Floor(bx + (m.M11 * i)), Floor(by + (m.M12 * i)));
				}

				return;
			}

			double periodX = this.flipX ? 2.0 * w : w;
			double periodY = this.flipY ? 2.0 * h : h;
			double stepX = Mod(m.M11, periodX);
			double stepY = Mod(m.M12, periodY);
			double u = 0, v = 0;
			for (int i = 0; i < destination.Length; i++)
			{
				if ((i & 255) == 0)
				{
					u = Mod(bx + (m.M11 * i), periodX);
					v = Mod(by + (m.M12 * i), periodY);
				}

				int ix = Math.Min((int)u, (int)periodX - 1);
				int iy = Math.Min((int)v, (int)periodY - 1);
				ix = ix >= w ? (2 * w) - 1 - ix : ix;
				iy = iy >= h ? (2 * h) - 1 - iy : iy;
				destination[i] = Unsafe.Add(ref colors, tex[(iy * w) + ix]);
				u += stepX;
				if (u >= periodX)
				{
					u -= periodX;
				}

				v += stepY;
				if (v >= periodY)
				{
					v -= periodY;
				}
			}

			return;
		}

		{
			double bx = m.X(px, py) - this.offset;
			double by = m.Y(px, py) - this.offset;
			if (this.clamp)
			{
				for (int i = 0; i < destination.Length; i++)
				{
					double sx = bx + (m.M11 * i);
					double sy = by + (m.M12 * i);
					long x0 = Floor(sx);
					long y0 = Floor(sy);
					uint fx = Weight(sx - x0);
					uint fy = Weight(sy - y0);
					destination[i] = Lerp(Lerp(this.Texel(x0, y0), this.Texel(x0 + 1, y0), fx), Lerp(this.Texel(x0, y0 + 1), this.Texel(x0 + 1, y0 + 1), fx), fy);
				}

				return;
			}

			int periodX = this.flipX ? 2 * w : w;
			int periodY = this.flipY ? 2 * h : h;
			double stepX = Mod(m.M11, periodX);
			double stepY = Mod(m.M12, periodY);
			double u = 0, v = 0;
			for (int i = 0; i < destination.Length; i++)
			{
				if ((i & 255) == 0)
				{
					u = Mod(bx + (m.M11 * i), periodX);
					v = Mod(by + (m.M12 * i), periodY);
				}

				int x0 = Math.Min((int)u, periodX - 1);
				int y0 = Math.Min((int)v, periodY - 1);
				uint fx = Weight(u - x0);
				uint fy = Weight(v - y0);
				int x1 = x0 + 1 == periodX ? 0 : x0 + 1;
				int y1 = y0 + 1 == periodY ? 0 : y0 + 1;
				x0 = x0 >= w ? (2 * w) - 1 - x0 : x0;
				x1 = x1 >= w ? (2 * w) - 1 - x1 : x1;
				int r0 = (y0 >= h ? (2 * h) - 1 - y0 : y0) * w;
				int r1 = (y1 >= h ? (2 * h) - 1 - y1 : y1) * w;
				destination[i] = Lerp(
					Lerp(Unsafe.Add(ref colors, tex[r0 + x0]), Unsafe.Add(ref colors, tex[r0 + x1]), fx),
					Lerp(Unsafe.Add(ref colors, tex[r1 + x0]), Unsafe.Add(ref colors, tex[r1 + x1]), fx),
					fy);
				u += stepX;
				if (u >= periodX)
				{
					u -= periodX;
				}

				v += stepY;
				if (v >= periodY)
				{
					v -= periodY;
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void NearestSpan(int x, int y, Span<uint> destination)
	{
		PaintAffine m = this.toBrush;
		double px = x + this.offset;
		double py = y + this.offset;

		// Texel i has its centre at i + offset, like the device pixels (GDI+ goldens: with the default pixel offset
		// mode a texture scaled 5 times has texel 0 centred on device pixel 0).
		double bx = m.X(px, py) + 0.5 - this.offset;
		double by = m.Y(px, py) + 0.5 - this.offset;
		if (this.clamp)
		{
			for (int i = 0; i < destination.Length; i++)
			{
				destination[i] = this.Texel(Floor(bx + (m.M11 * i)), Floor(by + (m.M12 * i)));
			}

			return;
		}

		// Tiling: step the coordinates inside one wrap period (a tile, or two when mirroring) instead of reducing
		// every texel index with a division; resynchronised every 256 pixels.
		int w = this.width, h = this.height;
		double periodX = this.flipX ? 2.0 * w : w;
		double periodY = this.flipY ? 2.0 * h : h;
		double stepX = Mod(m.M11, periodX);
		double stepY = Mod(m.M12, periodY);
		uint[] tex = this.texels;
		double u = 0, v = 0;
		for (int i = 0; i < destination.Length; i++)
		{
			if ((i & 255) == 0)
			{
				u = Mod(bx + (m.M11 * i), periodX);
				v = Mod(by + (m.M12 * i), periodY);
			}

			int ix = Math.Min((int)u, (int)periodX - 1);
			int iy = Math.Min((int)v, (int)periodY - 1);
			ix = ix >= w ? (2 * w) - 1 - ix : ix;
			iy = iy >= h ? (2 * h) - 1 - iy : iy;
			destination[i] = tex[(iy * w) + ix];
			u += stepX;
			if (u >= periodX)
			{
				u -= periodX;
			}

			v += stepY;
			if (v >= periodY)
			{
				v -= periodY;
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void BilinearSpan(int x, int y, Span<uint> destination)
	{
		PaintAffine m = this.toBrush;
		double px = x + this.offset;
		double py = y + this.offset;
		double bx = m.X(px, py) - this.offset;
		double by = m.Y(px, py) - this.offset;
		if (this.clamp)
		{
			for (int i = 0; i < destination.Length; i++)
			{
				double sx = bx + (m.M11 * i);
				double sy = by + (m.M12 * i);
				long x0 = Floor(sx);
				long y0 = Floor(sy);
				uint fx = Weight(sx - x0);
				uint fy = Weight(sy - y0);
				uint c00 = this.Texel(x0, y0);
				uint c10 = this.Texel(x0 + 1, y0);
				uint c01 = this.Texel(x0, y0 + 1);
				uint c11 = this.Texel(x0 + 1, y0 + 1);
				destination[i] = Lerp(Lerp(c00, c10, fx), Lerp(c01, c11, fx), fy);
			}

			return;
		}

		int w = this.width, h = this.height;
		int periodX = this.flipX ? 2 * w : w;
		int periodY = this.flipY ? 2 * h : h;
		double stepX = Mod(m.M11, periodX);
		double stepY = Mod(m.M12, periodY);
		uint[] tex = this.texels;
		double u = 0, v = 0;
		for (int i = 0; i < destination.Length; i++)
		{
			if ((i & 255) == 0)
			{
				u = Mod(bx + (m.M11 * i), periodX);
				v = Mod(by + (m.M12 * i), periodY);
			}

			int x0 = Math.Min((int)u, periodX - 1);
			int y0 = Math.Min((int)v, periodY - 1);
			uint fx = Weight(u - x0);
			uint fy = Weight(v - y0);
			int x1 = x0 + 1 == periodX ? 0 : x0 + 1;
			int y1 = y0 + 1 == periodY ? 0 : y0 + 1;
			x0 = x0 >= w ? (2 * w) - 1 - x0 : x0;
			x1 = x1 >= w ? (2 * w) - 1 - x1 : x1;
			int r0 = (y0 >= h ? (2 * h) - 1 - y0 : y0) * w;
			int r1 = (y1 >= h ? (2 * h) - 1 - y1 : y1) * w;
			destination[i] = Lerp(Lerp(tex[r0 + x0], tex[r0 + x1], fx), Lerp(tex[r1 + x0], tex[r1 + x1], fx), fy);
			u += stepX;
			if (u >= periodX)
			{
				u -= periodX;
			}

			v += stepY;
			if (v >= periodY)
			{
				v -= periodY;
			}
		}
	}

	// value mod period in [0, period); non-finite values give 0.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static double Mod(double value, double period)
	{
		double r = value - (Math.Floor(value / period) * period);
		return r >= 0 && r < period ? r : (r >= period ? (r - period < period && r - period >= 0 ? r - period : 0) : 0);
	}

	// A bilinear weight in [0, 256].
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Weight(double fraction) => (uint)MathCompat.Clamp((int)((fraction * 256) + 0.5), 0, 256);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private uint Texel(long tx, long ty)
	{
		int ix = PaintMath.WrapIndex(tx, this.width, this.flipX, this.clamp);
		int iy = PaintMath.WrapIndex(ty, this.height, this.flipY, this.clamp);
		if (ix < 0 || iy < 0)
		{
			return 0;
		}

		return this.indices is { } palettized ? this.palette[palettized[(iy * this.width) + ix]] : this.texels[(iy * this.width) + ix];
	}

	// Floors to a long, saturating far outside the representable range (the wrap then gives some texel or Clamp's
	// transparent: such coordinates only come from extreme transforms).
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static long Floor(double v)
	{
		double f = Math.Floor(v);
		return f >= 9.2e18 ? long.MaxValue / 2 : f <= -9.2e18 ? long.MinValue / 2 : double.IsNaN(f) ? 0 : (long)f;
	}

	// Interpolates two premultiplied colours channel-wise with a weight w in [0, 256] for b.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Lerp(uint a, uint b, uint w)
	{
		if (w == 0 || a == b)
		{
			return a;
		}

		if (w >= 256)
		{
			return b;
		}

		uint iw = 256 - w;
		uint rb = ((((a & 0x00FF00FFu) * iw) + ((b & 0x00FF00FFu) * w) + 0x00800080u) >> 8) & 0x00FF00FFu;
		uint ag = (((((a >> 8) & 0x00FF00FFu) * iw) + (((b >> 8) & 0x00FF00FFu) * w) + 0x00800080u) >> 8) & 0x00FF00FFu;
		return rb | (ag << 8);
	}
}
