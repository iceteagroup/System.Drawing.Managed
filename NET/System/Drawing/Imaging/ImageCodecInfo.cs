// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Provides the necessary storage members and methods to retrieve all pertinent information about
	/// the available image encoders and decoders.
	/// </summary>
	/// <remarks>
	/// The list mirrors the GDI+ built-in codecs (class identifiers 557CF400-557CF407): encoders for BMP, JPEG, GIF,
	/// TIFF and PNG; decoders for the same formats plus EMF, WMF and ICO. WebP is decoded and encoded through
	/// <see cref="ImageFormat.Webp"/> but, like in GDI+, it is not listed.
	/// </remarks>
	public sealed class ImageCodecInfo
	{
		private static readonly Guid BmpClsid = new("557cf400-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid JpegClsid = new("557cf401-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid GifClsid = new("557cf402-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid EmfClsid = new("557cf403-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid WmfClsid = new("557cf404-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid TiffClsid = new("557cf405-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid PngClsid = new("557cf406-1a04-11d3-9a73-0000f81ef32e");
		private static readonly Guid IcoClsid = new("557cf407-1a04-11d3-9a73-0000f81ef32e");

		/// <summary>The class identifier SDM uses for its WebP codec (not a GDI+ codec, never listed).</summary>
		internal static readonly Guid WebpClsid = new("557cf4f0-1a04-11d3-9a73-0000f81ef32e");

		/// <summary>The class identifier SDM uses for its PDF encoder (not a GDI+ codec, never listed).</summary>
		internal static readonly Guid PdfClsid = new("557cf4f1-1a04-11d3-9a73-0000f81ef32e");

		private const ImageCodecFlags EncoderFlags = ImageCodecFlags.Encoder | ImageCodecFlags.Decoder | ImageCodecFlags.SupportBitmap | ImageCodecFlags.Builtin;

		private ImageCodecInfo()
		{
		}

		/// <summary>
		/// Gets or sets a <see cref="Guid"/> structure that contains a GUID that identifies a specific codec.
		/// </summary>
		public Guid Clsid { get; set; }

		/// <summary>
		/// Gets or sets a <see cref="Guid"/> structure that contains a GUID that identifies the codec's format.
		/// </summary>
		public Guid FormatID { get; set; }

		/// <summary>
		/// Gets or sets a string that contains the name of the codec.
		/// </summary>
		public string? CodecName { get; set; }

		/// <summary>
		/// Gets or sets string that contains the path name of the DLL that holds the codec. If the codec is not in a
		/// DLL, this pointer is <see langword="null"/>.
		/// </summary>
		public string? DllName { get; set; }

		/// <summary>
		/// Gets or sets a string that describes the codec's file format.
		/// </summary>
		public string? FormatDescription { get; set; }

		/// <summary>
		/// Gets or sets string that contains the file name extension(s) used in the codec.
		/// The extensions are separated by semicolons.
		/// </summary>
		public string? FilenameExtension { get; set; }

		/// <summary>
		/// Gets or sets a string that contains the codec's Multipurpose Internet Mail Extensions (MIME) type.
		/// </summary>
		public string? MimeType { get; set; }

		/// <summary>
		/// Gets or sets 32-bit value used to store additional information about the codec.
		/// </summary>
		public ImageCodecFlags Flags { get; set; }

		/// <summary>
		/// Gets or sets the version number of the codec.
		/// </summary>
		public int Version { get; set; }

		/// <summary>
		/// Gets or sets a two dimensional array of bytes that represents the signature of the codec.
		/// </summary>
		[CLSCompliant(false)]
		public byte[][]? SignaturePatterns { get; set; }

		/// <summary>
		/// Gets or sets a two dimensional array of bytes that can be used as a filter.
		/// </summary>
		[CLSCompliant(false)]
		public byte[][]? SignatureMasks { get; set; }

		/// <summary>
		/// Returns an array of <see cref="ImageCodecInfo"/> objects that
		/// contain information about the image decoders built into GDI+.
		/// </summary>
		/// <returns>
		/// An array of <see cref="ImageCodecInfo"/> objects. Each <see cref="ImageCodecInfo"/> object
		/// in the array contains information about one of the built-in image decoders.
		/// </returns>
		public static ImageCodecInfo[] GetImageDecoders() =>
		[
			Create(BmpClsid, ImageFormat.Bmp, "BMP", "*.BMP;*.DIB;*.RLE", "image/bmp", EncoderFlags, [[0x42, 0x4D]]),
			Create(JpegClsid, ImageFormat.Jpeg, "JPEG", "*.JPG;*.JPEG;*.JPE;*.JFIF", "image/jpeg", EncoderFlags, [[0xFF, 0xD8]]),
			Create(GifClsid, ImageFormat.Gif, "GIF", "*.GIF", "image/gif", EncoderFlags, [[0x47, 0x49, 0x46, 0x38, 0x39, 0x61], [0x47, 0x49, 0x46, 0x38, 0x37, 0x61]]),
			Create(EmfClsid, ImageFormat.Emf, "EMF", "*.EMF", "image/x-emf", ImageCodecFlags.Decoder | ImageCodecFlags.SupportVector | ImageCodecFlags.Builtin, [[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x20, 0x45, 0x4D, 0x46]]),
			Create(WmfClsid, ImageFormat.Wmf, "WMF", "*.WMF", "image/x-wmf", ImageCodecFlags.Decoder | ImageCodecFlags.SupportVector | ImageCodecFlags.Builtin, [[0xD7, 0xCD, 0xC6, 0x9A]]),
			Create(TiffClsid, ImageFormat.Tiff, "TIFF", "*.TIF;*.TIFF", "image/tiff", EncoderFlags, [[0x49, 0x49], [0x4D, 0x4D]]),
			Create(PngClsid, ImageFormat.Png, "PNG", "*.PNG", "image/png", EncoderFlags, [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]]),
			Create(IcoClsid, ImageFormat.Icon, "ICO", "*.ICO", "image/x-icon", ImageCodecFlags.Decoder | ImageCodecFlags.SupportBitmap | ImageCodecFlags.Builtin, [[0x00, 0x00, 0x01, 0x00]]),
		];

		/// <summary>
		/// Returns an array of <see cref="ImageCodecInfo"/> objects that
		/// contain information about the image encoders built into GDI+.
		/// </summary>
		/// <returns>
		/// An array of <see cref="ImageCodecInfo"/> objects. Each <see cref="ImageCodecInfo"/> object
		/// in the array contains information about one of the built-in image encoders.
		/// </returns>
		public static ImageCodecInfo[] GetImageEncoders() =>
			Array.FindAll(GetImageDecoders(), c => (c.Flags & ImageCodecFlags.Encoder) != 0);

		/// <summary>
		/// Returns the encoder of an image format, including the encoders System.Drawing.Managed adds to those of GDI+
		/// (WebP and PDF), which <see cref="GetImageEncoders"/> does not list.
		/// </summary>
		/// <param name="format">The image format.</param>
		/// <returns>The encoder, or <see langword="null"/> when the format has none.</returns>
		/// <remarks>An extension of System.Drawing.Managed, for example for a multi-page PDF file:
		/// <c>image.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf), parameters)</c> with
		/// <see cref="EncoderValue.MultiFrame"/>, then <see cref="Image.SaveAdd(Image, EncoderParameters)"/>.</remarks>
		public static ImageCodecInfo? GetEncoder(ImageFormat format)
		{
			Arguments.ThrowIfNull(format);
			return FindEncoder(format.Guid);
		}

		/// <summary>
		/// Returns the encoder of a format, including the unlisted WebP and PDF encoders, or <see langword="null"/>.
		/// </summary>
		/// <param name="format">The format GUID.</param>
		/// <returns>The encoder, or <see langword="null"/> when the format has none.</returns>
		internal static ImageCodecInfo? FindEncoder(Guid format)
		{
			if (format == ImageFormat.Webp.Guid)
			{
				return Create(WebpClsid, ImageFormat.Webp, "WEBP", "*.WEBP", "image/webp", EncoderFlags, [[0x52, 0x49, 0x46, 0x46]]);
			}

			if (format == ImageFormat.Pdf.Guid)
			{
				return Create(PdfClsid, ImageFormat.Pdf, "PDF", "*.PDF", "application/pdf", ImageCodecFlags.Encoder | ImageCodecFlags.SupportBitmap | ImageCodecFlags.SupportVector | ImageCodecFlags.Builtin, [[0x25, 0x50, 0x44, 0x46, 0x2D]]);
			}

			return Array.Find(GetImageEncoders(), c => c.FormatID == format);
		}

		private static ImageCodecInfo Create(Guid clsid, ImageFormat format, string name, string extensions, string mime, ImageCodecFlags flags, byte[][] signatures) =>
			new()
			{
				Clsid = clsid,
				FormatID = format.Guid,
				CodecName = $"Built-in {name} Codec",
				FormatDescription = name,
				FilenameExtension = extensions,
				MimeType = mime,
				Flags = flags,
				Version = 1,
				SignaturePatterns = signatures,
				SignatureMasks = Array.ConvertAll(signatures, s => Enumerable.Repeat((byte)0xFF, s.Length).ToArray()),
			};
	}
}
