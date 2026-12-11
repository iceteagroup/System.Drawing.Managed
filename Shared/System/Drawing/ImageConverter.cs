// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Imaging;
using System.Drawing.Resources;
using System.Drawing.Svg;
using System.Globalization;

namespace System.Drawing
{
	/// <summary>
	/// Provides a type converter to convert <see cref="Image"/> objects to and from various other representations.
	/// This class supports conversion from byte arrays to <see cref="Image"/> objects and vice versa.
	/// </summary>
	public class ImageConverter : TypeConverter
	{
		/// <summary>
		/// Determines whether this converter can convert an object of the specified type to an <see cref="Image"/>, 
		/// using the specified context.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="sourceType">The <see cref="Type"/> to evaluate for conversion.</param>
		/// <returns><see langword="true"/> if the conversion is possible; otherwise, <see langword="false"/>.</returns>
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type? sourceType)
		{
			return sourceType == typeof(byte[]);
		}

		/// <summary>
		/// Determines whether this converter can convert an <see cref="Image"/> to the specified type, 
		/// using the specified context.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="destinationType">The <see cref="Type"/> to evaluate for conversion.</param>
		/// <returns><see langword="true"/> if the conversion is possible; otherwise, <see langword="false"/>.</returns>
		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
		{
			return destinationType == typeof(byte[]) || destinationType == typeof(string);
		}

		/// <summary>
		/// Converts the given object to an <see cref="Image"/> object, using the specified context and culture information.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="culture">The <see cref="CultureInfo"/> to use during conversion.</param>
		/// <param name="value">The object to convert.</param>
		/// <returns>An <see cref="Image"/> object, or <see langword="null"/> if the conversion cannot be performed.</returns>
		/// <exception cref="NotSupportedException">Thrown if the conversion cannot be performed.</exception>
		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			return
				value is byte[] bytes
					? Image.FromStream(new MemoryStream(bytes))
					: base.ConvertFrom(context, culture, value);
		}

		/// <summary>
		/// Converts the given <see cref="Image"/> object to another type, using the specified context and culture information.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="culture">The <see cref="CultureInfo"/> to use during conversion.</param>
		/// <param name="value">The <see cref="Image"/> object to convert.</param>
		/// <param name="destinationType">The <see cref="Type"/> to convert the object to.</param>
		/// <returns>The converted object.</returns>
		/// <exception cref="NotSupportedException">Thrown if the conversion cannot be performed.</exception>
		public override object ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (destinationType == typeof(string))
			{
				if (value == null)
					return SR.none;

				if (value is Image)
					return value.ToString()!;
			}
			else if (destinationType == typeof(byte[]))
			{
				if (value == null)
					return Array.Empty<byte>();

				if (value is Image image)
				{
					var ms = new MemoryStream();
					var format = image.RawFormat;

					 // Avoid using JPEG for serialization as it is a lossy format.
					if (format == ImageFormat.Jpeg)
						format = ImageFormat.Png;

					image.Save(ms, format);
					return ms.ToArray();
				}
			}

			throw GetConvertFromException(value);
		}

		/// <summary>
		/// Retrieves the set of properties for the <see cref="Image"/> type. 
		/// By default, this method returns the properties of the <see cref="Image"/> type; for an
		/// <see cref="SvgImage"/> it adds <see cref="SvgImage.TintColor"/>.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="value">The object to retrieve properties for.</param>
		/// <param name="attributes">An array of <see cref="Attribute"/> objects to filter the properties.</param>
		/// <returns>A <see cref="PropertyDescriptorCollection"/> containing the properties of the <see cref="Image"/> type.</returns>
		[RequiresUnreferencedCode("The Type of value cannot be statically discovered.")]
		public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object? value, Attribute[]? attributes)
		{
			PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(typeof(Image), attributes);
			if (value is SvgImage
				&& TypeDescriptor.GetProperties(typeof(SvgImage), attributes)[nameof(SvgImage.TintColor)] is { } tint)
			{
				var list = new PropertyDescriptor[properties.Count + 1];
				properties.CopyTo(list, 0);
				list[properties.Count] = tint;
				properties = new PropertyDescriptorCollection(list, readOnly: true);
			}

			return properties;
		}

		/// <summary>
		/// Returns whether <see cref="CreateInstance(ITypeDescriptorContext, IDictionary)"/> can create a new image from
		/// changed property values: only for a property whose value is an <see cref="SvgImage"/> (on one component), so
		/// that a property grid edit of <see cref="SvgImage.TintColor"/> assigns a new image to the property.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <returns><see langword="true"/> for an <see cref="SvgImage"/>; otherwise, <see langword="false"/>.</returns>
		public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context)
			=> GetSvgImage(context) != null;

		/// <summary>
		/// Creates a copy of the <see cref="SvgImage"/> of the property described by <paramref name="context"/> with the
		/// <see cref="SvgImage.TintColor"/> of <paramref name="propertyValues"/> (the other values are read-only).
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <param name="propertyValues">The new property values.</param>
		/// <returns>The new <see cref="SvgImage"/>, or <see langword="null"/> when the value is not an SVG image.</returns>
		public override object? CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
		{
			if (propertyValues == null)
			{
				throw new ArgumentNullException(nameof(propertyValues));
			}

			if (GetSvgImage(context) is not { } svg)
			{
				return base.CreateInstance(context, propertyValues);
			}

			var copy = (SvgImage)svg.Clone();
			if (propertyValues[nameof(SvgImage.TintColor)] is Color tint)
			{
				copy.TintColor = tint;
			}

			return copy;
		}

		/// <summary>
		/// Determines whether this object supports properties. 
		/// This implementation always returns <see langword="true"/>.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
		/// <returns><see langword="true"/> if properties are supported; otherwise, <see langword="false"/>.</returns>
		public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

		/// <summary>Returns the <see cref="SvgImage"/> the context edits (a property of one component), or null.</summary>
		private static SvgImage? GetSvgImage(ITypeDescriptorContext? context)
		{
			if (context?.PropertyDescriptor is not { } property || context.Instance is null or object[])
			{
				return null;
			}

			try
			{
				return property.GetValue(context.Instance) as SvgImage;
			}
			catch (Exception e) when (e is ArgumentException or InvalidCastException or ObjectDisposedException or System.Reflection.TargetInvocationException)
			{
				return null;
			}
		}
	}
}
