// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Converts rows of decompressed, chunky TIFF samples (16-bit samples already in machine order) to the page's output
/// layout: fast paths for the common layouts, and a general path that normalises every sample to 16 bits and applies
/// the photometric interpretation (TIFF 6.0 sections 4-6, 16 and 18).
/// </summary>
internal sealed class TiffRowConverter
{
	private readonly TiffPage page;
	private readonly Kind kind;
	private readonly int samples;
	private readonly int bits;
	private readonly int scale;
	private readonly bool invert;
	private readonly int paletteSize;
	private int[]? yTable;
	private int[]? crToR;
	private int[]? cbToB;
	private int[]? cbToG;
	private int[]? crToG;

	/// <summary>Initializes a new instance of the <see cref="TiffRowConverter"/> class.</summary>
	/// <param name="page">The page.</param>
	public TiffRowConverter(TiffPage page)
	{
		this.page = page;
		this.samples = page.Samples;
		this.bits = page.Bits;
		this.scale = 65535 / ((1 << page.Bits) - 1);
		this.invert = page.Photometric == TiffPhotometric.WhiteIsZero;
		this.paletteSize = page.Palette?.Length ?? 0;
		bool indexed = PixelLayoutInfo.IsIndexed(page.Layout);
		if (indexed)
		{
			this.kind = this.samples == 1 && page.Bits is 1 or 4 or 8 ? Kind.CopyIndices : Kind.Indices;
		}
		else if (page.Photometric == TiffPhotometric.Rgb && page.Bits == 8 && page.AlphaIndex < 0 && this.samples == 3)
		{
			this.kind = Kind.Rgb8;
		}
		else if (page.Photometric == TiffPhotometric.Rgb && page.Bits == 8 && page.AlphaIndex == 3 && this.samples == 4)
		{
			this.kind = page.AlphaAssociated ? Kind.PRgba8 : Kind.Rgba8;
		}
		else
		{
			this.kind = Kind.General;
		}
	}

	private enum Kind
	{
		CopyIndices,
		Indices,
		Rgb8,
		Rgba8,
		PRgba8,
		General,
	}

	/// <summary>Reads sample <paramref name="index"/> of a row of packed samples.</summary>
	/// <param name="row">The row.</param>
	/// <param name="index">The sample index.</param>
	/// <param name="bits">The bits per sample (1, 2, 4, 8 or 16).</param>
	/// <returns>The raw sample value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int ReadSample(ReadOnlySpan<byte> row, int index, int bits)
	{
		switch (bits)
		{
			case 8:
				return row[index];
			case 16:
				return BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(index * 2));
			default:
				int bit = index * bits;
				return (row[bit >> 3] >> (8 - bits - (bit & 7))) & ((1 << bits) - 1);
		}
	}

	/// <summary>Converts one row of chunky samples.</summary>
	/// <param name="source">The samples of the row (at least <paramref name="count"/> pixels).</param>
	/// <param name="count">The number of pixels.</param>
	/// <param name="output">The output buffer.</param>
	/// <param name="y">The output row.</param>
	/// <param name="x">The first output pixel.</param>
	public void Convert(ReadOnlySpan<byte> source, int count, PixelBuffer output, int y, int x)
	{
		Span<byte> row = output.Row(y);
		switch (this.kind)
		{
			case Kind.CopyIndices:
				this.CopyIndices(source, count, row, x);
				break;
			case Kind.Indices:
				for (int i = 0; i < count; i++)
				{
					int v = ReadSample(source, i * this.samples, this.bits);
					PixelConverter.WriteIndex(output.Layout, row, x + i, this.invert ? ((1 << this.bits) - 1) - v : v);
				}

				break;
			case Kind.Rgb8:
				ChannelSwap.Swap24(source, row.Slice(x * 3), count);
				break;
			case Kind.Rgba8:
				ChannelSwap.Swap32(source, row.Slice(x * 4), count);
				break;
			case Kind.PRgba8:
			{
				Span<byte> target = row.Slice(x * 4, count * 4);
				ChannelSwap.Swap32(source, target, count);
				Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(target);
				for (int i = 0; i < pixels.Length; i++)
				{
					uint p = pixels[i];
					if ((p >> 24) != 255)
					{
						pixels[i] = ColorMath.Unpremultiply(p);
					}
				}

				break;
			}

			default:
				this.ConvertGeneral(source, count, output.Layout, row, x);
				break;
		}
	}

	/// <summary>Converts a chunk of YCbCr data units (TIFF 6.0 section 21) to 24bpp output.</summary>
	/// <param name="units">The data units of the chunk.</param>
	/// <param name="chunkWidth">The chunk width in pixels.</param>
	/// <param name="output">The output.</param>
	/// <param name="x0">The chunk's first output column.</param>
	/// <param name="y0">The chunk's first output row.</param>
	/// <param name="width">The visible width.</param>
	/// <param name="rows">The visible rows.</param>
	public void ConvertYCbCr(ReadOnlySpan<byte> units, int chunkWidth, PixelBuffer output, int x0, int y0, int width, int rows)
	{
		this.EnsureYCbCrTables();
		int h = this.page.SubsamplingH;
		int v = this.page.SubsamplingV;
		int across = (chunkWidth + h - 1) / h;
		int unitBytes = (h * v) + 2;
		int[] yt = this.yTable!;
		int[] rt = this.crToR!;
		int[] bt = this.cbToB!;
		int[] gb = this.cbToG!;
		int[] gr = this.crToG!;
		for (int uy = 0; uy * v < rows; uy++)
		{
			for (int dy = 0; dy < v; dy++)
			{
				int y = (uy * v) + dy;
				if (y >= rows)
				{
					break;
				}

				Span<byte> target = output.Row(y0 + y).Slice(x0 * 3, width * 3);
				int unit = uy * across * unitBytes;
				for (int x = 0; x < width; x += h, unit += unitBytes)
				{
					ReadOnlySpan<byte> u = units.Slice(unit, unitBytes);
					int cb = u[h * v];
					int cr = u[(h * v) + 1];
					int r = rt[cr];
					int g = gb[cb] + gr[cr];
					int b = bt[cb];
					int n = Math.Min(h, width - x);
					for (int dx = 0; dx < n; dx++)
					{
						int luma = yt[u[(dy * h) + dx]];
						int o = (x + dx) * 3;
						target[o] = Clamp(luma + b);
						target[o + 1] = Clamp(luma - g);
						target[o + 2] = Clamp(luma + r);
					}
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Clamp(int fixed16)
	{
		int v = (fixed16 + 32768) >> 16;
		return (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
	}

	private void EnsureYCbCrTables()
	{
		if (this.yTable != null)
		{
			return;
		}

		double lr = this.page.YCbCrCoefficients[0];
		double lg = this.page.YCbCrCoefficients[1];
		double lb = this.page.YCbCrCoefficients[2];
		double[] rbw = this.page.ReferenceBlackWhite;
		this.yTable = new int[256];
		this.crToR = new int[256];
		this.cbToB = new int[256];
		this.cbToG = new int[256];
		this.crToG = new int[256];
		for (int i = 0; i < 256; i++)
		{
			// TIFF 6.0 section 20 (ReferenceBlackWhite) and section 21 (YCbCr to RGB).
			double luma = (i - rbw[0]) * 255 / (rbw[1] - rbw[0]);
			double cb = (i - rbw[2]) * 127 / (rbw[3] - rbw[2]);
			double cr = (i - rbw[4]) * 127 / (rbw[5] - rbw[4]);
			this.yTable[i] = (int)Math.Round(luma * 65536);
			this.crToR[i] = (int)Math.Round(cr * (2 - (2 * lr)) * 65536);
			this.cbToB[i] = (int)Math.Round(cb * (2 - (2 * lb)) * 65536);
			this.cbToG[i] = (int)Math.Round(cb * lb * (2 - (2 * lb)) / lg * 65536);
			this.crToG[i] = (int)Math.Round(cr * lr * (2 - (2 * lr)) / lg * 65536);
		}
	}

	private void CopyIndices(ReadOnlySpan<byte> source, int count, Span<byte> row, int x)
	{
		int bpp = this.bits;
		int start = x * bpp / 8;
		int bitCount = count * bpp;
		int bytes = (bitCount + 7) / 8;
		Span<byte> target = row.Slice(start, bytes);
		source.Slice(0, bytes).CopyTo(target);
		if (this.invert)
		{
			for (int i = 0; i < target.Length; i++)
			{
				target[i] = (byte)~target[i];
			}
		}

		int spare = (bytes * 8) - bitCount;
		if (spare > 0)
		{
			target[^1] &= (byte)(0xFF << spare);
		}
	}

	private void ConvertGeneral(ReadOnlySpan<byte> source, int count, PixelLayout layout, Span<byte> row, int x)
	{
		TiffPage p = this.page;
		int n = this.samples;
		int alphaIndex = p.AlphaIndex;
		ushort[] toWide = WideSamples.ColorToWide;
		ushort[]? map = p.ColorMap16;
		Span<int> s = stackalloc int[TiffPage.MaxSamples];
		for (int i = 0; i < count; i++)
		{
			int baseIndex = i * n;
			for (int k = 0; k < n; k++)
			{
				s[k] = ReadSample(source, baseIndex + k, this.bits);
			}

			int r;
			int g;
			int b;
			switch (p.Photometric)
			{
				case TiffPhotometric.WhiteIsZero:
					r = g = b = 65535 - (s[0] * this.scale);
					break;
				case TiffPhotometric.BlackIsZero:
					r = g = b = s[0] * this.scale;
					break;
				case TiffPhotometric.Palette:
				{
					int index = Math.Min(s[0], this.paletteSize - 1);
					r = map![index];
					g = map[this.paletteSize + index];
					b = map[(2 * this.paletteSize) + index];
					break;
				}

				case TiffPhotometric.Separated:
				{
					// Naive CMYK to RGB (no colour management) (GDI+ parity: unverified).
					int k = 65535 - (s[3] * this.scale);
					r = (int)((65535L - (s[0] * this.scale)) * k / 65535);
					g = (int)((65535L - (s[1] * this.scale)) * k / 65535);
					b = (int)((65535L - (s[2] * this.scale)) * k / 65535);
					break;
				}

				default:
					r = s[0] * this.scale;
					g = s[1] * this.scale;
					b = s[2] * this.scale;
					break;
			}

			int a = 65535;
			if (alphaIndex >= 0)
			{
				a = s[alphaIndex] * this.scale;
				if (p.AlphaAssociated)
				{
					if (a == 0)
					{
						r = g = b = 0;
					}
					else if (a < 65535)
					{
						r = (int)Math.Min(65535, ((long)r * 65535) / a);
						g = (int)Math.Min(65535, ((long)g * 65535) / a);
						b = (int)Math.Min(65535, ((long)b * 65535) / a);
					}
				}
			}

			int o = x + i;
			switch (layout)
			{
				case PixelLayout.Format24bppRgb:
					row[o * 3] = To8(b);
					row[(o * 3) + 1] = To8(g);
					row[(o * 3) + 2] = To8(r);
					break;
				case PixelLayout.Format32bppArgb:
					row[o * 4] = To8(b);
					row[(o * 4) + 1] = To8(g);
					row[(o * 4) + 2] = To8(r);
					row[(o * 4) + 3] = To8(a);
					break;
				case PixelLayout.Format48bppRgb:
				{
					Span<byte> t = row.Slice(o * 6, 6);
					BinaryPrimitives.WriteUInt16LittleEndian(t, toWide[b]);
					BinaryPrimitives.WriteUInt16LittleEndian(t.Slice(2), toWide[g]);
					BinaryPrimitives.WriteUInt16LittleEndian(t.Slice(4), toWide[r]);
					break;
				}

				default:
				{
					Span<byte> t = row.Slice(o * 8, 8);
					BinaryPrimitives.WriteUInt16LittleEndian(t, toWide[b]);
					BinaryPrimitives.WriteUInt16LittleEndian(t.Slice(2), toWide[g]);
					BinaryPrimitives.WriteUInt16LittleEndian(t.Slice(4), toWide[r]);
					BinaryPrimitives.WriteUInt16LittleEndian(t.Slice(6), WideSamples.AlphaToWide((ushort)a));
					break;
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte To8(int v16) => (byte)((v16 + 128) / 257);
}
