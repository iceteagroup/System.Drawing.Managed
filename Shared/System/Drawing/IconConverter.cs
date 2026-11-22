// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Resources;
using System.Globalization;

namespace System.Drawing;

/// <summary>
/// Converts an <see cref="Icon"/> object from one data type to another: from a byte array (an ICO file), and to a
/// byte array, a string, an <see cref="Image"/> or a <see cref="Bitmap"/>.
/// </summary>
public class IconConverter : ExpandableObjectConverter
{
	/// <summary>
	/// Determines whether this <see cref="IconConverter"/> can convert an instance of a specified type to an
	/// <see cref="Icon"/>, using the specified context.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="sourceType">A <see cref="Type"/> that represents the type you want to convert from.</param>
	/// <returns><see langword="true"/> for a byte array.</returns>
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
		=> sourceType == typeof(byte[]);

	/// <summary>
	/// Determines whether this <see cref="IconConverter"/> can convert an <see cref="Icon"/> to an instance of a
	/// specified type, using the specified context.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="destinationType">A <see cref="Type"/> that represents the type you want to convert to.</param>
	/// <returns><see langword="true"/> for a byte array, a string, an <see cref="Image"/> or a <see cref="Bitmap"/>.</returns>
	public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
		=> destinationType == typeof(Image) || destinationType == typeof(Bitmap) || destinationType == typeof(byte[]) || base.CanConvertTo(context, destinationType);

	/// <summary>
	/// Converts a byte array (an ICO file) to an <see cref="Icon"/>.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="culture">A <see cref="CultureInfo"/> that holds information about a specific culture.</param>
	/// <param name="value">The object to be converted.</param>
	/// <returns>The new <see cref="Icon"/>.</returns>
	/// <exception cref="NotSupportedException">The conversion cannot be performed.</exception>
	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		=> value is byte[] bytes
			? new Icon(new MemoryStream(bytes))
			: base.ConvertFrom(context, culture, value);

	/// <summary>
	/// Converts an <see cref="Icon"/> to a byte array (the ICO file), a string, an <see cref="Image"/> or a
	/// <see cref="Bitmap"/>.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="culture">A <see cref="CultureInfo"/> that holds information about a specific culture.</param>
	/// <param name="value">The object to convert.</param>
	/// <param name="destinationType">The type to convert to.</param>
	/// <returns>The converted object.</returns>
	/// <exception cref="NotSupportedException">The conversion cannot be performed.</exception>
	public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
	{
		if (destinationType == typeof(Image) || destinationType == typeof(Bitmap))
		{
			if (value is Icon icon)
			{
				return icon.ToBitmap();
			}
		}
		else if (destinationType == typeof(byte[]))
		{
			if (value is Icon icon)
			{
				using MemoryStream ms = new();
				icon.Save(ms);
				return ms.ToArray();
			}

			// GDI+ parity: unverified (null converts to an empty array, like ImageConverter).
			if (value is null)
			{
				return Array.Empty<byte>();
			}
		}
		else if (destinationType == typeof(string))
		{
			if (value is null)
			{
				return SR.none;
			}

			if (value is Icon)
			{
				return value.ToString();
			}
		}

		return base.ConvertTo(context, culture, value, destinationType);
	}
}
