// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Buffers.Binary;
using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Reads the ICC profile of a JPEG XL codestream, which is stored as commands that build the profile from predictions
/// and the bytes that differ from them (ISO/IEC 18181-1, annex E.4).
/// </summary>
internal sealed class JxlIccReader
{
	private const int HeaderSize = 128;
	private const int Contexts = 41;
	private const int MaxSize = 1 << 28;

	private static readonly string[] Tags = { "cprt", "wtpt", "bkpt", "rXYZ", "gXYZ", "bXYZ", "kXYZ", "rTRC", "gTRC", "bTRC", "kTRC", "chad", "desc", "chrm", "dmnd", "dmdd", "lumi" };
	private static readonly string[] Types = { "XYZ ", "desc", "text", "mluc", "para", "curv", "sf32", "gbd " };

	private readonly byte[] encoded;
	private readonly byte[] output;
	private readonly int commandsEnd;
	private int command;
	private int data;
	private int size;

	private JxlIccReader(byte[] encoded, CodecLimits limits)
	{
		this.encoded = encoded;
		uint outputSize = this.ReadVarInt(encoded.Length);
		uint commandsSize = this.ReadVarInt(encoded.Length);
		if (commandsSize > encoded.Length - this.command || outputSize > Math.Min(MaxSize, limits.MaxTotalBytes) || (long)outputSize + 65536 < encoded.Length)
		{
			throw Invalid();
		}

		this.commandsEnd = this.command + (int)commandsSize;
		this.data = this.commandsEnd;
		this.output = new byte[outputSize];
	}

	/// <summary>Reads the profile.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The profile.</returns>
	public static byte[] Read(JxlBitReader reader, CodecLimits limits)
	{
		ulong length = reader.ReadU64();
		if (length > MaxSize)
		{
			throw Invalid();
		}

		JxlSymbolReader symbols = new(JxlEntropyCode.Read(reader, Contexts), reader);

		// The buffer grows with what was read, so that a damaged length doesn't allocate much.
		byte[] encoded = new byte[Math.Min((int)length, 65536)];
		for (int i = 0; i < (int)length; i++)
		{
			if (i == encoded.Length)
			{
				reader.CheckEnd();
				Array.Resize(ref encoded, (int)Math.Min((long)length, encoded.Length * 2L));
			}

			int context = i <= HeaderSize ? 0 : 1 + KindOfPrevious(encoded[i - 1]) + (KindOfSecondPrevious(encoded[i - 2]) * 8);
			encoded[i] = (byte)symbols.ReadUint(context);
		}

		symbols.CheckFinalState();
		return new JxlIccReader(encoded, limits).Decode();
	}

	private static InvalidDataException Invalid() => new("The ICC profile of the JPEG XL image is invalid.");

	private static int KindOfPrevious(byte value) => value switch
	{
		(>= (byte)'a' and <= (byte)'z') or (>= (byte)'A' and <= (byte)'Z') => 0,
		(>= (byte)'0' and <= (byte)'9') or (byte)'.' or (byte)',' => 1,
		0 => 2,
		1 => 3,
		< 16 => 4,
		255 => 6,
		> 240 => 5,
		_ => 7,
	};

	private static int KindOfSecondPrevious(byte value) => value switch
	{
		(>= (byte)'a' and <= (byte)'z') or (>= (byte)'A' and <= (byte)'Z') => 0,
		(>= (byte)'0' and <= (byte)'9') or (byte)'.' or (byte)',' => 1,
		< 16 => 2,
		> 240 => 3,
		_ => 4,
	};

	private static byte[] Shuffle(ReadOnlySpan<byte> data, int width)
	{
		int height = (data.Length + width - 1) / width;
		byte[] result = new byte[data.Length];
		int start = 0;
		int from = 0;
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = data[from];
			from += height;
			if (from >= data.Length)
			{
				from = ++start;
			}
		}

		return result;
	}

	private static uint Predict(uint p1, uint p2, uint p3, int order) => order switch
	{
		0 => p1,
		1 => (2 * p1) - p2,
		_ => (3 * p1) - (3 * p2) + p3,
	};

	private byte[] Decode()
	{
		this.DecodeHeader();
		if (this.size < this.output.Length)
		{
			this.DecodeTags();
			while (this.command < this.commandsEnd)
			{
				this.DecodeCommand();
			}
		}

		return this.command == this.commandsEnd && this.data == this.encoded.Length && this.size == this.output.Length ? this.output : throw Invalid();
	}

	private void DecodeHeader()
	{
		byte[] header = new byte[HeaderSize];
		BinaryPrimitives.WriteInt32BigEndian(header, this.output.Length);
		header[8] = 4;
		"mntrRGB XYZ "u8.CopyTo(header.AsSpan(12));
		"acsp"u8.CopyTo(header.AsSpan(36));
		header[70] = 246;
		header[71] = 214;
		header[73] = 1;
		header[78] = 211;
		header[79] = 45;
		for (int i = 0; i < Math.Min(HeaderSize, this.output.Length); i++)
		{
			switch (i)
			{
				case 8:
					this.output.AsSpan(4, 4).CopyTo(header.AsSpan(80));
					break;
				case 41 when this.output[40] == 'A':
					"PPL"u8.CopyTo(header.AsSpan(41));
					break;
				case 41 when this.output[40] == 'M':
					"SFT"u8.CopyTo(header.AsSpan(41));
					break;
				case 42 when this.output[40] == 'S' && this.output[41] == 'G':
					"I "u8.CopyTo(header.AsSpan(42));
					break;
				case 42 when this.output[40] == 'S' && this.output[41] == 'U':
					"NW"u8.CopyTo(header.AsSpan(42));
					break;
			}

			this.Append((byte)(this.ReadData() + header[i]));
		}
	}

	private void DecodeTags()
	{
		uint count = this.ReadVarInt(this.commandsEnd);
		if (count == 0)
		{
			return;
		}

		count--;
		this.Append(count);
		uint previousStart = checked(HeaderSize + (count * 12));
		uint previousSize = 0;
		while (this.command < this.commandsEnd)
		{
			byte code = this.encoded[this.command++];
			int tagCode = code & 63;
			if (tagCode == 0)
			{
				return;
			}

			if (tagCode - 4 >= Tags.Length)
			{
				throw Invalid();
			}

			string? tag = tagCode switch
			{
				1 => null,
				2 => "rTRC",
				3 => "rXYZ",
				_ => Tags[tagCode - 4],
			};

			int tagAt = this.size;
			if (tag is null)
			{
				for (int i = 0; i < 4; i++)
				{
					this.Append(this.ReadData());
				}

				tag = global::System.Text.Encoding.ASCII.GetString(this.output, tagAt, 4);
			}
			else
			{
				this.Append(tag);
			}

			uint start = (code & 64) != 0 ? this.ReadVarInt(this.commandsEnd) : checked(previousStart + previousSize);
			uint length = (code & 128) != 0 ? this.ReadVarInt(this.commandsEnd) : tag is "rXYZ" or "gXYZ" or "bXYZ" or "kXYZ" or "wtpt" or "bkpt" or "lumi" ? 20 : previousSize;
			this.Append(start);
			this.Append(length);
			previousStart = start;
			previousSize = length;
			if (tagCode == 2)
			{
				this.AppendTag("gTRC", start, length);
				this.AppendTag("bTRC", start, length);
			}
			else if (tagCode == 3)
			{
				this.AppendTag("gXYZ", checked(start + length), length);
				this.AppendTag("bXYZ", checked(start + (length * 2)), length);
			}
		}
	}

	private void DecodeCommand()
	{
		int code = this.encoded[this.command++];
		switch (code)
		{
			case 1:
				this.Append(this.ReadData(this.ReadVarInt(this.commandsEnd)));
				break;
			case 2:
				this.Append(Shuffle(this.ReadData(this.ReadVarInt(this.commandsEnd)), 2));
				break;
			case 3:
				this.Append(Shuffle(this.ReadData(this.ReadVarInt(this.commandsEnd)), 4));
				break;
			case 4:
				this.DecodePredicted();
				break;
			case 10:
				this.Append("XYZ ");
				this.Append(0u);
				this.Append(this.ReadData(12));
				break;
			case >= 16 and < 24:
				this.Append(Types[code - 16]);
				this.Append(0u);
				break;
			default:
				throw Invalid();
		}
	}

	private void DecodePredicted()
	{
		if (this.command >= this.commandsEnd)
		{
			throw Invalid();
		}

		int flags = this.encoded[this.command++];
		int width = (flags & 3) + 1;
		int order = (flags >> 2) & 3;
		uint stride = (flags & 16) != 0 ? this.ReadVarInt(this.commandsEnd) : (uint)width;
		if (width == 3 || order == 3 || stride < width || this.size == 0 || (uint)(this.size - 1) >> 2 < stride)
		{
			throw Invalid();
		}

		byte[] differences = Shuffle(this.ReadData(this.ReadVarInt(this.commandsEnd)), width);
		int step = (int)stride;
		for (int i = 0; i < differences.Length; i++)
		{
			// The predicted number is big-endian and starts at the multiple of the width.
			int at = this.size - (i % width);
			uint prediction = Predict(this.Number(at - step, width), this.Number(at - (step * 2), width), this.Number(at - (step * 3), width), order);
			this.Append((byte)((prediction >> (8 * (width - 1 - (i % width)))) + differences[i]));
		}
	}

	private uint Number(int at, int width)
	{
		uint value = 0;
		for (int i = 0; i < width; i++)
		{
			value = (value << 8) | this.output[at + i];
		}

		return value;
	}

	private uint ReadVarInt(int end)
	{
		ulong value = 0;
		for (int i = 0; i < 10; i++)
		{
			if (this.command >= end)
			{
				throw Invalid();
			}

			byte b = this.encoded[this.command++];
			value |= (ulong)(b & 0x7F) << (7 * i);
			if ((b & 0x80) == 0)
			{
				return value <= uint.MaxValue ? (uint)value : throw Invalid();
			}
		}

		throw Invalid();
	}

	private byte ReadData() => this.data < this.encoded.Length ? this.encoded[this.data++] : throw Invalid();

	private ReadOnlySpan<byte> ReadData(uint length)
	{
		if (length > this.encoded.Length - this.data)
		{
			throw Invalid();
		}

		ReadOnlySpan<byte> result = this.encoded.AsSpan(this.data, (int)length);
		this.data += (int)length;
		return result;
	}

	private void Append(byte value)
	{
		if (this.size >= this.output.Length)
		{
			throw Invalid();
		}

		this.output[this.size++] = value;
	}

	private void Append(ReadOnlySpan<byte> values)
	{
		if (values.Length > this.output.Length - this.size)
		{
			throw Invalid();
		}

		values.CopyTo(this.output.AsSpan(this.size));
		this.size += values.Length;
	}

	private void Append(uint value)
	{
		Span<byte> bytes = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
		this.Append(bytes);
	}

	private void Append(string tag)
	{
		foreach (char c in tag)
		{
			this.Append((byte)c);
		}
	}

	private void AppendTag(string tag, uint start, uint length)
	{
		this.Append(tag);
		this.Append(start);
		this.Append(length);
	}
}
