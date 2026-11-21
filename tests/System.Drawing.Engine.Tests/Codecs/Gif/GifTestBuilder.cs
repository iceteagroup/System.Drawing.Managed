// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

/// <summary>Builds GIF files byte by byte from the GIF89a specification, independently of the encoder under test.</summary>
internal sealed class GifTestBuilder
{
	/// <summary>Red, green, blue and white: the global colour table of <see cref="SampleAnimation"/>.</summary>
	public static readonly uint[] Rgbw = { 0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF };

	private readonly List<byte> bytes = new();

	/// <summary>Starts a file with a header and Logical Screen Descriptor (and a global colour table when given).</summary>
	public static GifTestBuilder Create(int width, int height, uint[]? globalTable = null, int background = 0, string version = "89a")
	{
		var builder = new GifTestBuilder();
		builder.Raw(Encoding.ASCII.GetBytes("GIF" + version));
		builder.U16(width).U16(height);
		int packed = 0x70;
		if (globalTable != null)
		{
			packed |= 0x80 | (Bits(globalTable.Length) - 1);
		}

		builder.Raw((byte)packed, (byte)background, 0);
		if (globalTable != null)
		{
			builder.Table(globalTable);
		}

		return builder;
	}

	/// <summary>Six frames exercising every disposal method, transparency, offsets, interlacing and a local table.</summary>
	public static byte[] SampleAnimation()
	{
		uint[] local = { 0xFF808080, 0xFF00FFFF, 0xFFFF00FF, 0xFF000000 };
		return Create(6, 6, Rgbw)
			.Netscape(0)
			.Gce(disposal: 1, delay: 10)
			.LiteralImage(0, 0, 6, 6, 2, Enumerable.Range(0, 36).Select(i => (byte)(i % 3)).ToArray())
			.Gce(disposal: 2, delay: 20, transparent: 3)
			.LiteralImage(1, 1, 3, 3, 2, new byte[] { 3, 1, 3, 1, 3, 1, 3, 1, 3 })
			.Gce(disposal: 3, delay: 0)
			.LiteralImage(2, 2, 4, 4, 2, Enumerable.Repeat((byte)3, 16).ToArray(), localTable: local)
			.Gce(disposal: 0, delay: 5)
			.LiteralImage(0, 3, 6, 3, 2, Enumerable.Range(0, 18).Select(i => (byte)(i % 4)).ToArray(), interlaced: true)
			.Gce(disposal: 2, delay: 1, transparent: 0)
			.LiteralImage(4, 0, 2, 6, 2, Enumerable.Range(0, 12).Select(i => (byte)(i % 2 == 0 ? 0 : 2)).ToArray())
			.LiteralImage(0, 0, 2, 2, 2, new byte[] { 3, 3, 3, 3 })
			.Trailer().ToArray();
	}

	/// <summary>Appends raw bytes.</summary>
	public GifTestBuilder Raw(params byte[] values)
	{
		this.bytes.AddRange(values);
		return this;
	}

	/// <summary>Appends a Graphic Control Extension.</summary>
	public GifTestBuilder Gce(int disposal, int delay = 0, int transparent = -1)
	{
		this.Raw(0x21, 0xF9, 4, (byte)((disposal << 2) | (transparent >= 0 ? 1 : 0)));
		this.U16(delay);
		return this.Raw((byte)Math.Max(0, transparent), 0);
	}

	/// <summary>Appends a Comment Extension.</summary>
	public GifTestBuilder Comment(string text)
	{
		this.Raw(0x21, 0xFE);
		return this.SubBlocks(Encoding.ASCII.GetBytes(text));
	}

	/// <summary>Appends an Application Extension.</summary>
	public GifTestBuilder Application(string identifier, params byte[] data)
	{
		this.Raw(0x21, 0xFF, 11).Raw(Encoding.ASCII.GetBytes(identifier));
		return this.SubBlocks(data);
	}

	/// <summary>Appends a NETSCAPE2.0 looping extension.</summary>
	public GifTestBuilder Netscape(int loop) => this.Application("NETSCAPE2.0", 1, (byte)loop, (byte)(loop >> 8));

	/// <summary>Appends an Image Descriptor, optional local table, LZW minimum code size and the data as sub-blocks.</summary>
	public GifTestBuilder Image(int left, int top, int width, int height, int minCodeSize, byte[] lzw, uint[]? localTable = null, bool interlaced = false)
	{
		this.Raw(0x2C).U16(left).U16(top).U16(width).U16(height);
		int packed = interlaced ? 0x40 : 0;
		if (localTable != null)
		{
			packed |= 0x80 | (Bits(localTable.Length) - 1);
		}

		this.Raw((byte)packed);
		if (localTable != null)
		{
			this.Table(localTable);
		}

		this.Raw((byte)minCodeSize);
		return this.SubBlocks(lzw);
	}

	/// <summary>Appends an image whose pixels are written as literal codes (with Clear codes so the width stays fixed).</summary>
	public GifTestBuilder LiteralImage(int left, int top, int width, int height, int minCodeSize, byte[] indices, uint[]? localTable = null, bool interlaced = false)
	{
		return this.Image(left, top, width, height, minCodeSize, Literals(minCodeSize, indices), localTable, interlaced);
	}

	/// <summary>Appends the Trailer.</summary>
	public GifTestBuilder Trailer() => this.Raw(0x3B);

	/// <summary>Returns the bytes.</summary>
	public byte[] ToArray() => this.bytes.ToArray();

	/// <summary>Packs codes, least significant bit first, with explicit widths.</summary>
	public static byte[] Pack(params (int Code, int Width)[] codes)
	{
		var output = new List<byte>();
		ulong buffer = 0;
		int count = 0;
		foreach ((int code, int width) in codes)
		{
			buffer |= (ulong)code << count;
			count += width;
			while (count >= 8)
			{
				output.Add((byte)buffer);
				buffer >>= 8;
				count -= 8;
			}
		}

		if (count > 0)
		{
			output.Add((byte)buffer);
		}

		return output.ToArray();
	}

	/// <summary>Packs codes with the widths a GIF decoder expects (reference model of spec appendix F).</summary>
	public static byte[] Codes(int minCodeSize, params int[] codes)
	{
		return Pack(WithWidths(minCodeSize, codes));
	}

	/// <summary>Assigns each code the width the decoder reads it with.</summary>
	public static (int Code, int Width)[] WithWidths(int minCodeSize, IReadOnlyList<int> codes)
	{
		int clear = 1 << minCodeSize;
		int width = minCodeSize + 1;
		int next = clear + 2;
		bool first = true;
		var result = new (int, int)[codes.Count];
		for (int i = 0; i < codes.Count; i++)
		{
			int code = codes[i];
			result[i] = (code, width);
			if (code == clear)
			{
				width = minCodeSize + 1;
				next = clear + 2;
				first = true;
				continue;
			}

			if (code == clear + 1)
			{
				continue;
			}

			if (!first && next < 4096)
			{
				next++;
			}

			first = false;
			if (next >= (1 << width) && width < 12)
			{
				width++;
			}
		}

		return result;
	}

	/// <summary>Encodes indices as literal codes only, inserting a Clear before the width would grow.</summary>
	public static byte[] Literals(int minCodeSize, byte[] indices)
	{
		int clear = 1 << minCodeSize;
		var codes = new List<int> { clear };
		int sinceClear = 0;
		foreach (byte index in indices)
		{
			// After k codes the decoder has added k-1 entries; keep next below 2^(min+1) - 1.
			if (clear + 2 + sinceClear >= (1 << (minCodeSize + 1)) - 1)
			{
				codes.Add(clear);
				sinceClear = 0;
			}

			codes.Add(index);
			sinceClear++;
		}

		codes.Add(clear + 1);
		return Codes(minCodeSize, codes.ToArray());
	}

	private GifTestBuilder U16(int value) => this.Raw((byte)value, (byte)(value >> 8));

	private GifTestBuilder Table(uint[] table)
	{
		int size = 1 << Bits(table.Length);
		for (int i = 0; i < size; i++)
		{
			uint c = i < table.Length ? table[i] : 0;
			this.Raw((byte)(c >> 16), (byte)(c >> 8), (byte)c);
		}

		return this;
	}

	private GifTestBuilder SubBlocks(byte[] data)
	{
		for (int pos = 0; pos < data.Length; pos += 255)
		{
			int size = Math.Min(255, data.Length - pos);
			this.Raw((byte)size);
			this.bytes.AddRange(data.AsSpan(pos, size).ToArray());
		}

		return this.Raw(0);
	}

	private static int Bits(int entries)
	{
		int bits = 1;
		while ((1 << bits) < entries)
		{
			bits++;
		}

		return bits;
	}
}
