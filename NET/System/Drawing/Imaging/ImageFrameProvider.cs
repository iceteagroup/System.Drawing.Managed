// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// The frames of a multi-frame image (GIF or PNG animation, TIFF pages), decoded on demand by
/// <see cref="Image.SelectActiveFrame(FrameDimension, int)"/>. Each call returns a new buffer the image owns, so
/// changes made to a frame are lost when another frame is selected, as with GDI+.
/// </summary>
internal abstract class ImageFrameProvider
{
	/// <summary>Gets the number of frames.</summary>
	public abstract int Count { get; }

	/// <summary>Gets the frame dimension (<see cref="FrameDimension.Time"/> or <see cref="FrameDimension.Page"/>).</summary>
	public abstract Guid Dimension { get; }

	/// <summary>Decodes frame <paramref name="index"/>.</summary>
	/// <param name="index">The frame index.</param>
	/// <returns>A new buffer.</returns>
	public abstract PixelBuffer Decode(int index);

	/// <summary>Returns the property items of frame <paramref name="index"/> when they differ per frame (TIFF pages), else <see langword="null"/>.</summary>
	/// <param name="index">The frame index.</param>
	/// <returns>The property items, or <see langword="null"/> when the image keeps one set.</returns>
	public virtual List<PropertyEntry>? GetProperties(int index) => null;
}

/// <summary>The pages of a TIFF file, decoded lazily by the engine's <see cref="TiffFile"/>, with per-page property items.</summary>
internal sealed class TiffFrameProvider : ImageFrameProvider
{
	private readonly TiffFile file;
	private readonly object sync = new();

	/// <summary>Initializes a new instance of the <see cref="TiffFrameProvider"/> class.</summary>
	/// <param name="file">The opened file.</param>
	public TiffFrameProvider(TiffFile file) => this.file = file;

	/// <inheritdoc/>
	public override int Count => this.file.PageCount;

	/// <inheritdoc/>
	public override Guid Dimension => FrameDimension.Page.Guid;

	/// <inheritdoc/>
	public override PixelBuffer Decode(int index)
	{
		lock (this.sync)
		{
			return this.file.DecodePage(index);
		}
	}

	/// <inheritdoc/>
	public override List<PropertyEntry>? GetProperties(int index)
	{
		lock (this.sync)
		{
			return this.file.GetProperties(index);
		}
	}
}

/// <summary>The frames of an animated GIF, composited lazily by the engine's <see cref="GifFrameSource"/>.</summary>
internal sealed class GifFrameProvider : ImageFrameProvider
{
	private readonly GifFrameSource source;
	private readonly object sync = new();

	/// <summary>Initializes a new instance of the <see cref="GifFrameProvider"/> class.</summary>
	/// <param name="source">The engine frame source.</param>
	public GifFrameProvider(GifFrameSource source) => this.source = source;

	/// <inheritdoc/>
	public override int Count => this.source.FrameCount;

	/// <inheritdoc/>
	public override Guid Dimension => FrameDimension.Time.Guid;

	/// <inheritdoc/>
	public override PixelBuffer Decode(int index)
	{
		lock (this.sync)
		{
			return this.source.DecodeFrame(index);
		}
	}
}

/// <summary>The frames of an animated PNG, composited lazily by the engine's <see cref="PngFrameSource"/>.</summary>
internal sealed class PngFrameProvider : ImageFrameProvider
{
	private readonly PngFrameSource source;
	private readonly object sync = new();

	/// <summary>Initializes a new instance of the <see cref="PngFrameProvider"/> class.</summary>
	/// <param name="source">The engine frame source.</param>
	public PngFrameProvider(PngFrameSource source) => this.source = source;

	/// <inheritdoc/>
	public override int Count => this.source.FrameCount;

	/// <inheritdoc/>
	public override Guid Dimension => FrameDimension.Time.Guid;

	/// <inheritdoc/>
	public override PixelBuffer Decode(int index)
	{
		lock (this.sync)
		{
			return this.source.DecodeFrame(index);
		}
	}
}

/// <summary>Frames that are already decoded (WebP animations, multi-image ICO); each request gets a copy.</summary>
internal sealed class BufferFrameProvider : ImageFrameProvider
{
	private readonly IReadOnlyList<PixelBuffer> frames;
	private readonly Guid dimension;

	/// <summary>Initializes a new instance of the <see cref="BufferFrameProvider"/> class.</summary>
	/// <param name="frames">The frames.</param>
	/// <param name="dimension">The frame dimension.</param>
	public BufferFrameProvider(IReadOnlyList<PixelBuffer> frames, Guid dimension)
	{
		this.frames = frames;
		this.dimension = dimension;
	}

	/// <inheritdoc/>
	public override int Count => this.frames.Count;

	/// <inheritdoc/>
	public override Guid Dimension => this.dimension;

	/// <summary>Gets the delays of an animation in milliseconds, which are finer than the 1/100 s of its property item, or <see langword="null"/>.</summary>
	public int[]? DelaysMilliseconds { get; init; }

	/// <inheritdoc/>
	public override PixelBuffer Decode(int index) => this.frames[index].Clone();

	/// <summary>Converts the colors of the frames in place (see <see cref="ColorManagement"/>).</summary>
	/// <param name="transform">The transform.</param>
	/// <param name="converted">A frame converted already (the first frame of the image, which is also in the list), or <see langword="null"/>.</param>
	public void Apply(Engine.Icc.IccTransform transform, PixelBuffer? converted)
	{
		foreach (PixelBuffer frame in this.frames)
		{
			if (!ReferenceEquals(frame, converted))
			{
				transform.Apply(frame);
			}
		}
	}
}
