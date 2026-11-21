// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>The structure of a parsed GIF file: logical screen, colour tables, frames and extensions.</summary>
/// <remarks>Returned next to the <see cref="DecodedImage"/> for callers (and tests) that need the raw GIF details.</remarks>
internal sealed class GifMetadata
{
	/// <summary>Gets or sets the version string ("87a" or "89a").</summary>
	public string Version { get; set; } = "89a";

	/// <summary>Gets or sets the logical screen width from the Logical Screen Descriptor.</summary>
	public int ScreenWidth { get; set; }

	/// <summary>Gets or sets the logical screen height from the Logical Screen Descriptor.</summary>
	public int ScreenHeight { get; set; }

	/// <summary>Gets or sets the width of the decoded canvas (the logical screen, enlarged to hold the first frame).</summary>
	public int CanvasWidth { get; set; }

	/// <summary>Gets or sets the height of the decoded canvas.</summary>
	public int CanvasHeight { get; set; }

	/// <summary>Gets or sets the global colour table as opaque ARGB values, or <c>null</c> when absent.</summary>
	public uint[]? GlobalColorTable { get; set; }

	/// <summary>Gets or sets the background colour index.</summary>
	public int BackgroundIndex { get; set; }

	/// <summary>Gets or sets the pixel aspect ratio byte (0 = not given).</summary>
	public int PixelAspectRatio { get; set; }

	/// <summary>Gets or sets the Netscape/Animexts loop count (0 = forever), or <c>null</c> when the extension is absent.</summary>
	public int? LoopCount { get; set; }

	/// <summary>Gets the text of the Comment Extensions, in file order.</summary>
	public List<string> Comments { get; } = new();

	/// <summary>Gets the frames (Image Descriptors) in file order.</summary>
	/// <remarks>
	/// These are the images of the file. GDI+ presents them as <see cref="FrameStarts"/>.Count animation frames: an
	/// image without a Graphic Control Extension is drawn into the frame of the image before it.
	/// </remarks>
	public List<GifFrameInfo> Frames { get; } = new();

	/// <summary>
	/// Gets the index in <see cref="Frames"/> of the first image of each animation frame, as GDI+ counts them
	/// (<c>GetFrameCount(FrameDimension.Time)</c>): the first image, and every later image that has a Graphic Control
	/// Extension. The images up to the next start are composited into the same frame.
	/// </summary>
	/// <remarks>
	/// GDI+ parity: derived from the corpus goldens <c>codecs/gif-saveadd-file</c> and <c>-stream</c>: the GIF that GDI+
	/// writes for <c>Save(MultiFrame)</c> + two <c>SaveAdd</c> calls loads back with three FrameDelay values (three
	/// images) but one frame, which shows the last image; images with a Graphic Control Extension
	/// (<c>codecs/gif-anim-*</c>) are frames of their own.
	/// </remarks>
	public List<int> FrameStarts { get; } = new();

	/// <summary>Gets the number of animation frames (<see cref="FrameStarts"/>), at least 1 for a parsed file.</summary>
	public int FrameCount => this.FrameStarts.Count;

	/// <summary>Gets or sets a value indicating whether the file ended before its Trailer (or contained unparsable data that was ignored).</summary>
	public bool Truncated { get; set; }
}

/// <summary>One Image Descriptor of a GIF file with its Graphic Control Extension.</summary>
internal sealed class GifFrameInfo
{
	/// <summary>Gets or sets the left position on the logical screen.</summary>
	public int Left { get; set; }

	/// <summary>Gets or sets the top position on the logical screen.</summary>
	public int Top { get; set; }

	/// <summary>Gets or sets the image width.</summary>
	public int Width { get; set; }

	/// <summary>Gets or sets the image height.</summary>
	public int Height { get; set; }

	/// <summary>Gets or sets a value indicating whether the rows are stored interlaced (4 passes).</summary>
	public bool Interlaced { get; set; }

	/// <summary>Gets or sets the local colour table as opaque ARGB values, or <c>null</c> when absent.</summary>
	public uint[]? LocalColorTable { get; set; }

	/// <summary>Gets or sets the disposal method.</summary>
	public GifDisposal Disposal { get; set; }

	/// <summary>Gets or sets the transparent colour index, or -1.</summary>
	public int TransparentIndex { get; set; } = -1;

	/// <summary>Gets or sets the delay in 1/100 s.</summary>
	public int DelayCentiseconds { get; set; }

	/// <summary>Gets or sets a value indicating whether a Graphic Control Extension preceded the image.</summary>
	public bool HasGraphicControl { get; set; }

	/// <summary>Gets or sets the LZW minimum code size.</summary>
	public int MinCodeSize { get; set; }

	/// <summary>Gets or sets the offset of the first data sub-block (after the LZW minimum code size byte).</summary>
	internal int DataOffset { get; set; }

	/// <summary>Gets or sets the number of LZW indices actually decoded (less than Width × Height when truncated).</summary>
	public long DecodedPixels { get; set; }
}
