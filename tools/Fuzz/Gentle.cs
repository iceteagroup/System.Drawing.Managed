// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace SystemDrawingManaged.Fuzz;

/// <summary>
/// The gentle kind of damage: one small change, behind the header, that leaves the file whole enough for the decoder to go
/// on. <see cref="Mutate"/>'s other kind mostly ends at the first check of the header.
/// </summary>
internal static class Gentle
{
	private static readonly string[] s_numbers =
	{
		"0", "-1", "1", "2", "-0.5", "0.0001", "1e-30", "1e30", "-1e30", "255", "256", "65535", "65536", "99999999", "2147483647", "-2147483648", "4294967296", "NaN",
	};

	/// <summary>Changes one thing in the file. The same seed always changes the same thing.</summary>
	public static byte[] Change(byte[] source, string extension, int seed)
	{
		var random = new Random(unchecked((seed * 486187739) + source.Length + 1));
		byte[] data = (byte[])source.Clone();
		switch (extension.ToLowerInvariant())
		{
			case ".svg":
				return ChangeText(data, 0, data.Length, random);

			case ".pdf":
				// The parts between the binary streams are text, and so are the seeds' own page contents.
				if (random.Next(5) != 0)
				{
					return ChangeText(data, 8, data.Length, random);
				}

				ChangeBinary(data, 8, data.Length, random);
				return data;

			case ".png":
				ChangePng(data, random);
				return data;

			default:
				ChangeBinary(data, Math.Min(64, data.Length / 4), data.Length, random);
				return data;
		}
	}

	private static void ChangeBinary(byte[] data, int start, int end, Random random)
	{
		if (end - start < 1)
		{
			return;
		}

		int at = random.Next(start, end);
		int size = 1 << random.Next(3);
		if (random.Next(2) == 0)
		{
			// Fields of two and four bytes mostly start at a multiple of their size.
			at -= at % size;
		}

		at = Math.Max(start, Math.Min(at, end - size));
		if (at < 0 || at + size > data.Length || at < start)
		{
			size = 1;
			at = start;
		}

		Span<byte> field = data.AsSpan(at, size);
		bool little = random.Next(2) == 0;
		uint value = size switch
		{
			1 => field[0],
			2 => little ? BinaryPrimitives.ReadUInt16LittleEndian(field) : BinaryPrimitives.ReadUInt16BigEndian(field),
			_ => little ? BinaryPrimitives.ReadUInt32LittleEndian(field) : BinaryPrimitives.ReadUInt32BigEndian(field),
		};
		uint high = 1u << ((size * 8) - 1);
		value = random.Next(9) switch
		{
			0 => value + 1,
			1 => value - 1,
			2 => 0,
			3 => uint.MaxValue,
			4 => high,
			5 => high - 1,
			6 => value * 2,
			7 => (uint)random.NextInt64(1L << 32),
			_ => value ^ (1u << random.Next(size * 8)),
		};
		for (int i = 0; i < size; i++)
		{
			field[little ? i : size - 1 - i] = (byte)(value >> (i * 8));
		}
	}

	/// <summary>Changes the data of one chunk and repairs its checksum, so that the chunk is read.</summary>
	private static void ChangePng(byte[] data, Random random)
	{
		var chunks = new List<(int Start, int Length)>();
		for (int at = 8; at + 12 <= data.Length;)
		{
			uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));
			if (length > data.Length - at - 12)
			{
				break;
			}

			if (length > 0)
			{
				chunks.Add((at + 8, (int)length));
			}

			at += (int)length + 12;
		}

		if (chunks.Count == 0)
		{
			ChangeBinary(data, 0, data.Length, random);
			return;
		}

		(int start, int size) = chunks[random.Next(chunks.Count)];
		ChangeBinary(data, start, start + size, random);
		BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(start + size), Crc(data.AsSpan(start - 4, size + 4)));
	}

	/// <summary>Replaces a number, or swaps, repeats or removes a word.</summary>
	private static byte[] ChangeText(byte[] data, int start, int end, Random random)
	{
		// Latin-1 keeps every byte as it is, also those of a compressed stream in between.
		string text = Encoding.Latin1.GetString(data);
		for (int attempt = 0; attempt < 200; attempt++)
		{
			(int at, int length) = Word(text, random.Next(start, end));
			if (length == 0 || at < start || at + length > end)
			{
				continue;
			}

			bool number = double.TryParse(text.AsSpan(at, length), NumberStyles.Float, CultureInfo.InvariantCulture, out _);
			int kind = random.Next(8);
			if (number && kind < 5)
			{
				return Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), s_numbers[random.Next(s_numbers.Length)], text.AsSpan(at + length)));
			}

			switch (kind)
			{
				case 5:
					return Encoding.Latin1.GetBytes(text.Remove(at, length));
				case 6:
					return Encoding.Latin1.GetBytes(text.Insert(at, string.Concat(text.AsSpan(at, length), " ")));
				case 7:
					(int other, int otherLength) = Word(text, random.Next(start, end));
					if (otherLength > 0)
					{
						return Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), text.AsSpan(other, otherLength), text.AsSpan(at + length)));
					}

					break;
			}
		}

		return data;
	}

	/// <summary>The word (letters, digits, signs) around a position; empty when there is none, or no end within 40 characters.</summary>
	private static (int Start, int Length) Word(string text, int at)
	{
		static bool Part(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '#';
		int start = at, end = at;
		while (start > 0 && at - start < 40 && Part(text[start - 1]))
		{
			start--;
		}

		while (end < text.Length && end - at < 40 && Part(text[end]))
		{
			end++;
		}

		return (start, end - start);
	}

	private static uint Crc(ReadOnlySpan<byte> data)
	{
		uint crc = uint.MaxValue;
		foreach (byte b in data)
		{
			crc ^= b;
			for (int i = 0; i < 8; i++)
			{
				crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320);
			}
		}

		return ~crc;
	}
}
