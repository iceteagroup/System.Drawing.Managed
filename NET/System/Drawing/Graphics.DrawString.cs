// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the specified text string at the specified x and y coordinates with the specified <see cref="Brush" />
	/// and <see cref="Font" /> objects.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn text.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn text.</param>
	public void DrawString(string? s, Font font, Brush brush, float x, float y)
		=> this.DrawString(s, font, brush, new RectangleF(x, y, 0, 0), null);

	/// <summary>
	/// Draws the specified text string at the specified location with the specified <see cref="Brush" /> and
	/// <see cref="Font" /> objects.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="point"><see cref="PointF" /> structure that specifies the upper-left corner of the drawn text.</param>
	public void DrawString(string? s, Font font, Brush brush, PointF point)
		=> this.DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0, 0), null);

	/// <summary>
	/// Draws the specified text string at the specified location with the specified <see cref="Brush" /> and
	/// <see cref="Font" /> objects using the formatting attributes of the specified <see cref="StringFormat" />.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn text.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn text.</param>
	/// <param name="format">
	/// <see cref="StringFormat" /> that specifies formatting attributes, such as line spacing and alignment,
	/// that are applied to the drawn text.
	/// </param>
	public void DrawString(string? s, Font font, Brush brush, float x, float y, StringFormat? format)
		=> this.DrawString(s, font, brush, new RectangleF(x, y, 0, 0), format);

	/// <summary>
	/// Draws the specified text string at the specified location with the specified <see cref="Brush" /> and
	/// <see cref="Font" /> objects using the formatting
	/// attributes of the specified <see cref="StringFormat" />.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="point"><see cref="PointF" /> structure that specifies the upper-left corner of the drawn text.</param>
	/// <param name="format">
	/// <see cref="StringFormat" /> that specifies formatting attributes, such as line spacing and alignment,
	/// that are applied to the drawn text.
	/// </param>
	public void DrawString(string? s, Font font, Brush brush, PointF point, StringFormat? format)
		=> this.DrawString(s, font, brush, new RectangleF(point.X, point.Y, 0, 0), format);

	/// <summary>
	/// Draws the specified text string in the specified rectangle with the specified <see cref="Brush"/> and
	/// <see cref="Font"/> objects.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="layoutRectangle"><see cref="RectangleF"/> structure that specifies the location of the drawn text.</param>
	public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle)
		=> this.DrawString(s, font, brush, layoutRectangle, null);

	/// <summary>
	/// Draws the specified text string in the specified rectangle with the specified <see cref="Brush"/> and
	/// <see cref="Font"/> objects using the formatting attributes of the specified <see cref="StringFormat"/>.
	/// </summary>
	/// <param name="s">String to draw.</param>
	/// <param name="font"><see cref="Font" /> that defines the text format of the string.</param>
	/// <param name="brush"><see cref="Brush" /> that determines the color and texture of the drawn text.</param>
	/// <param name="layoutRectangle"><see cref="RectangleF"/> structure that specifies the location of the drawn text.</param>
	/// <param name="format">
	/// <see cref="StringFormat" /> that specifies formatting attributes, such as line spacing and alignment,
	/// that are applied to the drawn text.
	/// </param>
	public void DrawString(string? s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
	{
		if (s is null || s.Length == 0)
		{
			return;
		}

		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(font);
		if (this.recorder is { } recorder)
		{
			recorder.DrawString(this, s, font, brush, layoutRectangle, format);
			return;
		}

		// The text is laid out in world units, mapped to the device by the world and page transformations like
		// GDI+, so alignment, wrapping and clipping follow rotation, skew and scale.
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		float emSize = this.GetEmSize(font);
		TextLayoutMode layoutMode = this.TextLayoutMode;
		TextLayoutFormat layoutFormat = TextLayoutBridge.ToLayoutFormat(format, layoutMode, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), this.cssTextOptions);
		TextLayout layout = TextLayout.Rent();
		TextGeometry geometry = TextGeometry.Rent();
		geometry.Foreground = brush is SolidBrush textBrush ? unchecked((uint)textBrush.Color.ToArgb()) : 0xFF000000u;

		// The palette of the color glyphs (CssTextOptions.FontPalette applies to both layout modes).
		if (this.cssTextOptions?.FontPalette is { } palette && !palette.Selection.IsDefault)
		{
			geometry.Palette = palette.Selection;
		}

		bool held = this.HoldEffects(this.compositor);
		try
		{
			layout.GridFitScale = this.GetGridFitScale(worldToDevice);
			layout.GridFit = this.GetGridFitMode();

			// FractionalGridFitAdvances (opt-in) and the CSS layout: grid-fitted glyphs keep fractional advances, placed
			// like AntiAlias text.
			layout.FractionalAdvances = layout.GridFitScale > 0 && (this.FractionalGridFitAdvances || layoutMode == TextLayoutMode.Css);
			layout.IndicFitScale = layout.GridFitScale > 0 && !layout.FractionalAdvances ? 0F : GetAxisAlignedScale(worldToDevice);
			layout.Run(s, TextLayoutBridge.CreateLayoutFont(font, emSize), layoutRectangle, layoutFormat);

			// GDI+ clips the text to the layout rectangle unless StringFormatFlags.NoClip is set. It does not clip text
			// drawn at a point (zero-size layout rectangle): only the axes with a size are clipped.
			RectangleF? clip = null;
			bool clipX = layoutRectangle.Width > 0;
			bool clipY = layoutRectangle.Height > 0;
			if (!layoutFormat.Has(TextLayoutFlags.NoClip) && (clipX || clipY))
			{
				clip = RectangleF.FromLTRB(
					clipX ? layoutRectangle.Left : float.NegativeInfinity,
					clipY ? layoutRectangle.Top : float.NegativeInfinity,
					clipX ? layoutRectangle.Right : float.PositiveInfinity,
					clipY ? layoutRectangle.Bottom : float.PositiveInfinity);
			}

			// SingleBitPerPixel hints draw aliased text; the antialiased and ClearType hints draw grayscale antialiased
			// text (no subpixel rendering). The grid-fit hints hint TrueType glyphs; AntiAliasGridFit and SystemDefault
			// follow the font's gasp table, which can ask for aliased text at small sizes (glyph masks decide per face).
			bool antialias = this.TextRenderingHint is not (TextRenderingHint.SingleBitPerPixel or TextRenderingHint.SingleBitPerPixelGridFit);
			if (antialias && layout.GridFitScale > 0 && layout.Faces.Count > 0)
			{
				antialias = HintingPolicy.IsAntialiased(layout.Faces[0].Face, layout.EmSize * layout.GridFitScale, layout.GridFit, antialias);
			}

			// Unrotated, unskewed text with a uniform scale is drawn from cached glyph masks (origins rounded to an
			// eighth of a pixel); other text fills the glyph outlines.
			if (worldToDevice.M12 == 0F && worldToDevice.M21 == 0F && worldToDevice.M11 > 0F && worldToDevice.M11 == worldToDevice.M22)
			{
				GlyphMaskMode mode = !antialias ? GlyphMaskMode.Aliased
					: layout.GridFit == GridFitMode.Subpixel ? GlyphMaskMode.Subpixel
					: this.UseBoxFilter ? GlyphMaskMode.BoxFilter : GlyphMaskMode.ExactArea;
				geometry.BuildMaskedFill(layout, worldToDevice, clip, mode);
			}
			else
			{
				geometry.BuildFill(layout, DeviceScale(worldToDevice), clip);
			}

			this.FillFigures(brush, geometry.Glyphs, worldToDevice, antialias);
			this.FillColorLayers(brush, geometry.ColorLayers, worldToDevice, antialias);
			this.FillGlyphMasks(brush, geometry.Placements, worldToDevice);
			this.FillColorGlyphs(brush, geometry, worldToDevice);
			this.FillFigures(brush, geometry.Decorations, worldToDevice, antialias);
		}
		finally
		{
			this.ReleaseEffects(held);
			TextGeometry.Return(geometry);
			TextLayout.Return(layout);
		}
	}

	/// <summary>Blends glyph masks placed on the device with a brush, through the clip.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void FillGlyphMasks(Brush brush, List<GlyphPlacement> placements, in Matrix3x2 worldToDevice)
	{
		if (placements.Count == 0)
		{
			return;
		}

		Compositor compositor = this.GetCompositor(TextPixelCenter);
		if (!this.SetSource(compositor, brush, worldToDevice))
		{
			return;
		}

		// Subpixel masks, a text gamma or an enhanced contrast: per-channel blending (TextSubpixelOrder, TextGamma,
		// TextEnhancedContrast); otherwise as before.
		bool bgr = this.textSubpixelOrder == TextSubpixelOrder.Bgr;
		float gamma = this.textGamma;
		byte[]? contrast = this.textEnhancedContrast > 0F && brush is SolidBrush solid ? TextContrastTable.Get(this.textEnhancedContrast, solid.Color) : null;
		uint brushAlpha = brush is SolidBrush solidBrush ? (uint)solidBrush.Color.A : 255u;
		bool brushSource = true;
		for (int i = 0; i < placements.Count; i++)
		{
			GlyphPlacement p = placements[i];
			GlyphMask mask = p.Mask;
			if (mask.Pixels is not null)
			{
				// Color glyphs: FillColorGlyphs.
				continue;
			}

			if (p.LayerColor != 0)
			{
				// A layer of a color glyph (COLR): its coverage in the palette color.
				compositor.SetSource(ScaleAlpha(p.LayerColor, brushAlpha));
				brushSource = false;
				compositor.BlendMask(p.X + mask.Left, p.Y + mask.Top, mask.Coverage, mask.Width, mask.Height, mask.RowStart, mask.RowEnd, mask.VectorStart, mask.VectorEnd);
				continue;
			}

			if (!brushSource)
			{
				this.SetSource(compositor, brush, worldToDevice);
				brushSource = true;
			}

			if (mask.SubpixelCoverage is { } subpixels)
			{
				compositor.BlendTextMask(p.X + mask.Left, p.Y + mask.Top, subpixels, 3, mask.Coverage, mask.Width, mask.Height, mask.RowStart, mask.RowEnd, bgr, gamma, contrast);
			}
			else if (gamma != 1F || contrast is not null)
			{
				compositor.BlendTextMask(p.X + mask.Left, p.Y + mask.Top, mask.Coverage, 1, mask.Coverage, mask.Width, mask.Height, mask.RowStart, mask.RowEnd, bgr, gamma, contrast);
			}
			else
			{
				compositor.BlendMask(p.X + mask.Left, p.Y + mask.Top, mask.Coverage, mask.Width, mask.Height, mask.RowStart, mask.RowEnd, mask.VectorStart, mask.VectorEnd);
			}
		}
	}

	/// <summary>
	/// Fills the layers of the layered color glyphs (<c>COLR</c>) drawn from their contours: each in its palette color,
	/// or with the brush for the layers that take the text color; a solid brush's alpha makes the colors translucent.
	/// </summary>
	private void FillColorLayers(Brush brush, IReadOnlyList<ColorLayerFill> layers, in Matrix3x2 worldToDevice, bool antialias)
	{
		uint brushAlpha = brush is SolidBrush solid ? (uint)solid.Color.A : 255u;
		for (int i = 0; i < layers.Count; i++)
		{
			ColorLayerFill layer = layers[i];
			if (layer.Color == 0)
			{
				this.FillFigures(brush, layer.Figures, worldToDevice, antialias);
				continue;
			}

			using SolidBrush color = new(Color.FromArgb(unchecked((int)ScaleAlpha(layer.Color, brushAlpha))));
			this.FillFigures(color, layer.Figures, worldToDevice, antialias);
		}
	}

	/// <summary>Multiplies the alpha of a straight ARGB color by <paramref name="alpha"/> / 255.</summary>
	private static uint ScaleAlpha(uint argb, uint alpha)
		=> alpha >= 255 ? argb : (argb & 0x00FFFFFFu) | (((((argb >> 24) * alpha) + 127) / 255) << 24);

	/// <summary>
	/// Draws the color bitmap glyphs (emoji of color fonts with bitmap glyphs only): their colors as stored, not the
	/// brush's; a solid brush's alpha makes them translucent. Color masks are blended at their device pixels, the other
	/// color glyphs resample their strike image into their area (clipped to the layout clip).
	/// </summary>
	private void FillColorGlyphs(Brush brush, TextGeometry geometry, in Matrix3x2 worldToDevice)
	{
		List<GlyphPlacement> placements = geometry.Placements;
		IReadOnlyList<ColorGlyph> glyphs = geometry.ColorGlyphs;
		if (glyphs.Count == 0)
		{
			bool any = false;
			for (int i = 0; i < placements.Count && !any; i++)
			{
				any = placements[i].Mask.Pixels is not null;
			}

			if (!any)
			{
				return;
			}
		}

		uint alpha = brush is SolidBrush solid ? (uint)solid.Color.A : 255u;
		if (alpha == 0)
		{
			return;
		}

		Compositor compositor = this.GetCompositor(TextPixelCenter, ShapeEffects.Blending);
		for (int i = 0; i < placements.Count; i++)
		{
			GlyphPlacement p = placements[i];
			if (p.Mask.Pixels is { } pixels)
			{
				GlyphMask mask = p.Mask;
				var paint = new ColorGlyphPaint(pixels, p.X + mask.Left, p.Y + mask.Top, mask.Width, alpha);
				compositor.SetSource(paint);
				compositor.FillRectangle(new Rectangle(p.X + mask.Left, p.Y + mask.Top, mask.Width, mask.Height));
			}
		}

		for (int i = 0; i < glyphs.Count; i++)
		{
			ColorGlyph glyph = glyphs[i];
			Matrix3x2 toDevice = glyph.ImageToWorld * worldToDevice;
			if (!Matrix3x2.Invert(toDevice, out Matrix3x2 deviceToImage) || !IsFinite(deviceToImage))
			{
				continue;
			}

			Polylines area = this.DeviceFigures;
			geometry.GetColorGlyphArea(i, worldToDevice, area);
			if (area.FigureCount == 0)
			{
				continue;
			}

			BitmapGlyph bitmap = glyph.Bitmap;
			PixelBuffer source = new(bitmap.Width, bitmap.Height, PixelLayout.Format32bppPArgb);
			for (int y = 0; y < bitmap.Height; y++)
			{
				Span<uint> row = MemoryMarshal.Cast<byte, uint>(source.Row(y)).Slice(0, bitmap.Width);
				ColorGlyphPaint.Copy(bitmap.Pixels.AsSpan(y * bitmap.Width, bitmap.Width), row, alpha);
			}

			using ImageSampler sampler = new(source, new RectangleF(0, 0, bitmap.Width, bitmap.Height), deviceToImage, InterpolationKind.HighQualityBilinear, halfPixelOffset: true);
			compositor.SetSource(sampler);
			compositor.FillFigures(area, FillRule.NonZero, true, TextPixelCenter);
		}
	}

	/// <summary>
	/// Returns the em size of <paramref name="font"/> in world units: its size converted to the page unit, divided
	/// by the page scale (a font in world units keeps its size).
	/// </summary>
	/// <param name="font">The font.</param>
	/// <returns>The em size.</returns>
	internal float GetEmSize(Font font)
	{
		if (font.Unit == GraphicsUnit.World)
		{
			return font.Size;
		}

		float pixels = font.GetSizeInPixels(this.DpiY);
		float scale = this.PageScale > 0 && MathCompat.IsFinite(this.PageScale) ? this.PageScale : 1F;
		float page = this.PageUnit is GraphicsUnit.Pixel or GraphicsUnit.World
			|| (this.PageUnit == GraphicsUnit.Display && this.GraphicsType != GraphicsType.Print)
			? pixels
			: GraphicsUnitConverter.Convert(GraphicsUnit.Pixel, this.PageUnit, pixels, this.DpiY, this.GraphicsType);
		return page / scale;
	}

	/// <summary>
	/// Returns the device pixels per world unit used to grid-fit glyph advances for the current
	/// <see cref="TextRenderingHint"/>, or 0 when the hint does not grid-fit.
	/// </summary>
	/// <param name="worldToDevice">The world to device transformation.</param>
	/// <returns>The scale, or 0.</returns>
	internal float GetGridFitScale(in Matrix3x2 worldToDevice)
	{
		if (this.TextRenderingHint is not (TextRenderingHint.SystemDefault or TextRenderingHint.SingleBitPerPixelGridFit
			or TextRenderingHint.AntiAliasGridFit or TextRenderingHint.ClearTypeGridFit))
		{
			return 0F;
		}

		return GetAxisAlignedScale(worldToDevice);
	}

	/// <summary>
	/// Returns the device pixels per world unit of a transformation that does not rotate, skew or stretch, else 0.
	/// </summary>
	/// <param name="worldToDevice">The world to device transformation.</param>
	/// <returns>The scale, or 0.</returns>
	private static float GetAxisAlignedScale(in Matrix3x2 worldToDevice)
	{
		// Glyphs are fitted to the pixel grid only when it is not rotated, skewed or stretched.
		// GDI+ parity: unverified (grid fitting of rotated or anisotropically scaled text)
		float sx = MathF.Abs(worldToDevice.M11);
		float sy = MathF.Abs(worldToDevice.M22);
		bool axisAligned = worldToDevice.M12 == 0F && worldToDevice.M21 == 0F && sx > 0F && MathF.Abs(sx - sy) <= sx * 1E-4F;
		return axisAligned && MathCompat.IsFinite(sx) ? sx : 0F;
	}

	/// <summary>
	/// Returns the grid fitting of the <see cref="TextRenderingHint"/>: <c>SingleBitPerPixelGridFit</c> hints for
	/// aliased text, <c>AntiAliasGridFit</c> and <c>SystemDefault</c> follow the font's <c>gasp</c> table (as GDI+
	/// does with font smoothing on), <c>ClearTypeGridFit</c> hints for (grayscale) antialiased text.
	/// </summary>
	/// <returns>The grid fitting mode.</returns>
	// GDI+ parity: SystemDefault depends on the Windows font smoothing settings; the goldens (font smoothing on) draw
	// it like AntiAliasGridFit.
	internal GridFitMode GetGridFitMode() => this.TextRenderingHint switch
	{
		TextRenderingHint.SingleBitPerPixelGridFit => GridFitMode.Monochrome,
		TextRenderingHint.AntiAliasGridFit or TextRenderingHint.SystemDefault => GridFitMode.Grayscale,
		TextRenderingHint.ClearTypeGridFit => this.textSubpixelOrder != TextSubpixelOrder.None ? GridFitMode.Subpixel : GridFitMode.ClearType,
		_ => GridFitMode.None,
	};

	private static float DeviceScale(in Matrix3x2 m)
	{
		float scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant()));
		return scale > 0 && MathCompat.IsFinite(scale) ? scale : 1F;
	}

	/// <summary>The premultiplied pixels of a color glyph mask at a device position, scaled by an alpha.</summary>
	private sealed class ColorGlyphPaint : IPaintSource
	{
		private readonly uint[] pixels;
		private readonly int x0;
		private readonly int y0;
		private readonly int width;
		private readonly uint alpha;

		public ColorGlyphPaint(uint[] pixels, int x0, int y0, int width, uint alpha)
		{
			this.pixels = pixels;
			this.x0 = x0;
			this.y0 = y0;
			this.width = width;
			this.alpha = alpha;
		}

		public bool IsOpaque => false;

		/// <summary>Copies premultiplied pixels, every channel scaled by <paramref name="alpha"/>/255.</summary>
		public static void Copy(ReadOnlySpan<uint> source, Span<uint> destination, uint alpha)
		{
			if (alpha >= 255)
			{
				source.CopyTo(destination);
				return;
			}

			for (int i = 0; i < source.Length; i++)
			{
				uint c = source[i];
				uint a = (((c >> 24) * alpha) + 127) / 255;
				uint r = ((((c >> 16) & 0xFF) * alpha) + 127) / 255;
				uint g = ((((c >> 8) & 0xFF) * alpha) + 127) / 255;
				uint b = (((c & 0xFF) * alpha) + 127) / 255;
				destination[i] = (a << 24) | (r << 16) | (g << 8) | b;
			}
		}

		public void GetSpan(int x, int y, Span<uint> destination)
		{
			int start = ((y - this.y0) * this.width) + (x - this.x0);
			Copy(this.pixels.AsSpan(start, destination.Length), destination, this.alpha);
		}
	}
}
