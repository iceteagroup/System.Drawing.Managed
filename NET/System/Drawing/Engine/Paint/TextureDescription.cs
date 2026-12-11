// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// The engine description of a GDI+ <c>TextureBrush</c>: a copy of the source image (or of a rectangle of it) as
/// premultiplied ARGB, a wrap mode and a transform. Create the paint source for a fill with <see cref="CreatePaint"/>.
/// </summary>
/// <remarks>
/// <para>
/// In brush space texel (i, j) covers the unit square [i, i + 1) x [j, j + 1); tile (0, 0) has its top-left corner at
/// the brush origin. The brush transform, then the world-to-device transform, map brush space to the device.
/// </para>
/// <para>
/// GDI+ copies the image when the brush is created (later changes to the bitmap do not affect the brush), so the
/// texels are copied here; the colour adjuster (image attributes) is applied to that copy.
/// </para>
/// </remarks>
internal sealed class TextureDescription
{
	private PaintWrapMode wrapMode = PaintWrapMode.Tile;
	private Matrix3x2 transform = Matrix3x2.Identity;

	/// <summary>Initializes a new instance of the <see cref="TextureDescription"/> class.</summary>
	/// <param name="source">The image; 32bpp PArgb, Argb or Rgb (other layouts arrive with stream P's conversions).</param>
	/// <param name="sourceRectangle">The part of the image to use; <c>null</c> for the whole image.</param>
	/// <param name="adjuster">Optional colour adjustment (image attributes).</param>
	/// <exception cref="OutOfMemoryException">
	/// The rectangle is empty or not inside the image (what GDI+ returns; GDI+ parity: unverified for partially
	/// overlapping rectangles).
	/// </exception>
	/// <exception cref="NotSupportedException">The pixel layout is not one of the 32bpp layouts yet.</exception>
	public TextureDescription(PixelBuffer source, Rectangle? sourceRectangle = null, ITextureColorAdjuster? adjuster = null)
	{
		Arguments.ThrowIfNull(source);
		Rectangle rect = sourceRectangle ?? new Rectangle(0, 0, source.Width, source.Height);
		if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0
			|| (long)rect.X + rect.Width > source.Width || (long)rect.Y + rect.Height > source.Height)
		{
			throw new OutOfMemoryException();
		}

		PixelLayout layout = source.Layout;
		long count = (long)rect.Width * rect.Height;
		if (count > ArrayCompat.MaxLength)
		{
			throw new OutOfMemoryException();
		}

		if (layout == PixelLayout.Format8bppIndexed && adjuster is null && source.Palette is not null)
		{
			// A palette image stays one byte per texel, with its (premultiplied) palette: a quarter of the memory
			// of 32-bit texels, which matters when many brushes are made from recoloured copies of one picture.
			byte[] indices = new byte[count];
			for (int y = 0; y < rect.Height; y++)
			{
				source.Row(rect.Y + y).Slice(rect.X, rect.Width).CopyTo(indices.AsSpan(y * rect.Width, rect.Width));
			}

			// The colour of every index, exactly as the conversion of the image to ARGB gives it.
			Span<byte> every = stackalloc byte[256];
			for (int i = 0; i < 256; i++)
			{
				every[i] = (byte)i;
			}

			uint[] colors = new uint[256];
			PixelConverter.ToArgb(layout, every, 0, source.PaletteSpan, colors);
			Span<bool> used = stackalloc bool[256];
			used.Clear();
			for (int i = 0; i < indices.Length; i++)
			{
				used[indices[i]] = true;
			}

			bool allOpaque = true;
			for (int i = 0; i < 256; i++)
			{
				colors[i] = PaintColor.Premultiply(colors[i]);
				allOpaque &= !used[i] || colors[i] >= 0xFF000000u;
			}

			this.Indices = indices;
			this.Palette = colors;
			this.Width = rect.Width;
			this.Height = rect.Height;
			this.IsTextureOpaque = allOpaque;
			return;
		}

		uint[] texels = new uint[count];
		bool direct = layout is PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb or PixelLayout.Format32bppRgb;
		for (int y = 0; y < rect.Height; y++)
		{
			if (direct)
			{
				ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(source.Row(rect.Y + y)).Slice(rect.X, rect.Width);
				row.CopyTo(texels.AsSpan(y * rect.Width, rect.Width));
			}
			else
			{
				// Other layouts (indexed, 16, 24, 48 and 64 bpp) are read as straight ARGB.
				PixelConverter.ToArgb(layout, source.Row(rect.Y + y), rect.X, source.PaletteSpan, texels.AsSpan(y * rect.Width, rect.Width));
			}
		}

		if (direct && !BitConverter.IsLittleEndian)
		{
			for (int i = 0; i < texels.Length; i++)
			{
				texels[i] = Buffers.Binary.BinaryPrimitives.ReverseEndianness(texels[i]);
			}
		}

		// To straight ARGB when adjusting, then premultiplied.
		bool premultiplied = layout == PixelLayout.Format32bppPArgb;
		if (layout == PixelLayout.Format32bppRgb)
		{
			for (int i = 0; i < texels.Length; i++)
			{
				texels[i] |= 0xFF000000u;
			}
		}

		if (adjuster is not null)
		{
			if (premultiplied)
			{
				for (int i = 0; i < texels.Length; i++)
				{
					texels[i] = PaintColor.Unpremultiply(texels[i]);
				}
			}

			adjuster.Adjust(texels, rect.Width, rect.Height);
			premultiplied = false;
		}

		bool opaque = true;
		for (int i = 0; i < texels.Length; i++)
		{
			uint t = premultiplied ? texels[i] : PaintColor.Premultiply(texels[i]);
			texels[i] = t;
			opaque &= t >= 0xFF000000u;
		}

		this.DirectTexels = texels;
		this.Width = rect.Width;
		this.Height = rect.Height;
		this.IsTextureOpaque = opaque;
	}

	/// <summary>Initializes a new instance of the <see cref="TextureDescription"/> class.</summary>
	/// <remarks>
	/// Copies <paramref name="other"/>: the wrap mode and the transform are copied, the (read-only) texels are shared.
	/// A copy can be configured and used on another thread while the original is in use.
	/// </remarks>
	/// <param name="other">The description to copy.</param>
	public TextureDescription(TextureDescription other)
	{
		Arguments.ThrowIfNull(other);
		this.DirectTexels = other.DirectTexels;
		this.Indices = other.Indices;
		this.Palette = other.Palette;
		this.Width = other.Width;
		this.Height = other.Height;
		this.IsTextureOpaque = other.IsTextureOpaque;
		this.wrapMode = other.wrapMode;
		this.transform = other.transform;
	}

	/// <summary>Gets the texture width in texels.</summary>
	public int Width { get; }

	/// <summary>Gets the texture height in texels.</summary>
	public int Height { get; }

	/// <summary>Gets or sets the wrap mode (Tile by default).</summary>
	/// <exception cref="ArgumentException">The value is not a wrap mode.</exception>
	public PaintWrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			PaintMath.ValidateWrapMode(value, nameof(value));
			this.wrapMode = value;
		}
	}

	/// <summary>Gets or sets the brush transform (identity by default).</summary>
	/// <exception cref="ArgumentException">The matrix is not invertible or not finite.</exception>
	public Matrix3x2 Transform
	{
		get => this.transform;
		set
		{
			PaintMath.ValidateBrushTransform(value, nameof(value));
			this.transform = value;
		}
	}

	/// <summary>Gets the premultiplied texels, row by row (made from the indices of a palette texture on every
	/// call: use <see cref="DirectTexels"/>, or <see cref="Indices"/> and <see cref="Palette"/>, to draw).</summary>
	internal uint[] Texels
	{
		get
		{
			if (this.DirectTexels is { } direct)
			{
				return direct;
			}

			byte[] indices = this.Indices!;
			uint[] palette = this.Palette!;
			uint[] texels = new uint[indices.Length];
			for (int i = 0; i < texels.Length; i++)
			{
				texels[i] = palette[indices[i]];
			}

			return texels;
		}
	}

	/// <summary>Gets the premultiplied texels, row by row; <c>null</c> for a palette texture.</summary>
	internal uint[]? DirectTexels { get; }

	/// <summary>Gets the palette indices of a palette texture, row by row; <c>null</c> otherwise.</summary>
	internal byte[]? Indices { get; }

	/// <summary>Gets the 256 premultiplied colours of a palette texture; <c>null</c> otherwise.</summary>
	internal uint[]? Palette { get; }

	/// <summary>Gets a value indicating whether every texel is opaque.</summary>
	internal bool IsTextureOpaque { get; }

	/// <summary>Creates the paint source for one fill.</summary>
	/// <param name="worldToDevice">The Graphics world-to-device transform.</param>
	/// <param name="pixelOffset">0 for PixelOffsetMode None/HighSpeed/Default, 0.5 for Half/HighQuality.</param>
	/// <param name="interpolation">The Graphics interpolation mode (see <see cref="TexturePaint"/>).</param>
	public TexturePaint CreatePaint(Matrix3x2 worldToDevice, float pixelOffset, PaintInterpolationMode interpolation = PaintInterpolationMode.Bilinear)
		=> new(this, worldToDevice, pixelOffset, interpolation);
}
