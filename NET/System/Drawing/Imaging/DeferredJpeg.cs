// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// A JPEG file whose headers have been read and whose pixels are decoded when they are first needed, at full size or,
/// for a <see cref="Graphics.DrawImage(Image, Rectangle)"/> that reduces the image enough, at 1/2, 1/4 or 1/8 scale.
/// </summary>
/// <remarks>
/// <para>
/// GDI+ has no reduced decode in its API, so this is an internal optimization that keeps every observable behaviour:
/// the header pass (<see cref="JpegDecoder.ReadHeader"/>) throws what a full decode would throw and gives the size,
/// pixel format, resolution and property items; files the header pass cannot vouch for are decoded at once. The bytes
/// are owned (a private copy of the file) and never change, so several threads may decode from them at the same time.
/// </para>
/// <para>
/// Ownership: the images that hold this file (the loaded image and the clones made before its full decode) are its
/// owners. The file bytes of a large file come from <see cref="ArrayBuffers{T}"/> (<see cref="ImageCodecs"/> reads
/// them into a pooled array) and go back to it when the last owner lets go (<see cref="Release"/>: the image was
/// decoded at full size or disposed). An owner is added (<see cref="TryAddOwner"/>) and released under the lock of the
/// image that hands it on, so the bytes can never be returned while an image may still decode from them. A finalized
/// image never releases its share: the array is then left to the GC, never pooled.
/// </para>
/// </remarks>
internal sealed class DeferredJpeg
{
	private readonly int length;
	private readonly bool pooled;
	private byte[]? data;
	private int owners = 1;

	/// <summary>Initializes a new instance of the <see cref="DeferredJpeg"/> class.</summary>
	/// <param name="data">The file bytes, owned by this instance from now on.</param>
	/// <param name="header">The header read from them (<see cref="JpegHeader.CanDecodeLater"/> must be true).</param>
	public DeferredJpeg(byte[] data, JpegHeader header)
		: this(data, data.Length, header, pooled: false)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeferredJpeg"/> class.</summary>
	/// <param name="data">The file bytes (the first <paramref name="length"/> bytes), owned by this instance from now on.</param>
	/// <param name="length">The length of the file.</param>
	/// <param name="header">The header read from them (<see cref="JpegHeader.CanDecodeLater"/> must be true).</param>
	/// <param name="pooled">Whether <paramref name="data"/> was rented from <see cref="ArrayBuffers{T}.Rent"/>.</param>
	public DeferredJpeg(byte[] data, int length, JpegHeader header, bool pooled)
	{
		Arguments.ThrowIfGreaterThan((uint)length, (uint)data.Length, nameof(length));
		this.data = data;
		this.length = length;
		this.pooled = pooled;
		this.Header = header;
	}

	/// <summary>Gets the header of the file.</summary>
	public JpegHeader Header { get; }

	/// <summary>
	/// Gets or sets the conversion of the colors to sRGB applied to every decode (<see cref="ColorManagement"/>), or
	/// <see langword="null"/>. Set before the file is shared.
	/// </summary>
	public Engine.Icc.IccTransform? ColorTransform { get; set; }

	/// <summary>Gets the pixel layout of the decoded image.</summary>
	public PixelLayout Layout => this.Header.Layout;

	/// <summary>Gets a value indicating whether the file bytes were given back (tests).</summary>
	internal bool IsReleased => Volatile.Read(ref this.data) is null;

	/// <summary>Decodes the pixels.</summary>
	/// <param name="scale">1 for the full image, or 2, 4 or 8 for a reduced one.</param>
	/// <returns>A new buffer.</returns>
	public PixelBuffer Decode(int scale)
	{
		byte[] bytes = Volatile.Read(ref this.data) ?? throw new ObjectDisposedException(nameof(DeferredJpeg));
		try
		{
			PixelBuffer pixels = JpegDecoder.DecodePixels(bytes, this.length, CodecLimits.Default, this.Header, scale);
			this.ColorTransform?.Apply(pixels);
			return pixels;
		}
		catch (Exception e) when (ImageCodecs.IsMalformedData(e) && e is not ArgumentException)
		{
			// Not expected: the header pass checked everything the decode checks.
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}
	}

	/// <summary>Copies the file bytes (a PDF page embeds an undecoded JPEG file as it is).</summary>
	/// <returns>A copy of the file.</returns>
	public byte[] CopyFile()
	{
		byte[] bytes = Volatile.Read(ref this.data) ?? throw new ObjectDisposedException(nameof(DeferredJpeg));
		return bytes.AsSpan(0, this.length).ToArray();
	}

	/// <summary>Adds an owner (an image that shares this file); false when the file was already released.</summary>
	/// <returns>Whether the caller now owns a share.</returns>
	public bool TryAddOwner()
	{
		int current = Volatile.Read(ref this.owners);
		while (current > 0)
		{
			int seen = Interlocked.CompareExchange(ref this.owners, current + 1, current);
			if (seen == current)
			{
				return true;
			}

			current = seen;
		}

		return false;
	}

	/// <summary>
	/// Gives up one owner's share; the last one gives the bytes of a pooled file back. The caller must not decode from
	/// this instance afterwards.
	/// </summary>
	public void Release()
	{
		if (Interlocked.Decrement(ref this.owners) == 0 && Interlocked.Exchange(ref this.data, null) is byte[] bytes && this.pooled)
		{
			ArrayBuffers<byte>.Return(bytes);
		}
	}
}
