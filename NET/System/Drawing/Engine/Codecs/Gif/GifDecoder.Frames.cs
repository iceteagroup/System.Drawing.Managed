// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Gif;

/// <content>Frame-by-frame (lazy) decoding of animated GIFs.</content>
internal static partial class GifDecoder
{
	/// <summary>
	/// Parses a GIF without decoding its pixels and returns a <see cref="GifFrameSource"/> that decodes a frame only
	/// when it is requested (GDI+ <c>SelectActiveFrame(FrameDimension.Time, i)</c>), with the same presentation as
	/// <see cref="Decode(ReadOnlySpan{byte}, CodecLimits?, out GifMetadata)"/>. The source keeps a reference to
	/// <paramref name="data"/>.
	/// </summary>
	/// <param name="data">The GIF file.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The frame source.</returns>
	/// <exception cref="InvalidDataException">The data is not a decodable GIF or exceeds a limit.</exception>
	public static GifFrameSource Open(ReadOnlyMemory<byte> data, CodecLimits? limits = null)
	{
		GifMetadata metadata = Parse(data.Span, limits ?? CodecLimits.Default, lazy: true);
		return new GifFrameSource(data, metadata);
	}

	/// <summary>The disposal and compositing state of an animation, advanced one frame at a time.</summary>
	/// <remarks>
	/// <para>The canvas starts as the background (GDI+ goldens <c>codecs/gif-anim-offsets</c>: the area outside the first
	/// image shows the opaque logical-screen background colour, the global colour table entry at the background
	/// index). When the first image has a transparent index the background is transparent instead: GDI+ then reports
	/// <see cref="Imaging.ImageFlags.HasAlpha"/> for the animation (golden <c>codecs/gif-still-transparent</c>), and
	/// without it it does not (golden <c>codecs/gif-anim-frames</c>), which this rule keeps consistent. Disposal 2
	/// (restore to background) restores the same background (golden <c>codecs/gif-anim-disposal-background</c>: the
	/// area of the disposed image shows the background colour). Without a global colour table, or with a background
	/// index past it, the background is transparent black. GDI+ parity: unverified (the background of an animation
	/// whose first image is transparent, which follows the documented transparency of GDI+ animations here).</para>
	/// <para>A frame may hold several images (<see cref="GifMetadata.FrameStarts"/>); each image's disposal applies
	/// before the next image, also inside a frame.</para>
	/// </remarks>
	internal sealed class AnimationState
	{
		private readonly GifMetadata metadata;
		private readonly uint[] canvas;
		private readonly uint[] colors = new uint[256];
		private readonly uint background;
		private uint[]? saved;
		private int nextImage;

		/// <summary>Initializes a new instance of the <see cref="AnimationState"/> class at the start of the animation.</summary>
		public AnimationState(GifMetadata metadata)
		{
			this.metadata = metadata;
			this.canvas = new uint[checked(metadata.CanvasWidth * metadata.CanvasHeight)];
			this.background = Background(metadata);
			if (this.background != 0)
			{
				this.canvas.AsSpan().Fill(this.background);
			}
		}

		/// <summary>Gets the index of the next frame <see cref="Advance"/> composites.</summary>
		public int Next { get; private set; }

		/// <summary>Composites the next frame onto the canvas and returns a 32bpp ARGB copy of the canvas.</summary>
		public PixelBuffer Advance(ReadOnlySpan<byte> data, GifLzwDecoder decoder)
		{
			this.Composite(data, decoder);
			int width = this.metadata.CanvasWidth;
			var buffer = new PixelBuffer(width, this.metadata.CanvasHeight, PixelLayout.Format32bppArgb);
			MemoryMarshal.AsBytes(this.canvas.AsSpan()).CopyTo(buffer.Span);
			return buffer;
		}

		/// <summary>Composites the next frame onto the canvas without copying it out.</summary>
		public void Skip(ReadOnlySpan<byte> data, GifLzwDecoder decoder) => this.Composite(data, decoder);

		/// <summary>Returns the background of the canvas as a native-endian ARGB value (see the remarks of the class).</summary>
		private static uint Background(GifMetadata metadata)
		{
			if (metadata.Frames[0].TransparentIndex >= 0 || metadata.GlobalColorTable is not uint[] table || metadata.BackgroundIndex >= table.Length)
			{
				return 0;
			}

			uint argb = table[metadata.BackgroundIndex] | 0xFF000000;
			return BitConverter.IsLittleEndian ? argb : BinaryPrimitives.ReverseEndianness(argb);
		}

		private void Composite(ReadOnlySpan<byte> data, GifLzwDecoder decoder)
		{
			GifMetadata metadata = this.metadata;
			int end = this.Next + 1 < metadata.FrameCount ? metadata.FrameStarts[this.Next + 1] : metadata.Frames.Count;
			while (this.nextImage < end)
			{
				this.CompositeImage(data, decoder, this.nextImage);
				this.nextImage++;
			}

			this.Next++;
		}

		private void CompositeImage(ReadOnlySpan<byte> data, GifLzwDecoder decoder, int index)
		{
			GifMetadata metadata = this.metadata;
			int width = metadata.CanvasWidth;
			int height = metadata.CanvasHeight;
			uint[] canvas = this.canvas;
			GifFrameInfo frame = metadata.Frames[index];

			// Dispose of the previous image (spec section 23, Disposal Method).
			if (index > 0)
			{
				GifFrameInfo previous = metadata.Frames[index - 1];
				if (previous.Disposal == GifDisposal.RestoreToBackground)
				{
					FillRect(canvas, width, height, previous, this.background);
				}
				else if (previous.Disposal == GifDisposal.RestoreToPrevious && this.saved != null)
				{
					this.saved.AsSpan().CopyTo(canvas);
				}
			}

			if (frame.Disposal == GifDisposal.RestoreToPrevious)
			{
				this.saved ??= new uint[canvas.Length];
				canvas.AsSpan().CopyTo(this.saved);
			}

			uint[] colors = this.colors;
			uint[] table = frame.LocalColorTable ?? metadata.GlobalColorTable ?? GifHalftonePalette.CreatePalette();
			colors.AsSpan().Fill(0xFF000000); // GDI+ parity: unverified (indices beyond the colour table).
			table.AsSpan(0, Math.Min(256, table.Length)).CopyTo(colors);
			if (!BitConverter.IsLittleEndian)
			{
				for (int i = 0; i < colors.Length; i++)
				{
					colors[i] = BinaryPrimitives.ReverseEndianness(colors[i]);
				}
			}

			int transparent = frame.TransparentIndex;
			byte[] indices = DecodeIndices(data, frame, decoder, width, height, out int produced);
			try
			{
				ForEachRow(frame, produced, width, height, (sourceStart, count, x, y) =>
				{
					ReadOnlySpan<byte> source = indices.AsSpan(sourceStart, count);
					Span<uint> target = canvas.AsSpan((y * width) + x, count);
					if (transparent < 0)
					{
						for (int i = 0; i < source.Length; i++)
						{
							target[i] = colors[source[i]];
						}
					}
					else
					{
						for (int i = 0; i < source.Length; i++)
						{
							byte index = source[i];
							if (index != transparent)
							{
								target[i] = colors[index];
							}
						}
					}
				});
			}
			finally
			{
				LargeArrayPool<byte>.Return(indices);
			}
		}
	}
}

/// <summary>
/// The frames of a GIF, decoded on demand. A single-image GIF gives its 8bpp indexed frame; an animation gives one
/// 32bpp ARGB canvas per frame, composited with the disposal methods (see <see cref="GifDecoder"/>). Requesting the
/// frames in order costs one frame decode each; going back restarts from the first frame. Only the composition
/// canvas is kept between calls (no frame cache). Not thread-safe.
/// </summary>
internal sealed class GifFrameSource
{
	private readonly ReadOnlyMemory<byte> data;
	private readonly GifLzwDecoder decoder = new();
	private GifDecoder.AnimationState? state;

	/// <summary>Initializes a new instance of the <see cref="GifFrameSource"/> class.</summary>
	internal GifFrameSource(ReadOnlyMemory<byte> data, GifMetadata metadata)
	{
		this.data = data;
		this.Metadata = metadata;
		var header = new DecodedImage { RawFormat = GifConstants.RawFormatGuid };
		GifDecoder.AddProperties(metadata, header);
		this.Properties = header.Properties;
	}

	/// <summary>Gets the parsed structure of the file.</summary>
	public GifMetadata Metadata { get; }

	/// <summary>Gets the number of frames (<see cref="GifMetadata.FrameCount"/>).</summary>
	public int FrameCount => this.Metadata.FrameCount;

	/// <summary>Gets the width of every frame (the canvas).</summary>
	public int Width => this.Metadata.CanvasWidth;

	/// <summary>Gets the height of every frame (the canvas).</summary>
	public int Height => this.Metadata.CanvasHeight;

	/// <summary>Gets the GDI+ property items of the file (frame delays, loop count, palettes).</summary>
	public List<PropertyEntry> Properties { get; }

	/// <summary>Gets the animation loop count (0 = forever) for an animation, or <c>null</c> for a single image.</summary>
	public int? LoopCount => this.FrameCount > 1 ? this.Metadata.LoopCount ?? 1 : null;

	/// <summary>Decodes frame <paramref name="index"/> into a new buffer the caller owns.</summary>
	/// <param name="index">The frame index, 0 to <see cref="FrameCount"/> - 1.</param>
	/// <returns>The frame.</returns>
	public PixelBuffer DecodeFrame(int index)
	{
		if ((uint)index >= (uint)this.FrameCount)
		{
			throw new ArgumentOutOfRangeException(nameof(index));
		}

		ReadOnlySpan<byte> span = this.data.Span;
		if (this.Metadata.Frames.Count == 1)
		{
			return GifDecoder.DecodeSingle(span, this.Metadata, this.decoder).Pixels;
		}

		if (this.state == null || this.state.Next > index)
		{
			this.state = new GifDecoder.AnimationState(this.Metadata);
		}

		while (this.state.Next < index)
		{
			this.state.Skip(span, this.decoder);
		}

		return this.state.Advance(span, this.decoder);
	}
}
