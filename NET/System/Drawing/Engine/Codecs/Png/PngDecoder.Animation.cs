// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Png;

/// <content>Animated PNG (W3C PNG 3rd edition, sections 11.3.6.1 to 11.3.6.3 and 13.16).</content>
internal static partial class PngDecoder
{
	/// <summary>
	/// Reads a PNG file as an animation, without decoding its pixels: the source decodes a frame only when it is
	/// requested. The source keeps a reference to <paramref name="data"/>.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="still">
	/// Receives the default image when the method returns <c>null</c>: the file has no animation, one of a single frame, or
	/// one with invalid chunks, which is ignored as browsers do.
	/// </param>
	/// <returns>The frames, or <c>null</c>.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid PNG or exceeds the limits.</exception>
	public static PngFrameSource? OpenAnimation(ReadOnlyMemory<byte> data, PngDecoderOptions? options, CodecLimits? limits, out DecodedImage? still)
	{
		options ??= PngDecoderOptions.Default;
		limits ??= CodecLimits.Default;
		State state = ReadFile(data, options, limits);
		if (state.Animation?.Complete(state.Idat) is { Count: > 1 } frames)
		{
			CodecGuard.CheckFrameCount(frames.Count, limits);
			still = null;
			return new FrameSource(state, frames, options, limits);
		}

		still = DecodeStill(state, options, limits);
		return null;
	}

	/// <summary>The property items of the file, then the frame delays (1/100 s) and the loop count, as a GIF reports them.</summary>
	private static List<PropertyEntry> CreateProperties(State state, List<FrameControl> frames)
	{
		byte[] delays = new byte[frames.Count * 4];
		for (int i = 0; i < frames.Count; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * 4), frames[i].Delay);
		}

		byte[] loop = new byte[2];
		BinaryPrimitives.WriteUInt16LittleEndian(loop, (ushort)Math.Min(state.Animation!.Plays, ushort.MaxValue));
		return new List<PropertyEntry>(state.Properties)
		{
			new(PropertyTags.FrameDelay, PropertyTags.TypeLong, delays),
			new(PropertyTags.LoopCount, PropertyTags.TypeShort, loop),
		};
	}

	/// <summary>One frame: its fcTL chunk and the parts of its zlib stream.</summary>
	private sealed class FrameControl
	{
		public int X { get; init; }

		public int Y { get; init; }

		public int Width { get; init; }

		public int Height { get; init; }

		/// <summary>Gets the delay in 1/100 s.</summary>
		public int Delay { get; init; }

		public PngDisposal Disposal { get; init; }

		/// <summary>Gets a value indicating whether the frame is blended over the canvas instead of replacing it.</summary>
		public bool Blend { get; init; }

		public List<ReadOnlyMemory<byte>> Data { get; } = new();
	}

	/// <summary>Collects the animation chunks of a file in the order they are read.</summary>
	private sealed class AnimationControl
	{
		private readonly PngHeader header;
		private readonly List<FrameControl> frames = new();
		private uint sequence;
		private bool afterDefaultImage;
		private bool defaultImageIsFrame;
		private bool invalid;

		private AnimationControl(PngHeader header, uint plays)
		{
			this.header = header;
			this.Plays = plays;
		}

		/// <summary>Gets how often the animation plays (0 = forever).</summary>
		public uint Plays { get; }

		/// <summary>Reads the acTL chunk, or returns <c>null</c> when it is invalid. Its frame count is not relied on.</summary>
		public static AnimationControl? Read(ReadOnlySpan<byte> chunk, PngHeader header)
			=> chunk.Length == 8 && BinaryPrimitives.ReadUInt32BigEndian(chunk) != 0
				? new AnimationControl(header, BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(4)))
				: null;

		/// <summary>Reads an fcTL chunk, which starts a frame.</summary>
		public void AddFrame(ReadOnlySpan<byte> chunk)
		{
			if (chunk.Length != 26 || !this.Next(chunk))
			{
				this.invalid = true;
				return;
			}

			uint width = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(4));
			uint height = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(8));
			uint x = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(12));
			uint y = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(16));
			int disposal = chunk[24];
			bool inside = width > 0 && height > 0 && (ulong)x + width <= (ulong)this.header.Width && (ulong)y + height <= (ulong)this.header.Height;

			// The frame of the default image covers the canvas, and every frame before this one must have its data.
			bool full = this.afterDefaultImage || (this.frames.Count == 0 && width == this.header.Width && height == this.header.Height);
			if (!inside || !full || disposal > 2 || chunk[25] > 1 || !this.LastFrameHasData())
			{
				this.invalid = true;
				return;
			}

			this.frames.Add(new FrameControl
			{
				X = (int)x,
				Y = (int)y,
				Width = (int)width,
				Height = (int)height,
				Delay = ToHundredths(BinaryPrimitives.ReadUInt16BigEndian(chunk.Slice(20)), BinaryPrimitives.ReadUInt16BigEndian(chunk.Slice(22))),
				Disposal = (PngDisposal)disposal,
				Blend = chunk[25] == 1,
			});
		}

		/// <summary>Notes the first IDAT chunk: the default image is the first frame when an fcTL chunk came before it.</summary>
		public void StartDefaultImage()
		{
			this.afterDefaultImage = true;
			this.defaultImageIsFrame = this.frames.Count > 0;
		}

		/// <summary>Reads an fdAT chunk, a part of the data of the current frame.</summary>
		public void AddData(ReadOnlyMemory<byte> chunk)
		{
			if (chunk.Length < 4 || !this.Next(chunk.Span) || !this.afterDefaultImage || this.frames.Count == 0
				|| (this.frames.Count == 1 && this.defaultImageIsFrame))
			{
				this.invalid = true;
				return;
			}

			this.frames[this.frames.Count - 1].Data.Add(chunk.Slice(4));
		}

		/// <summary>Returns the frames, or <c>null</c> when a chunk is invalid. A truncated file keeps the frames it holds.</summary>
		/// <param name="idat">The data of the default image.</param>
		public List<FrameControl>? Complete(List<ReadOnlyMemory<byte>> idat)
		{
			if (this.invalid)
			{
				return null;
			}

			if (this.defaultImageIsFrame)
			{
				this.frames[0].Data.AddRange(idat);
			}

			this.frames.RemoveAll(f => f.Data.Count == 0);
			return this.frames;
		}

		private static int ToHundredths(int numerator, int denominator)
		{
			// A denominator of 0 means 100. A delay is not rounded to 0, which means "as fast as possible".
			double delay = numerator * 100.0 / (denominator == 0 ? 100 : denominator);
			return numerator == 0 ? 0 : Math.Max(1, (int)Math.Round(delay));
		}

		private bool LastFrameHasData()
			=> this.frames.Count == 0 || (this.frames.Count == 1 && this.defaultImageIsFrame) || this.frames[this.frames.Count - 1].Data.Count > 0;

		/// <summary>Checks the sequence number that fcTL and fdAT chunks share.</summary>
		private bool Next(ReadOnlySpan<byte> chunk) => BinaryPrimitives.ReadUInt32BigEndian(chunk) == this.sequence++;
	}

	/// <summary>The frames of a file, composited on one canvas that advances frame by frame.</summary>
	private sealed class FrameSource : PngFrameSource
	{
		private readonly State file;
		private readonly List<FrameControl> frames;
		private readonly PngDecoderOptions options;
		private readonly CodecLimits limits;
		private PixelBuffer? canvas;
		private PixelBuffer? saved;
		private int next;

		public FrameSource(State file, List<FrameControl> frames, PngDecoderOptions options, CodecLimits limits)
			: base(CreateProperties(file, frames))
		{
			this.file = file;
			this.frames = frames;
			this.options = options;
			this.limits = limits;
		}

		/// <inheritdoc/>
		public override int FrameCount => this.frames.Count;

		/// <inheritdoc/>
		public override PixelBuffer DecodeFrame(int index)
		{
			Arguments.ThrowIfNegative(index);
			Arguments.ThrowIfGreaterThanOrEqual(index, this.frames.Count);
			if (this.canvas == null || index < this.next - 1)
			{
				long total = 0;
				this.canvas = CodecGuard.Allocate(this.file.Header.Width, this.file.Header.Height, PixelLayout.Format32bppArgb, this.limits, ref total);
				this.next = 0;
			}

			while (this.next <= index)
			{
				this.Advance(this.canvas);
			}

			PixelBuffer frame = this.canvas.Clone();
			SetResolution(frame, this.file);
			return frame;
		}

		/// <summary>Disposes of the previous frame and draws the next one.</summary>
		private void Advance(PixelBuffer canvas)
		{
			FrameControl frame = this.frames[this.next];
			if (this.next > 0)
			{
				FrameControl previous = this.frames[this.next - 1];
				if (previous.Disposal == PngDisposal.Previous && this.saved != null)
				{
					CopyRows(this.saved, canvas, previous.X, previous.Y);
				}
				else if (previous.Disposal != PngDisposal.None)
				{
					// The first frame has no previous canvas: Previous is then Background (section 11.3.6.2).
					for (int y = 0; y < previous.Height; y++)
					{
						canvas.Row(previous.Y + y).Slice(previous.X * 4, previous.Width * 4).Clear();
					}
				}
			}

			this.saved = null;
			if (frame.Disposal == PngDisposal.Previous && this.next > 0)
			{
				this.saved = new PixelBuffer(frame.Width, frame.Height, PixelLayout.Format32bppArgb);
				for (int y = 0; y < frame.Height; y++)
				{
					canvas.Row(frame.Y + y).Slice(frame.X * 4, frame.Width * 4).CopyTo(this.saved.Row(y));
				}
			}

			// The frame is decoded as a PNG image of its size, with the palette and transparency of the file.
			PngHeader header = this.file.Header;
			State image = this.file.ForFrame(new PngHeader(frame.Width, frame.Height, header.BitDepth, header.ColorType, header.Interlaced), frame.Data);
			PixelBuffer pixels = DecodePixels(image, this.options, this.limits);
			if (pixels.Layout != PixelLayout.Format32bppArgb)
			{
				pixels = PixelOperations.ConvertTo(pixels, PixelLayout.Format32bppArgb);
			}

			if (frame.Blend)
			{
				for (int y = 0; y < frame.Height; y++)
				{
					BlendRow(pixels.Row(y), canvas.Row(frame.Y + y).Slice(frame.X * 4), frame.Width);
				}
			}
			else
			{
				CopyRows(pixels, canvas, frame.X, frame.Y);
			}

			this.next++;
		}

		private static void CopyRows(PixelBuffer source, PixelBuffer canvas, int x, int y)
		{
			for (int row = 0; row < source.Height; row++)
			{
				source.Row(row).Slice(0, source.Width * 4).CopyTo(canvas.Row(y + row).Slice(x * 4));
			}
		}

		/// <summary>Draws a row of straight-alpha pixels over the canvas (the "over" operator of section 13.16).</summary>
		private static void BlendRow(ReadOnlySpan<byte> source, Span<byte> canvas, int width)
		{
			for (int o = 0; o < width * 4; o += 4)
			{
				int sa = source[o + 3];
				int da = canvas[o + 3];
				if (sa == 255 || (sa > 0 && da == 0))
				{
					source.Slice(o, 4).CopyTo(canvas.Slice(o));
				}
				else if (sa > 0)
				{
					int u = sa * 255;
					int v = (255 - sa) * da;
					int a = u + v;
					for (int c = 0; c < 3; c++)
					{
						canvas[o + c] = (byte)(((source[o + c] * u) + (canvas[o + c] * v) + (a / 2)) / a);
					}

					canvas[o + 3] = (byte)((a + 127) / 255);
				}
			}
		}
	}
}
