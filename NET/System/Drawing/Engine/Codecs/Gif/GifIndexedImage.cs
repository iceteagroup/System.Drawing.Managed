// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>An image reduced to colour indices and a palette of at most 256 entries, ready for LZW compression.</summary>
internal sealed class GifIndexedImage
{
	/// <summary>Initializes a new instance of the <see cref="GifIndexedImage"/> class.</summary>
	public GifIndexedImage(int width, int height, byte[] indices, uint[] palette, int transparentIndex)
	{
		this.Width = width;
		this.Height = height;
		this.Indices = indices;
		this.Palette = palette;
		this.TransparentIndex = transparentIndex;
	}

	/// <summary>Gets the width.</summary>
	public int Width { get; }

	/// <summary>Gets the height.</summary>
	public int Height { get; }

	/// <summary>Gets the indices, row by row without padding.</summary>
	public byte[] Indices { get; }

	/// <summary>Gets the palette (ARGB; at least one, at most 256 entries).</summary>
	public uint[] Palette { get; }

	/// <summary>Gets the transparent index, or -1.</summary>
	public int TransparentIndex { get; }
}
