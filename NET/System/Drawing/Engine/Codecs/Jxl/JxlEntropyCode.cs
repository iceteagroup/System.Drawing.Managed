// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The entropy code of a JPEG XL section: the map from contexts to clusters and, per cluster, an ANS distribution or a
/// prefix code and how its tokens make up integers, with the optional LZ77 copies (ISO/IEC 18181-1, annex C).
/// </summary>
/// <remarks>A code is read once and shared by the readers of all groups, see <see cref="JxlSymbolReader"/>.</remarks>
internal sealed class JxlEntropyCode
{
	/// <summary>The number of bits of an ANS table position.</summary>
	public const int AnsBits = 12;

	/// <summary>The number of bits the first level of a prefix code table resolves.</summary>
	public const int PrefixRootBits = 8;

	private const int MaxPrefixBits = 15;
	private const int MaxClusters = 256;

	private static readonly byte[] HistogramCodeLengths = { 3, 7, 3, 4, 3, 3, 3, 4, 3, 4, 3, 4, 3, 3, 3, 4, 3, 5, 3, 4, 3, 3, 3, 4, 3, 4, 3, 4, 3, 3, 3, 4, 3, 6, 3, 4, 3, 3, 3, 4, 3, 4, 3, 4, 3, 3, 3, 4, 3, 5, 3, 4, 3, 3, 3, 4, 3, 4, 3, 4, 3, 3, 3, 4 };
	private static readonly byte[] HistogramCodeValues = { 10, 12, 7, 3, 6, 8, 9, 5, 10, 4, 7, 1, 6, 8, 9, 2, 10, 0, 7, 3, 6, 8, 9, 5, 10, 4, 7, 1, 6, 8, 9, 2, 10, 11, 7, 3, 6, 8, 9, 5, 10, 4, 7, 1, 6, 8, 9, 2, 10, 0, 7, 3, 6, 8, 9, 5, 10, 4, 7, 1, 6, 8, 9, 2 };
	private static readonly byte[] CodeLengthOrder = { 1, 2, 3, 4, 0, 5, 17, 6, 16, 7, 8, 9, 10, 11, 12, 13, 14, 15 };
	private static readonly byte[] CodeLengthLengths = { 2, 2, 2, 3, 2, 2, 2, 4, 2, 2, 2, 3, 2, 2, 2, 4 };
	private static readonly byte[] CodeLengthValues = { 0, 4, 3, 2, 0, 4, 3, 1, 0, 4, 3, 2, 0, 4, 3, 5 };

	private JxlEntropyCode(byte[] contextMap)
	{
		this.ContextMap = contextMap;
	}

	/// <summary>Gets the cluster of each context; with LZ77 the last entry is the cluster of the distances.</summary>
	public byte[] ContextMap { get; }

	/// <summary>Gets a value indicating whether the code uses prefix codes, not ANS.</summary>
	public bool UsePrefixCode { get; private set; }

	/// <summary>Gets the number of bits of an ANS symbol.</summary>
	public int LogAlphabetSize { get; private set; }

	/// <summary>
	/// Gets the ANS alias tables of all clusters, one after the other: per entry the cutoff (bits 0 to 7), the symbol
	/// above it (8 to 15), the frequency below it (16 to 31), the offset (32 to 47) and frequency (48 to 63) above it.
	/// </summary>
	public ulong[] AliasTables { get; private set; } = Array.Empty<ulong>();

	/// <summary>Gets the prefix code tables of all clusters: per entry the number of bits (bits 0 to 7) and the value (from bit 8).</summary>
	public uint[] PrefixTables { get; private set; } = Array.Empty<uint>();

	/// <summary>Gets the start of each cluster's table in <see cref="PrefixTables"/>.</summary>
	public int[] PrefixOffsets { get; private set; } = Array.Empty<int>();

	/// <summary>Gets how the tokens of each cluster make up integers.</summary>
	public HybridUint[] Configs { get; private set; } = Array.Empty<HybridUint>();

	/// <summary>Gets a value indicating whether the code has LZ77 copies.</summary>
	public bool UseLz77 { get; private set; }

	/// <summary>Gets the first token that stands for a copy.</summary>
	public uint Lz77MinSymbol { get; private set; } = uint.MaxValue;

	/// <summary>Gets the length of the shortest copy.</summary>
	public uint Lz77MinLength { get; private set; }

	/// <summary>Gets how the tokens of copies make up lengths.</summary>
	public HybridUint Lz77LengthConfig { get; private set; }

	/// <summary>Reads an entropy code.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="contexts">The number of contexts.</param>
	/// <param name="allowLz77">Whether the code may have LZ77 copies.</param>
	/// <returns>The code.</returns>
	public static JxlEntropyCode Read(JxlBitReader reader, int contexts, bool allowLz77 = true)
	{
		bool lz77 = reader.ReadBool();
		uint minSymbol = uint.MaxValue;
		uint minLength = 0;
		HybridUint lengthConfig = default;
		if (lz77)
		{
			minSymbol = reader.ReadU32(224, 0, 512, 0, 4096, 0, 8, 15);
			minLength = reader.ReadU32(3, 0, 4, 0, 5, 2, 9, 8);
			lengthConfig = ReadConfig(reader, 8);
			contexts++;
			if (!allowLz77)
			{
				throw new InvalidDataException("A JPEG XL context map uses LZ77 where it isn't allowed.");
			}
		}

		byte[] map = new byte[contexts];
		int clusters = contexts > 1 ? ReadContextMap(reader, map) : 1;
		JxlEntropyCode code = new(map)
		{
			UseLz77 = lz77,
			Lz77MinSymbol = minSymbol,
			Lz77MinLength = minLength,
			Lz77LengthConfig = lengthConfig,
			UsePrefixCode = reader.ReadBool(),
		};

		code.LogAlphabetSize = code.UsePrefixCode ? MaxPrefixBits : (int)reader.ReadBits(2) + 5;
		code.Configs = new HybridUint[clusters];
		for (int i = 0; i < clusters; i++)
		{
			code.Configs[i] = ReadConfig(reader, code.LogAlphabetSize);
		}

		if (code.UsePrefixCode)
		{
			code.ReadPrefixCodes(reader, clusters);
		}
		else
		{
			code.AliasTables = new ulong[clusters << code.LogAlphabetSize];
			for (int i = 0; i < clusters; i++)
			{
				BuildAliasTable(ReadHistogram(reader, 1 << code.LogAlphabetSize), code.LogAlphabetSize, code.AliasTables.AsSpan(i << code.LogAlphabetSize, 1 << code.LogAlphabetSize));
			}
		}

		reader.CheckEnd();
		return code;
	}

	/// <summary>Reads a map from contexts to clusters.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="map">Receives the cluster of each context.</param>
	/// <returns>The number of clusters.</returns>
	public static int ReadContextMap(JxlBitReader reader, byte[] map)
	{
		if (reader.ReadBool())
		{
			int bits = (int)reader.ReadBits(2);
			for (int i = 0; i < map.Length; i++)
			{
				map[i] = (byte)reader.ReadBits(bits);
			}
		}
		else
		{
			bool moveToFront = reader.ReadBool();
			JxlEntropyCode code = Read(reader, 1, map.Length > 2);
			JxlSymbolReader symbols = new(code, reader);
			for (int i = 0; i < map.Length; i++)
			{
				uint cluster = symbols.ReadUint(0);
				if (cluster >= MaxClusters)
				{
					throw new InvalidDataException("A JPEG XL context map is invalid.");
				}

				map[i] = (byte)cluster;
			}

			symbols.CheckFinalState();
			if (moveToFront)
			{
				InvertMoveToFront(map);
			}
		}

		int clusters = 0;
		bool[] used = new bool[MaxClusters];
		foreach (byte cluster in map)
		{
			used[cluster] = true;
			clusters = Math.Max(clusters, cluster + 1);
		}

		if (used.AsSpan(0, clusters).IndexOf(false) >= 0)
		{
			throw new InvalidDataException("A JPEG XL context map is incomplete.");
		}

		return clusters;
	}

	/// <summary>Returns the number of bits needed for values below a count.</summary>
	/// <param name="value">The count, at least 1.</param>
	/// <returns>The base-2 logarithm, rounded up.</returns>
	public static int CeilLog2(uint value)
	{
		int bits = 0;
		while (bits < 32 && (1UL << bits) < value)
		{
			bits++;
		}

		return bits;
	}

	/// <summary>Returns the position of a value's highest bit.</summary>
	/// <param name="value">The value, at least 1.</param>
	/// <returns>The base-2 logarithm, rounded down.</returns>
	public static int FloorLog2(uint value)
	{
		int bits = 0;
		while ((value >>= 1) != 0)
		{
			bits++;
		}

		return bits;
	}

	private static HybridUint ReadConfig(JxlBitReader reader, int logAlphabetSize)
	{
		int split = (int)reader.ReadBits(CeilLog2((uint)logAlphabetSize + 1));
		int msb = 0;
		int lsb = 0;
		if (split != logAlphabetSize)
		{
			msb = (int)reader.ReadBits(CeilLog2((uint)split + 1));
			if (msb <= split)
			{
				lsb = (int)reader.ReadBits(CeilLog2((uint)(split - msb) + 1));
			}
		}

		return split <= logAlphabetSize && msb + lsb <= split ? new HybridUint(split, msb, lsb) : throw new InvalidDataException("A JPEG XL integer configuration is invalid.");
	}

	private static void InvertMoveToFront(byte[] values)
	{
		byte[] front = new byte[MaxClusters];
		for (int i = 0; i < front.Length; i++)
		{
			front[i] = (byte)i;
		}

		for (int i = 0; i < values.Length; i++)
		{
			int index = values[i];
			byte value = front[index];
			values[i] = value;
			Array.Copy(front, 0, front, 1, index);
			front[0] = value;
		}
	}

	private static int ReadVarLenUint8(JxlBitReader reader)
	{
		if (!reader.ReadBool())
		{
			return 0;
		}

		int bits = (int)reader.ReadBits(3);
		return (1 << bits) + (int)reader.ReadBits(bits);
	}

	private static int ReadVarLenUint16(JxlBitReader reader)
	{
		if (!reader.ReadBool())
		{
			return 0;
		}

		int bits = (int)reader.ReadBits(4);
		return (1 << bits) + (int)reader.ReadBits(bits);
	}

	private static int[] ReadHistogram(JxlBitReader reader, int maxSize)
	{
		const int Range = 1 << AnsBits;
		int[] counts;
		if (reader.ReadBool())
		{
			bool two = reader.ReadBool();
			int first = ReadVarLenUint8(reader);
			int second = two ? ReadVarLenUint8(reader) : first;
			counts = new int[Math.Max(first, second) + 1];
			counts[first] = Range;
			if (two)
			{
				if (first == second)
				{
					throw new InvalidDataException("A JPEG XL histogram is invalid.");
				}

				counts[first] = (int)reader.ReadBits(AnsBits);
				counts[second] = Range - counts[first];
			}
		}
		else if (reader.ReadBool())
		{
			counts = new int[ReadVarLenUint8(reader) + 1];
			for (int i = 0; i < counts.Length; i++)
			{
				counts[i] = (Range / counts.Length) + (i < Range % counts.Length ? 1 : 0);
			}
		}
		else
		{
			counts = ReadGeneralHistogram(reader);
		}

		return counts.Length <= maxSize ? counts : throw new InvalidDataException("A JPEG XL histogram has too many symbols.");
	}

	private static int[] ReadGeneralHistogram(JxlBitReader reader)
	{
		int log = 0;
		while (log < 3 && reader.ReadBool())
		{
			log++;
		}

		int shift = (int)(reader.ReadBits(log) | (1u << log)) - 1;
		if (shift > AnsBits + 1)
		{
			throw new InvalidDataException("A JPEG XL histogram is invalid.");
		}

		int length = ReadVarLenUint8(reader) + 3;
		int[] counts = new int[length];
		int[] logs = new int[length];
		int[] same = new int[length];
		int omitLog = -1;
		int omit = -1;
		for (int i = 0; i < length; i++)
		{
			reader.Refill();
			int index = (int)reader.Peek(7);
			int value = HistogramCodeValues[index & 63];
			int bits = HistogramCodeLengths[index & 63];
			if ((index & 63) == 1)
			{
				// The only two codes of 7 bits.
				value = index == 1 ? 12 : 13;
			}

			reader.Consume(bits);
			logs[i] = value - 1;
			if (value - 1 == AnsBits)
			{
				int run = ReadVarLenUint8(reader);
				same[i] = run + 5;
				i += run + 3;
			}
			else if (value - 1 > omitLog)
			{
				omitLog = value - 1;
				omit = i;
			}
		}

		if (omit < 0 || (omit + 1 < length && logs[omit + 1] == AnsBits))
		{
			throw new InvalidDataException("A JPEG XL histogram is invalid.");
		}

		int previous = 0;
		int remaining = 0;
		int total = 0;
		for (int i = 0; i < length; i++)
		{
			if (same[i] != 0)
			{
				remaining = same[i] - 1;
				previous = i > 0 ? counts[i - 1] : 0;
			}

			if (remaining > 0)
			{
				counts[i] = previous;
				remaining--;
			}
			else
			{
				int code = logs[i];
				if (i == omit || code < 0)
				{
					continue;
				}

				counts[i] = 1 << code;
				if (shift != 0 && code != 0)
				{
					int bits = Math.Max(0, Math.Min(code, shift - ((AnsBits - code) >> 1)));
					counts[i] += (int)reader.ReadBits(bits) << (code - bits);
				}
			}

			total += counts[i];
		}

		counts[omit] = (1 << AnsBits) - total;
		return counts[omit] > 0 ? counts : throw new InvalidDataException("A JPEG XL histogram is invalid.");
	}

	private static void BuildAliasTable(int[] histogram, int logSize, Span<ulong> table)
	{
		const int Range = 1 << AnsBits;
		int entrySize = Range >> logSize;
		int single = Array.IndexOf(histogram, Range);
		if (single >= 0)
		{
			// The state doesn't change when the only symbol is decoded.
			for (int i = 0; i < table.Length; i++)
			{
				table[i] = Pack(0, single, 0, entrySize * i, Range);
			}

			return;
		}

		int[] cutoffs = new int[table.Length];
		int[] right = new int[table.Length];
		int[] offsets = new int[table.Length];
		Stack<int> underfull = new();
		Stack<int> overfull = new();
		for (int i = 0; i < table.Length; i++)
		{
			cutoffs[i] = i < histogram.Length ? histogram[i] : 0;
			if (cutoffs[i] > entrySize)
			{
				overfull.Push(i);
			}
			else if (cutoffs[i] < entrySize)
			{
				underfull.Push(i);
			}
		}

		while (overfull.Count > 0)
		{
			int over = overfull.Pop();
			int under = underfull.Pop();
			cutoffs[over] -= entrySize - cutoffs[under];
			right[under] = over;
			offsets[under] = cutoffs[over];
			if (cutoffs[over] < entrySize)
			{
				underfull.Push(over);
			}
			else if (cutoffs[over] > entrySize)
			{
				overfull.Push(over);
			}
		}

		for (int i = 0; i < table.Length; i++)
		{
			if (cutoffs[i] == entrySize)
			{
				right[i] = i;
				offsets[i] = 0;
				cutoffs[i] = 0;
			}
			else
			{
				offsets[i] -= cutoffs[i];
			}

			table[i] = Pack(cutoffs[i], right[i], i < histogram.Length ? histogram[i] : 0, offsets[i], right[i] < histogram.Length ? histogram[right[i]] : 0);
		}
	}

	private static ulong Pack(int cutoff, int right, int frequencyBelow, int offset, int frequencyAbove) =>
		(uint)cutoff | ((ulong)right << 8) | ((ulong)frequencyBelow << 16) | ((ulong)offset << 32) | ((ulong)frequencyAbove << 48);

	private static uint Entry(int bits, int value) => (uint)bits | ((uint)value << 8);

	private static uint[] ReadPrefixCode(JxlBitReader reader, int alphabetSize)
	{
		if (alphabetSize == 1)
		{
			return new uint[1 << PrefixRootBits];
		}

		int skip = (int)reader.ReadBits(2);
		if (skip == 1)
		{
			return ReadSimplePrefixCode(reader, alphabetSize);
		}

		byte[] lengthLengths = new byte[CodeLengthOrder.Length];
		int space = 32;
		int codes = 0;
		for (int i = skip; i < CodeLengthOrder.Length && space > 0; i++)
		{
			reader.Refill();
			int index = (int)reader.Peek(4);
			reader.Consume(CodeLengthLengths[index]);
			byte length = CodeLengthValues[index];
			lengthLengths[CodeLengthOrder[i]] = length;
			if (length != 0)
			{
				space -= 32 >> length;
				codes++;
			}
		}

		if (codes != 1 && space != 0)
		{
			throw new InvalidDataException("A JPEG XL prefix code is invalid.");
		}

		return BuildPrefixTable(ReadCodeLengths(reader, lengthLengths, alphabetSize), PrefixRootBits);
	}

	private static byte[] ReadCodeLengths(JxlBitReader reader, byte[] lengthLengths, int alphabetSize)
	{
		uint[] table = BuildPrefixTable(lengthLengths, 5);
		byte[] lengths = new byte[alphabetSize];
		int symbol = 0;
		int previous = 8;
		int repeat = 0;
		int repeated = 0;
		int space = 32768;
		while (symbol < alphabetSize && space > 0)
		{
			reader.Refill();
			uint entry = table[reader.Peek(5)];
			reader.Consume((int)(entry & 0xFF));
			int code = (int)(entry >> 8);
			if (code < 16)
			{
				repeat = 0;
				lengths[symbol++] = (byte)code;
				if (code != 0)
				{
					previous = code;
					space -= 32768 >> code;
				}

				continue;
			}

			int extra = code - 14;
			int length = code == 16 ? previous : 0;
			if (repeated != length)
			{
				repeat = 0;
				repeated = length;
			}

			int old = repeat;
			if (repeat > 0)
			{
				repeat = (repeat - 2) << extra;
			}

			repeat += (int)reader.ReadBits(extra) + 3;
			int run = repeat - old;
			if (run > alphabetSize - symbol)
			{
				throw new InvalidDataException("A JPEG XL prefix code is invalid.");
			}

			lengths.AsSpan(symbol, run).Fill((byte)repeated);
			symbol += run;
			if (repeated != 0)
			{
				space -= run << (15 - repeated);
			}
		}

		return space == 0 ? lengths : throw new InvalidDataException("A JPEG XL prefix code is invalid.");
	}

	private static uint[] ReadSimplePrefixCode(JxlBitReader reader, int alphabetSize)
	{
		int bits = CeilLog2((uint)alphabetSize);
		int count = (int)reader.ReadBits(2) + 1;
		int[] symbols = new int[count];
		for (int i = 0; i < count; i++)
		{
			symbols[i] = (int)reader.ReadBits(bits);
			if (symbols[i] >= alphabetSize || Array.IndexOf(symbols, symbols[i]) != i)
			{
				throw new InvalidDataException("A JPEG XL prefix code is invalid.");
			}
		}

		uint[] pattern;
		switch (count)
		{
			case 1:
				pattern = new[] { Entry(0, symbols[0]) };
				break;
			case 2:
				Array.Sort(symbols);
				pattern = new[] { Entry(1, symbols[0]), Entry(1, symbols[1]) };
				break;
			case 3:
				Array.Sort(symbols, 1, 2);
				pattern = new[] { Entry(1, symbols[0]), Entry(2, symbols[1]), Entry(1, symbols[0]), Entry(2, symbols[2]) };
				break;
			default:
				if (reader.ReadBool())
				{
					Array.Sort(symbols, 2, 2);
					pattern = new[]
					{
						Entry(1, symbols[0]), Entry(2, symbols[1]), Entry(1, symbols[0]), Entry(3, symbols[2]),
						Entry(1, symbols[0]), Entry(2, symbols[1]), Entry(1, symbols[0]), Entry(3, symbols[3]),
					};
				}
				else
				{
					Array.Sort(symbols);
					pattern = new[] { Entry(2, symbols[0]), Entry(2, symbols[2]), Entry(2, symbols[1]), Entry(2, symbols[3]) };
				}

				break;
		}

		uint[] table = new uint[1 << PrefixRootBits];
		for (int i = 0; i < table.Length; i++)
		{
			table[i] = pattern[i & (pattern.Length - 1)];
		}

		return table;
	}

	/// <summary>
	/// Builds the lookup table of a canonical prefix code: the first level is indexed by the next root bits; the entries
	/// of longer codes there hold the total number of bits and the distance to their second level table.
	/// </summary>
	/// <param name="lengths">The code length of each symbol, 0 for unused symbols.</param>
	/// <param name="rootBits">The number of bits of the first level.</param>
	/// <returns>The table.</returns>
	private static uint[] BuildPrefixTable(byte[] lengths, int rootBits)
	{
		int[] counts = new int[MaxPrefixBits + 1];
		int symbols = 0;
		int last = 0;
		for (int i = 0; i < lengths.Length; i++)
		{
			counts[lengths[i]]++;
			if (lengths[i] != 0)
			{
				symbols++;
				last = i;
			}
		}

		List<uint> table = new(new uint[1 << rootBits]);
		if (symbols <= 1)
		{
			for (int i = 0; i < table.Count; i++)
			{
				table[i] = Entry(0, last);
			}

			return table.ToArray();
		}

		int[] nextCode = new int[MaxPrefixBits + 2];
		int[] subBits = new int[1 << rootBits];
		for (int length = 1; length <= MaxPrefixBits; length++)
		{
			nextCode[length + 1] = (nextCode[length] + counts[length]) << 1;
		}

		// The longest code of each first level entry sizes its second level table.
		int[] codes = new int[lengths.Length];
		for (int i = 0; i < lengths.Length; i++)
		{
			int length = lengths[i];
			if (length == 0)
			{
				continue;
			}

			int code = nextCode[length]++;
			int reversed = 0;
			for (int bit = 0; bit < length; bit++)
			{
				reversed = (reversed << 1) | ((code >> bit) & 1);
			}

			codes[i] = reversed;
			if (length > rootBits)
			{
				int root = reversed & ((1 << rootBits) - 1);
				subBits[root] = Math.Max(subBits[root], length - rootBits);
			}
		}

		for (int root = 0; root < subBits.Length; root++)
		{
			if (subBits[root] > 0)
			{
				table[root] = Entry(subBits[root] + rootBits, table.Count - root);
				table.AddRange(new uint[1 << subBits[root]]);
			}
		}

		for (int i = 0; i < lengths.Length; i++)
		{
			int length = lengths[i];
			if (length == 0)
			{
				continue;
			}

			int start = codes[i];
			int bits = rootBits;
			int origin = 0;
			if (length > rootBits)
			{
				int root = start & ((1 << rootBits) - 1);
				origin = root + (int)(table[root] >> 8);
				bits = subBits[root];
				start >>= rootBits;
				length -= rootBits;
			}

			for (int index = start; index < 1 << bits; index += 1 << length)
			{
				table[origin + index] = Entry(length, i);
			}
		}

		return table.ToArray();
	}

	private void ReadPrefixCodes(JxlBitReader reader, int clusters)
	{
		int[] sizes = new int[clusters];
		for (int i = 0; i < clusters; i++)
		{
			sizes[i] = ReadVarLenUint16(reader) + 1;
			if (sizes[i] > 1 << MaxPrefixBits)
			{
				throw new InvalidDataException("A JPEG XL prefix code has too many symbols.");
			}
		}

		List<uint> tables = new();
		this.PrefixOffsets = new int[clusters];
		for (int i = 0; i < clusters; i++)
		{
			this.PrefixOffsets[i] = tables.Count;
			tables.AddRange(ReadPrefixCode(reader, sizes[i]));
		}

		this.PrefixTables = tables.ToArray();
	}

	/// <summary>How a token and the bits that follow it make up an integer.</summary>
	internal readonly struct HybridUint
	{
		private readonly uint splitToken;
		private readonly byte splitExponent;
		private readonly byte msbBits;
		private readonly byte lsbBits;

		/// <summary>Creates a configuration.</summary>
		/// <param name="splitExponent">The logarithm of the first token with bits after it.</param>
		/// <param name="msbBits">The number of high bits in the token.</param>
		/// <param name="lsbBits">The number of low bits in the token.</param>
		public HybridUint(int splitExponent, int msbBits, int lsbBits)
		{
			this.splitToken = 1u << splitExponent;
			this.splitExponent = (byte)splitExponent;
			this.msbBits = (byte)msbBits;
			this.lsbBits = (byte)lsbBits;
		}

		/// <summary>Returns whether a token is the integer itself.</summary>
		/// <param name="token">The token.</param>
		/// <returns>True when no bits follow the token.</returns>
		public bool IsLiteral(uint token) => token < this.splitToken;

		/// <summary>Completes the integer of a token; the reader's buffer must hold 32 bits.</summary>
		/// <param name="token">The token.</param>
		/// <param name="reader">The reader.</param>
		/// <returns>The integer.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public uint Read(uint token, JxlBitReader reader)
		{
			if (token < this.splitToken)
			{
				return token;
			}

			int inToken = this.msbBits + this.lsbBits;
			int bits = (int)(this.splitExponent - inToken + ((token - this.splitToken) >> inToken)) & 31;
			uint low = token & ((1u << this.lsbBits) - 1);
			token >>= this.lsbBits;
			uint high = (1u << this.msbBits) | (token & ((1u << this.msbBits) - 1));
			uint extra = reader.Peek(bits);
			reader.Consume(bits);
			return (((high << bits) | extra) << this.lsbBits) | low;
		}
	}
}
