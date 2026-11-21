// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>
/// Builds TIFF files by hand from the TIFF 6.0 structure (header, IFDs, out-of-line values, strip data), independent
/// of the encoder under test, so tests can describe any field combination.
/// </summary>
internal sealed class TiffTestBuilder
{
	private readonly List<Page> pages = new();

	public TiffTestBuilder(bool bigEndian = false)
	{
		this.BigEndian = bigEndian;
	}

	public bool BigEndian { get; }

	/// <summary>Gets or sets a value that, when set, replaces the next-IFD pointer of the last page (loop tests).</summary>
	public uint? LastNextOffset { get; set; }

	/// <summary>Starts a new page.</summary>
	public Page AddPage()
	{
		var page = new Page();
		this.pages.Add(page);
		return page;
	}

	/// <summary>Writes the file.</summary>
	public byte[] Build()
	{
		var output = new List<byte>();
		output.AddRange(this.BigEndian ? new byte[] { (byte)'M', (byte)'M', 0, 42 } : new byte[] { (byte)'I', (byte)'I', 42, 0 });
		output.AddRange(new byte[4]);
		int pointer = 4;
		foreach (Page page in this.pages)
		{
			// Chunk data first; then the chunk offsets are known.
			var offsets = new List<uint>();
			var counts = new List<uint>();
			foreach (byte[] chunk in page.Chunks)
			{
				Align(output);
				offsets.Add((uint)output.Count);
				counts.Add((uint)chunk.Length);
				output.AddRange(chunk);
			}

			var fields = new List<(int Tag, int Type, byte[] Value, int Count)>(page.Fields);
			if (page.Chunks.Count > 0)
			{
				fields.Add((page.Tiled ? 324 : 273, 4, Longs(offsets.ToArray()), offsets.Count));
				if (page.WriteByteCounts)
				{
					fields.Add((page.Tiled ? 325 : 279, 4, Longs(counts.ToArray()), counts.Count));
				}
			}

			foreach (var sub in page.SubIfds)
			{
				Align(output);
				int subOffset = output.Count;
				this.WriteIfd(output, sub.Fields, out _);
				fields.Add((sub.PointerTag, 4, Longs((uint)subOffset), 1));
			}

			fields.Sort((a, b) => a.Tag.CompareTo(b.Tag));
			Align(output);
			int ifd = output.Count;
			this.Put32(output, pointer, (uint)ifd);
			this.WriteIfd(output, fields, out pointer);
		}

		if (this.LastNextOffset is uint next)
		{
			this.Put32(output, pointer, next);
		}

		return output.ToArray();
	}

	public static byte[] Shorts(params int[] values)
	{
		byte[] b = new byte[values.Length * 2];
		for (int i = 0; i < values.Length; i++)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(i * 2), (ushort)values[i]);
		}

		return b;
	}

	public static byte[] Longs(params uint[] values)
	{
		byte[] b = new byte[values.Length * 4];
		for (int i = 0; i < values.Length; i++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(i * 4), values[i]);
		}

		return b;
	}

	private static void Align(List<byte> output)
	{
		if ((output.Count & 1) != 0)
		{
			output.Add(0);
		}
	}

	private void Put32(List<byte> output, int position, uint value)
	{
		byte[] b = new byte[4];
		if (this.BigEndian)
		{
			BinaryPrimitives.WriteUInt32BigEndian(b, value);
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(b, value);
		}

		for (int i = 0; i < 4; i++)
		{
			output[position + i] = b[i];
		}
	}

	private void WriteIfd(List<byte> output, List<(int Tag, int Type, byte[] Value, int Count)> fields, out int nextPointer)
	{
		int start = output.Count;
		int cursor = start + 2 + (12 * fields.Count) + 4;
		var tail = new List<byte>();
		this.Add16(output, fields.Count);
		foreach (var f in fields)
		{
			byte[] value = this.FileOrder(f.Value, f.Type);
			this.Add16(output, f.Tag);
			this.Add16(output, f.Type);
			this.Add32(output, (uint)f.Count);
			if (value.Length <= 4)
			{
				byte[] inline = new byte[4];
				value.CopyTo(inline, 0);
				output.AddRange(inline);
			}
			else
			{
				this.Add32(output, (uint)(cursor + tail.Count));
				tail.AddRange(value);
				if ((tail.Count & 1) != 0)
				{
					tail.Add(0);
				}
			}
		}

		nextPointer = output.Count;
		output.AddRange(new byte[4]);
		output.AddRange(tail);
	}

	private byte[] FileOrder(byte[] value, int type)
	{
		int unit = type switch { 3 or 8 => 2, 4 or 9 or 5 or 10 or 11 => 4, 12 => 8, _ => 1 };
		byte[] copy = (byte[])value.Clone();
		if (this.BigEndian && unit > 1)
		{
			for (int i = 0; i + unit <= copy.Length; i += unit)
			{
				Array.Reverse(copy, i, unit);
			}
		}

		return copy;
	}

	private void Add16(List<byte> output, int value)
	{
		byte[] b = new byte[2];
		if (this.BigEndian)
		{
			BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)value);
		}
		else
		{
			BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)value);
		}

		output.AddRange(b);
	}

	private void Add32(List<byte> output, uint value)
	{
		byte[] b = new byte[4];
		if (this.BigEndian)
		{
			BinaryPrimitives.WriteUInt32BigEndian(b, value);
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(b, value);
		}

		output.AddRange(b);
	}

	public sealed class Page
	{
		public List<(int Tag, int Type, byte[] Value, int Count)> Fields { get; } = new();

		public List<byte[]> Chunks { get; } = new();

		public List<(int PointerTag, List<(int Tag, int Type, byte[] Value, int Count)> Fields)> SubIfds { get; } = new();

		public bool Tiled { get; set; }

		public bool WriteByteCounts { get; set; } = true;

		/// <summary>Adds SHORT values (little-endian input; the builder converts).</summary>
		public Page Short(int tag, params int[] values)
		{
			this.Fields.Add((tag, 3, Shorts(values), values.Length));
			return this;
		}

		public Page Long(int tag, params uint[] values)
		{
			this.Fields.Add((tag, 4, Longs(values), values.Length));
			return this;
		}

		public Page Rational(int tag, uint numerator, uint denominator)
		{
			this.Fields.Add((tag, 5, Longs(numerator, denominator), 1));
			return this;
		}

		public Page Raw(int tag, int type, byte[] value, int count)
		{
			this.Fields.Add((tag, type, value, count));
			return this;
		}

		public Page Ascii(int tag, string text)
		{
			byte[] value = System.Text.Encoding.ASCII.GetBytes(text + "\0");
			this.Fields.Add((tag, 2, value, value.Length));
			return this;
		}

		public Page Chunk(byte[] data)
		{
			this.Chunks.Add(data);
			return this;
		}

		/// <summary>Sets the usual fields of a strip image.</summary>
		public Page Basic(int width, int height, int bits, int samples, int photometric, int compression = 1, int rowsPerStrip = 0)
		{
			this.Long(256, (uint)width).Long(257, (uint)height);
			int[] b = new int[samples];
			Array.Fill(b, bits);
			this.Short(258, b).Short(259, compression).Short(262, photometric).Short(277, samples);
			this.Long(278, (uint)(rowsPerStrip == 0 ? height : rowsPerStrip));
			return this;
		}
	}
}
