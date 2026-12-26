// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Png;

/// <content>Animated PNG (W3C PNG 3rd edition, sections 11.3.6.1 to 11.3.6.3).</content>
internal static partial class PngEncoder
{
	/// <summary>
	/// Encodes images as the frames of an animated PNG, 8-bit truecolour, with alpha when a pixel is not opaque. The
	/// first image is also the default image, which readers without animation support show. The other frames hold only
	/// the rectangle that differs from the frame before.
	/// </summary>
	/// <param name="images">The images; the canvas is as large as the largest, and the others are at its top left corner.</param>
	/// <param name="delays">The delays in 1/100 s; the last one repeats when there are fewer than images, and an empty list is 0.</param>
	/// <param name="plays">How often the animation plays (0 = forever).</param>
	/// <param name="output">The stream to write to.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	public static void EncodeAnimation(IReadOnlyList<PixelBuffer> images, IReadOnlyList<int> delays, int plays, Stream output, PngEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(images);
		Arguments.ThrowIfNull(delays);
		Arguments.ThrowIfNull(output);
		options ??= PngEncoderOptions.Default;
		int width = 0;
		int height = 0;
		foreach (PixelBuffer image in images)
		{
			width = Math.Max(width, image.Width);
			height = Math.Max(height, image.Height);
		}

		bool opaque = true;
		for (int i = 0; i < images.Count && opaque; i++)
		{
			opaque = images[i].Width == width && images[i].Height == height && IsOpaque(images[i]);
		}

		PixelLayout layout = opaque ? PixelLayout.Format24bppRgb : PixelLayout.Format32bppArgb;
		int chunkSize = Math.Max(1, options.MaxIdatSize);
		PixelBuffer canvas = ToCanvas(images[0], width, height, layout);
		WriteHeader(canvas, output, options);
		Span<byte> control = stackalloc byte[8];
		BinaryPrimitives.WriteInt32BigEndian(control, images.Count);
		BinaryPrimitives.WriteInt32BigEndian(control.Slice(4), plays);
		PngFormat.WriteChunk(output, PngFormat.Actl, control);

		uint sequence = 0;
		WriteFrameControl(output, sequence++, new Rectangle(0, 0, width, height), Delay(delays, 0));
		using (DataStream idat = new(output, chunkSize))
		{
			WriteImageData(canvas, idat, options);
		}

		for (int i = 1; i < images.Count; i++)
		{
			PixelBuffer next = ToCanvas(images[i], width, height, layout);
			Rectangle changed = Difference(canvas, next);
			WriteFrameControl(output, sequence++, changed, Delay(delays, i));
			using (DataStream fdat = new(output, chunkSize, sequence))
			{
				WriteImageData(PixelOperations.Clone(next, changed, layout), fdat, options);
				fdat.FlushChunk();
				sequence = fdat.Sequence!.Value;
			}

			canvas = next;
		}

		PngFormat.WriteChunk(output, PngFormat.IEND, default);
	}

	private static int Delay(IReadOnlyList<int> delays, int index)
		=> delays.Count == 0 ? 0 : Math.Max(0, delays[Math.Min(index, delays.Count - 1)]);

	private static void WriteFrameControl(Stream output, uint sequence, Rectangle area, int delay)
	{
		// Delays that do not fit in 1/100 s are written in seconds.
		bool seconds = delay > ushort.MaxValue;
		Span<byte> chunk = stackalloc byte[26];
		chunk.Clear();
		BinaryPrimitives.WriteUInt32BigEndian(chunk, sequence);
		BinaryPrimitives.WriteInt32BigEndian(chunk.Slice(4), area.Width);
		BinaryPrimitives.WriteInt32BigEndian(chunk.Slice(8), area.Height);
		BinaryPrimitives.WriteInt32BigEndian(chunk.Slice(12), area.X);
		BinaryPrimitives.WriteInt32BigEndian(chunk.Slice(16), area.Y);
		BinaryPrimitives.WriteUInt16BigEndian(chunk.Slice(20), (ushort)(seconds ? Math.Min(delay / 100, ushort.MaxValue) : delay));
		BinaryPrimitives.WriteUInt16BigEndian(chunk.Slice(22), (ushort)(seconds ? 1 : 100));

		// dispose_op None (0) and blend_op Source (0): the rectangle replaces what the canvas shows.
		PngFormat.WriteChunk(output, PngFormat.Fctl, chunk);
	}

	private static bool IsOpaque(PixelBuffer pixels)
	{
		if (pixels.Layout is PixelLayout.Format24bppRgb or PixelLayout.Format32bppRgb)
		{
			return true;
		}

		PixelBuffer argb = pixels.Layout == PixelLayout.Format32bppArgb ? pixels : PixelOperations.ConvertTo(pixels, PixelLayout.Format32bppArgb);
		for (int y = 0; y < argb.Height; y++)
		{
			ReadOnlySpan<byte> row = argb.Row(y);
			for (int o = 3; o < argb.Width * 4; o += 4)
			{
				if (row[o] != 255)
				{
					return false;
				}
			}
		}

		return true;
	}

	/// <summary>Returns an image in the layout and size of the animation; the area it does not cover is transparent.</summary>
	private static PixelBuffer ToCanvas(PixelBuffer image, int width, int height, PixelLayout layout)
	{
		PixelBuffer pixels = image.Layout == layout ? image : PixelOperations.ConvertTo(image, layout);
		if (image.Width != width || image.Height != height)
		{
			PixelBuffer canvas = new(width, height, layout);
			int bytes = image.Width * PixelLayoutInfo.BitsPerPixel(layout) / 8;
			for (int y = 0; y < image.Height; y++)
			{
				pixels.Row(y).Slice(0, bytes).CopyTo(canvas.Row(y));
			}

			pixels = canvas;
		}

		if (!ReferenceEquals(pixels, image))
		{
			pixels.DpiX = image.DpiX;
			pixels.DpiY = image.DpiY;
		}

		return pixels;
	}

	/// <summary>Returns the smallest rectangle that holds every pixel that differs, or one pixel when none does.</summary>
	private static Rectangle Difference(PixelBuffer a, PixelBuffer b)
	{
		int size = PixelLayoutInfo.BitsPerPixel(a.Layout) / 8;
		int rowBytes = a.Width * size;
		int left = rowBytes;
		int right = -1;
		int top = -1;
		int bottom = -1;
		for (int y = 0; y < a.Height; y++)
		{
			ReadOnlySpan<byte> ra = a.Row(y).Slice(0, rowBytes);
			ReadOnlySpan<byte> rb = b.Row(y).Slice(0, rowBytes);
			if (ra.SequenceEqual(rb))
			{
				continue;
			}

			top = top < 0 ? y : top;
			bottom = y;
			int first = 0;
			while (first < left && ra[first] == rb[first])
			{
				first++;
			}

			int last = rowBytes - 1;
			while (last > right && ra[last] == rb[last])
			{
				last--;
			}

			left = Math.Min(left, first);
			right = Math.Max(right, last);
		}

		return top < 0
			? new Rectangle(0, 0, 1, 1)
			: Rectangle.FromLTRB(left / size, top, (right / size) + 1, bottom + 1);
	}
}
