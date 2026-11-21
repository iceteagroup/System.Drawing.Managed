// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// A deliberately simple PNG writer for tests, written straight from the W3C PNG specification and independent of
/// the engine encoder: it packs a grid of samples, applies a chosen filter (or a rotation of all five) per row,
/// interlaces with Adam7 and lets tests add arbitrary chunks.
/// </summary>
internal sealed class PngTestWriter
{
	private static readonly uint[] CrcTable = CreateCrcTable();

	private readonly List<(string Type, byte[] Data)> chunks = new();

	public PngTestWriter(int width, int height, int bitDepth, int colorType, bool interlaced = false)
	{
		this.Width = width;
		this.Height = height;
		this.BitDepth = bitDepth;
		this.ColorType = colorType;
		this.Interlaced = interlaced;
	}

	public int Width { get; }

	public int Height { get; }

	public int BitDepth { get; }

	public int ColorType { get; }

	public bool Interlaced { get; }

	/// <summary>Gets or sets the filter of every row (0-4), or -1 to rotate through all five.</summary>
	public int Filter { get; set; } = -1;

	public int Channels => this.ColorType switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };

	/// <summary>Adds a chunk written before the image data.</summary>
	public PngTestWriter Chunk(string type, byte[] data)
	{
		this.chunks.Add((type, data));
		return this;
	}

	public PngTestWriter Text(string keyword, string text) => this.Chunk("tEXt", Encoding.Latin1.GetBytes(keyword + "\0" + text));

	public static byte[] Be32(uint value)
	{
		byte[] b = new byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(b, value);
		return b;
	}

	public static uint Crc(ReadOnlySpan<byte> data)
	{
		uint c = 0xFFFFFFFF;
		foreach (byte b in data)
		{
			c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
		}

		return ~c;
	}

	public static byte[] ChunkBytes(string type, ReadOnlySpan<byte> data)
	{
		byte[] result = new byte[12 + data.Length];
		BinaryPrimitives.WriteUInt32BigEndian(result, (uint)data.Length);
		Encoding.ASCII.GetBytes(type, result.AsSpan(4));
		data.CopyTo(result.AsSpan(8));
		BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(8 + data.Length), Crc(result.AsSpan(4, 4 + data.Length)));
		return result;
	}

	/// <summary>Builds the file from samples: samples[y][x * channels + c].</summary>
	public byte[] Build(Func<int, int, int, int> sample, Action<MemoryStream>? afterIdat = null)
	{
		using MemoryStream raw = new();
		if (!this.Interlaced)
		{
			this.WritePass(raw, sample, 0, 0, 1, 1);
		}
		else
		{
			int[] p = { 0, 0, 8, 8, 4, 0, 8, 8, 0, 4, 4, 8, 2, 0, 4, 4, 0, 2, 2, 4, 1, 0, 2, 2, 0, 1, 1, 2 };
			for (int i = 0; i < 7; i++)
			{
				this.WritePass(raw, sample, p[i * 4], p[(i * 4) + 1], p[(i * 4) + 2], p[(i * 4) + 3]);
			}
		}

		using MemoryStream compressed = new();
		using (ZLibStream z = new(compressed, CompressionLevel.Fastest, true))
		{
			z.Write(raw.ToArray());
		}

		using MemoryStream file = new();
		file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
		byte[] ihdr = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr, this.Width);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), this.Height);
		ihdr[8] = (byte)this.BitDepth;
		ihdr[9] = (byte)this.ColorType;
		ihdr[12] = (byte)(this.Interlaced ? 1 : 0);
		file.Write(ChunkBytes("IHDR", ihdr));
		foreach ((string type, byte[] data) in this.chunks)
		{
			file.Write(ChunkBytes(type, data));
		}

		// split the image data in two IDAT chunks to exercise concatenation.
		byte[] all = compressed.ToArray();
		int half = all.Length / 2;
		file.Write(ChunkBytes("IDAT", all.AsSpan(0, half)));
		file.Write(ChunkBytes("IDAT", all.AsSpan(half)));
		afterIdat?.Invoke(file);
		file.Write(ChunkBytes("IEND", default));
		return file.ToArray();
	}

	private void WritePass(Stream raw, Func<int, int, int, int> sample, int x0, int y0, int dx, int dy)
	{
		int w = (this.Width - x0 + dx - 1) / dx;
		int h = (this.Height - y0 + dy - 1) / dy;
		if (w <= 0 || h <= 0)
		{
			return;
		}

		int bitsPerPixel = this.BitDepth * this.Channels;
		int rowBytes = ((w * bitsPerPixel) + 7) / 8;
		int bpp = Math.Max(1, bitsPerPixel / 8);
		byte[] previous = new byte[rowBytes];
		for (int j = 0; j < h; j++)
		{
			byte[] row = new byte[rowBytes];
			int y = y0 + (j * dy);
			for (int i = 0; i < w; i++)
			{
				int x = x0 + (i * dx);
				for (int c = 0; c < this.Channels; c++)
				{
					int v = sample(x, y, c);
					int index = (i * this.Channels) + c;
					if (this.BitDepth == 16)
					{
						BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(index * 2), (ushort)v);
					}
					else if (this.BitDepth == 8)
					{
						row[index] = (byte)v;
					}
					else
					{
						int bit = index * this.BitDepth;
						row[bit / 8] |= (byte)(v << (8 - this.BitDepth - (bit % 8)));
					}
				}
			}

			int filter = this.Filter >= 0 ? this.Filter : (j + x0 + y0) % 5;
			raw.WriteByte((byte)filter);
			for (int k = 0; k < rowBytes; k++)
			{
				int a = k >= bpp ? row[k - bpp] : 0;
				int b = previous[k];
				int c = k >= bpp ? previous[k - bpp] : 0;
				int predictor = filter switch
				{
					0 => 0,
					1 => a,
					2 => b,
					3 => (a + b) / 2,
					_ => Paeth(a, b, c),
				};
				raw.WriteByte((byte)(row[k] - predictor));
			}

			previous = row;
		}
	}

	private static int Paeth(int a, int b, int c)
	{
		int p = a + b - c;
		int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
		return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
	}

	private static uint[] CreateCrcTable()
	{
		uint[] t = new uint[256];
		for (uint n = 0; n < 256; n++)
		{
			uint c = n;
			for (int k = 0; k < 8; k++)
			{
				c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
			}

			t[n] = c;
		}

		return t;
	}
}
