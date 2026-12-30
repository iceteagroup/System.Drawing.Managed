// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics : MarshalByRefObject, IDisposable
{
	/// <summary>
	/// The name of the <see cref="AppContext"/> switch that sets the initial value of
	/// <see cref="DefaultStrictPixelOffset"/>.
	/// </summary>
	internal const string StrictPixelOffsetSwitchName = "System.Drawing.Managed.StrictPixelOffset";

	// containers (BeginContainer) and saved states (Save) share the same stack, as in GDI+.
	private readonly Stack<(MarshalByRefObject Token, GraphicsContainer Snapshot)> stateStack;
	private readonly Image image;
	private RectangleF surfaceBounds;
	private bool isDisposed;
	private Matrix matrix;
	private CompositingMode compositingMode;
	private CompositingQuality compositingQuality;
	private InterpolationMode interpolationMode;
	private float pageScale = 1F;
	private GraphicsUnit pageUnit;
	private PixelOffsetMode pixelOffsetMode;
	private SmoothingMode smoothingMode;
	private int textContrast = 4;
	private TextRenderingHint textRenderingHint;
	private Point renderingOrigin;

	// GDI+ containers: the transformation and the clip of the enclosing containers (device coordinates). Inside a
	// container the world transformation starts as identity and the clip as infinite; drawing uses both combined.
	private Matrix3x2 containerTransform = Matrix3x2.Identity;
	private Region? containerClip;
	private Region? effectiveClip;

	// the clip region is kept in device coordinates: GDI+ transforms the clip geometry by the world
	// transformation when it is set, so a later change of the transformation does not move the clip.
	private Region clip;

	private Graphics(Image image)
	{
		this.image = image;
		image.AttachGraphics();
		this.clip = new();
		this.surfaceBounds = new RectangleF(0, 0, image.Width, image.Height);
		this.matrix = new();
		this.stateStack = new();
		this.DpiX = image.HorizontalResolution;
		this.DpiY = image.VerticalResolution;
		this.PageUnit = GraphicsUnit.Display;
		this.GraphicsType = GraphicsType.Screen;
		this.StrictPixelOffset = DefaultStrictPixelOffset;
		this.CrispRoundedRectangles = DefaultCrispRoundedRectangles;
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="Graphics"/> class.
	/// </summary>
	~Graphics() => this.Dispose(false);

	/// <summary>
	/// Gets the size of the drawing surface in pixels (the target image's size when the Graphics was created).
	/// </summary>
	internal Size SurfaceSize => new((int)this.surfaceBounds.Width, (int)this.surfaceBounds.Height);

	/// <summary>
	/// Gets or sets a <see cref="Region"/> that limits the drawing region of this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Like GDI+, the getter returns a copy of the current clip region and the setter stores a copy of
	/// the assigned region, so callers can save, modify, restore and dispose regions independently.
	/// </para>
	/// <para>
	/// The assigned region is transformed by the current world transformation and the clip stays fixed
	/// on the drawing surface when the transformation changes later. The getter returns the clip region
	/// in the current world coordinates.
	/// </para>
	/// </remarks>
	public Region Clip
	{
		get => this.GetWorldClip();
		set
		{
			Arguments.ThrowIfNull(value);
			this.SetClip(value, CombineMode.Replace);
		}
	}

	/// <summary>
	/// Gets a <see cref="RectangleF"/> structure that bounds the clipping region of this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// The bounds are expressed in the current world coordinates. Without a clip, they are the infinite device
	/// rectangle (±4194304 pixels) mapped to world coordinates.
	/// </remarks>
	// GDI+ parity: misc/buffered-graphics-context (a translate of (-7, -9) reports (-4194297, -4194295, 8388608, 8388608)).
	public RectangleF ClipBounds
	{
		get
		{
			if (this.clip.IsInfiniteNode && !this.GetWorldToDevice().IsIdentity && Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
			{
				Rectangle r = Engine.Raster.ScanRegion.InfiniteBounds;
				Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), inverse);
				Vector2 b = Vector2.Transform(new Vector2(r.Right, r.Top), inverse);
				Vector2 c = Vector2.Transform(new Vector2(r.Left, r.Bottom), inverse);
				Vector2 d = Vector2.Transform(new Vector2(r.Right, r.Bottom), inverse);
				Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
				Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
				return new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y);
			}

			using Region clip = this.GetWorldClip();
			return clip.GetBounds();
		}
	}

	/// <summary>
	/// Gets or sets a value that specifies how composited images are drawn to this <see cref="Graphics"/>.
	/// </summary>
	public CompositingMode CompositingMode
	{
		get => this.compositingMode;
		set
		{
			if (value != this.compositingMode)
			{
				this.SettingRecorder?.SetCompositingMode(value);
			}

			this.compositingMode = value;
		}
	}

	/// <summary>
	/// Gets or sets the rendering quality of composited images drawn to this <see cref="Graphics"/>.
	/// </summary>
	public CompositingQuality CompositingQuality
	{
		get => this.compositingQuality;
		set
		{
			if (value != this.compositingQuality)
			{
				this.SettingRecorder?.SetCompositingQuality(value);
			}

			this.compositingQuality = value;
		}
	}

	/// <summary>
	/// Gets the horizontal resolution of this <see cref="Graphics"/>.
	/// </summary>
	public float DpiX { get; }

	/// <summary>
	/// Gets the vertical resolution of this <see cref="Graphics"/>.
	/// </summary>
	public float DpiY { get; }

	/// <summary>
	/// Gets or sets the interpolation mode associated with this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>As in GDI+, <see cref="InterpolationMode.Default"/> and <see cref="InterpolationMode.Low"/> read
	/// back as <see cref="InterpolationMode.Bilinear"/> and <see cref="InterpolationMode.High"/> as
	/// <see cref="InterpolationMode.HighQualityBicubic"/>.</remarks>
	/// <exception cref="ArgumentException">The value is <see cref="InterpolationMode.Invalid"/> or not defined.</exception>
	public InterpolationMode InterpolationMode
	{
		get => this.interpolationMode switch
		{
			InterpolationMode.Default or InterpolationMode.Low => InterpolationMode.Bilinear,
			InterpolationMode.High => InterpolationMode.HighQualityBicubic,
			_ => this.interpolationMode,
		};

		set
		{
			if (value is < InterpolationMode.Default or > InterpolationMode.HighQualityBicubic)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			InterpolationMode current = this.InterpolationMode;
			this.interpolationMode = value;
			if (this.InterpolationMode != current)
			{
				this.SettingRecorder?.SetInterpolationMode(value);
			}
		}
	}

	/// <summary>
	/// Gets a value indicating whether the clipping region of this <see cref="Graphics"/> is empty.
	/// </summary>
	public bool IsClipEmpty => this.clip.IsEmpty(this);

	/// <summary>
	/// Gets a value indicating whether the visible clipping region of this <see cref="Graphics"/> is empty.
	/// </summary>
	public bool IsVisibleClipEmpty => !this.EffectiveClip.IsVisible(this.surfaceBounds);

	/// <summary>
	/// Gets or sets the scaling between world units and page units for this <see cref="Graphics"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The value is not positive (GDI+ InvalidParameter).</exception>
	public float PageScale
	{
		get => this.pageScale;
		set
		{
			if (!(value > 0F) || !MathCompat.IsFinite(value) || value > 1E9F)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			if (value != this.pageScale)
			{
				this.RecordPageTransform(this.pageUnit, value);
			}

			this.pageScale = value;
		}
	}

	/// <summary>
	/// Gets or sets the unit of measure used for page coordinates in this <see cref="Graphics"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The value is <see cref="GraphicsUnit.World"/> or not defined.</exception>
	public GraphicsUnit PageUnit
	{
		get => this.pageUnit;
		set
		{
			if (value is < GraphicsUnit.Display or > GraphicsUnit.Millimeter)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			if (value != this.pageUnit)
			{
				this.RecordPageTransform(value, this.pageScale);
			}

			this.pageUnit = value;
		}
	}

	/// <summary>
	/// Gets or sets a value specifying how pixels are offset during rendering of this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The pixel offset mode is applied only when <see cref="StrictPixelOffset"/> is <see langword="true"/>. Then, as
	/// in GDI+, with <see cref="PixelOffsetMode.None"/>, <see cref="PixelOffsetMode.Default"/> and
	/// <see cref="PixelOffsetMode.HighSpeed"/> the centers of the pixels are at integer coordinates: pixel (0, 0)
	/// covers the area from (-0.5, -0.5) to (0.5, 0.5), so a one pixel wide line at x = 10 covers exactly pixel 10
	/// and an antialiased <c>FillRectangle(0, 0, 10, 10)</c> half covers the pixels on its edges. With
	/// <see cref="PixelOffsetMode.Half"/> and <see cref="PixelOffsetMode.HighQuality"/> the pixels are offset by
	/// -0.5: pixel (0, 0) covers the area from (0, 0) to (1, 1). The same convention applies to fills, strokes,
	/// clipping, brushes and images.
	/// </para>
	/// <para>
	/// When <see cref="StrictPixelOffset"/> is <see langword="false"/> (the default) the value is stored and
	/// saved with the state of the <see cref="Graphics"/> but does not change the rendering.
	/// </para>
	/// </remarks>
	public PixelOffsetMode PixelOffsetMode
	{
		get => this.pixelOffsetMode;
		set
		{
			if (value is < PixelOffsetMode.Default or > PixelOffsetMode.Half)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			if (value != this.pixelOffsetMode)
			{
				this.SettingRecorder?.SetPixelOffsetMode(value);
			}

			this.pixelOffsetMode = value;
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether this <see cref="Graphics"/> applies the
	/// <see cref="PixelOffsetMode"/> exactly as GDI+ does. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When <see langword="true"/>, all drawing (fills, strokes, gradient and texture brushes, clipping, regions and
	/// <see cref="DrawImage(Image, PointF)"/>) uses one pixel grid selected by <see cref="PixelOffsetMode"/>, like
	/// GDI+: the centers of the pixels are at integer coordinates for <see cref="PixelOffsetMode.None"/>,
	/// <see cref="PixelOffsetMode.Default"/> and <see cref="PixelOffsetMode.HighSpeed"/>, and at +0.5 for
	/// <see cref="PixelOffsetMode.Half"/> and <see cref="PixelOffsetMode.HighQuality"/>. Without antialiasing a pixel
	/// is drawn when its center is inside the shape, including the centers on the left and top edges and excluding
	/// those on the right and bottom edges. Images are resampled with the GDI+ conventions (see
	/// <see cref="DrawImage(Image, PointF)"/>).
	/// </para>
	/// <para>
	/// When <see langword="false"/> (the default, the behavior of earlier versions of System.Drawing.Managed),
	/// <see cref="PixelOffsetMode"/> is ignored: strokes put the centers of the pixels at integer coordinates, and
	/// fills, text, brushes, clipping and images put them at +0.5, so shapes at integer coordinates have sharp edges.
	/// </para>
	/// <para>
	/// The initial value is <see cref="DefaultStrictPixelOffset"/>. The value is saved and restored with the state
	/// of the <see cref="Graphics"/> by <see cref="Save"/>, <see cref="Restore(GraphicsState)"/>,
	/// <see cref="BeginContainer()"/> and <see cref="EndContainer(GraphicsContainer)"/>.
	/// </para>
	/// </remarks>
	public bool StrictPixelOffset { get; set; }

	private bool? fractionalGridFitAdvances;
	private TextSubpixelOrder textSubpixelOrder;
	private float textGamma = 1F;
	private float textEnhancedContrast;
	private int canvasOpens;
	private int canvasDrawings;
	private Engine.Raster.PictureCanvas? lastCanvas;

	private TextLayoutMode? textLayoutMode;

	private CssTextOptions? cssTextOptions;

	/// <summary>
	/// Gets or sets whether the optional GPU package may run operations of this <see cref="Graphics"/> (its
	/// <c>SetGpuMode</c>). Not part of the saved state.
	/// </summary>
	internal Engine.AcceleratorMode Acceleration { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether new <see cref="Graphics"/> objects apply the
	/// <see cref="PixelOffsetMode"/> exactly as GDI+ does: the initial value of <see cref="StrictPixelOffset"/>.
	/// This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// The initial value is read from the <see cref="AppContext"/> switch
	/// <c>System.Drawing.Managed.StrictPixelOffset</c> and is <see langword="false"/> when the switch is not set,
	/// so an application can enable the exact GDI+ pixel offset behavior globally in its runtimeconfig.json
	/// (<c>"configProperties": { "System.Drawing.Managed.StrictPixelOffset": true }</c>) or in its project file
	/// (<c>&lt;RuntimeHostConfigurationOption Include="System.Drawing.Managed.StrictPixelOffset" Value="true" /&gt;</c>).
	/// Changing the value does not change existing <see cref="Graphics"/> objects.
	/// </remarks>
	public static bool DefaultStrictPixelOffset { get; set; } =
		AppContext.TryGetSwitch(StrictPixelOffsetSwitchName, out bool isEnabled) && isEnabled;

	/// <summary>
	/// Gets or sets the rendering origin of this <see cref="Graphics"/> for dithering and for hatch brushes.
	/// </summary>
	public Point RenderingOrigin
	{
		get => this.renderingOrigin;
		set
		{
			if (value != this.renderingOrigin)
			{
				this.SettingRecorder?.SetRenderingOrigin(value);
			}

			this.renderingOrigin = value;
		}
	}

	/// <summary>
	/// Gets or sets the rendering quality for this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>As in GDI+, <see cref="SmoothingMode.Default"/> and <see cref="SmoothingMode.HighSpeed"/> read back as
	/// <see cref="SmoothingMode.None"/>.</remarks>
	/// <exception cref="ArgumentException">The value is <see cref="SmoothingMode.Invalid"/> or not defined.</exception>
	public SmoothingMode SmoothingMode
	{
		get => this.smoothingMode is SmoothingMode.Default or SmoothingMode.HighSpeed ? SmoothingMode.None : this.smoothingMode;
		set
		{
			if (value is < SmoothingMode.Default or > SmoothingMode.AntiAlias)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			// GDI+ records a change of the mode it keeps: HighQuality is kept as AntiAlias and HighSpeed as None, while
			// the initial mode is neither (the record-antialias golden: setting None first writes a record, HighQuality
			// after AntiAlias does not with System.Drawing.Common 8.0; 9.0 passes HighQuality on as a mode of its own,
			// so that change writes a record too).
#if NET9_0_OR_GREATER
			if (RecordedSmoothing(value) != RecordedSmoothing(this.smoothingMode) || (value == SmoothingMode.HighQuality) != (this.smoothingMode == SmoothingMode.HighQuality))
#else
			if (RecordedSmoothing(value) != RecordedSmoothing(this.smoothingMode))
#endif
			{
				this.SettingRecorder?.SetSmoothingMode(RecordedSmoothing(value));
			}

			this.smoothingMode = value;
		}
	}

	/// <summary>
	/// Gets or sets the gamma correction value for rendering text.
	/// </summary>
	/// <exception cref="ArgumentException">The value is outside 0 to 12.</exception>
	public int TextContrast
	{
		get => this.textContrast;
		set
		{
			if (value is < 0 or > 12)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			if (value != this.textContrast)
			{
				this.SettingRecorder?.SetTextContrast(value);
			}

			this.textContrast = value;
		}
	}

	/// <summary>
	/// Gets or sets a copy of the geometric world transformation for this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// GDI+ uses three coordinate spaces: world, page, and device. World coordinates are the coordinates used to model
	/// a particular graphic world and are the coordinates you pass to methods in the .NET Framework.
	/// Page coordinates refer to the coordinate system used by a drawing surface, such as a form or a control.
	/// Device coordinates are the coordinates used by the physical device being drawn on, such as a screen or a printer.
	/// The <see cref="Transform"/> property represents the world transformation, which maps world coordinates to page coordinates.
	/// </para>
	/// <para>
	/// Because the matrix returned and by the <see cref="Transform"/> property is a copy of the geometric transform, you should dispose
	/// of the matrix when you no longer need it.
	/// </para>
	/// </remarks>
	public Matrix Transform
	{
		get
		{
			this.ThrowIfDisposed();
			return this.matrix.Clone();
		}

		set
		{
			Arguments.ThrowIfNull(value);
			if (!value.IsInvertible)
			{
				// GDI+ rejects a singular world transformation.
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			// store a copy, as GDI+ does: the caller keeps ownership of the matrix it assigned
			// and may dispose it (which resets it to identity) right after the assignment.
			Matrix copy = value.Clone();
			this.SettingRecorder?.SetWorldTransform(copy.MatrixElements);
			this.matrix.Dispose();
			this.matrix = copy;
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether text drawn with a grid-fitting <see cref="TextRenderingHint"/>
	/// (<see cref="TextRenderingHint.SystemDefault"/>, <see cref="TextRenderingHint.SingleBitPerPixelGridFit"/>,
	/// <see cref="TextRenderingHint.AntiAliasGridFit"/>, <see cref="TextRenderingHint.ClearTypeGridFit"/>) keeps its
	/// glyphs at fractional positions. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// GDI+ hints the glyphs of the grid-fitting hints and places each one on a whole device pixel, so the width of a
	/// line of text changes by a few percent from one scale to the next and does not match <c>MeasureString</c>.
	/// With this property set the glyphs keep their hinted shapes and baselines but are placed at fractional
	/// positions, as with <see cref="TextRenderingHint.AntiAlias"/>: text scales linearly with the transform or the font
	/// size (seamless zooming) and matches <c>MeasureString</c> at every scale. Text measurement and line breaking are
	/// the same either way.
	/// </para>
	/// <para>
	/// The default is the process-wide AppContext switch <c>System.Drawing.Managed.FractionalGridFitAdvances</c>
	/// (off unless set). Setting the property overrides the switch for this <see cref="Graphics"/>; the value is saved
	/// and restored by <see cref="Save"/>, <see cref="Restore(GraphicsState)"/>, <see cref="BeginContainer()"/> and
	/// <see cref="EndContainer(GraphicsContainer)"/>.
	/// </para>
	/// </remarks>
	public bool FractionalGridFitAdvances
	{
		get => this.fractionalGridFitAdvances ?? TextLayoutBridge.FractionalGridFitAdvances;
		set => this.fractionalGridFitAdvances = value;
	}

	/// <summary>
	/// Gets or sets the subpixel structure of the device that <see cref="TextRenderingHint.ClearTypeGridFit"/> text is
	/// drawn for. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// With <see cref="TextSubpixelOrder.None"/> (the default) ClearType text is drawn as grayscale antialiased text,
	/// as before. With <see cref="TextSubpixelOrder.Rgb"/> or <see cref="TextSubpixelOrder.Bgr"/> and
	/// <see cref="TextRenderingHint.ClearTypeGridFit"/>, glyphs are rasterized at three times the horizontal
	/// resolution, filtered across subpixels with the 5-tap filter of FreeType's default LCD filter (8, 77, 86, 77,
	/// 8 / 256) and blended channel by channel over opaque pixels (the destination of ClearType must be opaque, as in
	/// GDI): this is subpixel ("LCD") text like ClearType. Pixels that are not opaque, brushes other than solid colors
	/// and <see cref="CompositingMode.SourceCopy"/> get the grayscale coverage instead. TrueType glyphs are hinted
	/// vertically only (the font's instructions run as for ClearType, <c>GETINFO</c> reports a ClearType rasterizer of
	/// version 40, and the horizontal positions of the points are not changed, like FreeType's v40 interpreter and
	/// DirectWrite) and are placed at fractional horizontal positions (an eighth of a pixel) on whole pixel rows.
	/// </para>
	/// <para>
	/// With the default <see cref="TextGamma"/> and <see cref="TextEnhancedContrast"/> the weight of the text is that of
	/// Windows GDI+ ClearType (measured against GDI+ on Windows Server 2025: within about 5 % of its ink); raising
	/// them darkens the text further.
	/// </para>
	/// <para>The value is saved and restored by <see cref="Save"/>, <see cref="Restore(GraphicsState)"/>, <see cref="BeginContainer()"/> and <see cref="EndContainer(GraphicsContainer)"/>.</para>
	/// </remarks>
	public TextSubpixelOrder TextSubpixelOrder
	{
		get => this.textSubpixelOrder;
		set => this.textSubpixelOrder = value is TextSubpixelOrder.None or TextSubpixelOrder.Rgb or TextSubpixelOrder.Bgr ? value : throw new ArgumentOutOfRangeException(nameof(value));
	}

	/// <summary>
	/// Gets or sets the gamma that antialiased and ClearType text drawn from glyph masks is blended with, 1 to 3 (1, the
	/// default: blended linearly in the device's color values, as before). This is an extension of
	/// System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// Each channel is blended as <c>((1 - a) d^(1/g) + a s^(1/g))^g</c> (values from 0 to 1, <c>a</c> the coverage of
	/// the channel times the alpha of the color), the alpha correction of GDI's font smoothing with
	/// <c>SPI_GETFONTSMOOTHINGCONTRAST</c> / 1000 as <c>g</c>: dark text on a light background gets denser stems
	/// and light text on a dark background thinner ones. The default (1) already gives the weight of GDI+ ClearType on
	/// Windows; a higher gamma is an optional, heavier look (1.2 adds about 8 % ink to black text on white).
	/// The value is saved and restored like <see cref="TextSubpixelOrder"/>.
	/// </remarks>
	public float TextGamma
	{
		get => this.textGamma;
		set => this.textGamma = value is >= 1F and <= 3F ? value : throw new ArgumentOutOfRangeException(nameof(value));
	}

	/// <summary>
	/// Gets or sets the enhanced contrast of antialiased and ClearType text drawn from glyph masks with a solid color, 0
	/// to 10 (0, the default: the coverage as rasterized, as before). This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// DirectWrite's "enhanced contrast" (<c>IDWriteRenderingParams::GetEnhancedContrast</c>), an optional, heavier
	/// look: 1 adds about 20 % ink to black text on white: the coverage <c>a</c> of every pixel (every subpixel of ClearType text) becomes
	/// <c>a (k + 1) / (a k + 1)</c> before it is blended (and before <see cref="TextGamma"/>), which darkens the
	/// partially covered pixels of stems and keeps the fully covered and the empty ones. As DirectWrite does, the
	/// contrast <c>k</c> is reduced for light text: it is the value times <c>c²</c>, <c>c</c> = 4 (0.75 - luminance)
	/// clamped to 0..1 (luminance 0.30 R + 0.59 G + 0.11 B of the text color), so white text on a dark background is not
	/// thickened.
	/// </para>
	/// <para>The value is saved and restored like <see cref="TextSubpixelOrder"/>.</para>
	/// </remarks>
	public float TextEnhancedContrast
	{
		get => this.textEnhancedContrast;
		set => this.textEnhancedContrast = value is >= 0F and <= 10F ? value : throw new ArgumentOutOfRangeException(nameof(value));
	}

	/// <summary>Gets or sets the explicit <see cref="FractionalGridFitAdvances"/> value, or null for the switch.</summary>
	internal bool? FractionalGridFitAdvancesOverride
	{
		get => this.fractionalGridFitAdvances;
		set => this.fractionalGridFitAdvances = value;
	}

	/// <summary>
	/// Gets or sets how this <see cref="Graphics"/> measures and lays out text: like GDI+
	/// (<see cref="Text.TextLayoutMode.Gdi"/>, the default) or like a browser lays out CSS text
	/// (<see cref="Text.TextLayoutMode.Css"/>). This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The mode applies to <c>MeasureString</c> (every overload, including <c>charactersFitted</c> and
	/// <c>linesFilled</c>), <c>MeasureCharacterRanges</c> and <c>DrawString</c>. In <see cref="Text.TextLayoutMode.Css"/>
	/// mode the text is laid out as Chromium (or Firefox, see <see cref="Text.CssTextOptions.Browser"/>) lays out an element with <c>white-space: pre-wrap</c> (<c>pre</c> with
	/// <see cref="StringFormatFlags.NoWrap"/>), <c>overflow-wrap: break-word</c> and <c>line-height: normal</c> in the
	/// same font: no GDI+ padding, tracking or extra height, fractional advances with kerning and the standard
	/// ligatures, CSS line heights and line breaking, so that a server measures what the browser renders. The size of
	/// the font is taken in CSS pixels (1/96 inch). The other <see cref="StringFormat"/> settings (alignment, trimming,
	/// clipping, hotkey prefixes, tab stops, right-to-left and vertical text) keep their meaning. For other CSS
	/// settings (<c>white-space</c>, <c>overflow-wrap</c>, <c>line-height</c>) set <see cref="CssTextOptions"/>, or use
	/// <see cref="Text.CssTextMeasurer"/>.
	/// </para>
	/// <para>
	/// The default is the process-wide AppContext switch <c>System.Drawing.Managed.TextLayoutMode</c>
	/// (<c>Gdi</c> unless set to <c>Css</c>). Setting the property overrides the switch for this
	/// <see cref="Graphics"/>; the value is saved and restored by <see cref="Save"/>,
	/// <see cref="Restore(GraphicsState)"/>, <see cref="BeginContainer()"/> and <see cref="EndContainer(GraphicsContainer)"/>.
	/// Metafiles record the text, not its layout: a recorded <c>DrawString</c> is laid out by the graphics that plays it.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a <see cref="Text.TextLayoutMode"/>.</exception>
	public TextLayoutMode TextLayoutMode
	{
		get => this.textLayoutMode ?? TextLayoutBridge.DefaultTextLayoutMode;
		set => this.textLayoutMode = value is TextLayoutMode.Gdi or TextLayoutMode.Css ? value : throw new ArgumentOutOfRangeException(nameof(value));
	}

	/// <summary>
	/// Gets or sets the CSS properties (<c>white-space</c>, <c>overflow-wrap</c>, <c>line-height</c>, the browser and its
	/// platform) that this <see cref="Graphics"/> lays text out with in <see cref="Text.TextLayoutMode.Css"/> mode, or
	/// <see langword="null"/> (the default) for <c>white-space: pre-wrap</c>, <c>overflow-wrap: break-word</c>,
	/// <c>line-height: normal</c>, <see cref="Text.CssTextOptions.DefaultPlatform"/> and
	/// <see cref="Text.CssTextOptions.DefaultBrowser"/>. This is an extension of
	/// System.Drawing.Managed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The options apply to <c>MeasureString</c>, <c>MeasureCharacterRanges</c> and <c>DrawString</c> (and to the text
	/// a GDI metafile records as glyph outlines) when <see cref="TextLayoutMode"/> is <see cref="Text.TextLayoutMode.Css"/>;
	/// in <see cref="Text.TextLayoutMode.Gdi"/> mode they are ignored. <see cref="Drawing2D.GraphicsPath.AddString(string, FontFamily, int, float, PointF, StringFormat?)"/>
	/// takes no <see cref="Graphics"/> and keeps the defaults. A <see cref="Text.CssTextOptions"/> created with
	/// <c>new()</c> has the CSS initial values (<c>white-space: normal</c>, <c>overflow-wrap: normal</c>), not the
	/// defaults of <see langword="null"/>.
	/// </para>
	/// <para>
	/// The <see cref="StringFormat"/> keeps its GDI+ meaning: hotkey prefixes (removed before white space collapses,
	/// as the displayed text is), trimming, tab stops, alignment, line alignment, <see cref="StringFormatFlags.LineLimit"/>,
	/// clipping, right-to-left and the layout height. <see cref="StringFormatFlags.NoWrap"/> turns the soft wrapping of
	/// the <c>white-space</c> value off and keeps its white space processing: <c>normal</c> is laid out as
	/// <c>nowrap</c>, <c>pre-wrap</c> as <c>pre</c>, <c>pre-line</c> still collapses spaces and breaks lines at line
	/// feeds only; <c>nowrap</c> and <c>pre</c> do not wrap anyway.
	/// </para>
	/// <para>
	/// The setter copies the values: changing the assigned instance afterwards does not change this
	/// <see cref="Graphics"/> (assign it again), and one instance can be assigned to graphics on many threads. The getter
	/// returns a new copy, so changing it does not change this <see cref="Graphics"/> either. The value is saved and
	/// restored by <see cref="Save"/>, <see cref="Restore(GraphicsState)"/>, <see cref="BeginContainer()"/> and
	/// <see cref="EndContainer(GraphicsContainer)"/>. Metafiles record the text, not its layout: an EMF+
	/// <c>DrawString</c> record is laid out by the graphics that plays it, with that graphics' mode and options.
	/// </para>
	/// </remarks>
	public CssTextOptions? CssTextOptions
	{
		get => this.cssTextOptions?.Clone();
		set => this.cssTextOptions = value?.Clone();
	}

	/// <summary>Gets or sets the CSS options snapshot of <see cref="CssTextOptions"/> (never changed once set).</summary>
	internal CssTextOptions? CssTextOptionsSnapshot
	{
		get => this.cssTextOptions;
		set => this.cssTextOptions = value;
	}

	/// <summary>Gets or sets the explicit <see cref="TextLayoutMode"/>, or null for the switch.</summary>
	internal TextLayoutMode? TextLayoutModeOverride
	{
		get => this.textLayoutMode;
		set => this.textLayoutMode = value;
	}

	/// <summary>
	/// Gets or sets the rendering mode for text associated with this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// Like GDI+, the grid-fitting hints (<see cref="TextRenderingHint.SystemDefault"/>,
	/// <see cref="TextRenderingHint.SingleBitPerPixelGridFit"/>, <see cref="TextRenderingHint.AntiAliasGridFit"/>,
	/// <see cref="TextRenderingHint.ClearTypeGridFit"/>) hint the glyphs and place each one on a whole pixel, which spaces
	/// letters unevenly. The property <see cref="FractionalGridFitAdvances"/> (an extension of
	/// System.Drawing.Managed, off by default) keeps the hinted glyphs but places them at fractional positions, as
	/// <see cref="TextRenderingHint.AntiAlias"/> does, so that <c>DrawString</c> spaces letters evenly and matches
	/// <c>MeasureString</c>.
	/// </remarks>
	public TextRenderingHint TextRenderingHint
	{
		get => this.textRenderingHint;
		set
		{
			if (value != this.textRenderingHint)
			{
				this.SettingRecorder?.SetTextRenderingHint(value);
			}

			this.textRenderingHint = value;
		}
	}

	/// <summary>
	/// Gets the bounding rectangle of the visible clipping region of this <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>
	/// The visible clipping region is the intersection of the clipping region with the drawing surface,
	/// and the bounds are expressed in the current world coordinates. A graphics that records into a metafile has no
	/// drawing surface, as in GDI+: the bounds are those of the clip, and of the infinite region when there is none.
	/// </remarks>
	public RectangleF VisibleClipBounds
	{
		get
		{
			if (this.recorder is Imaging.Metafiles.Recording.MetafileRecorder)
			{
				return this.GetRecordingVisibleClipBounds();
			}

			using Region visible = this.GetVisibleClip();
			return visible.IsEmpty(this) ? RectangleF.Empty : visible.GetBounds();
		}
	}

	/// <summary>
	/// Gets or sets the type of graphics context for this <see cref="Graphics"/>.
	/// </summary>
	internal GraphicsType GraphicsType { get; set; }

	/// <summary>
	/// Gets or sets the transformation of the enclosing containers (applied after the world transformation), for
	/// <see cref="GraphicsContainer"/>.
	/// </summary>
	internal Matrix3x2 ContainerTransform
	{
		get => this.containerTransform;
		set => this.containerTransform = value;
	}

	/// <summary>
	/// Gets the world transformation followed by the transformation of the enclosing containers: world to page.
	/// </summary>
	internal Matrix3x2 WorldToPage => this.TransformElementsCore * this.containerTransform;

	/// <summary>
	/// Gets the clip that drawing uses: the clip intersected with the clip of the enclosing containers.
	/// </summary>
	internal Region EffectiveClip
	{
		get
		{
			if (this.containerClip == null)
			{
				return this.clip;
			}

			if (this.effectiveClip == null)
			{
				Region effective = this.clip.Clone();
				effective.Intersect(this.containerClip);
				this.effectiveClip = effective;
			}

			return this.effectiveClip;
		}
	}

	/// <summary>
	/// Saves a graphics container with the current state of this <see cref="Graphics"/> and opens and uses a new
	/// graphics container.
	/// </summary>
	/// <returns>The <see cref="GraphicsContainer"/>.</returns>
	public GraphicsContainer BeginContainer()
	{
		// Save the current state of the graphics object
		GraphicsContainer container = new(this);

		// Push it onto the stack
		this.stateStack.Push((container, container));
		this.recorder?.BeginContainer(container, null);
		this.EnterContainer();
		return container;
	}

	/// <summary>
	/// Saves a graphics container with the current state of this <see cref="Graphics"/> and opens and uses a
	/// new graphics container with the specified scale transformation.
	/// </summary>
	/// <param name="dstRect">
	/// <see cref="Rectangle"/> structure that, together with the <paramref name="srcRect"/> parameter, specifies
	/// a scale transformation for the container.
	/// </param>
	/// <param name="srcRect">
	/// <see cref="Rectangle"/> structure that, together with the <paramref name="dstRect"/> parameter, specifies
	/// a scale transformation for the container.
	/// </param>
	/// <param name="unit">
	/// Member of the <see cref="GraphicsUnit"/> enumeration that specifies the units of measure for the <paramref name="srcRect"/>
	/// </param>
	/// <returns>The <see cref="GraphicsContainer"/>.</returns>
	public GraphicsContainer BeginContainer(Rectangle dstRect, Rectangle srcRect, GraphicsUnit unit)
		=> this.BeginContainer((RectangleF)dstRect, (RectangleF)srcRect, unit);

	/// <summary>
	/// Saves a graphics container with the current state of this <see cref="Graphics"/> and opens and uses a
	/// new graphics container with the specified scale transformation.
	/// </summary>
	/// <param name="dstRect">
	/// <see cref="RectangleF"/> structure that, together with the <paramref name="srcRect"/> parameter, specifies
	/// a scale transformation for the container.
	/// </param>
	/// <param name="srcRect">
	/// <see cref="RectangleF"/> structure that, together with the <paramref name="dstRect"/> parameter, specifies
	/// a scale transformation for the container.
	/// </param>
	/// <param name="unit">
	/// Member of the <see cref="GraphicsUnit"/> enumeration that specifies the units of measure for the <paramref name="srcRect"/>
	/// </param>
	/// <returns>The <see cref="GraphicsContainer"/>.</returns>
	/// <remarks>
	/// As in GDI+, <paramref name="dstRect"/> is in the world coordinates of this <see cref="Graphics"/> (its current
	/// transformation and page unit apply) and <paramref name="srcRect"/> in <paramref name="unit"/>, converted to
	/// pixels: drawing inside the container maps that pixel rectangle onto <paramref name="dstRect"/> (real GDI+
	/// 10.0.26100: the container-mapping script of the metafile interop checker draws a container with the
	/// Millimeter page unit and a source in points).
	/// </remarks>
	public GraphicsContainer BeginContainer(RectangleF dstRect, RectangleF srcRect, GraphicsUnit unit)
	{
		// Save the current state of the graphics object
		GraphicsContainer container = new(this);

		// The source rectangle in pixels; the destination stays in world coordinates.
		RectangleF srcRectInPixels = GraphicsUnitConverter.Convert(
			unit,
			GraphicsUnit.Pixel,
			srcRect,
			this.DpiX,
			this.DpiY,
			this.GraphicsType);

		// Push the container onto the stack
		this.stateStack.Push((container, container));
		this.recorder?.BeginContainer(container, (dstRect, srcRect, unit));

		this.EnterContainer();

		// Apply the transformation to map srcRect to dstRect; it is part of the container's transformation.
		this.ApplyMappingTransformation(dstRect, srcRectInPixels);
		this.containerTransform = this.matrix.MatrixElements * this.containerTransform;
		this.matrix.Reset();
		return container;
	}

	/// <summary>
	/// Clears the entire drawing surface and fills it with the specified background color.
	/// </summary>
	/// <param name="color">
	/// <see cref="Color" /> structure that represents the background color of the drawing surface.
	/// </param>
	public void Clear(Color color)
	{
		if (this.recorder is { } recorder)
		{
			recorder.Clear(this, color);
			return;
		}

		// GDI+ replaces the pixels inside the clip, whatever the compositing mode; a translucent colour on a format
		// without alpha gives that colour over black (GDI+ goldens).
		this.GetCompositor(this.FillPixelCenter, ShapeEffects.None).Clear((uint)color.ToArgb());
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Adds a comment to the <see cref="Metafile"/> this <see cref="Graphics"/> records into.</summary>
	/// <param name="data">The data of the comment (an EmfPlusComment record).</param>
	/// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
	/// <remarks>On a <see cref="Graphics"/> that does not record a metafile nothing happens.</remarks>
	// GDI+ parity: unverified (GDI+'s status for a graphics that does not record).
	public void AddMetafileComment(byte[] data)
	{
		Arguments.ThrowIfNull(data);
		this.ThrowIfDisposed();
		this.recorder?.Comment(data);
	}

	/// <summary>
	/// Closes the current graphics container and restores the state of this <see cref="Graphics"/> to the state saved
	/// by a call to the <see cref="BeginContainer()"/> method.
	/// </summary>
	/// <param name="container"><see cref="GraphicsContainer"/> that represents the container this method restores.</param>
	/// <remarks>
	/// Like GDI+, the containers and the states saved by <see cref="Save"/> that were opened after
	/// <paramref name="container"/> are closed as well. A container that is not open is ignored.
	/// </remarks>
	public void EndContainer(GraphicsContainer container)
	{
		Arguments.ThrowIfNull(container);
		this.recorder?.Restore(container);
		this.RestoreState(container);
	}

	/// <summary>
	/// Updates the clip region of this <see cref="Graphics"/> to exclude the area specified by a
	/// <see cref="Rectangle"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="Rectangle"/> structure that specifies the rectangle to exclude from the clip region.</param>
	public void ExcludeClip(Rectangle rect)
		=> this.SetClip(rect, CombineMode.Exclude);

	/// <summary>
	/// Updates the clip region of this <see cref="Graphics"/> to exclude the area specified by a <see cref="Region"/>.
	/// </summary>
	/// <param name="region"><see cref="Region"/> that specifies the region to exclude from the clip region.</param>
	public void ExcludeClip(Region region)
		=> this.SetClip(region, CombineMode.Exclude);

	/// <summary>
	/// Creates an instance of the <see cref='Graphics'/> class from an existing <see cref='Image'/>.
	/// </summary>
	/// <param name="image"><see cref="Image"/> from which to create the new <see cref="Graphics"/>.</param>
	/// <returns>This method returns a new <see cref="Graphics"/> for the specified <see cref="Image"/>.</returns>
	/// <exception cref="ArgumentException">The image is disposed or has an indexed pixel format.</exception>
	/// <exception cref="OutOfMemoryException">
	/// (<see cref="System.Runtime.InteropServices.ExternalException"/> on .NET 10 and later.)
	/// The image has a pixel format GDI+ cannot draw on (16bpp greyscale, 16bpp ARGB 1555), or it is a
	/// <see cref="Metafile"/> that was loaded (or whose recording has ended or already has its graphics), not one
	/// created for recording: GDI+ cannot draw on it. The same holds for an <see cref="Svg.SvgImage"/>, which is
	/// vector-backed like a metafile.
	/// </exception>
	/// <exception cref="InvalidOperationException">The pixels of the image are locked by <c>LockBits</c>.</exception>
	/// <remarks>
	/// On a <see cref="Metafile"/> created for recording, the new graphics records into it (see <see cref="Metafile"/>).
	/// </remarks>
	public static Graphics FromImage(Image image)
	{
		Arguments.ThrowIfNull(image);
		if (image is Metafile metafile)
		{
			// GDI+ parity: unverified (a second Graphics on a metafile that is being recorded).
			return metafile.TryStartRecording(out Imaging.Metafiles.Recording.MetafileRecorder? recorder, out RectangleF surface)
				? new Graphics(metafile, recorder, surface)
				: throw GdiPlusStatus.OutOfMemory();
		}

		if (image is Svg.SvgImage)
		{
			throw GdiPlusStatus.OutOfMemory();
		}

		PixelFormat format = image.PixelFormat;
		if ((format & PixelFormat.Indexed) != 0)
		{
			throw new ArgumentException("A Graphics object cannot be created from an image that has an indexed pixel format.", nameof(image));
		}

		if (format is PixelFormat.Format16bppGrayScale or PixelFormat.Format16bppArgb1555)
		{
			throw GdiPlusStatus.OutOfMemory();
		}

		// GDI+ (WrongState): no graphics for pixels that LockBits holds.
		Image.ThrowIfLocked(image.RasterForMetadata);
		return new Graphics(image);
	}

	/// <summary>
	/// Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region
	/// and the specified <see cref="Rectangle"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="Rectangle"/> structure to intersect with the current clip region.</param>
	public void IntersectClip(Rectangle rect)
		=> this.SetClip(rect, CombineMode.Intersect);

	/// <summary>
	/// Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region
	/// and the specified <see cref="RectangleF"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="RectangleF"/> structure to intersect with the current clip region.</param>
	public void IntersectClip(RectangleF rect)
		=> this.SetClip(rect, CombineMode.Intersect);

	/// <summary>
	/// Updates the clip region of this <see cref="Graphics"/> to the intersection of the current clip region
	/// and the specified <see cref="Region"/>.
	/// </summary>
	/// <param name="region"><see cref="Region"/> to intersect with the current region.</param>
	public void IntersectClip(Region region)
		=> this.SetClip(region, CombineMode.Intersect);

	/// <summary>
	/// Indicates whether the point specified by a pair of coordinates is contained within the visible clip
	/// region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test for visibility.</param>
	/// <param name="y">The y-coordinate of the point to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if the point is contained within the visible clip region; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(int x, int y)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified <see cref="Point"/> structure is contained within the visible clip
	/// region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="point"><see cref="Point"/> structure to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if the point is contained within the visible clip region; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(Point point)
		=> this.IsVisible(new PointF(point.X, point.Y));

	/// <summary>
	/// Indicates whether the point specified by a pair of coordinates is contained within the visible clip
	/// region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the point to test for visibility.</param>
	/// <param name="y">The y-coordinate of the point to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if the point is contained within the visible clip region; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(float x, float y)
		=> this.IsVisible(new PointF(x, y));

	/// <summary>
	/// Indicates whether the specified <see cref="PointF"/> structure is contained within the visible clip
	/// region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="point"><see cref="PointF"/> structure to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if the point is contained within the visible clip region; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(PointF point)
	{
		Vector2 device = Vector2.Transform(new Vector2(point.X, point.Y), this.GetWorldToDevice());
		PointF devicePoint = new(device.X, device.Y);
		return this.surfaceBounds.Contains(devicePoint) && this.EffectiveClip.IsVisible(devicePoint);
	}

	/// <summary>
	/// Indicates whether the rectangle specified by a pair of coordinates, a width, and a height is contained
	/// within the visible clip region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test for visibility.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test for visibility.</param>
	/// <param name="width">Width of the rectangle to test for visibility.</param>
	/// <param name="height">Height of the rectangle to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if any part of the rectangle is contained within the visible clip region;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(int x, int y, int width, int height)
		=> this.IsVisible(new RectangleF(x, y, width, height));

	/// <summary>
	/// Indicates whether the rectangle specified by a <see cref="Rectangle"/> structure is contained within the
	/// visible clip region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="rect"><see cref="Rectangle"/> structure to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if any part of the rectangle is contained within the visible clip region;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(Rectangle rect)
		=> this.IsVisible((RectangleF)rect);

	/// <summary>
	/// Indicates whether the rectangle specified by a pair of coordinates, a width, and a height is contained
	/// within the visible clip region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to test for visibility.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to test for visibility.</param>
	/// <param name="width">Width of the rectangle to test for visibility.</param>
	/// <param name="height">Height of the rectangle to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if any part of the rectangle is contained within the visible clip region;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(float x, float y, float width, float height)
		=> this.IsVisible(new RectangleF(x, y, width, height));

	/// <summary>
	/// Indicates whether the rectangle specified by a <see cref="RectangleF"/> structure is contained within the
	/// visible clip region of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="rect"><see cref="RectangleF"/> structure to test for visibility.</param>
	/// <returns>
	/// <see langword="true"/> if any part of the rectangle is contained within the visible clip region;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsVisible(RectangleF rect)
	{
		using Region test = new(rect);
		test.Transform(this.GetWorldToDevice());
		test.Intersect(this.surfaceBounds);
		test.Intersect(this.EffectiveClip);
		return !test.IsEmpty(this);
	}

	/// <summary>
	/// Multiplies the world transformation of this <see cref="Graphics"/> by the specified <see cref="Matrix"/>.
	/// </summary>
	/// <param name="matrix"><see cref="Matrix"/> that multiplies the world transformation.</param>
	public void MultiplyTransform(Matrix matrix)
		=> this.MultiplyTransform(matrix, MatrixOrder.Prepend);

	/// <summary>
	/// Multiplies the world transformation of this <see cref="Graphics"/> by the specified <see cref="Matrix"/>
	/// in the specified order.
	/// </summary>
	/// <param name="matrix"><see cref="Matrix"/> that multiplies the world transformation.</param>
	/// <param name="order">Member of the <see cref="MatrixOrder"/> enumeration that determines the order of the multiplication.</param>
	public void MultiplyTransform(Matrix matrix, MatrixOrder order)
	{
		Arguments.ThrowIfNull(matrix);
		this.recorder?.MultiplyWorldTransform(matrix.MatrixElements, order);
		this.matrix.Multiply(matrix, order);
	}

	/// <summary>
	/// Resets the clip region of this <see cref="Graphics"/> to an infinite region.
	/// </summary>
	public void ResetClip()
	{
		this.recorder?.ResetClip();
		this.ReplaceClip(new Region());
	}

	/// <summary>
	/// Restores the state of this <see cref="Graphics"/> to the state represented by a <see cref="GraphicsState"/>.
	/// </summary>
	/// <param name="gstate"><see cref="GraphicsState"/> that represents the state to which to restore this <see cref="Graphics"/>.</param>
	/// <remarks>
	/// Like GDI+, the states and the containers that were saved or opened after <paramref name="gstate"/> are
	/// discarded as well. A state that was already restored is ignored.
	/// </remarks>
	public void Restore(GraphicsState gstate)
	{
		Arguments.ThrowIfNull(gstate);
		this.recorder?.Restore(gstate);
		this.RestoreState(gstate);
	}

	/// <summary>
	/// Applies the specified rotation to the transformation matrix of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="angle">Angle of rotation in degrees.</param>
	public void RotateTransform(float angle)
		=> this.RotateTransform(angle, MatrixOrder.Prepend);

	/// <summary>
	/// Applies the specified rotation to the transformation matrix of this <see cref="Graphics"/>
	/// in the specified order.
	/// </summary>
	/// <param name="angle">Angle of rotation in degrees.</param>
	/// <param name="order">
	/// Member of the <see cref="MatrixOrder"/> enumeration that specifies whether the rotation is prepended
	/// or appended to the transformation matrix.
	/// </param>
	public void RotateTransform(float angle, MatrixOrder order)
	{
		this.recorder?.RotateWorldTransform(angle, order);
		this.matrix.Rotate(angle, order);
	}

	/// <summary>
	/// Applies the specified scaling operation to the transformation matrix of this <see cref="Graphics"/>
	/// by prepending it to the object's transformation matrix.
	/// </summary>
	/// <param name="sx">Scale factor in the x direction.</param>
	/// <param name="sy">Scale factor in the y direction.</param>
	public void ScaleTransform(float sx, float sy)
		=> this.ScaleTransform(sx, sy, MatrixOrder.Prepend);

	/// <summary>
	/// Applies the specified scaling operation to the transformation matrix of this <see cref="Graphics"/>
	/// by prepending it to the object's transformation matrix.
	/// </summary>
	/// <param name="sx">Scale factor in the x direction.</param>
	/// <param name="sy">Scale factor in the y direction.</param>
	/// <param name="order">
	/// Member of the <see cref="MatrixOrder"/> enumeration that specifies whether the scaling operation is prepended
	/// or appended to the transformation matrix.
	/// </param>
	public void ScaleTransform(float sx, float sy, MatrixOrder order)
	{
		this.recorder?.ScaleWorldTransform(sx, sy, order);
		this.matrix.Scale(sx, sy, order);
	}

	/// <summary>
	/// Saves the current state of this <see cref="Graphics"/> and identifies the saved state with a
	/// <see cref="GraphicsState"/>.
	/// </summary>
	/// <returns>This method returns a <see cref="GraphicsState"/> that represents the saved state of this <see cref="Graphics"/>.</returns>
	public GraphicsState Save()
	{
		GraphicsState state = new();
		this.stateStack.Push((state, new GraphicsContainer(this)));
		this.recorder?.Save(state);
		return state;
	}

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the rectangle specified by
	/// a <see cref="RectangleF"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="RectangleF"/> structure that represents the new clip region.</param>
	public void SetClip(RectangleF rect)
		=> this.SetClip(rect, CombineMode.Replace);

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the rectangle specified by
	/// a <see cref="Rectangle"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="Rectangle"/> structure that represents the new clip region.</param>
	public void SetClip(Rectangle rect)
		=> this.SetClip(rect, CombineMode.Replace);

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the specified <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="graphicsPath"><see cref="GraphicsPath"/> that represents the new clip region.</param>
	public void SetClip(GraphicsPath graphicsPath)
		=> this.SetClip(graphicsPath, CombineMode.Replace);

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the <see cref="Clip"/> property of
	/// the specified <see cref="Graphics"/>.
	/// </summary>
	/// <param name="g"><see cref="Graphics"/> from which to take the new clip region.</param>
	public void SetClip(Graphics g)
		=> this.SetClip(g, CombineMode.Replace);

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the result of the specified operation
	/// combining the current clip region and the rectangle specified by a <see cref="RectangleF"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="RectangleF"/> structure to combine.</param>
	/// <param name="combineMode">
	/// Member from the <see cref="CombineMode"/> enumeration that specifies the combining operation to use.
	/// </param>
	public void SetClip(RectangleF rect, CombineMode combineMode)
	{
		this.recorder?.SetClipRect(rect, combineMode);
		this.clip.CombineTransformed(rect, this.GetWorldToDevice(), combineMode);
		this.InvalidateEffectiveClip();
	}

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the result of the specified operation
	/// combining the current clip region and the rectangle specified by a <see cref="Rectangle"/> structure.
	/// </summary>
	/// <param name="rect"><see cref="Rectangle"/> structure to combine.</param>
	/// <param name="combineMode">
	/// Member from the <see cref="CombineMode"/> enumeration that specifies the combining operation to use.
	/// </param>
	public void SetClip(Rectangle rect, CombineMode combineMode)
		=> this.SetClip((RectangleF)rect, combineMode);

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the result of the specified combining operation
	/// of the current clip region and the Clip property of the specified <see cref="GraphicsPath"/>.
	/// </summary>
	/// <param name="graphicsPath"><see cref="GraphicsPath"/> to combine.</param>
	/// <param name="combineMode">
	/// Member from the <see cref="CombineMode"/> enumeration that specifies the combining operation to use.
	/// </param>
	public void SetClip(GraphicsPath graphicsPath, CombineMode combineMode)
	{
		Arguments.ThrowIfNull(graphicsPath);

		this.recorder?.SetClipPath(graphicsPath, combineMode);
		using Region region = new(graphicsPath);
		this.CombineWorldClip(region, combineMode);
	}

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the result of the specified combining operation
	/// of the current clip region and the <see cref="Clip"/> property of the specified <see cref="Graphics"/>.
	/// </summary>
	/// <param name="g"><see cref="Graphics"/> that specifies the clip region to combine.</param>
	/// <param name="combineMode">
	/// Member from the <see cref="CombineMode"/> enumeration that specifies the combining operation to use.
	/// </param>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="g"/> is this <see cref="Graphics"/>: GDI+ fails with ObjectBusy ("Object is currently in use
	/// elsewhere."), as the Windows interop checker found with the clip-path-region script.
	/// </exception>
	public void SetClip(Graphics g, CombineMode combineMode)
	{
		Arguments.ThrowIfNull(g);
		if (ReferenceEquals(g, this))
		{
			throw new InvalidOperationException("Object is currently in use elsewhere.");
		}

		// the clip of the other graphics is already in device coordinates.
		this.recorder?.SetDeviceClip(this, g.clip, combineMode);
		this.CombineClip(g.clip, combineMode);
	}

	/// <summary>
	/// Sets the clipping region of this <see cref="Graphics"/> to the result of the specified operation combining
	/// the current clip region and the specified <see cref="Region"/>.
	/// </summary>
	/// <param name="region"><see cref="Region"/> to combine.</param>
	/// <param name="combineMode">
	/// Member from the <see cref="CombineMode"/> enumeration that specifies the combining operation to use.
	/// </param>
	public void SetClip(Region region, CombineMode combineMode)
	{
		Arguments.ThrowIfNull(region);

		this.recorder?.SetClipRegion(region, combineMode);
		this.CombineWorldClip(region, combineMode);
	}

	/// <summary>
	/// Combines the clip with a region in world coordinates, without recording it.
	/// </summary>
	/// <param name="region">The region, in world coordinates.</param>
	/// <param name="combineMode">The combine mode.</param>
	private void CombineWorldClip(Region region, CombineMode combineMode)
	{
		// the region is in world coordinates: GDI+ transforms it to device coordinates when it is set.
		this.clip.CombineTransformed(region, this.GetWorldToDevice(), combineMode);
		this.InvalidateEffectiveClip();
	}

	/// <summary>
	/// Translates the clipping region of this <see cref="Graphics"/> by specified amounts in the horizontal
	/// and vertical directions.
	/// </summary>
	/// <param name="dx">The x-coordinate of the translation.</param>
	/// <param name="dy">The y-coordinate of the translation.</param>
	public void TranslateClip(int dx, int dy)
		=> this.TranslateClip((float)dx, (float)dy);

	/// <summary>
	/// Translates the clipping region of this <see cref="Graphics"/> by specified amounts in the horizontal
	/// and vertical directions.
	/// </summary>
	/// <param name="dx">The x-coordinate of the translation.</param>
	/// <param name="dy">The y-coordinate of the translation.</param>
	/// <remarks>
	/// The offset is expressed in world units and is transformed to device units by the world transformation.
	/// </remarks>
	public void TranslateClip(float dx, float dy)
	{
		this.recorder?.OffsetClip(dx, dy);
		Vector2 offset = Vector2.TransformNormal(new Vector2(dx, dy), this.GetWorldToDevice());
		this.clip.Translate(offset.X, offset.Y);
		this.InvalidateEffectiveClip();
	}

	/// <summary>
	/// Changes the origin of the coordinate system by prepending the specified translation to the
	/// transformation matrix of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="dx">The x-coordinate of the translation.</param>
	/// <param name="dy">The y-coordinate of the translation.</param>
	public void TranslateTransform(float dx, float dy)
		=> this.TranslateTransform(dx, dy, MatrixOrder.Prepend);

	/// <summary>
	/// Changes the origin of the coordinate system by prepending the specified translation to the
	/// transformation matrix of this <see cref="Graphics"/>.
	/// </summary>
	/// <param name="dx">The x-coordinate of the translation.</param>
	/// <param name="dy">The y-coordinate of the translation.</param>
	/// <param name="order">
	/// Member of the <see cref="MatrixOrder"/> enumeration that specifies whether the translation is prepended
	/// or appended to the transformation matrix.
	/// </param>
	public void TranslateTransform(float dx, float dy, MatrixOrder order)
	{
		this.recorder?.TranslateWorldTransform(dx, dy, order);
		this.matrix.Translate(dx, dy, order);
	}

	/// <summary>
	/// Resets the transformation matrix of the graphics object to the identity matrix.
	/// </summary>
	/// <remarks>
	/// This method clears any transformations (such as scaling, rotation, or translation)  previously
	/// applied to the graphics object, restoring it to its default state.
	/// </remarks>
	public void ResetTransform()
	{
		this.recorder?.ResetWorldTransform();
		this.matrix.Reset();
	}

	/// <summary>Returns a copy of the clip of the enclosing containers (device), or null, for <see cref="GraphicsContainer"/>.</summary>
	/// <returns>The copy.</returns>
	internal Region? GetContainerClip() => this.containerClip?.Clone();

	/// <summary>Replaces the clip of the enclosing containers, taking ownership, for <see cref="GraphicsContainer"/>.</summary>
	/// <param name="region">The clip, or null.</param>
	internal void SetContainerClip(Region? region)
	{
		this.containerClip?.Dispose();
		this.containerClip = region;
		this.InvalidateEffectiveClip();
	}

	/// <summary>
	/// Returns a copy of the clip region in device coordinates, for <see cref="GraphicsContainer"/>.
	/// </summary>
	internal Region GetDeviceClip() => this.clip.Clone();

	/// <summary>
	/// Replaces the clip region with a copy of <paramref name="deviceClip"/>, which is in device coordinates, for the
	/// metafile players (a graphics that records into a metafile records it as a clip that replaces the clip).
	/// </summary>
	/// <param name="deviceClip">The clip, in device coordinates.</param>
	internal void SetDeviceClip(Region deviceClip)
	{
		this.recorder?.SetDeviceClip(this, deviceClip, CombineMode.Replace);
		this.ReplaceClip(deviceClip.Clone());
	}

	/// <summary>
	/// Starts a GDI+ container: the current transformation and clip become those of the container, and the world
	/// transformation, the clip and the rendering settings start from their defaults.
	/// </summary>
	private void EnterContainer()
	{
		this.containerTransform = this.WorldToPage;
		Region effective = this.EffectiveClip;
		this.SetContainerClip(effective.IsInfiniteNode ? null : effective.Clone());
		this.matrix.Reset();
		this.ReplaceClip(new Region());
		this.smoothingMode = SmoothingMode.Default;
		this.compositingMode = CompositingMode.SourceOver;
		this.compositingQuality = CompositingQuality.Default;
		this.interpolationMode = InterpolationMode.Default;
		this.pixelOffsetMode = PixelOffsetMode.Default;
		this.textRenderingHint = TextRenderingHint.SystemDefault;
		this.textContrast = 4;
	}

	private void InvalidateEffectiveClip()
	{
		this.effectiveClip?.Dispose();
		this.effectiveClip = null;
	}

	private void ApplyMappingTransformation(RectangleF dstRect, RectangleF srcRect)
	{
		// Calculate the scaling factors
		float scaleX = dstRect.Width / srcRect.Width;
		float scaleY = dstRect.Height / srcRect.Height;

		// Map srcRect onto dstRect: p' = (p * scale) + (dst - (src * scale)).
		// Both operations are prepended, so the scaling (prepended last) is applied first.
		// (on the matrix: the container mapping is recorded with EmfPlusBeginContainer, not as transformations)
		this.matrix.Translate(dstRect.X - (srcRect.X * scaleX), dstRect.Y - (srcRect.Y * scaleY), MatrixOrder.Prepend);
		this.matrix.Scale(scaleX, scaleY, MatrixOrder.Prepend);
	}

	/// <summary>
	/// Combines the current clip region with <paramref name="deviceRegion"/>, which is in device coordinates.
	/// </summary>
	private void CombineClip(Region deviceRegion, CombineMode combineMode)
	{
		this.clip.CombineTransformed(deviceRegion, Matrix3x2.Identity, combineMode);
		this.InvalidateEffectiveClip();
	}

	/// <summary>
	/// Replaces the current clip region with <paramref name="clip"/>, taking ownership of it.
	/// </summary>
	private void ReplaceClip(Region clip)
	{
		if (!ReferenceEquals(this.clip, clip))
		{
			this.clip.Dispose();
			this.clip = clip;
			this.InvalidateEffectiveClip();
		}
	}

	/// <summary>
	/// Returns a new region with the clip in the current world coordinates.
	/// </summary>
	private Region GetWorldClip()
	{
		Region clip = this.clip.Clone();
		if (Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
		{
			clip.Transform(inverse);
		}

		return clip;
	}

	/// <summary>
	/// Returns a new region with the intersection of the clip and the drawing surface in the current world coordinates.
	/// </summary>
	private Region GetVisibleClip()
	{
		Region visible = new(this.surfaceBounds);
		visible.Intersect(this.EffectiveClip);

		if (Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
		{
			visible.Transform(inverse);
		}

		return visible;
	}

	/// <summary>
	/// Restores the state saved with <paramref name="token"/> (a <see cref="GraphicsContainer"/> or a
	/// <see cref="GraphicsState"/>), discarding all the states saved after it.
	/// </summary>
	private void RestoreState(MarshalByRefObject token)
	{
		bool saved = false;
		foreach ((MarshalByRefObject Token, GraphicsContainer Snapshot) entry in this.stateStack)
		{
			if (ReferenceEquals(entry.Token, token))
			{
				saved = true;
				break;
			}
		}

		if (!saved)
		{
			return;
		}

		while (this.stateStack.Count > 0)
		{
			(MarshalByRefObject Token, GraphicsContainer Snapshot) entry = this.stateStack.Pop();
			if (ReferenceEquals(entry.Token, token))
			{
				// the metafile records the restore as one record (EmfPlusRestore or EmfPlusEndContainer), not the settings.
				this.recordingSuppressed = true;
				try
				{
					entry.Snapshot.Restore(this);
				}
				finally
				{
					this.recordingSuppressed = false;
				}

				return;
			}
		}
	}

	/// <summary>Throws the <see cref="ArgumentException"/> GDI+ reports for a disposed <see cref="Graphics"/>.</summary>
	internal void ThrowIfDisposed()
	{
		if (this.isDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}
	}

	private void Dispose(bool disposing)
	{
		if (!this.isDisposed)
		{
			try
			{
				if (disposing)
				{
					this.FinishCanvas();

					// A device context still taken is released (its drawing lands in the image).
					this.ReleaseDeviceContextOnDispose();

					// A graphics that records into a metafile completes it (writes the file or stream).
					this.EndRecording();

					// A graphics of a device context or a window (Windows) copies what was drawn to it.
					this.CloseSurface(disposing);
				}
			}
			finally
			{
				if (disposing)
				{
					this.matrix.Dispose();
					this.clip.Dispose();
				}

				this.stateStack.Clear();
				this.isDisposed = true;
				if (disposing)
				{
					// The scratch buffers serve the next graphics created on this thread.
					this.ReturnScratch();
				}

				this.image.DetachGraphics();
				if (disposing)
				{
					this.DisposeOwnedImage();
				}
			}
		}
	}
}
