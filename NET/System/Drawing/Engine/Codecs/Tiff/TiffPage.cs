// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// The validated structure of one TIFF page (one image file directory): geometry, sample layout, compression, the
/// strip or tile table and the pixel layout the page decodes to.
/// </summary>
/// <remarks>
/// Output layouts (what GDI+ reports, from its documentation and common observation; each one marked where unverified):
/// <list type="bullet">
/// <item>1-bit grey → Format1bppIndexed, palette black, white (WhiteIsZero data is inverted) (GDI+ parity: unverified,
/// check Palette.Entries and LockBits bytes of a WhiteIsZero fax page).</item>
/// <item>2- and 4-bit grey or palette → Format4bppIndexed with 4 or 16 entries; 8-bit → Format8bppIndexed (GDI+ parity:
/// unverified, check PixelFormat and palette size of 2-bit and 8-bit grey TIFFs).</item>
/// <item>RGB, YCbCr, CMYK 8-bit → Format24bppRgb; with an alpha extra sample → Format32bppArgb (associated alpha is
/// un-premultiplied) (GDI+ parity: unverified, GDI+ may report CMYK as its Format32bppCMYK (0x200F) and associated
/// alpha as Format32bppPArgb).</item>
/// <item>16-bit grey or RGB → Format48bppRgb, with alpha → Format64bppArgb, through <see cref="WideSamples"/> (GDI+
/// parity: unverified).</item>
/// </list>
/// </remarks>
internal sealed class TiffPage
{
	/// <summary>The largest SamplesPerPixel accepted.</summary>
	public const int MaxSamples = 16;

	private TiffPage(TiffDirectory directory)
	{
		this.Directory = directory;
	}

	/// <summary>Gets the directory the page was read from.</summary>
	public TiffDirectory Directory { get; }

	/// <summary>Gets the width.</summary>
	public int Width { get; private set; }

	/// <summary>Gets the height.</summary>
	public int Height { get; private set; }

	/// <summary>Gets the bits per sample (the same for every sample).</summary>
	public int Bits { get; private set; }

	/// <summary>Gets the samples per pixel.</summary>
	public int Samples { get; private set; }

	/// <summary>Gets the number of colour samples (1, 3 or 4) before the extra samples.</summary>
	public int ColorSamples { get; private set; }

	/// <summary>Gets the compression.</summary>
	public TiffCompression Compression { get; private set; }

	/// <summary>Gets the photometric interpretation.</summary>
	public TiffPhotometric Photometric { get; private set; }

	/// <summary>Gets a value indicating whether the bits of each byte are stored least significant first (FillOrder 2).</summary>
	public bool ReversedBits { get; private set; }

	/// <summary>Gets a value indicating whether samples are stored in separate planes (PlanarConfiguration 2).</summary>
	public bool Planar { get; private set; }

	/// <summary>Gets a value indicating whether horizontal differencing (Predictor 2) is applied.</summary>
	public bool HorizontalPredictor { get; private set; }

	/// <summary>Gets a value indicating whether the page is tiled.</summary>
	public bool Tiled { get; private set; }

	/// <summary>Gets the width of one chunk (the image width for strips).</summary>
	public int ChunkWidth { get; private set; }

	/// <summary>Gets the height of one chunk (RowsPerStrip for strips).</summary>
	public int ChunkHeight { get; private set; }

	/// <summary>Gets the number of chunks across.</summary>
	public int ChunksAcross { get; private set; }

	/// <summary>Gets the number of chunks down.</summary>
	public int ChunksDown { get; private set; }

	/// <summary>Gets the chunk offsets.</summary>
	public uint[] Offsets { get; private set; } = Array.Empty<uint>();

	/// <summary>Gets the chunk byte counts, or <c>null</c> when the file has none.</summary>
	public uint[]? ByteCounts { get; private set; }

	/// <summary>Gets the index of the alpha sample, or -1.</summary>
	public int AlphaIndex { get; private set; } = -1;

	/// <summary>Gets a value indicating whether the alpha is associated (premultiplied).</summary>
	public bool AlphaAssociated { get; private set; }

	/// <summary>Gets the palette as 0xAARRGGBB (palette pages).</summary>
	public uint[]? Palette { get; private set; }

	/// <summary>Gets the 16-bit palette channels (red, green, blue, each 2^bits values) for wide conversions.</summary>
	public ushort[]? ColorMap16 { get; private set; }

	/// <summary>Gets the horizontal YCbCr subsampling (1, 2 or 4).</summary>
	public int SubsamplingH { get; private set; } = 1;

	/// <summary>Gets the vertical YCbCr subsampling (1, 2 or 4).</summary>
	public int SubsamplingV { get; private set; } = 1;

	/// <summary>Gets the YCbCr coefficients (LumaRed, LumaGreen, LumaBlue).</summary>
	public double[] YCbCrCoefficients { get; private set; } = { 0.299, 0.587, 0.114 };

	/// <summary>Gets the ReferenceBlackWhite values.</summary>
	public double[] ReferenceBlackWhite { get; private set; } = { 0, 255, 128, 255, 128, 255 };

	/// <summary>Gets the T4Options value.</summary>
	public uint T4Options { get; private set; }

	/// <summary>Gets the JPEGTables entry, when present.</summary>
	public TiffEntry? JpegTables { get; private set; }

	/// <summary>Gets the horizontal resolution in dots per inch, or 0 when the file has none.</summary>
	public float DpiX { get; private set; }

	/// <summary>Gets the vertical resolution in dots per inch, or 0 when the file has none.</summary>
	public float DpiY { get; private set; }

	/// <summary>Gets the layout the page decodes to.</summary>
	public PixelLayout Layout { get; private set; }

	/// <summary>Gets the number of samples stored in one chunk (1 for planar pages).</summary>
	public int SamplesPerChunk => this.Planar ? 1 : this.Samples;

	/// <summary>Gets the number of planes (chunks per position).</summary>
	public int Planes => this.Planar ? this.Samples : 1;

	/// <summary>Gets a value indicating whether the page is subsampled YCbCr (decoded through data units).</summary>
	public bool IsYCbCrUnits => this.Photometric == TiffPhotometric.YCbCr && this.Compression != TiffCompression.Jpeg;

	/// <summary>Gets a value indicating whether the compression is one of the CCITT schemes.</summary>
	private bool IsFax => this.Compression is TiffCompression.CcittRle or TiffCompression.CcittT4 or TiffCompression.CcittT6;

	/// <summary>Gets a value indicating whether this is a photometric the codec skips as a page.</summary>
	/// <param name="directory">The directory.</param>
	/// <returns>Whether the directory is a transparency mask.</returns>
	public static bool IsTransparencyMask(TiffDirectory directory) =>
		directory.GetUInt(TiffTags.Photometric, 1) == (uint)TiffPhotometric.TransparencyMask;

	/// <summary>Validates a directory as a page.</summary>
	/// <param name="dir">The directory.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The page.</returns>
	/// <exception cref="InvalidDataException">Required fields are missing or inconsistent, or the page exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The page uses a feature the codec does not support.</exception>
	public static TiffPage Parse(TiffDirectory dir, CodecLimits limits)
	{
		var page = new TiffPage(dir);
		page.ParseCore(dir, limits);
		return page;
	}

	/// <summary>Gets the number of bytes one row of a chunk holds.</summary>
	/// <param name="width">The chunk width in pixels.</param>
	/// <returns>The bytes.</returns>
	public int RowBytes(int width) => checked((int)((((long)width * this.SamplesPerChunk * this.Bits) + 7) / 8));

	/// <summary>Gets the number of bytes a chunk decompresses to.</summary>
	/// <param name="width">The chunk width.</param>
	/// <param name="rows">The chunk rows.</param>
	/// <returns>The bytes.</returns>
	public long ChunkBytes(int width, int rows)
	{
		if (this.IsYCbCrUnits)
		{
			long units = (long)((width + this.SubsamplingH - 1) / this.SubsamplingH) * ((rows + this.SubsamplingV - 1) / this.SubsamplingV);
			return units * ((this.SubsamplingH * this.SubsamplingV) + 2);
		}

		return (long)this.RowBytes(width) * rows;
	}

	private static InvalidDataException Invalid(string message) => new("Invalid TIFF page: " + message);

	private void ParseCore(TiffDirectory dir, CodecLimits limits)
	{
		uint width = dir.GetUInt(TiffTags.ImageWidth, 0);
		uint height = dir.GetUInt(TiffTags.ImageLength, 0);
		CodecGuard.CheckDimensions(width, height, limits);
		this.Width = (int)width;
		this.Height = (int)height;

		uint samples = dir.GetUInt(TiffTags.SamplesPerPixel, 1);
		if (samples == 0 || samples > MaxSamples)
		{
			throw Invalid("unsupported SamplesPerPixel.");
		}

		this.Samples = (int)samples;
		uint[]? bits = dir.GetUInts(TiffTags.BitsPerSample, MaxSamples);
		uint bitDepth = bits is { Length: > 0 } ? bits[0] : 1;
		if (bits != null)
		{
			for (int i = 1; i < Math.Min(bits.Length, this.Samples); i++)
			{
				if (bits[i] != bitDepth)
				{
					throw new NotSupportedException("TIFF samples of different bit depths are not supported.");
				}
			}
		}

		if (bitDepth is not (1 or 2 or 4 or 8 or 16))
		{
			throw new NotSupportedException($"TIFF {bitDepth}-bit samples are not supported.");
		}

		this.Bits = (int)bitDepth;
		uint sampleFormat = dir.GetUInt(TiffTags.SampleFormat, 1);
		if (sampleFormat is not (1 or 4))
		{
			// 2 signed, 3 IEEE floating point (Predictor 3 belongs to these).
			throw new NotSupportedException("Signed and floating-point TIFF samples are not supported.");
		}

		uint compression = dir.GetUInt(TiffTags.Compression, 1);
		this.Compression = compression switch
		{
			1 => TiffCompression.None,
			2 => TiffCompression.CcittRle,
			3 => TiffCompression.CcittT4,
			4 => TiffCompression.CcittT6,
			5 => TiffCompression.Lzw,
			7 => TiffCompression.Jpeg,
			8 => TiffCompression.AdobeDeflate,
			32773 => TiffCompression.PackBits,
			32946 => TiffCompression.Deflate,
			6 => throw new NotSupportedException("Old-style JPEG compression (6) in TIFF is not supported."),
			_ => throw new NotSupportedException($"TIFF compression {compression} is not supported."),
		};

		uint photometric = dir.Has(TiffTags.Photometric)
			? dir.GetUInt(TiffTags.Photometric, 1)
			: (uint)(this.Samples >= 3 ? TiffPhotometric.Rgb : this.IsFax ? TiffPhotometric.WhiteIsZero : TiffPhotometric.BlackIsZero);
		this.Photometric = (TiffPhotometric)photometric;
		this.ColorSamples = this.Photometric switch
		{
			TiffPhotometric.WhiteIsZero or TiffPhotometric.BlackIsZero or TiffPhotometric.Palette => 1,
			TiffPhotometric.Rgb or TiffPhotometric.YCbCr => 3,
			TiffPhotometric.Separated => 4,
			TiffPhotometric.CieLab => throw new NotSupportedException("CIE L*a*b* TIFF images are not supported."),
			_ => throw new NotSupportedException($"TIFF photometric interpretation {photometric} is not supported."),
		};
		if (this.Samples < this.ColorSamples)
		{
			throw Invalid("too few samples for the photometric interpretation.");
		}

		if (this.Photometric == TiffPhotometric.Separated && dir.GetUInt(TiffTags.InkSet, 1) != 1)
		{
			throw new NotSupportedException("Only CMYK separated TIFF images (InkSet 1) are supported.");
		}

		uint fillOrder = dir.GetUInt(TiffTags.FillOrder, 1);
		this.ReversedBits = fillOrder == 2;
		this.Planar = dir.GetUInt(TiffTags.PlanarConfiguration, 1) == 2 && this.Samples > 1;
		uint predictor = dir.GetUInt(TiffTags.Predictor, 1);
		if (predictor == 2 && this.Compression is TiffCompression.Lzw or TiffCompression.AdobeDeflate or TiffCompression.Deflate or TiffCompression.PackBits or TiffCompression.None)
		{
			if (this.Bits < 8)
			{
				throw new NotSupportedException("The TIFF horizontal predictor with sub-byte samples is not supported.");
			}

			this.HorizontalPredictor = true;
		}
		else if (predictor == 3)
		{
			throw new NotSupportedException("The TIFF floating-point predictor is not supported.");
		}

		this.ParseExtraSamples(dir);
		this.ParseCompressionDetails(dir);
		this.ParseChunks(dir, limits);
		this.ParseResolution(dir);
		this.Layout = this.ChooseLayout();
	}

	private void ParseExtraSamples(TiffDirectory dir)
	{
		uint[]? extra = dir.GetUInts(TiffTags.ExtraSamples, MaxSamples);
		if (extra == null)
		{
			return;
		}

		for (int i = 0; i < extra.Length && this.ColorSamples + i < this.Samples; i++)
		{
			if (extra[i] is 1 or 2)
			{
				this.AlphaIndex = this.ColorSamples + i;
				this.AlphaAssociated = extra[i] == 1;
				return;
			}
		}
	}

	private void ParseCompressionDetails(TiffDirectory dir)
	{
		if (this.IsFax)
		{
			if (this.Bits != 1 || this.Samples != 1)
			{
				throw Invalid("CCITT compression needs 1-bit, 1-sample data.");
			}

			// T4Options bit 1 (uncompressed mode allowed) is rejected only when such data actually appears.
			this.T4Options = dir.GetUInt(TiffTags.T4Options, 0);
		}

		if (this.Photometric == TiffPhotometric.Palette)
		{
			if (this.Bits > 8)
			{
				throw new NotSupportedException("TIFF palettes of more than 256 entries are not supported.");
			}

			int entries = 1 << this.Bits;
			uint[]? map = dir.GetUInts(TiffTags.ColorMap, 3 * 256);
			if (map == null || map.Length < 3 * entries)
			{
				throw Invalid("the ColorMap is missing or too short.");
			}

			// Some writers store 8-bit values; treat a map without any value above 255 that way
			// (GDI+ parity: unverified).
			bool eightBit = true;
			for (int i = 0; i < 3 * entries; i++)
			{
				if (map[i] > 255)
				{
					eightBit = false;
					break;
				}
			}

			var palette = new uint[entries];
			var wide = new ushort[3 * entries];
			for (int i = 0; i < entries; i++)
			{
				uint r = map[i];
				uint g = map[entries + i];
				uint b = map[(2 * entries) + i];
				if (eightBit)
				{
					r *= 257;
					g *= 257;
					b *= 257;
				}

				wide[i] = (ushort)r;
				wide[entries + i] = (ushort)g;
				wide[(2 * entries) + i] = (ushort)b;
				palette[i] = 0xFF000000u | ((r >> 8) << 16) | ((g >> 8) << 8) | (b >> 8);
			}

			this.Palette = palette;
			this.ColorMap16 = wide;
		}

		if (this.Photometric == TiffPhotometric.YCbCr && this.Compression != TiffCompression.Jpeg)
		{
			if (this.Bits != 8 || this.Samples != 3)
			{
				throw new NotSupportedException("Only 8-bit, 3-sample YCbCr TIFF images are supported.");
			}

			uint[]? sub = dir.GetUInts(TiffTags.YCbCrSubSampling, 2);
			this.SubsamplingH = sub is { Length: 2 } ? (int)sub[0] : 2;
			this.SubsamplingV = sub is { Length: 2 } ? (int)sub[1] : 2;
			if (this.SubsamplingH is not (1 or 2 or 4) || this.SubsamplingV is not (1 or 2 or 4) || this.SubsamplingV > this.SubsamplingH)
			{
				throw Invalid("invalid YCbCrSubSampling.");
			}

			if (this.Planar && (this.SubsamplingH > 1 || this.SubsamplingV > 1))
			{
				throw new NotSupportedException("Planar subsampled YCbCr TIFF images are not supported.");
			}

			if (this.HorizontalPredictor && (this.SubsamplingH > 1 || this.SubsamplingV > 1))
			{
				throw new NotSupportedException("The horizontal predictor with subsampled YCbCr is not supported.");
			}

			double lr = dir.GetReal(TiffTags.YCbCrCoefficients, 0, 0.299);
			double lg = dir.GetReal(TiffTags.YCbCrCoefficients, 1, 0.587);
			double lb = dir.GetReal(TiffTags.YCbCrCoefficients, 2, 0.114);
			if (lg > 0.01 && lr >= 0 && lb >= 0 && lr < 1 && lb < 1)
			{
				this.YCbCrCoefficients = new[] { lr, lg, lb };
			}

			this.ReadReferenceBlackWhite(dir);
		}

		if (this.Compression == TiffCompression.Jpeg)
		{
			if (this.Bits != 8 || this.Planar)
			{
				throw new NotSupportedException("Only 8-bit, chunky JPEG-compressed TIFF images are supported.");
			}

			if (this.Photometric is TiffPhotometric.Palette)
			{
				throw Invalid("JPEG compression of palette images.");
			}

			if (dir.TryGet(TiffTags.JpegTables, out TiffEntry tables) && tables.Type is 7 or 1 && tables.Length >= 4)
			{
				this.JpegTables = tables;
			}
		}
	}

	private void ReadReferenceBlackWhite(TiffDirectory dir)
	{
		if (!dir.TryGet(TiffTags.ReferenceBlackWhite, out TiffEntry e) || e.Count < 6)
		{
			return;
		}

		var values = new double[6];
		for (int i = 0; i < 6; i++)
		{
			values[i] = dir.GetReal(TiffTags.ReferenceBlackWhite, i, double.NaN);
			if (double.IsNaN(values[i]))
			{
				return;
			}
		}

		if (values[1] - values[0] > 0.5 && values[3] - values[2] > 0.5 && values[5] - values[4] > 0.5)
		{
			this.ReferenceBlackWhite = values;
		}
	}

	private void ParseChunks(TiffDirectory dir, CodecLimits limits)
	{
		long rawImageBytes = (((long)this.Width * this.Samples * this.Bits) + 7) / 8 * this.Height;
		if (rawImageBytes > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The TIFF page is larger than the decoder limits.");
		}

		int offsetTag;
		int countTag;
		if (dir.Has(TiffTags.TileOffsets) && dir.Has(TiffTags.TileWidth))
		{
			this.Tiled = true;
			uint tw = dir.GetUInt(TiffTags.TileWidth, 0);
			uint th = dir.GetUInt(TiffTags.TileLength, 0);
			if (tw == 0 || th == 0 || tw > PixelBuffer.MaxDimension || th > PixelBuffer.MaxDimension)
			{
				throw Invalid("invalid tile size.");
			}

			if (this.Bits * this.SamplesPerChunk < 8 && (tw % 8) != 0)
			{
				throw new NotSupportedException("TIFF tiles of sub-byte pixels must be a multiple of 8 pixels wide.");
			}

			if (this.IsYCbCrUnits && ((tw % this.SubsamplingH) != 0 || (th % this.SubsamplingV) != 0))
			{
				throw Invalid("the tile size is not a multiple of the YCbCr subsampling.");
			}

			this.ChunkWidth = (int)tw;
			this.ChunkHeight = (int)th;
			offsetTag = TiffTags.TileOffsets;
			countTag = TiffTags.TileByteCounts;
		}
		else
		{
			uint rows = dir.GetUInt(TiffTags.RowsPerStrip, uint.MaxValue);
			if (rows == 0)
			{
				rows = uint.MaxValue;
			}

			this.ChunkWidth = this.Width;
			this.ChunkHeight = (int)Math.Min(rows, (uint)this.Height);
			if (this.IsYCbCrUnits && (this.ChunkHeight % this.SubsamplingV) != 0 && this.ChunkHeight != this.Height)
			{
				throw Invalid("RowsPerStrip is not a multiple of the YCbCr vertical subsampling.");
			}

			offsetTag = TiffTags.StripOffsets;
			countTag = TiffTags.StripByteCounts;
		}

		this.ChunksAcross = (int)(((long)this.Width + this.ChunkWidth - 1) / this.ChunkWidth);
		this.ChunksDown = (int)(((long)this.Height + this.ChunkHeight - 1) / this.ChunkHeight);
		long chunks = (long)this.ChunksAcross * this.ChunksDown * this.Planes;
		uint[]? offsets = dir.GetUInts(offsetTag, int.MaxValue);
		if (offsets == null || offsets.Length < chunks)
		{
			throw Invalid("the strip or tile offsets are missing or too few.");
		}

		this.Offsets = offsets;
		uint[]? counts = dir.GetUInts(countTag, int.MaxValue);
		this.ByteCounts = counts != null && counts.Length >= chunks ? counts : null;

		long chunkBytes = this.ChunkBytes(this.ChunkWidth, this.ChunkHeight);
		if (chunkBytes > ArrayCompat.MaxLength || (this.Tiled && chunkBytes > Math.Max(4 * rawImageBytes, 4L << 20)))
		{
			throw new InvalidDataException("A TIFF strip or tile is larger than the decoder limits.");
		}
	}

	private void ParseResolution(TiffDirectory dir)
	{
		double x = dir.GetReal(TiffTags.XResolution, 0, 0);
		double y = dir.GetReal(TiffTags.YResolution, 0, 0);
		if (x <= 0 || y <= 0 || x > 1e6 || y > 1e6)
		{
			return;
		}

		// ResolutionUnit 3 is centimetres. Unit 1 (none) is reported as if inches (GDI+ parity: unverified).
		double scale = dir.GetUInt(TiffTags.ResolutionUnit, 2) == 3 ? 2.54 : 1;
		this.DpiX = (float)(x * scale);
		this.DpiY = (float)(y * scale);
	}

	private PixelLayout ChooseLayout()
	{
		bool alpha = this.AlphaIndex >= 0;
		switch (this.Photometric)
		{
			case TiffPhotometric.WhiteIsZero:
			case TiffPhotometric.BlackIsZero:
				if (alpha)
				{
					return this.Bits == 16 ? PixelLayout.Format64bppArgb : PixelLayout.Format32bppArgb;
				}

				return this.Bits switch
				{
					1 => PixelLayout.Format1bppIndexed,
					2 or 4 => PixelLayout.Format4bppIndexed,
					8 => PixelLayout.Format8bppIndexed,
					_ => PixelLayout.Format48bppRgb,
				};
			case TiffPhotometric.Palette:
				if (alpha)
				{
					return PixelLayout.Format32bppArgb;
				}

				return this.Bits switch
				{
					1 => PixelLayout.Format1bppIndexed,
					2 or 4 => PixelLayout.Format4bppIndexed,
					_ => PixelLayout.Format8bppIndexed,
				};
			case TiffPhotometric.Rgb:
				if (this.Bits == 16)
				{
					return alpha ? PixelLayout.Format64bppArgb : PixelLayout.Format48bppRgb;
				}

				return alpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
			default:
				// CMYK and YCbCr.
				return alpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
		}
	}
}
