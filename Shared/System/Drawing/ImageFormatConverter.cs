// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Drawing.Resources;
using System.Globalization;

namespace System.Drawing
{
	/// <summary>
	/// Provides a type converter to convert <see cref="ImageFormat"/> objects to and from various other representations, such as strings and instance descriptors.
	/// </summary>
	public class ImageFormatConverter : TypeConverter
	{
		/// <summary>
		/// Returns whether this converter can convert an object of the given type to an <see cref="ImageFormat"/>, using the specified context.
		/// </summary>
		/// <param name="context">An optional format context that can provide additional information.</param>
		/// <param name="sourceType">The type to convert from.</param>
		/// <returns><c>true</c> if conversion is possible; otherwise, <c>false</c>.</returns>
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
		{
			return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
		}

		/// <summary>
		 /// Returns whether this converter can convert an <see cref="ImageFormat"/> to the specified destination type, using the given context.
		 /// </summary>
		 /// <param name="context">An optional format context that can provide additional information.</param>
		 /// <param name="destinationType">The type to convert to.</param>
		 /// <returns><c>true</c> if conversion is possible; otherwise, <c>false</c>.</returns>
		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
		{
			if ((destinationType == typeof(string)) || (destinationType == typeof(InstanceDescriptor)))
			{
				return true;
			}
			return base.CanConvertTo(context, destinationType);
		}

		/// <summary>
		/// Converts the specified value to an <see cref="ImageFormat"/> object, using the provided context and culture information.
		/// </summary>
		/// <param name="context">An optional format context that can provide additional information.</param>
		/// <param name="culture">The culture to use for conversion.</param>
		/// <param name="value">The value to convert.</param>
		/// <returns>An <see cref="ImageFormat"/> object that represents the converted value.</returns>
		/// <exception cref="FormatException">Thrown if the value cannot be converted to an <see cref="ImageFormat"/>.</exception>
		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			// Attempt to convert from a string representation to an ImageFormat instance.
			string? strFormat = value as string;
			if (strFormat == null)
			{
				// If not a string, defer to the base implementation.
				return base.ConvertFrom(context, culture, value);
			}

			// Handle long format (GUID-based) string representations.
			if ((strFormat[0] == '[') && (strFormat.Length >= 50) && Guid.TryParse(strFormat.Substring(14, 36), out Guid guid))
			{
				return new ImageFormat(guid);
			}

			// Handle short format names (case-insensitive).
			if (strFormat.Equals("Bmp", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Bmp;
			else if (strFormat.Equals("Emf", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Emf;
			else if (strFormat.Equals("Exif", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Exif;
			else if (strFormat.Equals("Gif", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Gif;
			else if (strFormat.Equals("Icon", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Icon;
			else if (strFormat.Equals("Jpeg", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Jpeg;
			else if (strFormat.Equals("MemoryBmp", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.MemoryBmp;
			else if (strFormat.Equals("Png", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Png;
			else if (strFormat.Equals("Tiff", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Tiff;
			else if (strFormat.Equals("Wmf", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Wmf;
			else if (strFormat.Equals("Heif", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Heif;
			else if (strFormat.Equals("Webp", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Webp;
			else if (strFormat.Equals("Svg", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Svg;
			else if (strFormat.Equals("Pdf", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Pdf;
			else if (strFormat.Equals("Jpeg2000", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Jpeg2000;
			else if (strFormat.Equals("Psd", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.Psd;
			else if (strFormat.Equals("JpegXl", StringComparison.OrdinalIgnoreCase))
				return ImageFormat.JpegXl;

			// If no match found, throw a format exception.
			throw new FormatException(String.Format(SR.ConvertInvalidPrimitive, strFormat, nameof(ImageFormat)));
		}

		/// <summary>
		/// Converts the given <see cref="ImageFormat"/> object to another type, using the specified context and culture information.
		/// </summary>
		/// <param name="context">An optional format context that can provide additional information.</param>
		/// <param name="culture">The culture to use for conversion.</param>
		/// <param name="value">The <see cref="ImageFormat"/> object to convert.</param>
		/// <param name="destinationType">The type to convert to.</param>
		/// <returns>An object representing the converted value.</returns>
		/// <exception cref="NotSupportedException">Thrown if the conversion cannot be performed.</exception>
		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is ImageFormat imgFormat)
			{
				// Convert to string representation.
				if (destinationType == typeof(string))
				{
					return imgFormat.ToString();
				}

				// Convert to InstanceDescriptor for serialization support.
				if (destinationType == typeof(InstanceDescriptor))
				{
					if (imgFormat.Guid.Equals(ImageFormat.Svg.Guid))
					{
						return new InstanceDescriptor(typeof(ImageFormat).GetProperty(nameof(ImageFormat.Svg)), null);
					}

					if (imgFormat.Guid.Equals(ImageFormat.Pdf.Guid))
					{
						return new InstanceDescriptor(typeof(ImageFormat).GetProperty(nameof(ImageFormat.Pdf)), null);
					}

					string? strFormat = null;
					if (imgFormat.Guid.Equals(ImageFormat.Bmp.Guid))
						strFormat = "Bmp";
					else if (imgFormat.Guid.Equals(ImageFormat.Emf.Guid))
						strFormat = "Emf";
					else if (imgFormat.Guid.Equals(ImageFormat.Exif.Guid))
						strFormat = "Exif";
					else if (imgFormat.Guid.Equals(ImageFormat.Gif.Guid))
						strFormat = "Gif";
					else if (imgFormat.Guid.Equals(ImageFormat.Icon.Guid))
						strFormat = "Icon";
					else if (imgFormat.Guid.Equals(ImageFormat.Jpeg.Guid))
						strFormat = "Jpeg";
					else if (imgFormat.Guid.Equals(ImageFormat.MemoryBmp.Guid))
						strFormat = "MemoryBmp";
					else if (imgFormat.Guid.Equals(ImageFormat.Png.Guid))
						strFormat = "Png";
					else if (imgFormat.Guid.Equals(ImageFormat.Tiff.Guid))
						strFormat = "Tiff";
					else if (imgFormat.Guid.Equals(ImageFormat.Wmf.Guid))
						strFormat = "Wmf";

					if (strFormat != null)
					{
						// Use the static property for known formats.
						return new InstanceDescriptor(typeof(ImageFormat).GetProperty(strFormat), null);
					}
					else
					{
						// Use the constructor for custom formats.
						var ctor = typeof(ImageFormat).GetConstructor(new Type[] { typeof(Guid) });
						return new InstanceDescriptor(ctor, new object[] { imgFormat.Guid });
					}
				}
			}

			// Defer to the base implementation for unsupported conversions.
			return base.ConvertTo(context, culture, value, destinationType);
		}

		/// <summary>
		/// Returns a collection of standard <see cref="ImageFormat"/> values supported by this converter.
		/// </summary>
		/// <param name="context">An optional format context that can provide additional information.</param>
		/// <returns>
		/// A <see cref="TypeConverter.StandardValuesCollection"/> containing the standard <see cref="ImageFormat"/> values,
		/// or <c>null</c> if the data type does not support a standard set of values.
		/// </returns>
		public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
		{
			return new TypeConverter.StandardValuesCollection(new ImageFormat[]
			{
				ImageFormat.MemoryBmp,
				ImageFormat.Bmp,
				ImageFormat.Emf,
				ImageFormat.Wmf,
				ImageFormat.Gif,
				ImageFormat.Jpeg,
				ImageFormat.Png,
				ImageFormat.Tiff,
				ImageFormat.Exif,
				ImageFormat.Icon,
				ImageFormat.Heif,
				ImageFormat.Webp,
				ImageFormat.Svg,
				ImageFormat.Pdf,
				ImageFormat.Jpeg2000,
				ImageFormat.Psd,
				ImageFormat.JpegXl
			});
		}

		/// <summary>
		/// Returns whether this object supports a standard set of values that can be picked from a list.
		/// </summary>
		/// <param name="context">An optional format context that can provide additional information.</param>
		/// <returns><c>true</c> if standard values are supported; otherwise, <c>false</c>.</returns>
		public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
			=> true;
	}
}
