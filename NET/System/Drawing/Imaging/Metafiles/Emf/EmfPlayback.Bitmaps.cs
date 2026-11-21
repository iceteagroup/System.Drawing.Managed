// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <content>
/// The bitmap records ([MS-EMF] 2.3.1: EMR_BITBLT, EMR_STRETCHBLT, EMR_MASKBLT, EMR_PLGBLT, EMR_SETDIBITSTODEVICE,
/// EMR_STRETCHDIBITS, EMR_ALPHABLEND, EMR_TRANSPARENTBLT, EMR_GRADIENTFILL) with ternary raster operations, reusing
/// the WMF DIB decoder and the shared raster operation compositor.
/// </content>
internal sealed partial class EmfPlayback
{
	private WmfRecordStatus BitBlt(in EmfRecord r, bool stretch)
	{
		// Bounds, xDest, yDest, cxDest, cyDest, BitBltRasterOperation, xSrc, ySrc, XformSrc, BkColorSrc, UsageSrc,
		// offBmiSrc, cbBmiSrc, offBitsSrc, cbBitsSrc, [cxSrc, cySrc].
		int xDest = r.I32(24), yDest = r.I32(28), cxDest = r.I32(32), cyDest = r.I32(36);
		int rop = WmfRasterOps.TernaryIndex(r.U32(40));
		int xSrc = r.I32(44), ySrc = r.I32(48);
		uint usage = r.U32(80), offBmi = r.U32(84), cbBmi = r.U32(88), offBits = r.U32(92), cbBits = r.U32(96);
		int cxSrc = stretch ? r.I32(100) : cxDest, cySrc = stretch ? r.I32(104) : cyDest;
		WmfRaster? raster = null;
		if (WmfRasterOps.UsesSource(rop))
		{
			if (cbBmi == 0)
			{
				this.report.Warn("A raster operation needs a source bitmap that the record does not have.");
				return WmfRecordStatus.Ignored;
			}

			raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out _);
			if (raster is null)
			{
				this.report.Warn($"{(EmfRecordType)r.Type}: the bitmap could not be decoded.");
				return WmfRecordStatus.Ignored;
			}
		}

		RectangleF source = FitSource(raster, new RectangleF(xSrc, ySrc, cxSrc, cySrc));
		return this.Blit(xDest, yDest, cxDest, cyDest, raster, source, rop);
	}

	private WmfRecordStatus StretchDIBits(in EmfRecord r)
	{
		// Bounds, xDest, yDest, xSrc, ySrc, cxSrc, cySrc, offBmiSrc, cbBmiSrc, offBitsSrc, cbBitsSrc, UsageSrc,
		// BitBltRasterOperation, cxDest, cyDest.
		int xDest = r.I32(24), yDest = r.I32(28), xSrc = r.I32(32), ySrc = r.I32(36), cxSrc = r.I32(40), cySrc = r.I32(44);
		uint offBmi = r.U32(48), cbBmi = r.U32(52), offBits = r.U32(56), cbBits = r.U32(60), usage = r.U32(64);
		int rop = WmfRasterOps.TernaryIndex(r.U32(68));
		int cxDest = r.I32(72), cyDest = r.I32(76);
		WmfRaster? raster = null;
		bool bottomUp = false;
		if (WmfRasterOps.UsesSource(rop))
		{
			raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out bottomUp);
			if (raster is null)
			{
				this.report.Warn("EMR_STRETCHDIBITS: the bitmap could not be decoded.");
				return WmfRecordStatus.Ignored;
			}
		}

		// StretchDIBits measures the source rectangle from the lower-left corner of a bottom-up DIB.
		float top = bottomUp && raster is not null ? raster.Height - ySrc - cySrc : ySrc;
		return this.Blit(xDest, yDest, cxDest, cyDest, raster, new RectangleF(xSrc, top, cxSrc, cySrc), rop);
	}

	private WmfRecordStatus SetDIBitsToDevice(in EmfRecord r)
	{
		// Bounds, xDest, yDest, xSrc, ySrc, cxSrc, cySrc, offBmiSrc, cbBmiSrc, offBitsSrc, cbBitsSrc, UsageSrc,
		// iStartScan, cScans.
		int xDest = r.I32(24), yDest = r.I32(28), xSrc = r.I32(32), ySrc = r.I32(36), cxSrc = r.I32(40), cySrc = r.I32(44);
		uint offBmi = r.U32(48), cbBmi = r.U32(52), offBits = r.U32(56), cbBits = r.U32(60), usage = r.U32(64);
		uint startScan = r.U32(68);
		WmfRaster? raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out bool bottomUp);
		if (raster is null)
		{
			this.report.Warn("EMR_SETDIBITSTODEVICE: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		// The bits hold the scan lines from iStartScan; the rectangle is copied 1:1 in logical units.
		float top = bottomUp ? raster.Height - ySrc - cySrc + Math.Min(startScan, 1u << 24) : ySrc;
		return this.Blit(xDest, yDest, cxSrc, cySrc, raster, new RectangleF(xSrc, top, cxSrc, cySrc), WmfRasterOps.SrcCopy);
	}

	private WmfRecordStatus MaskBlt(in EmfRecord r)
	{
		// As EMR_BITBLT, then xMask, yMask, UsageMask, offBmiMask, cbBmiMask, offBitsMask, cbBitsMask. The ROP4 has the
		// foreground operation (mask bit 1) in bits 16-23 and the background operation (mask bit 0) in bits 24-31.
		int xDest = r.I32(24), yDest = r.I32(28), cxDest = r.I32(32), cyDest = r.I32(36);
		uint rop4 = r.U32(40);
		int fore = (int)((rop4 >> 16) & 0xFF), back = (int)((rop4 >> 24) & 0xFF);
		int xSrc = r.I32(44), ySrc = r.I32(48);
		uint usage = r.U32(80), offBmi = r.U32(84), cbBmi = r.U32(88), offBits = r.U32(92), cbBits = r.U32(96);
		int xMask = r.I32(100), yMask = r.I32(104);
		uint offBmiMask = r.U32(112), cbBmiMask = r.U32(116), offBitsMask = r.U32(120), cbBitsMask = r.U32(124);
		WmfRaster? raster = null;
		if (cbBmi > 0)
		{
			raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out _);
		}

		if (raster is null && (WmfRasterOps.UsesSource(fore) || WmfRasterOps.UsesSource(back)))
		{
			this.report.Warn("EMR_MASKBLT: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		RectangleF source = FitSource(raster, new RectangleF(xSrc, ySrc, cxDest, cyDest));
		WmfRaster? mask = cbBmiMask > 0 ? WmfDib.Decode(PackDib(r, offBmiMask, cbBmiMask, offBitsMask, cbBitsMask), 0, null, out _) : null;
		if (mask is null || fore == back)
		{
			return this.Blit(xDest, yDest, cxDest, cyDest, raster, source, fore);
		}

		if (back == WmfRasterOps.Nop && raster is not null)
		{
			// The usual case: draw the foreground operation where the mask is set, leave the destination elsewhere.
			int[] pixels = (int[])raster.Pixels.Clone();
			for (int y = 0; y < raster.Height; y++)
			{
				for (int x = 0; x < raster.Width; x++)
				{
					int mx = x - (int)source.X + xMask, my = y - (int)source.Y + yMask;
					bool set = mx >= 0 && my >= 0 && mx < mask.Width && my < mask.Height && (mask.Pixels[(my * mask.Width) + mx] & 0xFFFFFF) != 0;
					if (!set)
					{
						pixels[(y * raster.Width) + x] = 0;
					}
				}
			}

			return this.Blit(xDest, yDest, cxDest, cyDest, new WmfRaster(raster.Width, raster.Height, pixels), source, fore);
		}

		this.report.Warn($"EMR_MASKBLT with background operation 0x{back:X2} is approximated by its foreground operation.");
		this.Blit(xDest, yDest, cxDest, cyDest, raster, source, fore);
		return WmfRecordStatus.Approximated;
	}

	private WmfRecordStatus PlgBlt(in EmfRecord r)
	{
		// Bounds, aptlDest[3], xSrc, ySrc, cxSrc, cySrc, XformSrc, BkColorSrc, UsageSrc, offBmiSrc, cbBmiSrc, offBitsSrc,
		// cbBitsSrc, xMask, yMask, UsageMask, offBmiMask, cbBmiMask, offBitsMask, cbBitsMask.
		PointF[] parallelogram = { ToPoint(r.PointL(24)), ToPoint(r.PointL(32)), ToPoint(r.PointL(40)) };
		int xSrc = r.I32(48), ySrc = r.I32(52), cxSrc = r.I32(56), cySrc = r.I32(60);
		uint usage = r.U32(92), offBmi = r.U32(96), cbBmi = r.U32(100), offBits = r.U32(104), cbBits = r.U32(108);
		int xMask = r.I32(112), yMask = r.I32(116);
		uint offBmiMask = r.U32(124), cbBmiMask = r.U32(128), offBitsMask = r.U32(132), cbBitsMask = r.U32(136);
		WmfRaster? raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out _);
		if (raster is null)
		{
			this.report.Warn("EMR_PLGBLT: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		RectangleF source = FitSource(raster, new RectangleF(xSrc, ySrc, cxSrc, cySrc));
		WmfRaster? mask = cbBmiMask > 0 ? WmfDib.Decode(PackDib(r, offBmiMask, cbBmiMask, offBitsMask, cbBitsMask), 0, null, out _) : null;
		if (mask is not null)
		{
			int[] pixels = (int[])raster.Pixels.Clone();
			for (int y = 0; y < raster.Height; y++)
			{
				for (int x = 0; x < raster.Width; x++)
				{
					int mx = x - (int)source.X + xMask, my = y - (int)source.Y + yMask;
					if (!(mx >= 0 && my >= 0 && mx < mask.Width && my < mask.Height && (mask.Pixels[(my * mask.Width) + mx] & 0xFFFFFF) != 0))
					{
						pixels[(y * raster.Width) + x] = 0;
					}
				}
			}

			raster = new WmfRaster(raster.Width, raster.Height, pixels);
		}

		if (!this.EnsureTransform() || source.Width <= 0 || source.Height <= 0)
		{
			return WmfRecordStatus.Played;
		}

		using Bitmap bitmap = raster.ToBitmap(0xFF000000, 0xFFFFFFFF);
		using ImageAttributes? attributes = this.PrepareStretch();
		this.graphics.DrawImage(bitmap, parallelogram, source, GraphicsUnit.Pixel, attributes);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus AlphaBlend(in EmfRecord r)
	{
		// Bounds, xDest, yDest, cxDest, cyDest, BLENDFUNCTION (BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat),
		// xSrc, ySrc, XformSrc, BkColorSrc, UsageSrc, offBmiSrc, cbBmiSrc, offBitsSrc, cbBitsSrc, cxSrc, cySrc.
		int xDest = r.I32(24), yDest = r.I32(28), cxDest = r.I32(32), cyDest = r.I32(36);
		ReadOnlySpan<byte> blend = r.Slice(40, 4);
		int constantAlpha = blend[2];
		bool sourceAlpha = (blend[3] & 1) != 0;
		int xSrc = r.I32(44), ySrc = r.I32(48);
		uint usage = r.U32(80), offBmi = r.U32(84), cbBmi = r.U32(88), offBits = r.U32(92), cbBits = r.U32(96);
		int cxSrc = r.I32(100), cySrc = r.I32(104);
		WmfRaster? raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out _, keepAlpha: sourceAlpha);
		if (raster is null)
		{
			this.report.Warn("EMR_ALPHABLEND: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		// The source is premultiplied (AC_SRC_ALPHA): unpremultiply for GDI+, then apply the constant alpha.
		int[] pixels = new int[raster.Pixels.Length];
		for (int i = 0; i < pixels.Length; i++)
		{
			uint p = (uint)raster.Pixels[i];
			uint a = p >> 24, red = (p >> 16) & 0xFF, green = (p >> 8) & 0xFF, blue = p & 0xFF;
			if (sourceAlpha && a > 0 && a < 255)
			{
				red = Math.Min(255u, ((red * 255) + (a / 2)) / a);
				green = Math.Min(255u, ((green * 255) + (a / 2)) / a);
				blue = Math.Min(255u, ((blue * 255) + (a / 2)) / a);
			}

			a = (a * (uint)constantAlpha) / 255;
			pixels[i] = (int)((a << 24) | (red << 16) | (green << 8) | blue);
		}

		RectangleF source = FitSource(raster, new RectangleF(xSrc, ySrc, cxSrc, cySrc));
		return this.DrawRaster(xDest, yDest, cxDest, cyDest, new WmfRaster(raster.Width, raster.Height, pixels), source);
	}

	private WmfRecordStatus TransparentBlt(in EmfRecord r)
	{
		// As EMR_ALPHABLEND with TransparentColor instead of the BLENDFUNCTION.
		int xDest = r.I32(24), yDest = r.I32(28), cxDest = r.I32(32), cyDest = r.I32(36);
		int key = this.Resolve(r.U32(40)).ToArgb() & 0xFFFFFF;
		int xSrc = r.I32(44), ySrc = r.I32(48);
		uint usage = r.U32(80), offBmi = r.U32(84), cbBmi = r.U32(88), offBits = r.U32(92), cbBits = r.U32(96);
		int cxSrc = r.I32(100), cySrc = r.I32(104);
		WmfRaster? raster = WmfDib.Decode(PackDib(r, offBmi, cbBmi, offBits, cbBits), (int)Math.Min(usage, 2u), this.dc.Palette, out _);
		if (raster is null)
		{
			this.report.Warn("EMR_TRANSPARENTBLT: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		int[] pixels = (int[])raster.Pixels.Clone();
		for (int i = 0; i < pixels.Length; i++)
		{
			if ((pixels[i] & 0xFFFFFF) == key)
			{
				pixels[i] = 0;
			}
		}

		RectangleF source = FitSource(raster, new RectangleF(xSrc, ySrc, cxSrc, cySrc));
		return this.DrawRaster(xDest, yDest, cxDest, cyDest, new WmfRaster(raster.Width, raster.Height, pixels), source);
	}

	private WmfRecordStatus GradientFill(in EmfRecord r)
	{
		// Bounds, nVer, nTri, ulMode, TriVertex[nVer] (x, y, Red, Green, Blue, Alpha as 16-bit), then
		// GradientRectangle (2 indexes) or GradientTriangle (3 indexes) objects.
		uint vertices = r.U32(24), meshes = r.U32(28), mode = r.U32(32);
		if (vertices > EmfLimits.MaxGradientElements || meshes > EmfLimits.MaxGradientElements || mode > 2)
		{
			throw new EmfFormatException("Invalid gradient.");
		}

		int meshSize = mode == 2 ? 12 : 8;
		if (36 + ((long)vertices * 16) + ((long)meshes * meshSize) > r.Length)
		{
			throw new EmfFormatException("Gradient outside of the record.");
		}

		PointF[] points = new PointF[vertices];
		Color[] colors = new Color[vertices];
		for (int i = 0; i < vertices; i++)
		{
			int o = 36 + (i * 16);
			points[i] = new PointF(r.I32(o), r.I32(o + 4));
			colors[i] = Color.FromArgb(r.U16(o + 8) >> 8, r.U16(o + 10) >> 8, r.U16(o + 12) >> 8);
		}

		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		int meshes0 = 36 + ((int)vertices * 16);
		for (int m = 0; m < meshes; m++)
		{
			int o = meshes0 + (m * meshSize);
			uint a = r.U32(o), b = r.U32(o + 4);
			if (a >= vertices || b >= vertices)
			{
				continue;
			}

			if (mode == 2)
			{
				uint c = r.U32(o + 8);
				if (c >= vertices)
				{
					continue;
				}

				this.FillTriangle(points[a], points[b], points[c], colors[a], colors[b], colors[c]);
				continue;
			}

			// GRADIENT_FILL_RECT_H (0) or _V (1): from the upper-left vertex's colour to the lower-right one's.
			PointF p0 = points[a], p1 = points[b];
			RectangleF rect = RectangleF.FromLTRB(MathF.Min(p0.X, p1.X), MathF.Min(p0.Y, p1.Y), MathF.Max(p0.X, p1.X), MathF.Max(p0.Y, p1.Y));
			if (rect.Width <= 0 || rect.Height <= 0)
			{
				continue;
			}

			bool horizontal = mode == 0;
			bool reversed = horizontal ? p0.X > p1.X : p0.Y > p1.Y;
			Color c0 = reversed ? colors[b] : colors[a], c1 = reversed ? colors[a] : colors[b];
			RectangleF brushRect = rect;
			brushRect.Inflate(horizontal ? 0.5f : 0, horizontal ? 0 : 0.5f);
			using LinearGradientBrush brush = new(brushRect, c0, c1, horizontal ? LinearGradientMode.Horizontal : LinearGradientMode.Vertical);
			brush.WrapMode = WrapMode.TileFlipXY;
			this.graphics.FillRectangle(brush, rect);
		}

		return WmfRecordStatus.Played;
	}

	/// <summary>
	/// Fills a Gouraud-shaded triangle: a path gradient centred on the centroid with the mean colour is linear on each
	/// of the three sub-triangles, so it equals the barycentric interpolation of the vertex colours.
	/// </summary>
	private void FillTriangle(PointF a, PointF b, PointF c, Color ca, Color cb, Color cc)
	{
		float area = ((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y));
		if (MathF.Abs(area) < 1e-6f)
		{
			return;
		}

		PointF[] triangle = { a, b, c };
		using PathGradientBrush brush = new(triangle)
		{
			CenterPoint = new PointF((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3),
			CenterColor = Color.FromArgb((ca.R + cb.R + cc.R) / 3, (ca.G + cb.G + cc.G) / 3, (ca.B + cb.B + cc.B) / 3),
			SurroundColors = new[] { ca, cb, cc },
		};
		this.graphics.FillPolygon(brush, triangle);
	}

	/// <summary>
	/// Returns the source rectangle inside a decoded bitmap. GDI records only the source rectangle of BitBlt-like records
	/// with some writers, while the source origin stays the one of the source device context: such a rectangle that
	/// lies outside a bitmap of exactly its size starts at the origin.
	/// </summary>
	private static RectangleF FitSource(WmfRaster? raster, RectangleF source)
	{
		if (raster is not null && (source.X != 0 || source.Y != 0)
			&& (source.Right > raster.Width || source.Bottom > raster.Height || source.X < 0 || source.Y < 0)
			&& Math.Abs(source.Width) == raster.Width && Math.Abs(source.Height) == raster.Height)
		{
			source.X = source.Width < 0 ? raster.Width : 0;
			source.Y = source.Height < 0 ? raster.Height : 0;
		}

		return source;
	}

	private static PointF ToPoint(System.Numerics.Vector2 v) => new(v.X, v.Y);

	/// <summary>Draws a bitmap with alpha into a destination rectangle (logical units), without raster operation.</summary>
	private WmfRecordStatus DrawRaster(float xDst, float yDst, float dstWidth, float dstHeight, WmfRaster raster, RectangleF source)
	{
		if (!this.EnsureTransform() || dstWidth == 0 || dstHeight == 0 || source.Width == 0 || source.Height == 0)
		{
			return WmfRecordStatus.Played;
		}

		NormalizeMirroring(ref xDst, ref yDst, ref dstWidth, ref dstHeight, ref source);
		PointF[] parallelogram = { new(xDst, yDst), new(xDst + dstWidth, yDst), new(xDst, yDst + dstHeight) };
		using Bitmap bitmap = raster.ToBitmap(0xFF000000, 0xFFFFFFFF);
		using ImageAttributes? attributes = this.PrepareStretch();
		this.graphics.DrawImage(bitmap, parallelogram, source, GraphicsUnit.Pixel, attributes);
		return WmfRecordStatus.Played;
	}

	private static void NormalizeMirroring(ref float xDst, ref float yDst, ref float dstWidth, ref float dstHeight, ref RectangleF source)
	{
		// Negative source extents mirror the bitmap: move the mirroring to the destination.
		if (source.Width < 0)
		{
			source.X += source.Width;
			source.Width = -source.Width;
			xDst += dstWidth;
			dstWidth = -dstWidth;
		}

		if (source.Height < 0)
		{
			source.Y += source.Height;
			source.Height = -source.Height;
			yDst += dstHeight;
			dstHeight = -dstHeight;
		}
	}

	/// <summary>Draws a bitmap and/or the brush into a destination rectangle (logical units) with a ternary ROP.</summary>
	private WmfRecordStatus Blit(float xDst, float yDst, float dstWidth, float dstHeight, WmfRaster? raster, RectangleF source, int rop)
	{
		if (!this.EnsureTransform() || dstWidth == 0 || dstHeight == 0 || rop == WmfRasterOps.Nop)
		{
			return WmfRecordStatus.Played;
		}

		bool usesSource = WmfRasterOps.UsesSource(rop);
		if (usesSource && raster is null)
		{
			this.report.Warn("A raster operation needs a source bitmap that the record does not have.");
			return WmfRecordStatus.Ignored;
		}

		NormalizeMirroring(ref xDst, ref yDst, ref dstWidth, ref dstHeight, ref source);
		if (usesSource && (source.Width == 0 || source.Height == 0))
		{
			return WmfRecordStatus.Played;
		}

		PointF[] parallelogram = { new(xDst, yDst), new(xDst + dstWidth, yDst), new(xDst, yDst + dstHeight) };
		if (!usesSource && !WmfRasterOps.UsesPattern(rop) && rop is WmfRasterOps.Blackness or WmfRasterOps.Whiteness)
		{
			using SolidBrush solid = new(rop == WmfRasterOps.Blackness ? Color.Black : Color.White);
			this.graphics.FillPolygon(solid, MetafileCompositor.Quad(parallelogram));
			return WmfRecordStatus.Played;
		}

		if (rop == WmfRasterOps.PatCopy)
		{
			using Brush? brush = this.CreateBrush(this.dc.Brush);
			if (brush is not null)
			{
				this.graphics.FillPolygon(brush, MetafileCompositor.Quad(parallelogram));
			}

			return WmfRecordStatus.Played;
		}

		Color fore = this.Resolve(this.dc.TextColor), back = this.Resolve(this.dc.BkColor);
		using Bitmap? bitmap = raster?.ToBitmap((uint)fore.ToArgb(), (uint)back.ToArgb());
		using ImageAttributes? attributes = this.PrepareStretch();
		if (rop == WmfRasterOps.SrcCopy)
		{
			this.graphics.DrawImage(bitmap!, parallelogram, source, GraphicsUnit.Pixel, attributes);
			return WmfRecordStatus.Played;
		}

		using Brush? pattern = WmfRasterOps.UsesPattern(rop) ? this.CreateBrush(this.dc.Brush) : null;
		if (this.compositor.CompositeRop3(parallelogram, bitmap, source, rop, attributes, pattern, back, this.logicalToTarget))
		{
			return WmfRecordStatus.Played;
		}

		// No destination access: approximate with a copy of the source.
		this.report.Warn($"Raster operation 0x{rop:X2} needs the destination pixels, which are only available on Bitmap targets; approximated.");
		if (bitmap is not null)
		{
			this.graphics.DrawImage(bitmap, parallelogram, source, GraphicsUnit.Pixel, attributes);
		}

		return WmfRecordStatus.Approximated;
	}

	/// <summary>
	/// Sets the interpolation of the stretch mode: HALFTONE smooths, the other modes pick pixels. Smoothing samples past
	/// the bitmap edges by mirroring, so edges stay hard.
	/// </summary>
	private ImageAttributes? PrepareStretch()
	{
		bool halftone = this.dc.StretchMode == 4;
		this.graphics.InterpolationMode = halftone ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
		if (!halftone)
		{
			return null;
		}

		ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.TileFlipXY);
		return attributes;
	}
}
