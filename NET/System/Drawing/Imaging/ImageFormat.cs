// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Specifies the file format of the image. Not inheritable.
	/// </summary>
	[TypeConverter(typeof(ImageFormatConverter))]
	public sealed class ImageFormat
	{
		private Guid guid;

		/// <summary>
		/// Initializes a new instance of the <see cref="ImageFormat"/> class with the specified GUID.
		/// </summary>
		/// <param name="guid">The <see cref="Guid"/> structure that specifies a particular image format.</param>
		public ImageFormat(Guid guid) => this.guid = guid;

		/// <summary>
		/// Gets the a global unique identifier (GUID) that represents this <see cref="ImageFormat"/>.
		/// </summary>
		public Guid Guid => this.guid;

		/// <summary>
		/// Gets the a memory bitmap image format.
		/// </summary>
		public static ImageFormat MemoryBmp { get; } = new ImageFormat(new Guid("{b96b3caa-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the bitmap image format.
		/// </summary>
		public static ImageFormat Bmp { get; } = new ImageFormat(new Guid("{b96b3cab-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the enhanced Windows metafile image format.
		/// </summary>
		public static ImageFormat Emf { get; } = new ImageFormat(new Guid("{b96b3cac-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the Windows metafile image format.
		/// </summary>
		public static ImageFormat Wmf { get; } = new ImageFormat(new Guid("{b96b3cad-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the GIF image format.
		/// </summary>
		public static ImageFormat Gif { get; } = new ImageFormat(new Guid("{b96b3cb0-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the JPEG image format.
		/// </summary>
		public static ImageFormat Jpeg { get; } = new ImageFormat(new Guid("{b96b3cae-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the W3C PNG image format.
		/// </summary>
		public static ImageFormat Png { get; } = new ImageFormat(new Guid("{b96b3caf-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the Tag Image File Format (TIFF) image format.
		/// </summary>
		public static ImageFormat Tiff { get; } = new ImageFormat(new Guid("{b96b3cb1-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the Exchangeable Image Format (EXIF).
		/// </summary>
		public static ImageFormat Exif { get; } = new ImageFormat(new Guid("{b96b3cb2-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the Windows icon image format.
		/// </summary>
		public static ImageFormat Icon { get; } = new ImageFormat(new Guid("{b96b3cb5-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the WebP image format.
		/// </summary>
		public static ImageFormat Webp { get; } = new ImageFormat(new Guid("{b96b3cb7-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the High Efficiency Image File Format (HEIF). SDM loads AVIF images (AV1 in HEIF) of this format; it
		/// cannot save them.
		/// </summary>
		public static ImageFormat Heif { get; } = new ImageFormat(new Guid("{b96b3cb6-0728-11d3-9d7b-0000f81ef32e}"));

		/// <summary>
		/// Gets the SVG (Scalable Vector Graphics) image format of <see cref="System.Drawing.Svg.SvgImage"/>, plain or gzip-compressed.
		/// </summary>
		/// <remarks>
		/// An extension of System.Drawing.Managed: GDI+ has no SVG format. The GUID is fixed and not a GDI+ one.
		/// Saving an <see cref="System.Drawing.Svg.SvgImage"/> in this format writes its original bytes; no other image can be saved
		/// as SVG.
		/// </remarks>
		public static ImageFormat Svg { get; } = new ImageFormat(new Guid("{d296f5a2-9b16-4aa7-ac9c-20fab3163984}"));

		/// <summary>
		/// Gets the PDF (Portable Document Format) image format.
		/// </summary>
		/// <remarks>
		/// An extension of System.Drawing.Managed: GDI+ has no PDF format. The GUID is fixed and not a GDI+ one. Any image
		/// can be saved in this format: one page per image, or per page of a multi-page TIFF; <c>Save</c> with
		/// <see cref="EncoderValue.MultiFrame"/> and <c>SaveAdd</c> write one page per added image. Bitmaps are written as
		/// raster pages. The encoder is not listed by <see cref="ImageCodecInfo.GetImageEncoders"/> (which lists the GDI+
		/// encoders); <see cref="ImageCodecInfo.GetEncoder(ImageFormat)"/> returns it.
		/// </remarks>
		public static ImageFormat Pdf { get; } = new ImageFormat(new Guid("{a5c1d5f0-7c4b-4e2e-9b8f-5d0f2c3e4a71}"));

		/// <summary>
		/// Gets the JPEG 2000 image format (JP2 files and codestreams).
		/// </summary>
		/// <remarks>
		/// An extension of System.Drawing.Managed: GDI+ has no JPEG 2000 format. The GUID is fixed and not a GDI+ one. SDM
		/// loads images of this format; it cannot save them.
		/// </remarks>
		public static ImageFormat Jpeg2000 { get; } = new ImageFormat(new Guid("{7c1a9f3e-52d4-4b0e-8f6b-2e9d4c7a1b58}"));

		/// <summary>
		/// Gets the Adobe Photoshop image format (PSD and PSB files).
		/// </summary>
		/// <remarks>
		/// An extension of System.Drawing.Managed: GDI+ has no Photoshop format. The GUID is fixed and not a GDI+ one. SDM
		/// loads the flattened picture of these files, not their layers; it cannot save them.
		/// </remarks>
		public static ImageFormat Psd { get; } = new ImageFormat(new Guid("{e3b7d2c4-1f86-4a59-9d0c-6b5a8e2f7c13}"));

		/// <summary>
		/// Gets the JPEG XL image format.
		/// </summary>
		/// <remarks>
		/// An extension of System.Drawing.Managed: GDI+ has no JPEG XL format. The GUID is fixed and not a GDI+ one. SDM
		/// loads images of this format, with the frames of animations; it cannot save them.
		/// </remarks>
		public static ImageFormat JpegXl { get; } = new ImageFormat(new Guid("{fc682742-ddfe-4510-b009-f0cd91b50906}"));

		/// <inheritdoc/>
		public override bool Equals([NotNullWhen(true)] object? o)
		{
			if (o is not ImageFormat format)
			{
				return false;
			}

			return this.guid == format.guid;
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return this.guid.GetHashCode();
		}

		/// <summary>
		/// Returns the encoder of this format, or <see langword="null"/> when the format cannot be saved.
		/// </summary>
		/// <returns>The encoder.</returns>
		internal ImageCodecInfo? FindEncoder() => ImageCodecInfo.FindEncoder(this.guid);

		/// <summary>
		/// Converts this <see cref="ImageFormat"/> to a human-readable string.
		/// </summary>
		/// <returns>
		/// A string that represents this <see cref="ImageFormat"/>.
		/// </returns>
		public override string ToString()
		{
			if (this.Guid == MemoryBmp.Guid)
			{
				return "MemoryBMP";
			}

			if (this.Guid == Bmp.Guid)
			{
				return "Bmp";
			}

			if (this.Guid == Emf.Guid)
			{
				return "Emf";
			}

			if (this.Guid == Wmf.Guid)
			{
				return "Wmf";
			}

			if (this.Guid == Gif.Guid)
			{
				return "Gif";
			}

			if (this.Guid == Jpeg.Guid)
			{
				return "Jpeg";
			}

			if (this.Guid == Png.Guid)
			{
				return "Png";
			}

			if (this.Guid == Tiff.Guid)
			{
				return "Tiff";
			}

			if (this.Guid == Exif.Guid)
			{
				return "Exif";
			}

			if (this.Guid == Icon.Guid)
			{
				return "Icon";
			}

			if (this.Guid == Webp.Guid)
			{
				return "Webp";
			}

			if (this.Guid == Heif.Guid)
			{
				return "Heif";
			}

			if (this.Guid == Svg.Guid)
			{
				return "Svg";
			}

			if (this.Guid == Pdf.Guid)
			{
				return "Pdf";
			}

			if (this.Guid == Jpeg2000.Guid)
			{
				return "Jpeg2000";
			}

			if (this.Guid == Psd.Guid)
			{
				return "Psd";
			}

			if (this.Guid == JpegXl.Guid)
			{
				return "JpegXl";
			}

			return $"[ImageFormat: {this.guid}]";
		}
	}
}
