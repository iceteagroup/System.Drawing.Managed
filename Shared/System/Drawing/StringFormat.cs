// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
using System.Drawing.Text;
using System.Runtime.Versioning;

namespace System.Drawing;

/// <summary>
/// Encapsulates text layout information (such as alignment, orientation and tab stops),
/// display manipulations (such as ellipsis insertion and national digit substitution) and OpenType features.
/// This class cannot be inherited.
/// </summary>
public sealed class StringFormat : MarshalByRefObject, ICloneable, IDisposable
{
	/// <summary>
	/// Initializes a new instance of the <see cref="StringFormat"/> class.
	/// </summary>
	[ResourceExposure(ResourceScope.Process)]
	[ResourceConsumption(ResourceScope.Process)]
	public StringFormat()
		: this(0, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="StringFormat"/> class.
	/// </summary>
	/// <param name="options">The <see cref="StringFormatFlags"/> enumeration for the new StringFormat object.</param>
	[ResourceExposure(ResourceScope.Process)]
	[ResourceConsumption(ResourceScope.Process)]
	public StringFormat(StringFormatFlags options)
		: this(options, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="StringFormat"/> class.
	/// </summary>
	/// <param name="options">The <see cref="StringFormatFlags"/> enumeration for the new StringFormat object.</param>
	/// <param name="language">A value that indicates the language of the text.</param>
	public StringFormat(StringFormatFlags options, int language)
	{
		this.FormatFlags = options;
		this.Language = language;
		this.Trimming = StringTrimming.Character;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="StringFormat"/> class.
	/// </summary>
	/// <param name="format">
	/// The <see cref="StringFormat"/> object from which to initialize the new <see cref="StringFormat"/> object.
	/// </param>
	[ResourceExposure(ResourceScope.Process)]
	[ResourceConsumption(ResourceScope.Process)]
	public StringFormat(StringFormat format)
	{
		if (format is null)
		{
			throw new ArgumentNullException(nameof(format));
		}

		this.Language = format.Language;
		this.Alignment = format.Alignment;
		this.FormatFlags = format.FormatFlags;
		this.HotkeyPrefix = format.HotkeyPrefix;
		this.LineAlignment = format.LineAlignment;
		this.Trimming = format.Trimming;
		this.CopyLayoutSettings(format);
	}

	/// <summary>
	/// Gets a value that indicates the language of the text.
	/// </summary>
	internal int Language { get; private set; }

	/// <summary>
	/// Gets or sets horizontal alignment of the string.
	/// </summary>
	public StringAlignment Alignment { get; set; }

	/// <summary>
	/// Gets or sets a <see cref="StringFormatFlags"/> enumeration that contains formatting information.
	/// </summary>
	public StringFormatFlags FormatFlags { get; set; }

	/// <summary>
	/// Gets or sets the <see cref="HotkeyPrefix"/> object for this <see cref="StringFormat"/> object.
	/// </summary>
	public HotkeyPrefix HotkeyPrefix { get; set; }

	/// <summary>
	/// Gets or sets the vertical alignment of the string.
	/// </summary>
	public StringAlignment LineAlignment { get; set; }

	/// <summary>
	/// Gets or sets the StringTrimming enumeration for this <see cref="StringFormat"/> object.
	/// </summary>
	/// <remarks>Like GDI+, a new <see cref="StringFormat"/> trims to the nearest character.</remarks>
	public StringTrimming Trimming { get; set; }

	/// <summary>
	/// Gets the language that is used when local digits are substituted for western digits.
	/// </summary>
	public int DigitSubstitutionLanguage { get; private set; }

	/// <summary>
	/// Gets the method to be used for digit substitution.
	/// </summary>
	public StringDigitSubstitute DigitSubstitutionMethod { get; private set; }

	/// <summary>
	/// Gets a value indicating whether this is the typographic layout of <see cref="GenericTypographic"/> (and its
	/// copies): no padding at the ends of the lines, no tracking and no default tab stops. GDI+ keeps this as a
	/// hidden property: a format with the same flags is not typographic.
	/// </summary>
	internal bool IsTypographic { get; private set; }

	/// <summary>
	/// Gets or sets a value indicating whether the layout applies the font's pair kerning (OpenType GPOS pair
	/// adjustments, else the legacy kern table), as browsers do. GDI+ never kerns, so this is off by default and has
	/// no public counterpart; internal callers that need browser-like text (the SVG renderer) set it on their own
	/// format. Copies of the format keep it. Ignored on .NET Framework, where GDI+ lays out the text.
	/// </summary>
	internal bool Kerning { get; set; }

	/// <summary>
	/// Gets the offset of the first tab stop.
	/// </summary>
	internal float FirstTabOffset { get; private set; }

	/// <summary>
	/// Gets the distances between tab stops (an empty array when none are set).
	/// </summary>
	internal float[] TabStops { get; private set; } = [];

	/// <summary>
	/// Gets the character ranges measured by <c>Graphics.MeasureCharacterRanges</c>.
	/// </summary>
	internal CharacterRange[] MeasurableCharacterRanges { get; private set; } = [];

	/// <summary>
	/// Gets a generic default <see cref='StringFormat'/>.
	/// A generic, default <see cref="StringFormat"/> object has the following characteristics:
	/// <list type="bullet">
	/// <item>No string format flags are set.</item>
	/// <item>Character alignment and line alignment are set to <see cref="StringAlignment.Near"/>.</item>
	/// <item>Language ID is set to neutral language, which means that the current language associated with the calling thread is used.</item>
	/// <item>Hot key prefix is set to <see cref="HotkeyPrefix.None"/>. </item>
	/// <item>String trimming is set to <see cref="StringTrimming.Character"/>. </item>
	/// </list>
	/// </summary>
	public static StringFormat GenericDefault => new() { FormatFlags = 0, Trimming = StringTrimming.Character };

	/// <summary>
	/// Gets a generic typographic <see cref='StringFormat'/>.
	/// A generic, typographic <see cref="StringFormat"/> object has the following characteristics:
	/// <list type="bullet">
	/// <item>Format flags are set to <see cref="StringFormatFlags.NoClip"/>, <see cref="StringFormatFlags.FitBlackBox"/> and <see cref="StringFormatFlags.LineLimit"/>.</item>
	/// <item>Character alignment and line alignment are set to <see cref="StringAlignment.Near"/>.</item>
	/// <item>Language ID is set to neutral language, which means that the current language associated with the calling thread is used.</item>
	/// <item>Hot key prefix is set to <see cref="HotkeyPrefix.None"/>. </item>
	/// <item>String trimming is set to <see cref="StringTrimming.None"/>. </item>
	/// </list>
	/// </summary>
	public static StringFormat GenericTypographic
		=> new()
		{
			FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.LineLimit | StringFormatFlags.NoClip,
			Trimming = StringTrimming.None,
			IsTypographic = true,
		};

	/// <inheritdoc/>
	public object Clone()
		=> new StringFormat(this);

	/// <summary>
	/// Gets the tab stops for this <see cref="StringFormat"/> object.
	/// </summary>
	/// <param name="firstTabOffset">The number of spaces between the beginning of a text line and the first tab stop.</param>
	/// <returns>An array of distances (in number of spaces) between tab stops.</returns>
	public float[] GetTabStops(out float firstTabOffset)
	{
		firstTabOffset = this.FirstTabOffset;
		return (float[])this.TabStops.Clone();
	}

	/// <summary>
	/// Sets tab stops for this <see cref="StringFormat"/> object.
	/// </summary>
	/// <param name="firstTabOffset">The number of spaces between the beginning of a line of text and the first tab stop.</param>
	/// <param name="tabStops">An array of distances between tab stops in the units specified by the <c>Graphics.PageUnit</c> property.</param>
	public void SetTabStops(float firstTabOffset, float[] tabStops)
	{
		if (tabStops is null)
		{
			throw new ArgumentNullException(nameof(tabStops));
		}

		if (firstTabOffset < 0 || float.IsNaN(firstTabOffset))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(firstTabOffset));
		}

		this.FirstTabOffset = firstTabOffset;
		this.TabStops = (float[])tabStops.Clone();
	}

	/// <summary>
	/// Specifies an array of <see cref="CharacterRange"/> structures that represent the ranges of characters measured
	/// by a call to the <c>Graphics.MeasureCharacterRanges</c> method.
	/// </summary>
	/// <param name="ranges">An array of <see cref="CharacterRange"/> structures that specifies the ranges of characters measured.</param>
	/// <exception cref="OverflowException">More than 32 character ranges are set.</exception>
	public void SetMeasurableCharacterRanges(CharacterRange[] ranges)
	{
		if (ranges is null)
		{
			throw new ArgumentNullException(nameof(ranges));
		}

		// GDI+ measures at most 32 ranges (ValueOverflow, which .NET reports as an OverflowException).
		if (ranges.Length > 32)
		{
			throw new OverflowException("Arithmetic operation resulted in an overflow.");
		}

		this.MeasurableCharacterRanges = (CharacterRange[])ranges.Clone();
	}

	/// <summary>
	/// Specifies the language and method to be used when local digits are substituted for western digits.
	/// </summary>
	/// <param name="language">A National Language Support (NLS) language identifier that identifies the language that will be used when local digits are substituted for western digits.</param>
	/// <param name="substitute">A member of the <see cref="StringDigitSubstitute"/> enumeration that specifies how digits are displayed.</param>
	public void SetDigitSubstitution(int language, StringDigitSubstitute substitute)
	{
		this.DigitSubstitutionLanguage = language;
		this.DigitSubstitutionMethod = substitute;
	}

	/// <summary>
	/// Marks this format as typographic (see <see cref="IsTypographic"/>), for a format read from a metafile whose
	/// margins and tracking are the typographic ones.
	/// </summary>
	internal void MakeTypographic() => this.IsTypographic = true;

	private void CopyLayoutSettings(StringFormat format)
	{
		this.IsTypographic = format.IsTypographic;
		this.Kerning = format.Kerning;
		this.FirstTabOffset = format.FirstTabOffset;
		this.TabStops = (float[])format.TabStops.Clone();
		this.MeasurableCharacterRanges = (CharacterRange[])format.MeasurableCharacterRanges.Clone();
		this.DigitSubstitutionLanguage = format.DigitSubstitutionLanguage;
		this.DigitSubstitutionMethod = format.DigitSubstitutionMethod;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
	}

	/// <inheritdoc/>
	public override string ToString()
		=> "[StringFormat, FormatFlags=" + this.FormatFlags.ToString() + "]";
}
