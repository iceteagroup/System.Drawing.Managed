// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>One layer of a color glyph to fill: its contours (world space) and its color.</summary>
/// <param name="Figures">The closed contours of the layer glyph (non-zero winding).</param>
/// <param name="Color">The straight ARGB color, or 0 for the text brush.</param>
internal readonly record struct ColorLayerFill(Polylines Figures, uint Color);

/// <summary>
/// Layered color glyphs (<c>COLR</c>): each layer of a base glyph is an ordinary glyph whose coverage is filled with a
/// palette color, or with the text brush (palette index 0xFFFF), bottom layer first.
/// </summary>
/// <remarks>
/// Drawn in color in both layout modes. GDI+ parity: GDI+ draws such glyphs (Segoe UI Emoji) with the base glyph's
/// own outline in the brush; browsers draw the layers, as here.
/// </remarks>
internal sealed partial class TextGeometry
{
	private readonly List<ColorLayerFill> colorLayers = new();
	private readonly List<Polylines> layerPool = new();
	private readonly List<GlyphPlacement> layerPlacements = new();

	/// <summary>
	/// Gets the layers of the color glyphs of the last <see cref="BuildFill"/> or <see cref="BuildMaskedFill"/> drawn
	/// from their contours (the layers drawn from masks are in <see cref="Placements"/>, with their color).
	/// </summary>
	public IReadOnlyList<ColorLayerFill> ColorLayers => this.colorLayers;

	/// <summary>Returns the color layers of <paramref name="glyph"/> in <paramref name="face"/>, if it is a layered color glyph.</summary>
	private static bool TryGetLayers(LayoutFace face, int glyph, out ReadOnlySpan<ColorLayer> layers)
	{
		if (face.Face.ColorLayers is { } table && table.TryGetLayers(glyph, out layers))
		{
			return true;
		}

		layers = default;
		return false;
	}

	/// <summary>
	/// Places the layers of a color glyph as cached coverage masks at the glyph's anchor; false (nothing placed) when a
	/// layer has no mask or the clip cuts one, so that the glyph is drawn from its layer contours instead.
	/// </summary>
	private bool TryPlaceLayers(LayoutFace face, ReadOnlySpan<ColorLayer> layers, in MaskParameters p, int anchorX, int anchorY, in ClipEdges clip)
	{
		const int Sub = GlyphMaskCache.Subpixels;
		GlyphMaskCache cache = GlyphMaskCache.Shared;
		this.layerPlacements.Clear();
		foreach (ColorLayer layer in layers)
		{
			var key = new GlyphMaskKey(face.Face.Id, layer.Glyph, p.Linear, p.Bold, p.SubX, p.SubY, p.Mode, p.Hinting, p.OutlineSize);
			GlyphMask? mask = cache.TryGet(key);
			if (mask is null)
			{
				GlyphOutline outline = GetOutline(face, layer.Glyph, p.PixelsPerEm, p.Hinting);
				Matrix3x2 local = p.Linear with { M31 = (float)p.SubX / Sub, M32 = (float)p.SubY / Sub };
				mask = outline.IsEmpty ? GlyphMask.Empty : this.BuildMask(outline, local, p.Bold, p.Mode);
				if (mask is null)
				{
					return false;
				}

				mask = cache.Add(key, mask);
			}

			if (mask.Width == 0)
			{
				continue;
			}

			RectangleF ob = mask.OutlineBounds;
			if (!(anchorX + ob.Left >= clip.Left && anchorX + ob.Right <= clip.Right && anchorY + ob.Top >= clip.Top && anchorY + ob.Bottom <= clip.Bottom))
			{
				return false;
			}

			this.layerPlacements.Add(new GlyphPlacement(mask, anchorX, anchorY, layer.IsForeground ? 0u : layer.Color));
		}

		this.placements.AddRange(this.layerPlacements);
		return true;
	}

	/// <summary>
	/// Adds the contours of the layers of a color glyph to <see cref="ColorLayers"/>, each outline mapped by
	/// <paramref name="transform"/> (the same as the base glyph's).
	/// </summary>
	private void AddLayerContours(LayoutFace face, ReadOnlySpan<ColorLayer> layers, float pixelsPerEm, HintingMode hinting, in Matrix3x2 transform, float tolerance, float em)
	{
		foreach (ColorLayer layer in layers)
		{
			GlyphOutline outline = GetOutline(face, layer.Glyph, pixelsPerEm, hinting);
			if (outline.IsEmpty)
			{
				continue;
			}

			Polylines figures = this.RentLayer();
			if (face.SimulateBold)
			{
				this.scratch.Clear();
				this.sink.Reset(this.scratch, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
				Embolden(this.scratch, figures, SyntheticStyle.GetBoldOffset(em));
			}
			else
			{
				this.sink.Reset(figures, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
			}

			this.colorLayers.Add(new ColorLayerFill(figures, layer.IsForeground ? 0u : layer.Color));
		}
	}

	/// <summary>Clips the layer contours to the layout rectangle.</summary>
	private void ClipColorLayers(RectangleF clip)
	{
		foreach (ColorLayerFill layer in this.colorLayers)
		{
			ClipInPlace(layer.Figures, this.scratch, clip);
		}
	}

	/// <summary>Returns an empty contour list for a layer (reused between calls).</summary>
	private Polylines RentLayer()
	{
		int used = this.colorLayers.Count;
		if (used < this.layerPool.Count)
		{
			Polylines reused = this.layerPool[used];
			reused.Clear();
			return reused;
		}

		var figures = new Polylines();
		this.layerPool.Add(figures);
		return figures;
	}

	/// <summary>What the mask of a glyph at one position depends on, besides the glyph (see <see cref="GlyphMaskKey"/>).</summary>
	private readonly record struct MaskParameters(Matrix3x2 Linear, float Bold, byte SubX, byte SubY, GlyphMaskMode Mode, HintingMode Hinting, float OutlineSize, float PixelsPerEm);

	/// <summary>The clip on the device as edges (infinite for unbounded axes).</summary>
	private readonly record struct ClipEdges(float Left, float Top, float Right, float Bottom);
}
