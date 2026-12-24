// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Resources;
using System.Globalization;
using System.Text;

namespace System.Drawing;

/// <summary>
/// FontConverter is a class that can be used to convert fonts from one data type to another.
/// Access this class through the TypeDescriptor.
/// </summary>
public class FontConverter : TypeConverter
{
	private const string StylePrefix = "style=";

	// DEFAULT_CHARSET, the character set of a font made without one.
	private const byte DefaultCharSet = 1;
	private const string WeightPrefix = "weight=";
	private const string LetterSpacingPrefix = "letterSpacing=";
	private const string LineHeightPrefix = "lineHeight=";

	/// <inheritdoc/>
	public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
		=> true;

	/// <inheritdoc/>
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
		=> sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

	/// <inheritdoc/>
	public override bool CanConvertTo(ITypeDescriptorContext? context, [NotNullWhen(true)] Type? destinationType)
		=> destinationType == typeof(string) || destinationType == typeof(InstanceDescriptor);

	/// <inheritdoc/>
	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
	{
		if (!(value is string font))
		{
			return base.ConvertFrom(context, culture, value);
		}

		font = font?.Trim() ?? string.Empty;

		// Expected string format: "name[, size[, units[, style=style1[, style2[...]]]]]"
		// Example using 'vi-VN' culture: "Microsoft Sans Serif, 8,25pt, style=Italic, Bold"
		// The properties SDM adds follow when they are set: ", weight=600, letterSpacing=0,5, lineHeight=1,5"
		if (font.Length == 0)
		{
			return null;
		}

		culture ??= CultureInfo.CurrentCulture;

		char separator = culture.TextInfo.ListSeparator[0]; // For vi-VN: ','
		string fontName = font; // start with the assumption that only the font name was provided.
		string? style = null;
		string? sizeStr = null;
		float fontSize = 8.25f;
		FontStyle fontStyle = FontStyle.Regular;
		GraphicsUnit units = GraphicsUnit.Point;
		float weight = 0F, letterSpacing = 0F, lineHeight = 0F;

		// Get the index of the first separator (would indicate the end of the name in the string).
		int nameIndex = font.IndexOf(separator);

		if (nameIndex < 0)
		{
			return new Font(fontName, fontSize, fontStyle, units);
		}

		// Some parameters are provided in addition to name.
		fontName = font.Substring(0, nameIndex);

		// The properties SDM adds, taken off the end of the string.
		string description = font;
		lineHeight = TakeNumber(LineHeightPrefix);
		letterSpacing = TakeNumber(LetterSpacingPrefix);
		weight = TakeNumber(WeightPrefix);
		if (weight != 0 && (weight is < 1 or > 1000 || weight != (int)weight))
		{
			throw new ArgumentException(string.Format(SR.TextParseFailedFormat, description, WeightPrefix + "1-1000"), nameof(value));
		}

		if (lineHeight < 0)
		{
			throw new ArgumentException(string.Format(SR.TextParseFailedFormat, description, LineHeightPrefix + "1" + culture.NumberFormat.NumberDecimalSeparator + "5"), nameof(value));
		}

		if (nameIndex < font.Length - 1)
		{
			// Get the style index (if any). The size is a bit problematic because it can be formatted differently
			// depending on the culture, we'll parse it last.
			int styleIndex = culture.CompareInfo.IndexOf(font, StylePrefix, CompareOptions.IgnoreCase);

			if (styleIndex != -1)
			{
				// style found.
				style = font.Substring(styleIndex, font.Length - styleIndex);

				// Get the mid-substring containing the size information.
				sizeStr = font.Substring(nameIndex + 1, styleIndex - nameIndex - 1);
			}
			else
			{
				// no style.
				sizeStr = font.Substring(nameIndex + 1);
			}

			// Parse size.
			(string? Size, string? Unit) unitTokens = ParseSizeTokens(sizeStr, separator);

			if (unitTokens.Size != null)
			{
				try
				{
					fontSize = (float)GetFloatConverter().ConvertFromString(context, culture, unitTokens.Size)!;
				}
				catch
				{
					// Exception from converter is too generic.
					throw new ArgumentException(string.Format(SR.TextParseFailedFormat, font, $"name{separator} size[units[{separator} style=style1[{separator} style2{separator} ...]]]"), nameof(value));
				}
			}

			if (unitTokens.Unit != null)
			{
				// ParseGraphicsUnits throws an ArgumentException if format is invalid.
				units = ParseGraphicsUnits(unitTokens.Unit);
			}

			if (style != null)
			{
				// Parse FontStyle
				style = style.Substring(6); // style string always starts with style=
				string[] styleTokens = style.Split(separator);

				for (int tokenCount = 0; tokenCount < styleTokens.Length; tokenCount++)
				{
					string styleText = styleTokens[tokenCount];
					styleText = styleText.Trim();

					fontStyle |= (FontStyle)Enum.Parse(typeof(FontStyle), styleText, true);

					// Enum.IsDefined doesn't do what we want on flags enums...
					FontStyle validBits = FontStyle.Regular | FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout;
					if ((fontStyle | validBits) != validBits)
					{
						throw new InvalidEnumArgumentException(nameof(style), (int)fontStyle, typeof(FontStyle));
					}
				}
			}
		}

		Font result = new(fontName, fontSize, fontStyle, units);
		return weight == 0 && letterSpacing == 0 && lineHeight == 0 ? result : result.With((int)weight, letterSpacing, lineHeight);

		// Removes "prefix<number>" from the string and returns the number, 0 when it is not there.
		float TakeNumber(string prefix)
		{
			int at = culture.CompareInfo.IndexOf(font, prefix, nameIndex, CompareOptions.IgnoreCase);
			if (at < 0)
			{
				return 0F;
			}

			// The number ends at the next property: a comma can be its decimal separator and the list separator.
			int start = at + prefix.Length;
			int end = font.IndexOf('=', start);
			if (end < 0)
			{
				end = font.Length;
			}
			else
			{
				while (end > start && char.IsLetter(font[end - 1]))
				{
					end--;
				}
			}

			string number = font.Substring(start, end - start).Trim().TrimEnd(separator).Trim();
			if (!float.TryParse(number, NumberStyles.Float, culture, out float parsed) || float.IsNaN(parsed) || float.IsInfinity(parsed))
			{
				throw new ArgumentException(string.Format(SR.TextParseFailedFormat, description, prefix + "1" + culture.NumberFormat.NumberDecimalSeparator + "5"), nameof(value));
			}

			font = (font.Substring(0, at) + font.Substring(end)).TrimEnd().TrimEnd(separator);
			return parsed;
		}

		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "TypeDescriptor.GetConverter is safe for primitive types.")]
		static TypeConverter GetFloatConverter() => TypeDescriptor.GetConverter(typeof(float));
	}

	private (string? Size, string? Units) ParseSizeTokens(string text, char separator)
	{
		string? size = null;
		string? units = null;

		text = text.Trim();

		int length = text.Length;
		int splitPoint;

		if (length > 0)
		{
			// text is expected to have a format like " 8,25pt, ". Leading and trailing spaces (trimmed above),
			// last comma, unit and decimal value may not appear.  We need to make it ####.##CC
			for (splitPoint = 0; splitPoint < length; splitPoint++)
			{
				if (char.IsLetter(text[splitPoint]))
				{
					break;
				}
			}

			char[] trimChars = new char[] { separator, ' ' };

			if (splitPoint > 0)
			{
				size = text.Substring(0, splitPoint);

				// Trimming spaces between size and units.
				size = size.Trim(trimChars);
			}

			if (splitPoint < length)
			{
				units = text.Substring(splitPoint);
				units = units.TrimEnd(trimChars);
			}
		}

		return (size, units);
	}

	private GraphicsUnit ParseGraphicsUnits(string units) =>
		units switch
		{
			"display" => GraphicsUnit.Display,
			"doc" => GraphicsUnit.Document,
			"pt" => GraphicsUnit.Point,
			"in" => GraphicsUnit.Inch,
			"mm" => GraphicsUnit.Millimeter,
			"px" => GraphicsUnit.Pixel,
			"world" => GraphicsUnit.World,
			_ => throw new ArgumentException(string.Format(SR.InvalidArgumentValueFontConverter, units))
		};

	/// <inheritdoc/>
	public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
	{
		if (value is Font font)
		{
			if (destinationType == typeof(string))
			{
				culture ??= CultureInfo.CurrentCulture;

				var sb = new StringBuilder();

				sb.Append(font.RequestedName);
				sb.Append(culture.TextInfo.ListSeparator[0]);
				sb.Append(" ");
				sb.Append(font.Size.ToString(culture.NumberFormat));

				switch (font.Unit)
				{
					case GraphicsUnit.Display:
						sb.Append("display");
						break;

					case GraphicsUnit.Document:
						sb.Append("doc");
						break;

					case GraphicsUnit.Point:
						sb.Append("pt");
						break;

					case GraphicsUnit.Inch:
						sb.Append("in");
						break;

					case GraphicsUnit.Millimeter:
						sb.Append("mm");
						break;

					case GraphicsUnit.Pixel:
						sb.Append("px");
						break;

					case GraphicsUnit.World:
						sb.Append("world");
						break;
				}

				if (font.Style != FontStyle.Regular)
				{
					sb.Append(culture.TextInfo.ListSeparator[0]);
					sb.Append(" style=");
					sb.Append(font.Style.ToString());
				}

				if (font.ShouldSerializeWeight())
				{
					AppendNumber(WeightPrefix, font.Weight);
				}

				if (font.ShouldSerializeLetterSpacing())
				{
					AppendNumber(LetterSpacingPrefix, font.LetterSpacing);
				}

				if (font.ShouldSerializeLineHeight())
				{
					AppendNumber(LineHeightPrefix, font.LineHeight);
				}

				return sb.ToString();

				void AppendNumber(string prefix, float number)
					=> sb.Append(culture.TextInfo.ListSeparator[0]).Append(' ').Append(prefix).Append(number.ToString(culture.NumberFormat));
			}

			if (destinationType == typeof(InstanceDescriptor))
			{
				// The shortest constructor that has all that is set, as System.Drawing.Common. The last one is SDM's.
				bool weight = font.ShouldSerializeWeight(), letterSpacing = font.ShouldSerializeLetterSpacing(), lineHeight = font.ShouldSerializeLineHeight();
				int count =
					weight || letterSpacing || lineHeight ? 9 :
					font.GdiVerticalFont ? 6 :
					font.GdiCharSet != DefaultCharSet ? 5 :
					font.Unit != GraphicsUnit.Point ? 4 :
					font.Style != FontStyle.Regular ? 3 : 2;

				Type[] types = [typeof(string), typeof(float), typeof(FontStyle), typeof(GraphicsUnit), typeof(byte), typeof(bool), typeof(int), typeof(float), typeof(float)];
				object[] args =
				[
					font.RequestedName, font.Size, font.Style, font.Unit, font.GdiCharSet, font.GdiVerticalFont,
					weight ? font.Weight : 0, letterSpacing ? font.LetterSpacing : 0F, lineHeight ? font.LineHeight : 0F,
				];
				Array.Resize(ref types, count);
				Array.Resize(ref args, count);

				return new InstanceDescriptor(typeof(Font).GetConstructor(types), args);
			}
		}

		return base.ConvertTo(context, culture, value, destinationType);
	}

	/// <inheritdoc/>
	public override bool GetPropertiesSupported(ITypeDescriptorContext? context)
		=> true;

	/// <summary>
	/// Returns the properties of a <see cref="Font"/>, sorted with <see cref="Font.Name"/>, <see cref="Font.Size"/>
	/// and <see cref="Font.Unit"/> first, as System.Drawing.Common does. <see cref="Font.Weight"/>,
	/// <see cref="Font.LetterSpacing"/> and <see cref="Font.LineHeight"/> are <see langword="null"/> when they are not set,
	/// so that <see cref="CreateInstance"/> does not set them on the font it makes from the values. <see cref="Font.Name"/> is
	/// the family that was asked for, also when it is not installed and the font is drawn with another one.
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="value">The font.</param>
	/// <param name="attributes">The attributes that filter the properties.</param>
	/// <returns>The properties.</returns>
	[RequiresUnreferencedCode("The Type of value cannot be statically discovered.")]
	public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object? value, Attribute[]? attributes)
		=> value is Font
			? new PropertyDescriptorCollection(TypeDescriptor.GetProperties(value, attributes).Cast<PropertyDescriptor>().Select(FontProperty.Wrap).ToArray())
				.Sort([nameof(Font.Name), nameof(Font.Size), nameof(Font.Unit)])
			: base.GetProperties(context, value!, attributes)!;

	/// <inheritdoc/>
	public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context)
		=> true;

	/// <summary>
	/// Creates a <see cref="Font"/> from the values of its properties: <c>Name</c>, <c>Size</c>, <c>Unit</c>,
	/// <c>Bold</c>, <c>Italic</c>, <c>Underline</c>, <c>Strikeout</c>, <c>GdiCharSet</c>, <c>GdiVerticalFont</c>,
	/// <c>Weight</c>, <c>LetterSpacing</c> and <c>LineHeight</c> (the last three stay unset when missing).
	/// Missing values default to "Tahoma", 8 points, regular, character set 1 (DEFAULT_CHARSET), horizontal.
	/// GDI+ parity: unverified (the defaults of System.Drawing.Common for missing values).
	/// </summary>
	/// <param name="context">An <see cref="ITypeDescriptorContext"/> that provides a format context.</param>
	/// <param name="propertyValues">The property values.</param>
	/// <returns>The new font.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="propertyValues"/> is <see langword="null"/>.</exception>
	public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
	{
		if (propertyValues == null)
		{
			throw new ArgumentNullException(nameof(propertyValues));
		}

		string name = propertyValues["Name"] as string ?? "Tahoma";
		float size = propertyValues["Size"] is float s ? s : 8F;
		GraphicsUnit unit = propertyValues["Unit"] is GraphicsUnit u ? u : GraphicsUnit.Point;
		byte charSet = propertyValues["GdiCharSet"] is byte c ? c : (byte)1;
		bool vertical = propertyValues["GdiVerticalFont"] is bool v && v;

		FontStyle style = FontStyle.Regular;
		if (propertyValues["Bold"] is bool bold && bold)
		{
			style |= FontStyle.Bold;
		}

		if (propertyValues["Italic"] is bool italic && italic)
		{
			style |= FontStyle.Italic;
		}

		if (propertyValues["Strikeout"] is bool strikeout && strikeout)
		{
			style |= FontStyle.Strikeout;
		}

		if (propertyValues["Underline"] is bool underline && underline)
		{
			style |= FontStyle.Underline;
		}

		Font font = new(name, size, style, unit, charSet, vertical);
		int weight = propertyValues["Weight"] is int w ? w : 0;
		float letterSpacing = propertyValues["LetterSpacing"] is float l ? l : 0F;
		float lineHeight = propertyValues["LineHeight"] is float h ? h : 0F;
		return weight == 0 && letterSpacing == 0 && lineHeight == 0 ? font : font.With(weight, letterSpacing, lineHeight);
	}

	/// <summary>
	/// <see cref="Font.Weight"/>, <see cref="Font.LetterSpacing"/> or <see cref="Font.LineHeight"/> as an optional value:
	/// null when it is not set; or <see cref="Font.Name"/> as the family that was asked for. A font does not change: a new value makes a new font (<see cref="CreateInstance"/>).
	/// </summary>
	private sealed class FontProperty : PropertyDescriptor
	{
		private readonly PropertyDescriptor property;

		private FontProperty(PropertyDescriptor property, Type type)
			: base(property.Name, property.Attributes.Cast<Attribute>().Where(a => a is not ReadOnlyAttribute).ToArray())
		{
			this.property = property;
			this.PropertyType = type;
		}

		public override Type ComponentType => this.property.ComponentType;

		public override bool IsReadOnly => true;

		public override Type PropertyType { get; }

		public static PropertyDescriptor Wrap(PropertyDescriptor property) => property.Name switch
		{
			nameof(Font.Name) => new FontProperty(property, typeof(string)),
			nameof(Font.Weight) => new FontProperty(property, typeof(int?)),
			nameof(Font.LetterSpacing) or nameof(Font.LineHeight) => new FontProperty(property, typeof(float?)),
			_ => property,
		};

		public override bool CanResetValue(object component) => false;

		public override object? GetValue(object? component)
			=> component is not Font font ? null :
				this.Name == nameof(Font.Name) ? font.RequestedName :
				this.IsSet(font) ? this.property.GetValue(font) : null;

		public override void ResetValue(object component)
		{
		}

		public override void SetValue(object? component, object? value)
		{
		}

		public override bool ShouldSerializeValue(object component) => component is Font font && this.IsSet(font);

		private bool IsSet(Font font) => this.Name switch
		{
			nameof(Font.Name) => this.property.ShouldSerializeValue(font),
			nameof(Font.Weight) => font.ShouldSerializeWeight(),
			nameof(Font.LetterSpacing) => font.ShouldSerializeLetterSpacing(),
			_ => font.ShouldSerializeLineHeight(),
		};
	}

	/// <summary>
	/// <para>Converts font units to and from other unit types.</para>
	/// <para>This API supports the product infrastructure and is not intended to be used directly from your code.</para>
	/// </summary>
	public class FontUnitConverter : EnumConverter
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="FontUnitConverter"/> class.
		/// </summary>
		public FontUnitConverter()
			: base(typeof(GraphicsUnit))
		{
		}

		/// <inheritdoc/>
		public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
		{
			if (this.Values is null)
			{
				base.GetStandardValues(context); // Sets values.
				ArrayList filteredValues = new(this.Values!);
				filteredValues.Remove(GraphicsUnit.Display);
				this.Values = new StandardValuesCollection(filteredValues);
			}

			return this.Values;
		}
	}

	/// <summary>
	/// <para>
	/// FontNameConverter is a type converter that is used to convert a font name to and from various
	/// other representations.
	/// </para>
	/// <para>This API supports the product infrastructure and is not intended to be used directly from your code.</para>
	/// </summary>
	public sealed class FontNameConverter : TypeConverter, IDisposable
	{
		private readonly FontFamily[] fonts;
		private StandardValuesCollection? values;

		/// <summary>
		/// Initializes a new instance of the <see cref="FontNameConverter" /> class.
		/// </summary>
		public FontNameConverter() => this.fonts = FontFamily.Families;

		/// <summary>Releases nothing: the converter holds no resources (System.Drawing.Common compatibility).</summary>
		void IDisposable.Dispose()
		{
		}

		/// <summary>
		/// Determines if this converter can convert an object in the given source type to the native type of the converter.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext" /> that can be used to extract additional information about the environment this converter is being invoked from. This may be <see langword="null" />, so you should always check. Also, properties on the context object may return <see langword="null" />.</param>
		/// <param name="sourceType">The type you wish to convert from.</param>
		/// <returns>
		/// <see langword="true" /> if the converter can perform the conversion; otherwise, <see langword="false" />.
		/// </returns>
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

		/// <summary>
		/// Converts the given object to the converter's native type.
		/// </summary>
		/// <param name="context">An <see cref="ITypeDescriptorContext" /> that can be used to extract additional information about the environment this converter is being invoked from. This may be <see langword="null" />, so you should always check. Also, properties on the context object may return <see langword="null" />.</param>
		/// <param name="culture">A <see cref="CultureInfo" /> to use to perform the conversion</param>
		/// <param name="value">The object to convert.</param>
		/// <exception cref="NotSupportedException">The conversion cannot be completed.</exception>
		/// <returns>The converted object.</returns>
		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
			=> value is string strValue
			? this.MatchFontName(strValue, context)
			: base.ConvertFrom(context, culture, value);

		/// <inheritdoc/>
		public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
			=> false;

		/// <inheritdoc/>
		public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
			=> true;

		/// <inheritdoc/>
		public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
		{
			if (this.values is not null)
			{
				return this.values;
			}

			string[] fonts = new string[this.fonts.Length];
			for (int i = 0; i < this.fonts.Length; i++)
			{
				fonts[i] = this.fonts[i].Name;
			}

			Array.Sort(fonts, Comparer.Default);

			return this.values = new StandardValuesCollection(fonts);
		}

		private string MatchFontName(string name, ITypeDescriptorContext? context)
		{
			// Try a partial match
			string? bestMatch = null;

			foreach (string fontName in this.GetStandardValues(context))
			{
				if (fontName.Equals(name, StringComparison.InvariantCultureIgnoreCase))
				{
					// For an exact match, return immediately
					return fontName;
				}

				if (fontName.StartsWith(name, StringComparison.InvariantCultureIgnoreCase))
				{
					if (bestMatch == null || fontName.Length <= bestMatch.Length)
					{
						bestMatch = fontName;
					}
				}
			}

			// No match... fall back on whatever was provided
			return bestMatch ?? name;
		}
	}
}
