// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>
/// The sequence and picture parameter sets of an H.264 stream, which an MP4 file keeps in its headers, and the conversion
/// of the encoder's output to the samples of an MP4 file.
/// </summary>
/// <remarks>Written from ITU-T H.264, 7.3.1, 7.4.1 and Annex B (NAL units and the byte stream format), and from the AVC file format
/// of ISO/IEC 14496-15: 5.3.3.1 (the decoder configuration record 'avcC') and samples of NAL units with a length of four bytes.</remarks>
internal sealed class ParameterSets
{
	private const int IdrSlice = 5;
	private const int Sequence = 7;
	private const int Picture = 8;
	private const int Delimiter = 9;

	private readonly List<byte[]> sequences = new();
	private readonly List<byte[]> pictures = new();

	/// <summary>Gets a value indicating whether the stream can be decoded: it has a set of each kind.</summary>
	public bool Complete => this.sequences.Count > 0 && this.pictures.Count > 0;

	/// <summary>Adds a parameter set, unless it is known.</summary>
	/// <param name="unit">The NAL unit, without a start code.</param>
	public void Add(ReadOnlySpan<byte> unit)
	{
		int type = unit.Length > 0 ? unit[0] & 0x1F : 0;
		List<byte[]>? list = type switch { Sequence => this.sequences, Picture => this.pictures, _ => null };
		if (list == null || (type == Sequence && unit.Length < 4))
		{
			return;
		}

		foreach (byte[] known in list)
		{
			if (unit.SequenceEqual(known))
			{
				return;
			}
		}

		list.Add(unit.ToArray());
	}

	/// <summary>Converts a picture in the byte stream format, with start codes, to a sample. Its parameter sets are added here.</summary>
	/// <param name="stream">The byte stream of one picture.</param>
	/// <returns>The sample: NAL units with their lengths in front; empty when there is no picture in the stream.</returns>
	public H264Picture FromByteStream(ReadOnlySpan<byte> stream)
	{
		var units = new List<(int Start, int Length)>();
		int total = 0;
		int start = NextStartCode(stream, 0, out int code);
		while (start < stream.Length)
		{
			int first = start + code;
			int end = NextStartCode(stream, first, out code);

			// Zero bytes after a NAL unit belong to the byte stream: the unit ends with its stop bit.
			int last = end;
			while (last > first && stream[last - 1] == 0)
			{
				last--;
			}

			if (last > first)
			{
				int type = stream[first] & 0x1F;
				if (type is Sequence or Picture)
				{
					this.Add(stream.Slice(first, last - first));
				}
				else if (type != Delimiter)
				{
					units.Add((first, last - first));
					total += 4 + last - first;
				}
			}

			start = end;
		}

		byte[] sample = new byte[total];
		int position = 0;
		bool key = false;
		foreach ((int from, int length) in units)
		{
			sample[position] = (byte)(length >> 24);
			sample[position + 1] = (byte)(length >> 16);
			sample[position + 2] = (byte)(length >> 8);
			sample[position + 3] = (byte)length;
			stream.Slice(from, length).CopyTo(sample.AsSpan(position + 4));
			position += 4 + length;
			key |= (stream[from] & 0x1F) == IdrSlice;
		}

		return new H264Picture(sample, key);
	}

	/// <summary>Reads whether a sample, NAL units with a length of four bytes, is a picture that decoding can start at.</summary>
	/// <param name="sample">The sample.</param>
	/// <returns>Whether it holds an IDR slice.</returns>
	public static bool IsKey(ReadOnlySpan<byte> sample)
	{
		int position = 0;
		while (position + 4 < sample.Length)
		{
			if ((sample[position + 4] & 0x1F) == IdrSlice)
			{
				return true;
			}

			int length = (sample[position] << 24) | (sample[position + 1] << 16) | (sample[position + 2] << 8) | sample[position + 3];
			if (length < 0 || length > sample.Length - position - 4)
			{
				return false;
			}

			position += 4 + length;
		}

		return false;
	}

	/// <summary>Writes the decoder configuration box, 'avcC'.</summary>
	/// <param name="box">The writer.</param>
	public void Write(BoxWriter box)
	{
		byte[] first = this.sequences[0];
		box.Begin("avcC");
		box.Byte(1);
		box.Byte(first[1]);
		box.Byte(first[2]);
		box.Byte(first[3]);
		box.Byte(0xFF);
		box.Byte(0xE0 | this.sequences.Count);
		foreach (byte[] set in this.sequences)
		{
			box.UInt16(set.Length);
			box.Bytes(set);
		}

		box.Byte(this.pictures.Count);
		foreach (byte[] set in this.pictures)
		{
			box.UInt16(set.Length);
			box.Bytes(set);
		}

		if (first[1] is 100 or 110 or 122 or 144)
		{
			// The High profiles: 4:2:0 color of 8 bits, no extensions of the sequence parameter set.
			box.Byte(0xFC | 1);
			box.Byte(0xF8);
			box.Byte(0xF8);
			box.Byte(0);
		}

		box.End();
	}

	private static int NextStartCode(ReadOnlySpan<byte> stream, int from, out int length)
	{
		length = 3;
		for (int i = from; i + 2 < stream.Length; i++)
		{
			if (stream[i + 2] > 1)
			{
				i += 2;
			}
			else if (stream[i] == 0 && stream[i + 1] == 0 && stream[i + 2] == 1)
			{
				return i;
			}
		}

		return stream.Length;
	}
}
