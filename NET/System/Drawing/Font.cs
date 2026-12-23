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
		/// Initializes a new instance of the <see cref="Font"/> class that uses the
		/// specified existing <see cref="Font"/> and <see cref="FontStyle"/> enumeration.
		/// </summary>
		/// <param name="prototype">The existing <see cref="Font"/> from which to create the new <see cref="Font"/>.</param>
		/// <param name="newStyle">
		/// The <see cref="FontStyle"/> to apply to the new <see cref="Font"/>.
		/// Multiple values of the <see cref="FontStyle"/> enumeration can be combined with the OR operator.</param>
		public Font(Font prototype, FontStyle newStyle)
			=> this.Initialize(prototype.FontFamily, prototype.OriginalFontName, prototype.Size, newStyle, prototype.Unit, DEFAULTCHARSET, false);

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
			}

			this.Initialize(new FontFamily(StripVerticalName(familyName), true), familyName, emSize, style, unit, DEFAULTCHARSET, IsVerticalName(familyName));
		}


		/// <summary>
		/// Gets the face used to draw and measure this font, with the styles GDI+ simulates.
		/// </summary>
		internal LayoutFace Face => this.face ??= this.FontFamily.GetLayoutFace(this.Style);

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
			private set => this._originalFontName = value;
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
			};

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
			// From the font index when the face is not loaded (Height on every font of a list loaded every face).
			GdiFontMetrics metrics = this.face?.Metrics ?? this.FontFamily.GetMetrics(this.Style);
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
				font.Unit == this.Unit;
		}

		/// <inheritdoc/>
		public override int GetHashCode()
			=> HashCode.Combine(this.FontFamily, this.GdiVerticalFont, this.GdiCharSet, this.Style, this.Size, this.Unit);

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
		}
	}
}
