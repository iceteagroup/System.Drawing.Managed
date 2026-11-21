// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <content>
/// The bitmap records ([MS-WMF] 2.3.1: PATBLT, BITBLT, STRETCHBLT, DIBBITBLT, DIBSTRETCHBLT, STRETCHDIB,
/// SETDIBTODEV) and the pattern brushes (CREATEPATTERNBRUSH, DIBCREATEPATTERNBRUSH), with ternary raster operations.
/// </content>
internal sealed partial class WmfPlayback
{
	private WmfRecordStatus PatBlt(in WmfRecord r)
	{
		uint rop = r.U32(0);
		return this.Blit(r.I16(5), r.I16(4), r.I16(3), r.I16(2), null, default, WmfRasterOps.TernaryIndex(rop));
	}

	private WmfRecordStatus BlitRecord(in WmfRecord r)
	{
		// The variants without a bitmap have exactly the fixed parameters (the high byte of the function), with a
		// reserved word after XSrc.
		WmfRecordType type = (WmfRecordType)r.Function;
		bool noBitmap = r.WordCount == r.Function >> 8;
		bool stretch = type is WmfRecordType.StretchBlt or WmfRecordType.DibStretchBlt;
		uint rop = r.U32(0);
		int w = 2;
		int srcHeight = 0, srcWidth = 0;
		if (stretch)
		{
			srcHeight = r.I16(w);
			srcWidth = r.I16(w + 1);
			w += 2;
		}

		int ySrc = r.I16(w), xSrc = r.I16(w + 1);
		w += noBitmap ? 3 : 2;
		int dstHeight = r.I16(w), dstWidth = r.I16(w + 1), yDst = r.I16(w + 2), xDst = r.I16(w + 3);
		w += 4;
		if (!stretch)
		{
			srcWidth = dstWidth;
			srcHeight = dstHeight;
		}

		WmfRaster? raster = null;
		int index = WmfRasterOps.TernaryIndex(rop);
		if (!noBitmap && WmfRasterOps.UsesSource(index))
		{
			ReadOnlySpan<byte> bitmap = r.From(w * 2);
			raster = type is WmfRecordType.BitBlt or WmfRecordType.StretchBlt
				? WmfDib.DecodeBitmap16(bitmap, 10)
				: WmfDib.Decode(bitmap, WmfDib.DibRgbColors, this.dc.Palette, out _);
			if (raster is null)
			{
				this.report.Warn($"{type}: the bitmap could not be decoded.");
				return WmfRecordStatus.Ignored;
			}
		}

		// The source rectangle of a memory device context: y down from the top of the bitmap.
		return this.Blit(xDst, yDst, dstWidth, dstHeight, raster, new RectangleF(xSrc, ySrc, srcWidth, srcHeight), index);
	}

	private WmfRecordStatus StretchDib(in WmfRecord r)
	{
		uint rop = r.U32(0);
		int colorUsage = r.U16(2);
		int srcHeight = r.I16(3), srcWidth = r.I16(4), ySrc = r.I16(5), xSrc = r.I16(6);
		int dstHeight = r.I16(7), dstWidth = r.I16(8), yDst = r.I16(9), xDst = r.I16(10);
		int index = WmfRasterOps.TernaryIndex(rop);
		WmfRaster? raster = null;
		bool bottomUp = false;
		if (WmfRasterOps.UsesSource(index))
		{
			raster = WmfDib.Decode(r.From(22), colorUsage, this.dc.Palette, out bottomUp);
			if (raster is null)
			{
				this.report.Warn("StretchDib: the bitmap could not be decoded.");
				return WmfRecordStatus.Ignored;
			}
		}

		// StretchDIBits measures the source rectangle from the lower-left corner of a bottom-up DIB.
		float top = bottomUp && raster is not null ? raster.Height - ySrc - srcHeight : ySrc;
		return this.Blit(xDst, yDst, dstWidth, dstHeight, raster, new RectangleF(xSrc, top, srcWidth, srcHeight), index);
	}

	private WmfRecordStatus SetDibToDev(in WmfRecord r)
	{
		int colorUsage = r.U16(0);
		int scanCount = r.U16(1), startScan = r.U16(2);
		int yDib = r.I16(3), xDib = r.I16(4), height = r.I16(5), width = r.I16(6), yDst = r.I16(7), xDst = r.I16(8);
		WmfRaster? raster = WmfDib.Decode(r.From(18), colorUsage, this.dc.Palette, out bool bottomUp);
		if (raster is null)
		{
			this.report.Warn("SetDibToDev: the bitmap could not be decoded.");
			return WmfRecordStatus.Ignored;
		}

		// The bits hold scan lines StartScan .. StartScan + ScanCount - 1 (from the bottom of a bottom-up DIB); the
		// rectangle is copied 1:1 (one logical unit per pixel of the bitmap here, as the recording device did).
		float top = bottomUp ? raster.Height - yDib - height : yDib;
		if (scanCount > 0 && startScan > 0 && bottomUp)
		{
			top += startScan;
		}

		return this.Blit(xDst, yDst, width, height, raster, new RectangleF(xDib, top, width, height), WmfRasterOps.SrcCopy);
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

		if (usesSource && (source.Width == 0 || source.Height == 0))
		{
			return WmfRecordStatus.Played;
		}

		PointF[] parallelogram = { new(xDst, yDst), new(xDst + dstWidth, yDst), new(xDst, yDst + dstHeight) };
		if (!usesSource && !WmfRasterOps.UsesPattern(rop) && rop is WmfRasterOps.Blackness or WmfRasterOps.Whiteness)
		{
			using SolidBrush solid = new(rop == WmfRasterOps.Blackness ? Color.Black : Color.White);
			this.graphics.FillPolygon(solid, Quad(parallelogram));
			return WmfRecordStatus.Played;
		}

		if (rop == WmfRasterOps.PatCopy)
		{
			using Brush? brush = this.CreateBrush(this.dc.Brush);
			if (brush is not null)
			{
				this.graphics.FillPolygon(brush, Quad(parallelogram));
			}

			return WmfRecordStatus.Played;
		}

		Color fore = this.Resolve(this.dc.TextColor), back = this.Resolve(this.dc.BkColor);
		using Bitmap? bitmap = raster?.ToBitmap((uint)fore.ToArgb(), (uint)back.ToArgb());
		using ImageAttributes? attributes = this.PrepareStretch(source, dstWidth, dstHeight);
		if (rop == WmfRasterOps.SrcCopy)
		{
			this.graphics.DrawImage(bitmap!, parallelogram, source, GraphicsUnit.Pixel, attributes);
			return WmfRecordStatus.Played;
		}

		if (this.CompositeRop3(parallelogram, bitmap, source, rop, attributes))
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

	private static PointF[] Quad(PointF[] parallelogram)
		=> new[] { parallelogram[0], parallelogram[1], new PointF(parallelogram[1].X + parallelogram[2].X - parallelogram[0].X, parallelogram[1].Y + parallelogram[2].Y - parallelogram[0].Y), parallelogram[2] };

	/// <summary>
	/// Sets the interpolation of the stretch mode: HALFTONE smooths, the other modes (BLACKONWHITE, WHITEONBLACK,
	/// COLORONCOLOR) pick pixels. Smoothing samples past the bitmap edges by mirroring, so edges stay hard.
	/// </summary>
	private ImageAttributes? PrepareStretch(RectangleF source, float dstWidth, float dstHeight)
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

	private static WmfBrush CreatePatternBrush(in WmfRecord r)
	{
		// META_CREATEPATTERNBRUSH: a Bitmap16 header (14 bytes, the Bits pointer ignored), 18 reserved bytes, the bits.
		ReadOnlySpan<byte> header = r.Slice(0, 10);
		Span<byte> bitmap = new byte[10 + Math.Max(0, r.Parameters.Length - 32)];
		header.CopyTo(bitmap);
		if (r.Parameters.Length > 32)
		{
			r.From(32).CopyTo(bitmap[10..]);
		}

		WmfRaster raster = WmfDib.DecodeBitmap16(bitmap, 10) ?? throw new WmfFormatException("Invalid pattern.");
		return new WmfBrush(3, 0, 0, raster);
	}

	private WmfBrush CreateDibPatternBrush(in WmfRecord r)
	{
		// META_DIBCREATEPATTERNBRUSH: Style, ColorUsage, then a DIB. With BS_PATTERN the colour usage is
		// DIB_RGB_COLORS, and a 1 bit per pixel pattern (a converted monochrome bitmap) takes the text and
		// background colours like a monochrome pattern brush.
		int style = r.U16(0);
		int colorUsage = style == 3 ? WmfDib.DibRgbColors : r.U16(1);
		ReadOnlySpan<byte> dib = r.From(4);
		WmfRaster raster = WmfDib.Decode(dib, colorUsage, this.dc.Palette, out _) ?? throw new WmfFormatException("Invalid pattern.");
		int bitCount = dib.Length >= 16 ? (BinaryPrimitives.ReadUInt32LittleEndian(dib) == 12 ? BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]) : BinaryPrimitives.ReadUInt16LittleEndian(dib[14..])) : 0;
		if (style == 3 && bitCount == 1)
		{
			int[] bits = new int[raster.Pixels.Length];
			for (int i = 0; i < bits.Length; i++)
			{
				bits[i] = (raster.Pixels[i] & 0xFFFFFF) == 0 ? 0 : 1;
			}

			raster = new WmfRaster(raster.Width, raster.Height, bits, isMonochrome: true);
		}

		return new WmfBrush(5, 0, 0, raster);
	}
}
