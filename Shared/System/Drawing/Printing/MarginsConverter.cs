// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using System.Reflection;

namespace System.Drawing.Printing;

/// <summary>
/// Provides a <see cref="TypeConverter"/> for <see cref="Margins"/>.
/// </summary>
/// <remarks>
/// The string form is the four margins in hundredths of an inch, in the order left, right, top, bottom, separated by
/// the list separator of the culture (for example <c>"100, 100, 100, 100"</c> with the invariant culture).
/// </remarks>
public class MarginsConverter : ExpandableObjectConverter
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MarginsConverter"/> class.
	/// </summary>
	public MarginsConverter()
	{
	}

	/// <summary>
	/// Returns whether this converter can convert an object of the specified source type to the native type of the
	/// converter using the specified context.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="sourceType">A <see cref="Type"/> that represents the type from which you want to convert.</param>
	/// <returns><see langword="true"/> if an object can perform the conversion; otherwise, <see langword="false"/>.</returns>
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
		=> sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

	/// <summary>
	/// Returns whether this converter can convert an object to the given destination type using the context.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="destinationType">A <see cref="Type"/> that represents the type to which you want to convert.</param>
	/// <returns><see langword="true"/> if this converter can perform the conversion; otherwise, <see langword="false"/>.</returns>
	public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
		=> destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

	/// <summary>
	/// Converts the specified object to the converter's native type.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="culture">A <see cref="CultureInfo"/> that provides the language to convert to.</param>
	/// <param name="value">The <see cref="object"/> to convert.</param>
	/// <returns>An <see cref="object"/> that represents the converted value.</returns>
	/// <exception cref="ArgumentException"><paramref name="value"/> does not contain values for all four margins.</exception>
	/// <exception cref="NotSupportedException">The conversion cannot be performed.</exception>
	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
	{
		if (value is not string text)
		{
			return base.ConvertFrom(context, culture, value);
		}

		text = text.Trim();
		if (text.Length == 0)
		{
			return null;
		}

		culture ??= CultureInfo.CurrentCulture;
		char separator = culture.TextInfo.ListSeparator[0];
		string[] parts = text.Split(separator);
		if (parts.Length != 4)
		{
			throw new ArgumentException(
				$"Text \"{text}\" cannot be parsed. The expected text format is \"Left{separator}Right{separator}Top{separator}Bottom\".",
				nameof(value));
		}

		TypeConverter intConverter = TypeDescriptor.GetConverter(typeof(int));
		int[] values = new int[4];
		for (int i = 0; i < 4; i++)
		{
			values[i] = (int)intConverter.ConvertFromString(context, culture, parts[i].Trim())!;
		}

		return new Margins(values[0], values[1], values[2], values[3]);
	}

	/// <summary>
	/// Converts the given value object to the specified destination type using the specified context and arguments.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="culture">A <see cref="CultureInfo"/> that provides the language to convert to.</param>
	/// <param name="value">The <see cref="object"/> to convert.</param>
	/// <param name="destinationType">The <see cref="Type"/> to which to convert the value.</param>
	/// <returns>An <see cref="object"/> that represents the converted value.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="destinationType"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The conversion cannot be performed.</exception>
	public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
	{
		if (destinationType is null)
		{
			throw new ArgumentNullException(nameof(destinationType));
		}

		if (value is Margins margins)
		{
			if (destinationType == typeof(string))
			{
				culture ??= CultureInfo.CurrentCulture;
				string separator = culture.TextInfo.ListSeparator + " ";
				TypeConverter intConverter = TypeDescriptor.GetConverter(typeof(int));
				return string.Join(
					separator,
					intConverter.ConvertToString(context, culture, margins.Left),
					intConverter.ConvertToString(context, culture, margins.Right),
					intConverter.ConvertToString(context, culture, margins.Top),
					intConverter.ConvertToString(context, culture, margins.Bottom));
			}

			if (destinationType == typeof(InstanceDescriptor))
			{
				ConstructorInfo? constructor = typeof(Margins).GetConstructor([typeof(int), typeof(int), typeof(int), typeof(int)]);
				if (constructor is not null)
				{
					return new InstanceDescriptor(constructor, new object[] { margins.Left, margins.Right, margins.Top, margins.Bottom });
				}
			}
		}

		return base.ConvertTo(context, culture, value, destinationType);
	}

	/// <summary>
	/// Creates an <see cref="object"/> given a set of property values for the object.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="propertyValues">An <see cref="IDictionary"/> of new property values.</param>
	/// <returns>A <see cref="Margins"/> with the specified values.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="propertyValues"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A property value is missing or is not an <see cref="int"/>.</exception>
	public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
	{
		if (propertyValues is null)
		{
			throw new ArgumentNullException(nameof(propertyValues));
		}

		if (propertyValues["Left"] is not int left
			|| propertyValues["Right"] is not int right
			|| propertyValues["Top"] is not int top
			|| propertyValues["Bottom"] is not int bottom)
		{
			throw new ArgumentException("One or more entries are not valid in the IDictionary parameter. Verify that all values match up to the object's properties.", nameof(propertyValues));
		}

		return new Margins(left, right, top, bottom);
	}

	/// <summary>
	/// Returns whether changing a value on this object requires a call to the
	/// <see cref="CreateInstance(ITypeDescriptorContext, IDictionary)"/> method to create a new value, using the
	/// specified context.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <returns>This method always returns <see langword="true"/>.</returns>
	public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;
}
