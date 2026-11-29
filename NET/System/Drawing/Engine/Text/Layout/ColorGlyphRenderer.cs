// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Color glyphs for hosts that place glyphs themselves (WPF NT): whether a glyph is drawn in color, and drawing it at a
/// device position. <c>Graphics.DrawString</c> draws color glyphs through <see cref="TextGeometry"/> instead.
/// </summary>
/// <remarks>
/// <para>A color glyph is a painted glyph (<c>COLR</c> version 1 paint graph or <c>SVG</c> document, drawn into an
/// image at the size: <see cref="PaintedGlyphs"/>), a layered glyph (<c>COLR</c> version 0 with <c>CPAL</c>: outline
/// layers filled with palette colors or the text color) or a color bitmap (<c>CBDT</c>/<c>CBLC</c> or <c>sbix</c>: the PNG image of the strike
/// nearest the size, scaled to the em and placed by its bearings). A face with both draws the layers.</para>
/// <para>Text measurement does not change: a color glyph advances by its <c>hmtx</c> advance like any glyph.</para>
/// </remarks>
internal static class ColorGlyphRenderer
{
	/// <summary>The flattening tolerance of layer outlines, in device pixels.</summary>
	private const float Tolerance = 0.2F;

	/// <summary>The pixel center of the fills (as <c>Graphics.DrawString</c> draws text).</summary>
	private const float PixelCenter = 0.5F;

	/// <summary>Returns whether <paramref name="glyph"/> is drawn in color by <paramref name="face"/> (layers or a color bitmap).</summary>
	/// <param name="face">The face.</param>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it is.</returns>
	public static bool IsColorGlyph(LayoutFace face, int glyph)
	{
		Arguments.ThrowIfNull(face);
		return face.Face.Painted?.Contains(glyph) == true
			|| face.Face.ColorLayers?.Contains(glyph) == true
			|| (face.Face.Bitmaps is { HasColor: true } bitmaps && bitmaps.SelectStrike(glyph, 0F, true) is not null);
	}

	/// <summary>
	/// Draws a color glyph with its origin (left end of the baseline) at a device position, one em being
	/// <paramref name="pixelsPerEm"/> pixels, through the compositor's clip and compositing mode.
	/// </summary>
	/// <param name="compositor">The compositor of the target.</param>
	/// <param name="face">The face (its simulated italic slants the glyph).</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size in device pixels per em.</param>
	/// <param name="origin">The glyph origin on the device.</param>
	/// <param name="foreground">The straight ARGB text color, for the layers that take it.</param>
	/// <param name="antialias">Whether the layer outlines are antialiased.</param>
	/// <returns>False when the glyph is not a color glyph (nothing is drawn; draw its outline as usual).</returns>
	/// <remarks>The compositor's source is left set to the last layer's color or image.</remarks>
	public static bool Draw(Compositor compositor, LayoutFace face, int glyph, float pixelsPerEm, PointF origin, uint foreground, bool antialias = true)
	{
		Arguments.ThrowIfNull(compositor);
		Arguments.ThrowIfNull(face);
		if (!(pixelsPerEm > 0) || !MathCompat.IsFinite(pixelsPerEm))
		{
			return false;
		}

		Matrix3x2 slant = face.SimulateItalic ? new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0) : Matrix3x2.Identity;
		Matrix3x2 place = slant * Matrix3x2.CreateTranslation(origin.X, origin.Y);

		// A painted glyph (COLR version 1, SVG) is drawn from its image; a glyph whose image is empty from its layers or outline.
		BitmapGlyph? painted = face.Face.Painted is { } p && p.Contains(glyph) ? p.GetGlyph(glyph, pixelsPerEm, foreground) : null;
		if (painted is null && face.Face.ColorLayers is { } table && table.TryGetLayers(glyph, out ReadOnlySpan<ColorLayer> layers))
		{
			var figures = new Polylines();
			var sink = new TextGeometry.FlatteningSink();
			foreach (ColorLayer layer in layers)
			{
				GlyphOutline outline = GlyphOutlineCache.Shared.Get(face.Face, layer.Glyph, pixelsPerEm, out Matrix3x2 toPixels);
				if (outline.IsEmpty)
				{
					continue;
				}

				figures.Clear();
				sink.Reset(figures, Tolerance);
				outline.Replay(sink, toPixels * place);
				sink.Finish();
				compositor.SetSource(layer.IsForeground ? foreground : layer.Color);
				compositor.FillFigures(figures, FillRule.NonZero, antialias, PixelCenter);
			}

			return true;
		}

		BitmapGlyph? image = painted ?? (face.Face.Bitmaps is { HasColor: true } bitmaps ? bitmaps.GetGlyph(glyph, pixelsPerEm, true) : null);
		if (image is not { Pixels: { } pixels } bitmap)
		{
			return false;
		}

		if (bitmap.Width == 0 || bitmap.Height == 0)
		{
			return true;
		}

		// The strike image scaled to the em, its top left corner at the bearings.
		float sx = pixelsPerEm / bitmap.PixelsPerEmX, sy = pixelsPerEm / bitmap.PixelsPerEmY;
		Matrix3x2 imageToDevice = new Matrix3x2(sx, 0, 0, sy, bitmap.BearingX * sx, -bitmap.BearingY * sy) * place;
		if (!Matrix3x2.Invert(imageToDevice, out Matrix3x2 deviceToImage))
		{
			return true;
		}

		var source = new PixelBuffer(bitmap.Width, bitmap.Height, PixelLayout.Format32bppPArgb);
		for (int y = 0; y < bitmap.Height; y++)
		{
			pixels.AsSpan(y * bitmap.Width, bitmap.Width).CopyTo(MemoryMarshal.Cast<byte, uint>(source.Row(y)));
		}

		var area = new Polylines();
		area.BeginFigure();
		area.Add(Map(0, 0, imageToDevice));
		area.Add(Map(bitmap.Width, 0, imageToDevice));
		area.Add(Map(bitmap.Width, bitmap.Height, imageToDevice));
		area.Add(Map(0, bitmap.Height, imageToDevice));
		area.EndFigure(true);
		using var sampler = new ImageSampler(source, new RectangleF(0, 0, bitmap.Width, bitmap.Height), deviceToImage, InterpolationKind.HighQualityBilinear, halfPixelOffset: true);
		compositor.SetSource(sampler);
		compositor.FillFigures(area, FillRule.NonZero, true, PixelCenter);
		return true;
	}

	private static PointF Map(float x, float y, in Matrix3x2 m)
	{
		Vector2 v = Vector2.Transform(new Vector2(x, y), m);
		return new PointF(v.X, v.Y);
	}
}
