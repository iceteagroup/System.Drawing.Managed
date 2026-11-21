// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO.Compression;

namespace DrawingCorpus;

/// <summary>
/// A minimal PNG writer and reader (PNG specification, ISO/IEC 15948, sections 5, 9-11) used for the result images,
/// so writing and comparing results never depends on the System.Drawing codecs under test.
/// </summary>
/// <remarks>
/// The writer emits 8-bit RGBA, non-interlaced, with a per-row filter choice. The reader accepts what the writer
/// produces plus the other common non-interlaced 8-bit layouts (gray, gray+alpha, RGB, RGBA, palette), which covers
/// PNGs re-saved by other tools.
/// </remarks>
internal static class PngCodec
{
	private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

	private static readonly uint[] CrcTable = BuildCrcTable();

	/// <summary>
	/// Encodes an image as 8-bit RGBA PNG.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <returns>The PNG bytes.</returns>
	public static byte[] Encode(RgbaImage image)
	{
		int w = image.Width;
		int h = image.Height;
		int rowBytes = w * 4;
		var raw = new byte[h * (rowBytes + 1)];
		var prev = new byte[rowBytes];
		var cur = new byte[rowBytes];
		var candidate = new byte[rowBytes];
		var best = new byte[rowBytes];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				uint p = image.Pixels[(y * w) + x];
				cur[(x * 4) + 0] = (byte)(p >> 16);
				cur[(x * 4) + 1] = (byte)(p >> 8);
				cur[(x * 4) + 2] = (byte)p;
				cur[(x * 4) + 3] = (byte)(p >> 24);
			}

			int bestFilter = 0;
			long bestSum = long.MaxValue;
			for (int filter = 0; filter <= 4; filter++)
			{
				long sum = 0;
				for (int i = 0; i < rowBytes; i++)
				{
					int a = i >= 4 ? cur[i - 4] : 0;
					int b = prev[i];
					int c = i >= 4 ? prev[i - 4] : 0;
					int predicted = filter switch
					{
						0 => 0,
						1 => a,
						2 => b,
						3 => (a + b) >> 1,
						_ => Paeth(a, b, c),
					};
					byte v = (byte)(cur[i] - predicted);
					candidate[i] = v;
					sum += (sbyte)v < 0 ? -(sbyte)v : v;
				}

				if (sum < bestSum)
				{
					bestSum = sum;
					bestFilter = filter;
					Buffer.BlockCopy(candidate, 0, best, 0, rowBytes);
				}
			}

			int offset = y * (rowBytes + 1);
			raw[offset] = (byte)bestFilter;
			Buffer.BlockCopy(best, 0, raw, offset + 1, rowBytes);
			(prev, cur) = (cur, prev);
		}

		using var compressed = new MemoryStream();
		using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
		{
			z.Write(raw, 0, raw.Length);
		}

		using var output = new MemoryStream();
		output.Write(Signature);
		var ihdr = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
		ihdr[8] = 8;
		ihdr[9] = 6;
		WriteChunk(output, "IHDR", ihdr);
		WriteChunk(output, "IDAT", compressed.ToArray());
		WriteChunk(output, "IEND", Array.Empty<byte>());
		return output.ToArray();
	}

	/// <summary>
	/// Decodes a non-interlaced 8-bit PNG.
	/// </summary>
	/// <param name="png">The PNG bytes.</param>
	/// <returns>The image.</returns>
	/// <exception cref="InvalidDataException">The file is not a PNG this reader supports.</exception>
	public static RgbaImage Decode(byte[] png)
	{
		if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Signature))
		{
			throw new InvalidDataException("Not a PNG file.");
		}

		int pos = 8;
		int width = 0, height = 0, colorType = -1;
		byte[]? palette = null;
		byte[]? paletteAlpha = null;
		using var idat = new MemoryStream();
		while (pos + 8 <= png.Length)
		{
			int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
			string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
			if (length < 0 || pos + 12L + length > png.Length)
			{
				throw new InvalidDataException("Truncated PNG chunk.");
			}

			ReadOnlySpan<byte> data = png.AsSpan(pos + 8, length);
			switch (type)
			{
				case "IHDR":
					width = BinaryPrimitives.ReadInt32BigEndian(data);
					height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
					if (data[8] != 8 || data[12] != 0 || width <= 0 || height <= 0 || (long)width * height > 1 << 26)
					{
						throw new InvalidDataException("Only 8-bit non-interlaced PNGs up to 64 Mpx are supported.");
					}

					colorType = data[9];
					break;
				case "PLTE":
					palette = data.ToArray();
					break;
				case "tRNS":
					paletteAlpha = data.ToArray();
					break;
				case "IDAT":
					idat.Write(data);
					break;
			}

			pos += 12 + length;
			if (type == "IEND")
			{
				break;
			}
		}

		int channels = colorType switch
		{
			0 => 1,
			2 => 3,
			3 => 1,
			4 => 2,
			6 => 4,
			_ => throw new InvalidDataException("Unsupported PNG color type."),
		};
		int rowBytes = checked(width * channels);
		var raw = new byte[checked(height * (rowBytes + 1))];
		idat.Position = 0;
		using (var z = new ZLibStream(idat, CompressionMode.Decompress))
		{
			int read = 0;
			while (read < raw.Length)
			{
				int n = z.Read(raw, read, raw.Length - read);
				if (n == 0)
				{
					throw new InvalidDataException("Truncated PNG image data.");
				}

				read += n;
			}
		}

		var image = new RgbaImage(width, height);
		var prev = new byte[rowBytes];
		var cur = new byte[rowBytes];
		for (int y = 0; y < height; y++)
		{
			int offset = y * (rowBytes + 1);
			int filter = raw[offset];
			for (int i = 0; i < rowBytes; i++)
			{
				int a = i >= channels ? cur[i - channels] : 0;
				int b = prev[i];
				int c = i >= channels ? prev[i - channels] : 0;
				int predicted = filter switch
				{
					0 => 0,
					1 => a,
					2 => b,
					3 => (a + b) >> 1,
					4 => Paeth(a, b, c),
					_ => throw new InvalidDataException("Bad PNG filter."),
				};
				cur[i] = (byte)(raw[offset + 1 + i] + predicted);
			}

			for (int x = 0; x < width; x++)
			{
				uint argb = colorType switch
				{
					0 => RgbaImage.Pack(255, cur[x], cur[x], cur[x]),
					2 => RgbaImage.Pack(255, cur[x * 3], cur[(x * 3) + 1], cur[(x * 3) + 2]),
					3 => PaletteColor(palette, paletteAlpha, cur[x]),
					4 => RgbaImage.Pack(cur[(x * 2) + 1], cur[x * 2], cur[x * 2], cur[x * 2]),
					_ => RgbaImage.Pack(cur[(x * 4) + 3], cur[x * 4], cur[(x * 4) + 1], cur[(x * 4) + 2]),
				};
				image[x, y] = argb;
			}

			(prev, cur) = (cur, prev);
		}

		return image;
	}

	/// <summary>
	/// Builds a PNG from raw (unfiltered) scanlines, for decoder test files: any color type and bit depth, optional
	/// extra chunks before IDAT (e.g. PLTE, tRNS, gAMA). Each row is written with filter type 0.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="bitDepth">The bit depth.</param>
	/// <param name="colorType">The color type.</param>
	/// <param name="rows">The packed scanlines without filter bytes.</param>
	/// <param name="chunks">Extra chunks (type, data) written after IHDR.</param>
	/// <param name="interlaced">Whether to set the Adam7 flag (the rows must then hold the passes, see <see cref="Adam7"/>).</param>
	/// <returns>The file bytes.</returns>
	public static byte[] Build(int width, int height, int bitDepth, int colorType, IReadOnlyList<byte[]> rows, IEnumerable<(string Type, byte[] Data)>? chunks = null, bool interlaced = false)
	{
		using var raw = new MemoryStream();
		foreach (byte[] row in rows)
		{
			raw.WriteByte(0);
			raw.Write(row);
		}

		using var compressed = new MemoryStream();
		using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
		{
			raw.Position = 0;
			raw.CopyTo(z);
		}

		using var output = new MemoryStream();
		output.Write(Signature);
		var ihdr = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
		ihdr[8] = (byte)bitDepth;
		ihdr[9] = (byte)colorType;
		ihdr[12] = (byte)(interlaced ? 1 : 0);
		WriteChunk(output, "IHDR", ihdr);
		foreach ((string type, byte[] data) in chunks ?? Array.Empty<(string, byte[])>())
		{
			WriteChunk(output, type, data);
		}

		WriteChunk(output, "IDAT", compressed.ToArray());
		WriteChunk(output, "IEND", Array.Empty<byte>());
		return output.ToArray();
	}

	/// <summary>
	/// Splits 8-bit RGB pixels into the seven Adam7 passes as scanlines for <see cref="Build"/>.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="rgb">The pixel bytes, row-major, three per pixel.</param>
	/// <returns>The scanlines of all non-empty passes in order.</returns>
	public static List<byte[]> Adam7(int width, int height, byte[] rgb)
	{
		int[] x0 = { 0, 4, 0, 2, 0, 1, 0 };
		int[] y0 = { 0, 0, 4, 0, 2, 0, 1 };
		int[] dx = { 8, 8, 4, 4, 2, 2, 1 };
		int[] dy = { 8, 8, 8, 4, 4, 2, 2 };
		var rows = new List<byte[]>();
		for (int pass = 0; pass < 7; pass++)
		{
			int pw = (width - x0[pass] + dx[pass] - 1) / dx[pass];
			int ph = (height - y0[pass] + dy[pass] - 1) / dy[pass];
			if (pw <= 0 || ph <= 0)
			{
				continue;
			}

			for (int j = 0; j < ph; j++)
			{
				var row = new byte[pw * 3];
				int y = y0[pass] + (j * dy[pass]);
				for (int i = 0; i < pw; i++)
				{
					int x = x0[pass] + (i * dx[pass]);
					Buffer.BlockCopy(rgb, ((y * width) + x) * 3, row, i * 3, 3);
				}

				rows.Add(row);
			}
		}

		return rows;
	}

	private static uint PaletteColor(byte[]? palette, byte[]? alpha, int index)
	{
		if (palette == null || (index * 3) + 2 >= palette.Length)
		{
			throw new InvalidDataException("Bad PNG palette index.");
		}

		int a = alpha != null && index < alpha.Length ? alpha[index] : 255;
		return RgbaImage.Pack(a, palette[index * 3], palette[(index * 3) + 1], palette[(index * 3) + 2]);
	}

	private static int Paeth(int a, int b, int c)
	{
		int p = a + b - c;
		int pa = Math.Abs(p - a);
		int pb = Math.Abs(p - b);
		int pc = Math.Abs(p - c);
		return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
	}

	private static void WriteChunk(Stream output, string type, byte[] data)
	{
		Span<byte> header = stackalloc byte[8];
		BinaryPrimitives.WriteInt32BigEndian(header, data.Length);
		System.Text.Encoding.ASCII.GetBytes(type, header[4..]);
		output.Write(header);
		output.Write(data);
		uint crc = 0xFFFFFFFF;
		crc = UpdateCrc(crc, header[4..]);
		crc = UpdateCrc(crc, data);
		Span<byte> trailer = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(trailer, crc ^ 0xFFFFFFFF);
		output.Write(trailer);
	}

	private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
	{
		foreach (byte b in data)
		{
			crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
		}

		return crc;
	}

	private static uint[] BuildCrcTable()
	{
		var table = new uint[256];
		for (uint n = 0; n < 256; n++)
		{
			uint c = n;
			for (int k = 0; k < 8; k++)
			{
				c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
			}

			table[n] = c;
		}

		return table;
	}
}
