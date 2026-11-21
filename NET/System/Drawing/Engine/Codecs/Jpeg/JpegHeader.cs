// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>The facts a header pass (<see cref="JpegDecoder.ReadHeader"/>) learns about a JPEG file.</summary>
internal sealed class JpegHeader
{
	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; init; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; init; }

	/// <summary>Gets the colour model of the components.</summary>
	public JpegColorSpace ColorSpace { get; init; }

	/// <summary>Gets the pixel layout of the decoded image.</summary>
	public PixelLayout Layout => JpegColorConverter.LayoutFor(this.ColorSpace);

	/// <summary>Gets a value indicating whether CMYK/YCCK samples use the Adobe convention.</summary>
	public bool AdobeInverted { get; init; }

	/// <summary>Gets the horizontal resolution.</summary>
	public float DpiX { get; init; }

	/// <summary>Gets the vertical resolution.</summary>
	public float DpiY { get; init; }

	/// <summary>Gets the property items (EXIF, JFIF density, quantization tables).</summary>
	public List<PropertyEntry> Properties { get; init; } = new();

	/// <summary>Gets the embedded EXIF JPEG thumbnail (see <see cref="JpegExif.Read"/>), or <c>null</c>.</summary>
	public byte[]? Thumbnail { get; init; }

	/// <summary>Gets a value indicating whether the frame is progressive.</summary>
	public bool Progressive { get; init; }

	/// <summary>
	/// Gets a value indicating whether <see cref="JpegDecoder.DecodePixels"/> can decode the file later without
	/// throwing: false when the header pass could not tell whether the decode would find image data (the first MCU of
	/// the first scan is corrupt); such files are decoded at once.
	/// </summary>
	public bool CanDecodeLater { get; init; }

	/// <summary>Gets a value indicating whether a sequential frame is coded in one scan with every component.</summary>
	public bool SingleScan { get; init; }

	/// <summary>Gets the facts reported by the decoder (<see cref="JpegInfo.HadErrors"/> is known after decoding only).</summary>
	public JpegInfo Info { get; init; } = null!;
}
