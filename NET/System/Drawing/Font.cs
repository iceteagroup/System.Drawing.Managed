// Copyright (c) Ice Tea Group LLC.

#if SDC_INTEROP
extern alias sdc;
#endif

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Globalization;
using System.Runtime.Serialization;
using System.Runtime.Versioning;
#if SDC_INTEROP
using Gdi = sdc::System.Drawing;
#endif

namespace System.Drawing
{
	/// <summary>
	/// Defines a particular format for text, including font face, size, and style attributes.
	/// This class cannot be inherited.
	/// </summary>
	[Serializable]
	[TypeConverter(typeof(FontConverter))]
	public sealed partial class Font : MarshalByRefObject, ICloneable, IDisposable, ISerializable
	{
		private const int DEFAULTCHARSET = 1;
		private readonly object syncLock = new();
		private bool isDisposed;

		// backing field for OriginalFontName, do not change, it's accessed through reflection.
#pragma warning disable SA1309 // Field names should not begin with underscore
		private string? _originalFontName;
#pragma warning restore SA1309 // Field names should not begin with underscore

		// backing field for the GdiFont property (a System.Drawing.Common Font), typed IDisposable so that using and disposing
		// a Font never loads System.Drawing.Common, which applications without Windows Forms or WPF do not have.
		private IDisposable? gdipFont;

		// the face used to draw and measure the font, resolved on first use.
		private LayoutFace? face;

		// Weight, LetterSpacing and LineHeight as set; 0 when they are not (then the font's own values apply).
		private int weight;
		private float letterSpacing;
		private float lineHeight;

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize)
			: this(familyName, emSize, FontStyle.Regular)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			FontStyle style)
			: this(familyName, emSize, style, GraphicsUnit.Point)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			GraphicsUnit unit)
			: this(familyName, emSize, FontStyle.Regular, unit)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			FontStyle style,
			GraphicsUnit unit)
			: this(familyName, emSize, style, unit, DEFAULTCHARSET)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <param name="gdiCharSet">A Byte that specifies a GDI character set to use for this font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet)
			: this(familyName, emSize, style, unit, gdiCharSet, IsVerticalName(familyName))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <param name="gdiCharSet">A Byte that specifies a GDI character set to use for this font.</param>
		/// <param name="gdiVerticalFont">A Boolean value indicating whether the new font is derived from a GDI vertical font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet,
			bool gdiVerticalFont)
			=> this.Initialize(new FontFamily(StripVerticalName(familyName), true), familyName, emSize, style, unit, gdiCharSet, gdiVerticalFont);

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class with a weight, a letter spacing and a line height. It is
		/// the constructor that designers write for a font that has any of them (<see cref="FontConverter"/>).
		/// </summary>
		/// <param name="familyName">A string representation of the <see cref="FontFamily"/> for the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <param name="gdiCharSet">A Byte that specifies a GDI character set to use for this font.</param>
		/// <param name="gdiVerticalFont">A Boolean value indicating whether the new font is derived from a GDI vertical font.</param>
		/// <param name="weight">The <see cref="Weight"/>, from 1 to 1000, or 0 to leave it unset.</param>
		/// <param name="letterSpacing">The <see cref="LetterSpacing"/>, in <paramref name="unit"/>, or 0 to leave it unset.</param>
		/// <param name="lineHeight">The <see cref="LineHeight"/>, a multiple of the font size, or 0 to leave it unset.</param>
		/// <exception cref="ArgumentException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentOutOfRangeException">
		/// <paramref name="weight"/>, <paramref name="letterSpacing"/> or <paramref name="lineHeight"/> is not valid.
		/// </exception>
		public Font(
			string familyName,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet,
			bool gdiVerticalFont,
			int weight,
			float letterSpacing,
			float lineHeight)
			: this(familyName, emSize, style, unit, gdiCharSet, gdiVerticalFont)
			=> this.SetTextSettings(weight, letterSpacing, lineHeight);

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class that uses the
		/// specified existing <see cref="Font"/> and <see cref="FontStyle"/> enumeration.
		/// </summary>
		/// <param name="prototype">The existing <see cref="Font"/> from which to create the new <see cref="Font"/>.</param>
		/// <param name="newStyle">
		/// The <see cref="FontStyle"/> to apply to the new <see cref="Font"/>.
		/// Multiple values of the <see cref="FontStyle"/> enumeration can be combined with the OR operator.</param>
		/// <remarks>
		/// The new font keeps the <see cref="LetterSpacing"/> and the <see cref="LineHeight"/> of <paramref name="prototype"/>,
		/// and its <see cref="Weight"/> unless <paramref name="newStyle"/> turns <see cref="FontStyle.Bold"/> on or off: the
		/// new style then gives the weight.
		/// </remarks>
		public Font(Font prototype, FontStyle newStyle)
		{
			this.Initialize(prototype.FontFamily, prototype.OriginalFontName, prototype.Size, newStyle, prototype.Unit, DEFAULTCHARSET, false);
			this.CopyTextSettings(prototype);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize)
			: this(family, emSize, FontStyle.Regular)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize,
			FontStyle style)
			: this(family, emSize, style, GraphicsUnit.Point)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize,
			GraphicsUnit unit)
			: this(family, emSize, FontStyle.Regular, unit)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize,
			FontStyle style,
			GraphicsUnit unit)
			: this(family, emSize, style, unit, DEFAULTCHARSET)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <param name="gdiCharSet">A Byte that specifies a GDI character set to use for this font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet)
			: this(family, emSize, style, unit, gdiCharSet, false)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Font"/> class.
		/// </summary>
		/// <param name="family">The <see cref="FontFamily"/> of the new <see cref="Font"/>.</param>
		/// <param name="emSize">The em-size of the new font in the units specified by the unit parameter.</param>
		/// <param name="style">The <see cref="FontStyle"/> of the new font.</param>
		/// <param name="unit">The <see cref="GraphicsUnit"/> of the new font.</param>
		/// <param name="gdiCharSet">A Byte that specifies a GDI character set to use for this font.</param>
		/// <param name="gdiVerticalFont">A Boolean value indicating whether the new font is derived from a GDI vertical font.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="emSize"/> is less than or equal to 0, evaluates to infinity, or is not a valid number.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="family"/> is <see langword="null"/>
		/// </exception>
		public Font(
			FontFamily family,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet,
			bool gdiVerticalFont)
			=> this.Initialize(family, family?.CanonicalName ?? string.Empty, emSize, style, unit, gdiCharSet, gdiVerticalFont);

#if SDC_INTEROP
		[SupportedOSPlatform("windows")]
		private Font(Gdi.Font nativeFont)
		{
			this.gdipFont = nativeFont;

			this.Initialize(
				new FontFamily(nativeFont.FontFamily.Name),
				nativeFont.OriginalFontName,
				nativeFont.Size,
				(FontStyle)nativeFont.Style,
				(GraphicsUnit)nativeFont.Unit,
				nativeFont.GdiCharSet,
				nativeFont.GdiVerticalFont);
		}
#endif

		internal Font(string familyName, float emSize, string systemName)
			: this(familyName, emSize, FontStyle.Regular, GraphicsUnit.Point, DEFAULTCHARSET, false)
		{
			this.SystemFontName = systemName;
		}

		private Font(SerializationInfo info, StreamingContext context)
		{
			string? familyName = null;
			float emSize = -1f;
			FontStyle style = FontStyle.Regular;
			GraphicsUnit unit = GraphicsUnit.Point;
			SingleConverter singleConverter = new();
			SerializationInfoEnumerator enumerator = info.GetEnumerator();
			while (enumerator.MoveNext())
			{
				if (enumerator.Value is null)
				{
					continue;
				}

				if (string.Equals(enumerator.Name, "Name", StringComparison.OrdinalIgnoreCase))
				{
					familyName = enumerator.Value as string;
				}
				else if (string.Equals(enumerator.Name, "Size", StringComparison.OrdinalIgnoreCase))
				{
					if (enumerator.Value is not string)
					{
						emSize = (float)enumerator.Value;
					}
					else
					{
						object? converted = singleConverter.ConvertFrom(enumerator.Value);
						if (converted is not null)
						{
							emSize = (float)converted;
						}
					}
				}
				else if (string.Compare(enumerator.Name, "Style", ignoreCase: true, CultureInfo.InvariantCulture) == 0)
				{
					style = (FontStyle)enumerator.Value;
				}
				else if (string.Compare(enumerator.Name, "Unit", ignoreCase: true, CultureInfo.InvariantCulture) == 0)
				{
					unit = (GraphicsUnit)enumerator.Value;
				}
				else if (string.Equals(enumerator.Name, nameof(this.Weight), StringComparison.OrdinalIgnoreCase))
				{
					this.Weight = Convert.ToInt32(enumerator.Value, CultureInfo.InvariantCulture);
				}
				else if (string.Equals(enumerator.Name, nameof(this.LetterSpacing), StringComparison.OrdinalIgnoreCase))
				{
					this.LetterSpacing = Convert.ToSingle(enumerator.Value, CultureInfo.InvariantCulture);
				}
				else if (string.Equals(enumerator.Name, nameof(this.LineHeight), StringComparison.OrdinalIgnoreCase))
				{
					this.LineHeight = Convert.ToSingle(enumerator.Value, CultureInfo.InvariantCulture);
				}
			}

			this.Initialize(new FontFamily(StripVerticalName(familyName), true), familyName, emSize, style, unit, DEFAULTCHARSET, IsVerticalName(familyName));
		}


		/// <summary>
		/// Gets the face used to draw and measure this font, with the styles GDI+ simulates.
		/// </summary>
		internal LayoutFace Face => this.face ??= this.weight == 0 ? this.FontFamily.GetLayoutFace(this.Style) : this.FontFamily.GetLayoutFace(this.Style, this.weight);

#if SDC_INTEROP
		/// <summary>
		/// Gets the underlying font object used for rendering text.
		/// </summary>
		[DebuggerHidden]
		[SupportedOSPlatform("windows")]
		internal Gdi.Font? GdiFont
		{
			get
			{
				if (this.gdipFont == null)
				{
					lock (this.syncLock)
					{
						this.gdipFont ??=
							new Gdi.Font(
								this.OriginalFontName ?? this.FontFamily.CanonicalName,
								this.Size,
								(Gdi.FontStyle)this.Style,
								(Gdi.GraphicsUnit)this.Unit,
								this.GdiCharSet,
								this.GdiVerticalFont);
					}
				}

				return (Gdi.Font?)this.gdipFont;
			}
		}
#endif

		/// <summary>
		/// Gets a value indicating whether this <see cref="Font"/> is bold.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool Bold => (this.Style & FontStyle.Bold) != 0;

		/// <summary>
		/// Gets the <see cref="FontFamily"/> associated with this Font.
		/// </summary>
		[Browsable(false)]
		public FontFamily FontFamily
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets a byte value that specifies the GDI character set that this Font uses.
		/// </summary>
		/// <remarks>
		/// This property returns 1, unless a different character set is specified in the
		/// Font(String, Single, FontStyle, GraphicsUnit, Byte) constructor.
		/// This property takes a value from the list defined in the Windows SDK header file WinGDI.h.
		/// The character sets and byte values are listed in the following table.
		/// <see href="https://learn.microsoft.com/en-us/dotnet/api/system.drawing.font.gdicharset"/>
		/// </remarks>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public byte GdiCharSet
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets a value indicating whether this Font is derived from a GDI vertical font.
		/// </summary>
		/// <remarks>
		/// Use this property to determine if a font is compatible with native Win32 controls on non-Unicode platforms.
		/// GdiVerticalFont only returns true if this font was created from a classic GDI
		/// font definition, like a LOGFONT or HFONT.
		/// </remarks>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool GdiVerticalFont
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the line spacing of this font.
		/// </summary>
		[Browsable(false)]
		public int Height => (int)Math.Ceiling(this.GetHeight());

		/// <summary>
		/// Gets a value indicating whether the font is a member of <see cref="SystemFonts"/>.
		/// </summary>
		public bool IsSystemFont => !string.IsNullOrEmpty(this.SystemFontName);

		/// <summary>
		/// Gets a value indicating whether this <see cref="Font"/> is italic.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool Italic => (this.Style & FontStyle.Italic) != 0;

		/// <summary>
		/// Gets a value indicating whether the font is bold but the face used to draw it is not, so the glyph
		/// outlines must be emboldened (GDI+ simulates the missing bold face).
		/// </summary>
		internal bool SimulateBold => this.Face.SimulateBold;

		/// <summary>
		/// Gets a value indicating whether the font is italic but the face used to draw it is upright, so the
		/// glyph outlines must be slanted (GDI+ simulates the missing italic face).
		/// </summary>
		internal bool SimulateItalic => this.Face.SimulateItalic;

		/// <summary>
		/// Gets the space added after each character when text is measured and drawn, in the unit of the font
		/// (<see cref="Unit"/>), as CSS <c>letter-spacing</c>. 0, the default, adds none; a negative value brings the
		/// characters closer. This is an extension of System.Drawing.Managed.
		/// </summary>
		/// <remarks>Fonts do not change: set it when creating one, <c>new Font("Segoe UI", 12) { LetterSpacing = 0.5F }</c>.</remarks>
		/// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
		[ReadOnly(true)]
		public float LetterSpacing
		{
			get => this.letterSpacing;
			init => this.letterSpacing = MathCompat.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
		}

		/// <summary>
		/// Gets the height of a line of text, as a multiple of the font size (<c>1.5F</c>), as a CSS <c>line-height</c>
		/// number. When it is not set, it is that of the font itself (its line spacing). This is an extension of
		/// System.Drawing.Managed.
		/// </summary>
		/// <remarks>
		/// Fonts do not change: set it when creating one, <c>new Font("Segoe UI", 12) { LineHeight = 1.5F }</c>. The text is
		/// centered in the height of its line, as in CSS, and <see cref="Height"/> and <see cref="GetHeight()"/> return it.
		/// </remarks>
		/// <exception cref="ArgumentOutOfRangeException">The value is not a finite number greater than 0.</exception>
		[ReadOnly(true)]
		public float LineHeight
		{
			get
			{
				if (this.lineHeight > 0)
				{
					return this.lineHeight;
				}

				GdiFontMetrics metrics = this.GetMetrics();
				return (float)metrics.LineSpacing / metrics.EmHeight;
			}

			init => this.lineHeight = value > 0 && MathCompat.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
		}

		/// <summary>
		/// Gets the weight of the font, from 1 to 1000, as CSS <c>font-weight</c> (400 is regular, 700 bold). When it is not
		/// set, it is that of the font itself: the weight of the face that <see cref="Style"/> selects. This is an extension
		/// of System.Drawing.Managed.
		/// </summary>
		/// <remarks>
		/// <para>
		/// Fonts do not change: set it when creating one, <c>new Font("Segoe UI", 12) { Weight = 600 }</c>. A weight that is
		/// set wins over <see cref="FontStyle.Bold"/>.
		/// </para>
		/// <para>
		/// A variable font takes any weight of its range. Of other families, the installed face that CSS font matching
		/// selects is used, also one that Windows lists as a family of its own (Segoe UI Semibold for Segoe UI at 600); bold
		/// is simulated for 600 and more when the family has no such face.
		/// </para>
		/// </remarks>
		/// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 1000.</exception>
		[ReadOnly(true)]
		public int Weight
		{
			get => this.weight != 0 ? this.weight : this.FontFamily.GetWeight(this.Style);
			init => this.weight = value is >= 1 and <= 1000 ? value : throw new ArgumentOutOfRangeException(nameof(value));
		}

		/// <summary>
		/// Gets the face name of this <see cref="Font"/>.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		[TypeConverter(typeof(FontConverter.FontNameConverter))]
		public string Name => this.FontFamily.Name;

		/// <summary>
		/// Gets the name of the font originally specified.
		/// </summary>
		/// <remarks>
		/// The actual font name and original font name can be different.
		/// System requirements may cause the use of a font other than the font originally specified.
		/// </remarks>
		[Browsable(false)]
#pragma warning disable RCS1085 // Use auto-implemented property
		public string? OriginalFontName
#pragma warning restore RCS1085 // Use auto-implemented property
		{
			get => this._originalFontName;
			internal set => this._originalFontName = value;
		}

		/// <summary>
		/// Gets the em-size of this <see cref="Font"/> measured in the units specified by the <see cref="Unit"/> property.
		/// </summary>
		public float Size
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the em-size, in points, of this Font.
		/// </summary>
		[Browsable(false)]
		public float SizeInPoints => GraphicsUnitConverter.Convert(
			this.Unit,
			GraphicsUnit.Point,
			this.Size,
			GraphicsUnitConverter.SystemResolution,
			GraphicsType.Screen);

		/// <summary>
		/// Gets a value indicating whether this <see cref="Font"/> specifies a horizontal line through the font.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool Strikeout => (this.Style & FontStyle.Strikeout) != 0;

		/// <summary>
		/// Gets style information for this <see cref="Font"/>.
		/// </summary>
		[Browsable(false)]
		public FontStyle Style
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the name of the system font if the <see cref="IsSystemFont"/> property returns true.
		/// </summary>
		[Browsable(false)]
		public string SystemFontName
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets a value indicating whether this <see cref="Font"/> is underlined.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool Underline => (this.Style & FontStyle.Underline) != 0;

		/// <summary>
		/// Gets the unit of measure for this <see cref="Font"/>.
		/// </summary>
		[TypeConverter(typeof(FontConverter.FontUnitConverter))]
		public GraphicsUnit Unit
		{
			get;
			private set;
		}

#if SDC_INTEROP
		/// <summary>
		/// Converts the specified <see cref='Gdi.Font'/> to a <see cref='Font'/>.
		/// </summary>
		/// <param name="font">The font to convert.</param>
		[SupportedOSPlatform("windows")]
		public static implicit operator Font(Gdi.Font font)
			=> new(font);

		/// <summary>
		/// Converts the specified <see cref='Font'/> to a <see cref='Gdi.Font'/>.
		/// </summary>
		/// <param name="font">The font to convert.</param>
		[SupportedOSPlatform("windows")]
		public static implicit operator Gdi.Font?(Font font)
			=> font.GdiFont;
#endif

		[MemberNotNull(nameof(SystemFontName))]
		[MemberNotNull(nameof(FontFamily))]
		private void Initialize(
			FontFamily family,
			string? originalName,
			float emSize,
			FontStyle style,
			GraphicsUnit unit,
			byte gdiCharSet,
			bool gdiVerticalFont)
		{
			Arguments.ThrowIfNull(family);

			if (float.IsNaN(emSize) || float.IsInfinity(emSize) || emSize <= 0)
			{
				throw new ArgumentException($"Value of '{emSize}' is not valid for 'emSize'. 'emSize' should be greater than 0 and less than or equal to System.Single.MaxValue");
			}

			// Like GDI+, fonts cannot be measured in display units (or an undefined unit).
			if (unit is GraphicsUnit.Display or < GraphicsUnit.World or > GraphicsUnit.Millimeter)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(unit));
			}

			this.Unit = unit;
			this.Size = emSize;
			this.Style = style;
			this.FontFamily = family;
			this.GdiCharSet = gdiCharSet;
			this.SystemFontName = string.Empty;
			this.OriginalFontName = originalName;
			this.GdiVerticalFont = gdiVerticalFont;
		}

		/// <inheritdoc/>
		public object Clone()
			=> new Font(this.FontFamily, this.Size, this.Style, this.Unit, this.GdiCharSet, this.GdiVerticalFont)
			{
				OriginalFontName = this.OriginalFontName,
				SystemFontName = this.SystemFontName,
				weight = this.weight,
				letterSpacing = this.letterSpacing,
				lineHeight = this.lineHeight,
			};

		/// <summary>
		/// Takes the weight, the letter spacing (in proportion to the size) and the line height set on another font: for a
		/// font just made from it, with another size, unit, style or family, before anything uses it. A font of the same
		/// family also takes the family name that was asked for.
		/// </summary>
		/// <param name="source">The other font.</param>
		/// <returns>This font.</returns>
		/// <remarks>When only one of them is bold, the weight is not taken: it would win over the style of this font.</remarks>
		internal Font CopyTextSettings(Font source)
		{
			this.weight = this.Bold == source.Bold ? source.weight : 0;
			this.letterSpacing = this.Size == source.Size && this.Unit == source.Unit ? source.letterSpacing : source.letterSpacing * (this.Size / source.Size);
			this.lineHeight = source.lineHeight;
			if (this.FontFamily.Equals(source.FontFamily))
			{
				this.OriginalFontName = source.OriginalFontName;
			}

			return this;
		}

		/// <summary>
		/// Gets the family name that was asked for when the font is drawn with another family, because that one is not
		/// installed; otherwise <see cref="Name"/>.
		/// </summary>
		internal string RequestedName
		{
			get
			{
				string name = this.Name, requested = StripVerticalName(this.OriginalFontName);
				return string.IsNullOrEmpty(requested)
					|| string.Equals(requested, name, StringComparison.OrdinalIgnoreCase)
					|| string.Equals(requested, this.FontFamily.CanonicalName, StringComparison.OrdinalIgnoreCase)
						? name
						: requested;
			}
		}

		/// <summary>Returns a copy of this font with a weight, letter spacing and line height, which are checked.</summary>
		/// <param name="weight">The weight, or 0 to leave it unset.</param>
		/// <param name="letterSpacing">The letter spacing, in <see cref="Unit"/>.</param>
		/// <param name="lineHeight">The line height, or 0 to leave it unset.</param>
		/// <returns>The font.</returns>
		internal Font With(int weight, float letterSpacing, float lineHeight)
		{
			Font font = (Font)this.Clone();
			font.SetTextSettings(weight, letterSpacing, lineHeight);
			return font;
		}

		// Sets the weight, letter spacing and line height, 0 for unset, after checking them.
		private void SetTextSettings(int weight, float letterSpacing, float lineHeight)
		{
			this.weight = weight is >= 0 and <= 1000 ? weight : throw new ArgumentOutOfRangeException(nameof(weight));
			this.letterSpacing = MathCompat.IsFinite(letterSpacing) ? letterSpacing : throw new ArgumentOutOfRangeException(nameof(letterSpacing));
			this.lineHeight = lineHeight >= 0 && MathCompat.IsFinite(lineHeight) ? lineHeight : throw new ArgumentOutOfRangeException(nameof(lineHeight));
		}

		/// <summary>Returns a font with a weight, letter spacing and line height.</summary>
		/// <param name="family">The family.</param>
		/// <param name="emSize">The em size, in <paramref name="unit"/>.</param>
		/// <param name="style">The style.</param>
		/// <param name="unit">The unit.</param>
		/// <param name="weight">The weight, or 0 to leave it unset.</param>
		/// <param name="letterSpacing">The letter spacing, in <paramref name="unit"/>.</param>
		/// <param name="lineHeight">The line height, or 0 to leave it unset.</param>
		/// <returns>The font.</returns>
		internal static Font Create(FontFamily family, float emSize, FontStyle style, GraphicsUnit unit, int weight, float letterSpacing, float lineHeight)
			=> new(family, emSize, style, unit)
			{
				weight = weight,
				letterSpacing = letterSpacing,
				lineHeight = lineHeight,
			};

		/// <summary>Returns whether <see cref="Weight"/> is set (also the convention of <see cref="TypeDescriptor"/>).</summary>
		/// <returns><see langword="true"/> when it is.</returns>
		internal bool ShouldSerializeWeight() => this.weight != 0;

		/// <summary>Returns whether <see cref="LetterSpacing"/> is set (also the convention of <see cref="TypeDescriptor"/>).</summary>
		/// <returns><see langword="true"/> when it is.</returns>
		internal bool ShouldSerializeLetterSpacing() => this.letterSpacing != 0;

		/// <summary>Returns whether <see cref="LineHeight"/> is set (also the convention of <see cref="TypeDescriptor"/>).</summary>
		/// <returns><see langword="true"/> when it is.</returns>
		internal bool ShouldSerializeLineHeight() => this.lineHeight != 0;

		private GdiFontMetrics GetMetrics()
			=> this.weight != 0 ? this.Face.Metrics : this.face?.Metrics ?? this.FontFamily.GetMetrics(this.Style);

		/// <inheritdoc/>
		public void Dispose()
		{
			this.Dispose(true);
			GC.SuppressFinalize(this);
		}

		private void Dispose(bool disposing)
		{
			if (!this.isDisposed)
			{
				if (disposing)
				{
					this.gdipFont?.Dispose();
					this.gdipFont = null;
				}

				this.isDisposed = true;
			}
		}

		/// <summary>
		/// Returns the line spacing of this font.
		/// </summary>
		/// <returns>The line spacing, in pixels, of this font.</returns>
		public float GetHeight()
			=> this.GetHeight(GraphicsUnitConverter.SystemResolution);

		/// <summary>
		/// Returns the line spacing, in the current unit of a specified <see cref="Graphics"/>, of this font.
		/// </summary>
		/// <param name="graphics">
		/// A <see cref="Graphics"/> that holds the vertical resolution, in dots per inch, of the display device
		/// as well as settings for page unit and page scale.
		/// </param>
		/// <returns>The line spacing, in the graphics unit, of this font.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException"><paramref name="graphics"/> is disposed.</exception>
		public float GetHeight(Graphics graphics)
		{
			Arguments.ThrowIfNull(graphics);
			graphics.ThrowIfDisposed();

			// In the page unit with the page scale applied (GDI+), consistent with Graphics.MeasureString (GetEmSize).
			float pixels = this.GetHeight(graphics.DpiY);
			float scale = graphics.PageScale > 0 && MathCompat.IsFinite(graphics.PageScale) ? graphics.PageScale : 1F;
			float page = graphics.PageUnit is GraphicsUnit.Pixel or GraphicsUnit.World
				|| (graphics.PageUnit == GraphicsUnit.Display && graphics.GraphicsType != GraphicsType.Print)
				? pixels
				: GraphicsUnitConverter.Convert(GraphicsUnit.Pixel, graphics.PageUnit, pixels, graphics.DpiY, graphics.GraphicsType);
			return page / scale;
		}

		/// <summary>
		/// Returns the height, in pixels, of this <see cref="Font"/> when drawn to a device with the specified
		/// vertical resolution.
		/// </summary>
		/// <param name="dpi">The vertical resolution, in dots per inch, used to calculate the height of the font.</param>
		/// <returns>The height, in pixels, of this <see cref="Font"/>.</returns>
		public float GetHeight(float dpi)
		{
			if (this.lineHeight > 0)
			{
				return this.lineHeight * this.GetSizeInPixels(dpi);
			}

			// From the font index when the face is not loaded (Height on every font of a list loaded every face).
			GdiFontMetrics metrics = this.GetMetrics();
			return metrics.LineSpacing * this.GetSizeInPixels(dpi) / metrics.EmHeight;
		}

		/// <summary>
		/// Returns the em size of this font in pixels at <paramref name="dpi"/> (world and pixel sizes are pixels).
		/// </summary>
		/// <param name="dpi">The resolution.</param>
		/// <returns>The em size in pixels.</returns>
		internal float GetSizeInPixels(float dpi)
			=> this.Unit is GraphicsUnit.World or GraphicsUnit.Pixel
				? this.Size
				: GraphicsUnitConverter.Convert(this.Unit, GraphicsUnit.Pixel, this.Size, dpi, GraphicsType.Screen);

		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			if (obj == this)
			{
				return true;
			}

			if (obj is not Font font)
			{
				return false;
			}

			return font.FontFamily.Equals(this.FontFamily) &&
				font.GdiVerticalFont == this.GdiVerticalFont &&
				font.GdiCharSet == this.GdiCharSet &&
				font.Style == this.Style &&
				font.Size == this.Size &&
				font.Unit == this.Unit &&
				font.weight == this.weight &&
				font.letterSpacing == this.letterSpacing &&
				font.lineHeight == this.lineHeight;
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			int hash = HashCode.Combine(this.FontFamily, this.GdiVerticalFont, this.GdiCharSet, this.Style, this.Size, this.Unit);
			return this.weight == 0 && this.letterSpacing == 0 && this.lineHeight == 0
				? hash
				: HashCode.Combine(hash, this.weight, this.letterSpacing, this.lineHeight);
		}

		/// <inheritdoc/>
		public override string ToString()
		{
			return string.Format(
				CultureInfo.CurrentCulture,
				"[{0}: Name={1}, Size={2}, Units={3}, GdiCharSet={4}, GdiVerticalFont={5}]",
				typeof(Font).Name,
				this.FontFamily.Name,
				this.Size,
				(int)this.Unit,
				this.GdiCharSet,
				this.GdiVerticalFont);
		}

		private static bool IsVerticalName(string? familyName)
		{
			if (familyName?.Length > 0)
			{
				return familyName[0] == '@';
			}

			return false;
		}

		private static string StripVerticalName(string? familyName)
		{
			if (familyName?.Length > 1 && familyName[0] == '@')
			{
				return familyName[1..];
			}

			return familyName ?? string.Empty;
		}

		/// <summary>
		/// Populates a System.Runtime.Serialization.SerializationInfo with the data needed to serialize the target object.
		/// </summary>
		/// <param name="si">The <see cref="SerializationInfo"/> to populate with data.</param>
		/// <param name="context">The destination <see cref="StreamingContext"/> for this serialization.</param>
		void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context)
		{
			si.AddValue("Name", string.IsNullOrEmpty(this.OriginalFontName) ? this.Name : this.OriginalFontName);
			si.AddValue("Size", this.Size);
			si.AddValue("Style", this.Style);
			si.AddValue("Unit", this.Unit);

			// Only when they are set: the data of other fonts does not change.
			if (this.weight != 0)
			{
				si.AddValue(nameof(this.Weight), this.weight);
			}

			if (this.letterSpacing != 0)
			{
				si.AddValue(nameof(this.LetterSpacing), this.letterSpacing);
			}

			if (this.lineHeight != 0)
			{
				si.AddValue(nameof(this.LineHeight), this.lineHeight);
			}
		}
	}
}
