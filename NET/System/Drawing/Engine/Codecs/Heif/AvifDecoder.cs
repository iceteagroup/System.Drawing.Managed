// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Av1;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// Decodes AVIF images (AV1 image items in a HEIF file, AV1 Image File Format): the primary item, a single AV1 item
/// or a grid of them, with its alpha plane, the display transforms (clean aperture, rotation, mirroring), and the ICC
/// profile and Exif metadata as property items.
/// </summary>
/// <remarks>
/// <para>
/// The AV1 data is decoded by <see cref="Av1Decoder"/>. YUV is converted to RGB with the matrix and range of the item's
/// <c>colr</c> box (else of the AV1 sequence header): BT.601, BT.709, BT.2020, other matrices from their coefficients,
/// identity (GBR); 4:2:0 and 4:2:2 chroma is upsampled bilinearly from the centered chroma samples. Samples of 10 and
/// 12 bits are scaled to 8 bits. Colors are not converted between color spaces (an ICC profile is kept as a property).
/// </para>
/// <para>
/// The image is <see cref="PixelLayout.Format32bppArgb"/> with an alpha item, <see cref="PixelLayout.Format24bppRgb"/>
/// without. The transforms are applied in the order MIAF requires: clean aperture, rotation, mirroring.
/// </para>
/// </remarks>
internal static class AvifDecoder
{
	/// <summary>Returns whether a HEIF file's primary item is an AV1 image (or a grid of them).</summary>
	/// <param name="file">The file.</param>
	/// <returns>True for AVIF.</returns>
	public static bool IsAvif(HeifFile file)
	{
		HeifItem item = file.Items[file.PrimaryItemId];
		if (item.Type == "grid" && item.References.TryGetValue("dimg", out List<uint>? tiles) && tiles.Count > 0 && file.Items.TryGetValue(tiles[0], out HeifItem? tile))
		{
			item = tile;
		}

		return item.Type == "av01";
	}

	/// <summary>Decodes the primary image of an AVIF file.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits = null)
	{
		limits ??= CodecLimits.Default;
		HeifFile file = HeifFile.Read(data);
		return Decode(file, limits);
	}

	/// <summary>Decodes the primary image of an AVIF file already read.</summary>
	/// <param name="file">The file.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(HeifFile file, CodecLimits limits)
	{
		HeifItem primary = file.Items[file.PrimaryItemId];
		if (primary.UnknownEssential.Count > 0)
		{
			throw new NotSupportedException($"The AVIF image has essential properties that are not supported: {string.Join(", ", primary.UnknownEssential)}.");
		}

		Size size = ImageSize(file, primary, limits);
		CodecGuard.CheckDimensions(size.Width, size.Height, limits);
		HeifItem? alpha = file.AlphaOf(primary);
		if (alpha is not null)
		{
			CheckAlpha(file, alpha, size, limits);
		}

		// The canvas holds 4 bytes per pixel next to the decoded planes and the final image.
		if ((long)size.Width * size.Height * 4 > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		uint[] argb = new uint[(long)size.Width * size.Height];
		argb.AsSpan().Fill(0xFF000000);
		(int Primaries, int Transfer) cicp = Draw(file, primary, size, argb, isAlpha: false, limits, primary);
		if (alpha is not null)
		{
			Draw(file, alpha, size, argb, isAlpha: true, limits, alpha);
		}

		// The display transforms of the primary item, in the order MIAF requires.
		int width = size.Width, height = size.Height;
		if (primary.CleanAperture is { } clap && clap.Crop(size) is { } crop)
		{
			argb = Crop(argb, width, crop);
			width = crop.Width;
			height = crop.Height;
		}

		for (int i = 0; i < primary.Rotation; i++)
		{
			// irot: 90 degrees anticlockwise per step.
			argb = RotateAnticlockwise(argb, width, height);
			(width, height) = (height, width);
		}

		if (primary.Mirror >= 0)
		{
			Mirror(argb, width, height, primary.Mirror);
		}

		PixelLayout layout = alpha is not null ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
		long total = 0;
		PixelBuffer buffer = CodecGuard.Allocate(width, height, layout, limits, ref total);
		Write(argb, width, height, buffer);
		var image = new DecodedImage { RawFormat = RawFormats.Heif };
		image.Frames.Add(new DecodedFrame(buffer));
		if (primary.IccProfile is { } icc)
		{
			image.Properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, icc));
		}
		else
		{
			// The colors as CICP (the nclx box, else the AV1 sequence header; ICC profiles take precedence).
			image.Cicp = cicp;
		}

		if (file.ExifOf(primary) is { } exif)
		{
			JpegExif.Read(exif, image.Properties);
		}

		return image;
	}

	/// <summary>Returns the size of an image item: its grid's output size, its ispe, or (without either) zero.</summary>
	private static Size ImageSize(HeifFile file, HeifItem item, CodecLimits limits)
	{
		if (item.Type == "grid")
		{
			ReadGrid(file, item, limits, out _, out _, out int outputWidth, out int outputHeight);
			return new Size(outputWidth, outputHeight);
		}

		if (item.Size.Width <= 0 || item.Size.Height <= 0)
		{
			throw new InvalidDataException("The AVIF image item has no size (ispe).");
		}

		return item.Size;
	}

	/// <summary>
	/// Checks the alpha item against the color image before anything is decoded: the planes must have the same size
	/// (MIAF), and that size is within the limits (the alpha item may be a grid of its own, with its own output size).
	/// </summary>
	private static void CheckAlpha(HeifFile file, HeifItem alpha, Size size, CodecLimits limits)
	{
		if (alpha.Type != "grid" && alpha.Type != "av01")
		{
			throw new NotSupportedException($"HEIF images of type '{alpha.Type}' are not supported.");
		}

		Size alphaSize = alpha.Type == "grid" ? ImageSize(file, alpha, limits) : alpha.Size;
		if (alphaSize.Width > 0 && alphaSize.Height > 0)
		{
			CodecGuard.CheckDimensions(alphaSize.Width, alphaSize.Height, limits);
			if (alphaSize != size)
			{
				throw new InvalidDataException("The AVIF alpha plane does not have the size of the image.");
			}
		}
	}

	private static void ReadGrid(HeifFile file, HeifItem item, CodecLimits limits, out int rows, out int columns, out int outputWidth, out int outputHeight)
	{
		byte[] grid = file.GetData(item);
		var r = new HeifFile.Reader(grid);
		r.U8();
		int flags = r.U8();
		rows = r.U8() + 1;
		columns = r.U8() + 1;
		long w = (flags & 1) != 0 ? r.U32() : r.U16();
		long h = (flags & 1) != 0 ? r.U32() : r.U16();
		if (w <= 0 || h <= 0 || w > int.MaxValue || h > int.MaxValue)
		{
			throw new InvalidDataException("The AVIF grid size is not valid.");
		}

		CodecGuard.CheckDimensions(w, h, limits);

		outputWidth = (int)w;
		outputHeight = (int)h;
	}

	/// <summary>
	/// Draws an image item (AV1 or grid) into the canvas: its color, or its luma into the alpha channel. Returns the CICP
	/// color primaries and transfer characteristics of the colors.
	/// </summary>
	private static (int Primaries, int Transfer) Draw(HeifFile file, HeifItem item, Size size, uint[] argb, bool isAlpha, CodecLimits limits, HeifItem colorSource)
	{
		if (item.Type == "grid")
		{
			// The cells are assembled in YUV, then converted once: chroma upsampling crosses the cell boundaries.
			Av1Image grid = DecodeGrid(file, item, limits, out HeifColor? cellColor);
			return Convert(grid, item.Color ?? cellColor ?? colorSource.Color, argb, size.Width, size.Height, 0, 0, isAlpha);
		}

		if (item.Type != "av01")
		{
			throw new NotSupportedException($"HEIF images of type '{item.Type}' are not supported.");
		}

		Av1Image image = DecodeItem(file, item, limits);
		if (isAlpha && (image.Width != size.Width || image.Height != size.Height))
		{
			throw new InvalidDataException("The AVIF alpha plane does not have the size of the image.");
		}

		return Convert(image, item.Color, argb, size.Width, size.Height, 0, 0, isAlpha);
	}

	/// <summary>Decodes the cells of a grid and assembles their planes into the planes of the grid.</summary>
	/// <remarks>
	/// The cells all have the size of the first (the grid is rejected before decoding when their ispe boxes disagree), and
	/// they cover the output without a cell that lies outside it (as the HEIF specification requires), so the decoded
	/// pixels of a grid are at most four times its output. A cell referenced more than once is decoded once.
	/// </remarks>
	private static Av1Image DecodeGrid(HeifFile file, HeifItem item, CodecLimits limits, out HeifColor? cellColor)
	{
		ReadGrid(file, item, limits, out int rows, out int columns, out int outputWidth, out int outputHeight);
		if (!item.References.TryGetValue("dimg", out List<uint>? cells) || cells.Count != rows * columns)
		{
			throw new InvalidDataException("The AVIF grid does not have one image per cell.");
		}

		// Cells that are referenced more than once are decoded once and kept; the others are let go after assembling.
		var shared = new Dictionary<uint, Av1Image>();
		var repeated = new HashSet<uint>();
		var seen = new HashSet<uint>();
		Size cellSize = default;
		foreach (uint id in cells)
		{
			if (!file.Items.TryGetValue(id, out HeifItem? cell) || cell.Type != "av01")
			{
				throw new NotSupportedException("An AVIF grid cell is not an AV1 image.");
			}

			if (!seen.Add(id))
			{
				repeated.Add(id);
			}

			if (cell.Size.Width > 0 && cell.Size.Height > 0)
			{
				if (cellSize.IsEmpty)
				{
					cellSize = cell.Size;
					CodecGuard.CheckDimensions(cellSize.Width, cellSize.Height, limits);
					CheckCover(cellSize.Width, cellSize.Height, rows, columns, outputWidth, outputHeight);
				}
				else if (cell.Size != cellSize)
				{
					throw new InvalidDataException("The AVIF grid cells differ in size or format.");
				}
			}
		}

		Av1Plane[]? planes = null;
		Av1Image? first = null;
		cellColor = null;
		for (int i = 0; i < cells.Count; i++)
		{
			HeifItem cell = file.Items[cells[i]];
			if (!shared.TryGetValue(cells[i], out Av1Image? decoded))
			{
				decoded = DecodeItem(file, cell, limits);
				if (repeated.Contains(cells[i]))
				{
					shared[cells[i]] = decoded;
				}
			}

			if (first is null)
			{
				first = decoded;
				cellColor = cell.Color;
				CheckCover(decoded.Width, decoded.Height, rows, columns, outputWidth, outputHeight);
				planes = new Av1Plane[decoded.Planes.Length];
				for (int p = 0; p < planes.Length; p++)
				{
					int sx = p > 0 ? decoded.Sequence.SubsamplingX : 0, sy = p > 0 ? decoded.Sequence.SubsamplingY : 0;
					planes[p] = new Av1Plane((outputWidth + sx) >> sx, (outputHeight + sy) >> sy);
				}
			}
			else if (decoded.Width != first.Width || decoded.Height != first.Height || decoded.Planes.Length != first.Planes.Length
				|| decoded.Sequence.BitDepth != first.Sequence.BitDepth || decoded.Sequence.SubsamplingX != first.Sequence.SubsamplingX
				|| decoded.Sequence.SubsamplingY != first.Sequence.SubsamplingY)
			{
				throw new InvalidDataException("The AVIF grid cells differ in size or format.");
			}

			for (int p = 0; p < planes!.Length; p++)
			{
				int sx = p > 0 ? decoded.Sequence.SubsamplingX : 0, sy = p > 0 ? decoded.Sequence.SubsamplingY : 0;
				Av1Plane source = decoded.Planes[p], target = planes[p];
				int left = ((i % columns) * decoded.Width) >> sx, top = ((i / columns) * decoded.Height) >> sy;
				int w = Math.Min(source.Width, target.Width - left), h = Math.Min(source.Height, target.Height - top);
				for (int y = 0; y < h; y++)
				{
					Array.Copy(source.Data, y * source.Stride, target.Data, ((top + y) * target.Stride) + left, Math.Max(0, w));
				}
			}
		}

		return new Av1Image(first!.Sequence, first.Header, planes!, outputWidth, outputHeight);
	}

	/// <summary>
	/// Checks that the cells of a grid cover its output and that none lies outside it (the last row and column of cells
	/// each start inside the output).
	/// </summary>
	private static void CheckCover(int cellWidth, int cellHeight, int rows, int columns, int outputWidth, int outputHeight)
	{
		if ((long)cellWidth * columns < outputWidth || (long)cellHeight * rows < outputHeight)
		{
			throw new InvalidDataException("The AVIF grid cells do not cover the grid.");
		}

		if ((long)cellWidth * (columns - 1) >= outputWidth || (long)cellHeight * (rows - 1) >= outputHeight)
		{
			throw new InvalidDataException("An AVIF grid cell lies outside the grid.");
		}
	}

	private static Av1Image DecodeItem(HeifFile file, HeifItem item, CodecLimits limits)
	{
		Av1SequenceHeader? sequence = item.CodecConfiguration is { } config ? Av1Decoder.ReadConfiguration(config.Span) : null;
		return Av1Decoder.Decode(file.GetData(item), sequence, limits);
	}

	/// <summary>
	/// Converts the planes of a decoded image to RGB (or to alpha) into the canvas at (left, top). Returns the CICP color
	/// primaries and transfer characteristics of the colors.
	/// </summary>
	private static (int Primaries, int Transfer) Convert(Av1Image image, HeifColor? color, uint[] argb, int canvasWidth, int canvasHeight, int left, int top, bool isAlpha)
	{
		Av1SequenceHeader seq = image.Sequence;
		int width = Math.Min(image.Width, canvasWidth - left);
		int height = Math.Min(image.Height, canvasHeight - top);
		(int, int) cicp = (color?.Primaries ?? seq.ColorPrimaries, color?.Transfer ?? seq.TransferCharacteristics);
		if (width <= 0 || height <= 0)
		{
			return cicp;
		}

		int max = (1 << seq.BitDepth) - 1;
		int matrix = color?.Matrix ?? seq.MatrixCoefficients;
		int primaries = color?.Primaries ?? seq.ColorPrimaries;
		bool fullRange = color?.FullRange ?? seq.ColorRange;
		Av1Plane y = image.Planes[0];

		// Limited range: Y in [16, 235], chroma in [16, 240] (scaled to the bit depth); full range: [0, max].
		float yOffset = fullRange ? 0 : 16 << (seq.BitDepth - 8);
		float yScale = fullRange ? max : 219 << (seq.BitDepth - 8);
		float cScale = fullRange ? max : 224 << (seq.BitDepth - 8);
		float cMid = 1 << (seq.BitDepth - 1);
		if (isAlpha)
		{
			for (int row = 0; row < height; row++)
			{
				int at = ((top + row) * canvasWidth) + left;
				for (int col = 0; col < width; col++)
				{
					float a = (y[col, row] - yOffset) / yScale;
					uint value = (uint)MathCompat.Clamp((int)((a * 255F) + 0.5F), 0, 255);
					argb[at + col] = (argb[at + col] & 0x00FFFFFF) | (value << 24);
				}
			}

			return cicp;
		}

		(float kr, float kb) = Coefficients(matrix, primaries);
		bool mono = image.Planes.Length == 1;
		bool identity = matrix == 0;
		int subX = seq.SubsamplingX, subY = seq.SubsamplingY;
		for (int row = 0; row < height; row++)
		{
			int at = ((top + row) * canvasWidth) + left;
			for (int col = 0; col < width; col++)
			{
				float yv = (y[col, row] - yOffset) / yScale;
				bool lastCol = (image.Width & 1) != 0 && col == image.Width - 1;
				float r, g, b;
				if (mono)
				{
					r = g = b = yv;
				}
				else
				{
					float u = (Chroma(image.Planes[1], col, row, subX, subY, lastCol) - (identity ? yOffset : cMid)) / (identity ? yScale : cScale);
					float v = (Chroma(image.Planes[2], col, row, subX, subY, lastCol) - (identity ? yOffset : cMid)) / (identity ? yScale : cScale);
					if (identity)
					{
						// GBR: Y is green, U blue, V red.
						g = yv;
						b = u;
						r = v;
					}
					else
					{
						float kg = 1F - kr - kb;
						r = yv + (2F * (1F - kr) * v);
						b = yv + (2F * (1F - kb) * u);
						g = (yv - (kr * r) - (kb * b)) / kg;
					}
				}

				argb[at + col] = (argb[at + col] & 0xFF000000) | (To8(r) << 16) | (To8(g) << 8) | To8(b);
			}
		}

		return cicp;

		static uint To8(float x) => (uint)MathCompat.Clamp((int)((x * 255F) + 0.5F), 0, 255);
	}

	/// <summary>
	/// Returns the chroma at a luma position, bilinearly interpolated from centered chroma samples. The last column of an
	/// odd width takes the last chroma sample as it is, as libyuv's horizontal upsampling (and so Chrome) does.
	/// </summary>
	private static float Chroma(Av1Plane plane, int x, int y, int subX, int subY, bool lastCol)
	{
		if (subX == 0 && subY == 0)
		{
			return plane[x, y];
		}

		// The chroma sample i covers luma (i << sub) .. ; its center is at luma ((i << sub) + (1 << sub) / 2 - 0.5).
		float fx = subX != 0 ? (lastCol ? x >> 1 : ((x + 0.5F) / 2F) - 0.5F) : x;
		float fy = subY != 0 ? ((y + 0.5F) / 2F) - 0.5F : y;
		int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
		float wx = fx - x0, wy = fy - y0;
		int x1 = Math.Min(x0 + 1, plane.Width - 1), y1 = Math.Min(y0 + 1, plane.Height - 1);
		x0 = MathCompat.Clamp(x0, 0, plane.Width - 1);
		y0 = MathCompat.Clamp(y0, 0, plane.Height - 1);
		float top = (plane[x0, y0] * (1 - wx)) + (plane[x1, y0] * wx);
		float bottom = (plane[x0, y1] * (1 - wx)) + (plane[x1, y1] * wx);
		return (top * (1 - wy)) + (bottom * wy);
	}

	/// <summary>Returns Kr and Kb of a matrix (ITU-T H.273); the unspecified matrix uses those of the primaries.</summary>
	private static (float Kr, float Kb) Coefficients(int matrix, int primaries)
	{
		switch (matrix)
		{
			case 1:
				return (0.2126F, 0.0722F);
			case 4:
				return (0.30F, 0.11F);
			case 5:
			case 6:
				return (0.299F, 0.114F);
			case 7:
				return (0.212F, 0.087F);
			case 9:
			case 10:
				return (0.2627F, 0.0593F);
		}

		return primaries switch
		{
			5 or 6 => (0.299F, 0.114F),
			9 => (0.2627F, 0.0593F),
			12 => (0.2290F, 0.0793F),
			_ => (0.2126F, 0.0722F),
		};
	}

	internal static uint[] Crop(uint[] argb, int width, Rectangle crop)
	{
		uint[] result = new uint[(long)crop.Width * crop.Height];
		for (int y = 0; y < crop.Height; y++)
		{
			Array.Copy(argb, ((crop.Y + y) * width) + crop.X, result, y * crop.Width, crop.Width);
		}

		return result;
	}

	internal static uint[] RotateAnticlockwise(uint[] argb, int width, int height)
	{
		// The pixel (x, y) moves to (y, width - 1 - x) of the height x width result.
		uint[] result = new uint[argb.Length];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				result[((width - 1 - x) * height) + y] = argb[(y * width) + x];
			}
		}

		return result;
	}

	internal static void Mirror(uint[] argb, int width, int height, int axis)
	{
		if (axis != 0)
		{
			// Mode 1: left to right (columns swap).
			for (int y = 0; y < height; y++)
			{
				Array.Reverse(argb, y * width, width);
			}
		}
		else
		{
			// Mode 0: top to bottom (rows swap), as in HEIF's current edition, libavif and the browsers.
			for (int y = 0; y < height / 2; y++)
			{
				for (int x = 0; x < width; x++)
				{
					(argb[(y * width) + x], argb[((height - 1 - y) * width) + x]) = (argb[((height - 1 - y) * width) + x], argb[(y * width) + x]);
				}
			}
		}
	}

	internal static void Write(uint[] argb, int width, int height, PixelBuffer buffer)
	{
		bool alpha = buffer.Layout == PixelLayout.Format32bppArgb;
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < width; x++)
			{
				uint p = argb[(y * width) + x];
				if (alpha)
				{
					row[(x * 4) + 0] = (byte)p;
					row[(x * 4) + 1] = (byte)(p >> 8);
					row[(x * 4) + 2] = (byte)(p >> 16);
					row[(x * 4) + 3] = (byte)(p >> 24);
				}
				else
				{
					row[(x * 3) + 0] = (byte)p;
					row[(x * 3) + 1] = (byte)(p >> 8);
					row[(x * 3) + 2] = (byte)(p >> 16);
				}
			}
		}
	}
}
