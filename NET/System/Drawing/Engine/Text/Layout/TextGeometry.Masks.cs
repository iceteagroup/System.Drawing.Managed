// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Glyph masks: axis-aligned text drawn from cached coverage masks instead of rasterizing every glyph outline.
/// </summary>
internal sealed partial class TextGeometry
{
	private readonly List<GlyphPlacement> placements = new();

	private readonly Polylines maskFigures = new();
	private readonly Polylines maskBold = new();
	private Rasterizer? maskRasterizer;
	private SupersampleRasterizer? maskSupersampler;
	private DropoutScanConverter? maskScanConverter;

	/// <summary>Gets the glyph masks of the last <see cref="BuildMaskedFill"/> (device space).</summary>
	public List<GlyphPlacement> Placements => this.placements;

	/// <summary>
	/// Like <see cref="BuildFill"/>, but glyphs that are drawn whole (inside the clip, not too large) become cached
	/// coverage masks placed at their origin rounded to 1/<see cref="GlyphMaskCache.Subpixels"/> device pixel
	/// (<see cref="Placements"/>); the other glyphs and the decorations are built as contours in world space.
	/// </summary>
	/// <param name="layout">The layout.</param>
	/// <param name="worldToDevice">The world-to-device transformation: a uniform positive scale and a translation.</param>
	/// <param name="clip">The clip rectangle in world space (infinite edges for unbounded axes), or null.</param>
	/// <param name="mode">
	/// The rasterization mode of the masks (with <see cref="GridFitMode.Grayscale"/> grid fitting, sizes the font's
	/// <c>gasp</c> table does not smooth are drawn <see cref="GlyphMaskMode.Aliased"/>).
	/// </param>
	public void BuildMaskedFill(TextLayout layout, in Matrix3x2 worldToDevice, RectangleF? clip, GlyphMaskMode mode)
	{
		Arguments.ThrowIfNull(layout);
		float deviceScale = worldToDevice.M11;
		Matrix3x2 toWorld = layout.LayoutToWorld;
		this.placements.Clear();
		if (toWorld.M12 != 0 || toWorld.M21 != 0 || !(deviceScale > 0) || !MathCompat.IsFinite(deviceScale)
			|| worldToDevice.M22 != deviceScale || worldToDevice.M12 != 0 || worldToDevice.M21 != 0)
		{
			this.BuildFill(layout, deviceScale > 0 && MathCompat.IsFinite(deviceScale) ? deviceScale : 1, clip);
			return;
		}

		this.glyphs.Clear();
		this.decorations.Clear();
		this.colorGlyphs.Clear();
		this.colorLayers.Clear();
		this.colorClip = clip;
		float tolerance = DeviceTolerance / deviceScale;
		float em = layout.EmSize;
		float pixelsPerEm = em * deviceScale;
		IReadOnlyList<LayoutFace> faces = layout.Faces;

		// The clip on the device (infinite edges stay infinite; kept as edges, a RectangleF cannot hold them).
		float clipLeft = float.NegativeInfinity, clipTop = float.NegativeInfinity, clipRight = float.PositiveInfinity, clipBottom = float.PositiveInfinity;
		if (clip is RectangleF c)
		{
			clipLeft = MapAxis(c.Left, worldToDevice.M11, worldToDevice.M31);
			clipTop = MapAxis(c.Top, worldToDevice.M22, worldToDevice.M32);
			clipRight = MapAxis(c.Right, worldToDevice.M11, worldToDevice.M31);
			clipBottom = MapAxis(c.Bottom, worldToDevice.M22, worldToDevice.M32);
		}

		GlyphMaskCache cache = GlyphMaskCache.Shared;
		long now = IdleTrimmer.CoarseNow;
		const int Sub = GlyphMaskCache.Subpixels;
		const int SubShift = 3;
		GridFitMode gridFit = layout.GridFitScale > 0 ? layout.GridFit : GridFitMode.None;

		// What depends on the face only is computed again only when the face changes (runs of one face).
		int lastFace = -1;
		LayoutFace face = null!;
		HintingMode hinting = HintingMode.None;
		GlyphMaskMode glyphMode = mode;
		Matrix3x2 faceTransform = Matrix3x2.Identity;
		GlyphMaskCache.Strike? strike = null;
		Matrix3x2 transform = Matrix3x2.Identity, device = Matrix3x2.Identity;
		float bold = 0;
		bool colored = false;
		int hits = 0, misses = 0;
		foreach (PlacedGlyph g in layout.Glyphs)
		{
			if (g.FaceIndex != lastFace)
			{
				lastFace = g.FaceIndex;
				face = faces[g.FaceIndex];
				hinting = HintingPolicy.GetHintingMode(face.Face, pixelsPerEm, gridFit);
				glyphMode = mode != GlyphMaskMode.Aliased && !HintingPolicy.IsAntialiased(face.Face, pixelsPerEm, gridFit, true)
					? GlyphMaskMode.Aliased
					: mode;
				Matrix3x2 toPixels = hinting != HintingMode.None ? Matrix3x2.Identity : GlyphOutlineCache.GetToPixels(face.Face, pixelsPerEm);
				faceTransform = toPixels * Matrix3x2.CreateScale(1F / deviceScale);
				if (face.SimulateItalic)
				{
					faceTransform *= new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0);
				}

				// The masks of this face run share one strike (the linear part does not depend on the glyph's position);
				// it is looked up once below, and each glyph by an integer.
				strike = null;
				transform = Multiply(faceTransform, toWorld);
				device = Multiply(transform, worldToDevice);
				bold = face.SimulateBold ? SyntheticStyle.GetBoldOffset(em) * deviceScale : 0;
				colored = face.Face.GetColorLayers(this.Palette) is not null || (this.PaintColorGlyphs && face.Face.Painted is not null);
			}

			// The products faceTransform * translation (the glyph's place) * toWorld * worldToDevice: only their
			// translations change from glyph to glyph.
			(float worldX, float worldY) = Offset(g.X, g.Y, toWorld);
			transform.M31 = (faceTransform.M31 * toWorld.M11) + (faceTransform.M32 * toWorld.M21) + worldX;
			transform.M32 = (faceTransform.M31 * toWorld.M12) + (faceTransform.M32 * toWorld.M22) + worldY;
			(device.M31, device.M32) = Offset(transform.M31, transform.M32, worldToDevice);
			if (hinting != HintingMode.None && Math.Abs(device.M31) < 1 << 24 && Math.Abs(device.M32) < 1 << 24)
			{
				// Grid-fitted glyphs start on whole device pixels; hinted vertically only (subpixel text), on whole
				// pixel rows at their fractional horizontal positions.
				float dx = hinting == HintingMode.Subpixel ? 0F : MathF.Floor(device.M31 + 0.5F) - device.M31;
				float dy = MathF.Floor(device.M32 + 0.5F) - device.M32;
				transform.M31 += dx / deviceScale;
				transform.M32 += dy / deviceScale;
				device.M31 += dx;
				device.M32 += dy;
			}

			if (colored && this.TryGetLayers(face, g.Glyph, out ReadOnlySpan<ColorLayer> layers))
			{
				// A layered color glyph: its layers as colored masks, else as colored contours.
				if (Math.Abs(device.M31) < 1 << 24 && Math.Abs(device.M32) < 1 << 24)
				{
					long lx = (long)Math.Round(device.M31 * (double)Sub);
					long ly = (long)Math.Round(device.M32 * (double)Sub);
					var parameters = new MaskParameters(
						device with { M31 = 0, M32 = 0 },
						bold,
						(byte)(((lx % Sub) + Sub) % Sub),
						(byte)(((ly % Sub) + Sub) % Sub),
						glyphMode,
						hinting,
						hinting != HintingMode.None ? pixelsPerEm : GlyphOutlineCache.GetSizeBucket(pixelsPerEm),
						pixelsPerEm);
					if (this.TryPlaceLayers(face, layers, parameters, (int)Math.Floor(lx / (double)Sub), (int)Math.Floor(ly / (double)Sub), new ClipEdges(clipLeft, clipTop, clipRight, clipBottom)))
					{
						continue;
					}
				}

				this.AddLayerContours(face, layers, pixelsPerEm, hinting, transform, tolerance, em);
				continue;
			}

			// A painted color glyph (COLR version 1, SVG): its image as a color mask, else resampled. One that takes the
			// text color is resampled (the mask cache does not key on the color).
			bool painted = colored && this.GetPaintedGlyph(face, g.Glyph, pixelsPerEm) is not null;
			GlyphOutline? outline = painted ? GlyphOutline.Empty : null;
			if (Math.Abs(device.M31) < 1 << 24 && Math.Abs(device.M32) < 1 << 24 && !(painted && this.IsVariablePaint(face, g.Glyph)))
			{
				long qx = (long)Math.Round(device.M31 * (double)Sub);
				long qy = (long)Math.Round(device.M32 * (double)Sub);
				byte subX = (byte)(qx & (Sub - 1));
				byte subY = (byte)(qy & (Sub - 1));
				int anchorX = (int)(qx >> SubShift), anchorY = (int)(qy >> SubShift);
				Matrix3x2 linear = device with { M31 = 0, M32 = 0 };

				// The linear transformation maps the cached outline, which is already scaled: to its size bucket
				// (unhinted, up to 128 ppem; the residual scale is 1 for every multiple of 1/4 px) or grid-fitted at the
				// size. The key needs that size too, or "N" at 10 px and at 14 px share a mask.
				if (strike is null)
				{
					float outlineSize = hinting != HintingMode.None ? pixelsPerEm : GlyphOutlineCache.GetSizeBucket(pixelsPerEm);
					strike = cache.GetStrike(new GlyphStrikeKey(face.Face.Id, linear, bold, glyphMode, hinting, outlineSize));
				}

				int glyphKey = GlyphStrikeKey.GlyphKey(g.Glyph, subX, subY);
				GlyphMask? mask = cache.TryGet(strike, glyphKey, now);
				if (mask is not null)
				{
					hits++;
				}
				else
				{
					misses++;
					outline ??= GetOutline(face, g.Glyph, pixelsPerEm, hinting);
					Matrix3x2 local = linear with { M31 = (float)subX / Sub, M32 = (float)subY / Sub };
					mask = !outline.IsEmpty ? this.BuildMask(outline, local, bold, glyphMode)
						: painted || HasColorBitmap(face, g.Glyph, pixelsPerEm) ? this.BuildColorMask(face, g.Glyph, pixelsPerEm, subX, subY, toWorld)
						: GlyphMask.Empty;
					if (mask is not null)
					{
						mask = cache.Add(strike, glyphKey, mask);
					}
				}

				if (mask is not null)
				{
					if (mask.Width == 0)
					{
						continue;
					}

					mask.Prefetch();

					// Whole glyphs only: a glyph the layout rectangle clips is filled from its outline.
					RectangleF ob = mask.OutlineBounds;
					if (anchorX + ob.Left >= clipLeft && anchorX + ob.Right <= clipRight && anchorY + ob.Top >= clipTop && anchorY + ob.Bottom <= clipBottom)
					{
						this.placements.Add(new GlyphPlacement(mask, anchorX, anchorY));
						continue;
					}
				}
			}

			outline ??= GetOutline(face, g.Glyph, pixelsPerEm, hinting);
			if (outline.IsEmpty)
			{
				// A color bitmap glyph that is clipped, synthetically slanted or too large for a mask.
				this.TryAddColorGlyph(face, g, em, pixelsPerEm, toWorld);
				continue;
			}

			// Outline path (as BuildFill).
			if (face.SimulateBold)
			{
				this.scratch.Clear();
				this.sink.Reset(this.scratch, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
				Embolden(this.scratch, this.glyphs, SyntheticStyle.GetBoldOffset(em));
			}
			else
			{
				this.sink.Reset(this.glyphs, tolerance);
				outline.Replay(this.sink, transform);
				this.sink.Finish();
			}
		}

		if (hits + misses > 0)
		{
			cache.Record(hits, misses);
		}

		foreach (RectangleF r in layout.Decorations)
		{
			AddRectangle(this.decorations, r, toWorld);
		}

		if (clip is RectangleF k)
		{
			ClipInPlace(this.glyphs, this.scratch, k);
			ClipInPlace(this.decorations, this.scratch, k);
			this.ClipColorLayers(k);
		}
	}

	/// <summary>
	/// Returns the outline of <paramref name="glyph"/>: grid-fitted (pixels, no further scaling) when
	/// <paramref name="hinting"/> is set, else the cached scaled outline (to map with
	/// <see cref="GlyphOutlineCache.GetToPixels"/>).
	/// </summary>
	private static GlyphOutline GetOutline(LayoutFace face, int glyph, float pixelsPerEm, HintingMode hinting)
		=> hinting != HintingMode.None
			? GlyphOutlineCache.Shared.GetGridFitted(face.Face, glyph, HintingPolicy.GetHintedPixelsPerEm(pixelsPerEm), hinting)
			: GlyphOutlineCache.Shared.Get(face.Face, glyph, pixelsPerEm, out _);

	/// <summary>Returns whether the face of <paramref name="face"/> has a color bitmap for <paramref name="glyph"/>.</summary>
	private static bool HasColorBitmap(LayoutFace face, int glyph, float pixelsPerEm)
		=> face.Face.Bitmaps is { HasColor: true } bitmaps && bitmaps.SelectStrike(glyph, pixelsPerEm, true) is not null;

	/// <summary>
	/// Builds the color mask of a color bitmap glyph: the image of the strike nearest to <paramref name="pixelsPerEm"/>
	/// resampled to the device pixels at the glyph's sub-pixel position, placed by its bearings. Null when the glyph is
	/// drawn by resampling instead (synthetic italic, a mirrored or scaled layout, an image larger than a mask).
	/// </summary>
	private GlyphMask? BuildColorMask(LayoutFace face, int glyph, float pixelsPerEm, byte subX, byte subY, in Matrix3x2 toWorld)
	{
		if (face.SimulateItalic || toWorld.M11 != 1 || toWorld.M22 != 1
			|| this.GetColorBitmap(face, glyph, pixelsPerEm) is not { Pixels: { } pixels } bitmap)
		{
			return null;
		}

		if (bitmap.Width == 0 || bitmap.Height == 0)
		{
			return GlyphMask.Empty;
		}

		const int Sub = GlyphMaskCache.Subpixels;
		float sx = pixelsPerEm / bitmap.PixelsPerEmX, sy = pixelsPerEm / bitmap.PixelsPerEmY;
		float offsetX = ((float)subX / Sub) + (bitmap.BearingX * sx);
		float offsetY = ((float)subY / Sub) - (bitmap.BearingY * sy);
		uint[]? scaled = ColorGlyphScaler.Scale(pixels, bitmap.Width, bitmap.Height, sx, sy, offsetX, offsetY, GlyphMaskCache.MaxMaskSide, out int left, out int top, out int width, out int height);
		return scaled is null ? null : new GlyphMask(scaled, width, height, left, top, new RectangleF(left, top, width, height));
	}

	private static float MapAxis(float v, float scale, float offset) => float.IsInfinity(v) ? v : (v * scale) + offset;

	/// <summary>
	/// The matrix product <paramref name="a"/> * <paramref name="b"/>, for the code that runs once per glyph. The operator
	/// of <see cref="Matrix3x2"/> uses <c>MultiplyAddEstimate</c>, which ReadyToRun code never contains: with CoreCLR on
	/// iOS, where nothing is compiled at run time, the interpreter runs it (12 calls per product).
	/// </summary>
	private static Matrix3x2 Multiply(in Matrix3x2 a, in Matrix3x2 b) => new(
		(a.M11 * b.M11) + (a.M12 * b.M21),
		(a.M11 * b.M12) + (a.M12 * b.M22),
		(a.M21 * b.M11) + (a.M22 * b.M21),
		(a.M21 * b.M12) + (a.M22 * b.M22),
		(a.M31 * b.M11) + (a.M32 * b.M21) + b.M31,
		(a.M31 * b.M12) + (a.M32 * b.M22) + b.M32);

	/// <summary>The point (<paramref name="x"/>, <paramref name="y"/>) mapped by <paramref name="m"/>, as <see cref="Multiply"/> computes a translation.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static (float X, float Y) Offset(float x, float y, in Matrix3x2 m)
		=> ((x * m.M11) + (y * m.M21) + m.M31, (x * m.M12) + (y * m.M22) + m.M32);

	private static RectangleF TransformBounds(RectangleF r, in Matrix3x2 m)
	{
		Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), m);
		Vector2 b = Vector2.Transform(new Vector2(r.Right, r.Top), m);
		Vector2 c = Vector2.Transform(new Vector2(r.Right, r.Bottom), m);
		Vector2 d = Vector2.Transform(new Vector2(r.Left, r.Bottom), m);
		Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
		Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
		return RectangleF.FromLTRB(min.X, min.Y, max.X, max.Y);
	}

	/// <summary>
	/// Rasterizes one glyph whose outline maps to the device by <paramref name="local"/> (its sub-pixel offset as the
	/// translation) into a mask; null when it does not fit a mask.
	/// </summary>
	private GlyphMask? BuildMask(GlyphOutline outline, Matrix3x2 local, float bold, GlyphMaskMode mode)
	{
		RectangleF bounds = TransformBounds(outline.ControlBounds, local);
		bounds.Inflate(bold, bold);
		if (!MathCompat.IsFinite(bounds.Left) || !MathCompat.IsFinite(bounds.Top) || !MathCompat.IsFinite(bounds.Right) || !MathCompat.IsFinite(bounds.Bottom))
		{
			return null;
		}

		int left = (int)MathF.Floor(bounds.Left) - 1;
		int top = (int)MathF.Floor(bounds.Top) - 1;
		int width = (int)MathF.Ceiling(bounds.Right) + 2 - left;
		int height = (int)MathF.Ceiling(bounds.Bottom) + 2 - top;
		if (width <= 0 || height <= 0 || width > GlyphMaskCache.MaxMaskSide || height > GlyphMaskCache.MaxMaskSide)
		{
			return null;
		}

		// The figures in mask coordinates.
		Matrix3x2 toMask = local * Matrix3x2.CreateTranslation(-left, -top);
		this.maskFigures.Clear();
		this.sink.Reset(this.maskFigures, DeviceTolerance);
		outline.Replay(this.sink, toMask);
		this.sink.Finish();
		Polylines figures = this.maskFigures;
		if (bold != 0)
		{
			this.maskBold.Clear();
			Embolden(this.maskFigures, this.maskBold, bold);
			figures = this.maskBold;
		}

		const float TextPixelCenter = 0.5F;
		if (mode == GlyphMaskMode.Subpixel)
		{
			return this.BuildSubpixelMask(outline, toMask, bold, width, height, left, top, bounds);
		}

		byte[] coverage = new byte[width * height];
		var sink = new MaskSink(coverage, width);
		Rectangle area = new(0, 0, width, height);
		if (mode == GlyphMaskMode.Aliased && MathCompat.IsFinite(outline.HintedAdvance) && bold == 0)
		{
			// Aliased grid-fitted glyphs: the TrueType scan converter, with the dropout control the font asked for.
			(this.maskScanConverter ??= new DropoutScanConverter()).Convert(figures, coverage, width, height, outline.Dropout);
		}
		else if (mode == GlyphMaskMode.BoxFilter)
		{
			(this.maskSupersampler ??= new SupersampleRasterizer()).Rasterize(figures, FillRule.NonZero, area, TextPixelCenter, ref sink);
		}
		else
		{
			(this.maskRasterizer ??= new Rasterizer()).Rasterize(figures, FillRule.NonZero, area, mode == GlyphMaskMode.ExactArea, TextPixelCenter, ref sink);
		}

		return new GlyphMask(coverage, width, height, left, top, bounds);
	}

	/// <summary>
	/// Rasterizes a glyph for subpixel rendering: exact-area coverage at three times the horizontal resolution (the
	/// subpixels), filtered with the 5-tap LCD filter of FreeType (its default weights 8 77 86 77 8 / 256) so that each subpixel also takes a part of its neighbours (color
	/// fringes stay faint), three values per pixel.
	/// </summary>
	private GlyphMask BuildSubpixelMask(GlyphOutline outline, Matrix3x2 toMask, float bold, int width, int height, int left, int top, RectangleF bounds)
	{
		int wide = width * 3;
		Matrix3x2 toSubpixels = toMask * Matrix3x2.CreateScale(3F, 1F);
		this.maskFigures.Clear();
		this.sink.Reset(this.maskFigures, DeviceTolerance);
		outline.Replay(this.sink, toSubpixels);
		this.sink.Finish();
		Polylines figures = this.maskFigures;
		if (bold != 0)
		{
			// The synthetic bold offset applied in subpixel space (horizontally a third of the grayscale emboldening).
			this.maskBold.Clear();
			Embolden(this.maskFigures, this.maskBold, bold);
			figures = this.maskBold;
		}

		byte[] raw = new byte[wide * height];
		var sink = new MaskSink(raw, wide);
		(this.maskRasterizer ??= new Rasterizer()).Rasterize(figures, FillRule.NonZero, new Rectangle(0, 0, wide, height), true, 0.5F, ref sink);

		// The mask has a free pixel (three subpixels) on each side, so the filter's reach of two subpixels stays inside.
		byte[] filtered = new byte[wide * height];
		ReadOnlySpan<byte> w = [8, 77, 86, 77, 8];
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> src = raw.AsSpan(y * wide, wide);
			Span<byte> dst = filtered.AsSpan(y * wide, wide);
			for (int x = 0; x < wide; x++)
			{
				int sum = 0;
				for (int k = -2; k <= 2; k++)
				{
					int i = x + k;
					if ((uint)i < (uint)wide)
					{
						sum += src[i] * w[k + 2];
					}
				}

				dst[x] = (byte)Math.Min(255, (sum + 128) >> 8);
			}
		}

		return new GlyphMask(filtered, width, height, left, top, 3, bounds);
	}

	/// <summary>Writes coverage into a mask.</summary>
	private readonly struct MaskSink : ICoverageSink
	{
		private readonly byte[] coverage;
		private readonly int width;

		public MaskSink(byte[] coverage, int width)
		{
			this.coverage = coverage;
			this.width = width;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> values) => values.CopyTo(this.coverage.AsSpan((y * this.width) + x, values.Length));

		public void Run(int y, int x, int length, byte value) => this.coverage.AsSpan((y * this.width) + x, length).Fill(value);
	}
}
