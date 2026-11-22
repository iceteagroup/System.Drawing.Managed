// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>Encodes Type 2 charstrings (TN #5177 section 3.2) from numbers and operator names.</summary>
internal sealed class CharString
{
	private static readonly Dictionary<string, int[]> Operators = new()
	{
		["hstem"] = [1], ["vstem"] = [3], ["vmoveto"] = [4], ["rlineto"] = [5], ["hlineto"] = [6], ["vlineto"] = [7],
		["rrcurveto"] = [8], ["callsubr"] = [10], ["return"] = [11], ["endchar"] = [14], ["vsindex"] = [15], ["blend"] = [16],
		["hstemhm"] = [18], ["hintmask"] = [19], ["cntrmask"] = [20], ["rmoveto"] = [21], ["hmoveto"] = [22],
		["vstemhm"] = [23], ["rcurveline"] = [24], ["rlinecurve"] = [25], ["vvcurveto"] = [26], ["hhcurveto"] = [27],
		["callgsubr"] = [29], ["vhcurveto"] = [30], ["hvcurveto"] = [31],
		["and"] = [12, 3], ["or"] = [12, 4], ["not"] = [12, 5], ["abs"] = [12, 9], ["add"] = [12, 10], ["sub"] = [12, 11],
		["div"] = [12, 12], ["neg"] = [12, 14], ["eq"] = [12, 15], ["drop"] = [12, 18], ["put"] = [12, 20], ["get"] = [12, 21],
		["ifelse"] = [12, 22], ["random"] = [12, 23], ["mul"] = [12, 24], ["sqrt"] = [12, 26], ["dup"] = [12, 27],
		["exch"] = [12, 28], ["index"] = [12, 29], ["roll"] = [12, 30], ["hflex"] = [12, 34], ["flex"] = [12, 35],
		["hflex1"] = [12, 36], ["flex1"] = [12, 37],
	};

	private readonly List<byte> bytes = new();

	public static byte[] Parse(string program)
	{
		var cs = new CharString();
		foreach (string token in program.Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			if (Operators.TryGetValue(token, out int[]? op))
			{
				cs.bytes.AddRange(op.Select(x => (byte)x));
			}
			else if (token.StartsWith("0x", StringComparison.Ordinal))
			{
				cs.bytes.Add(Convert.ToByte(token.Substring(2), 16));
			}
			else if (token.Contains('.'))
			{
				int fixedValue = (int)Math.Round(double.Parse(token, Globalization.CultureInfo.InvariantCulture) * 65536);
				cs.bytes.Add(255);
				cs.bytes.AddRange(Enumerable.Reverse(BitConverter.GetBytes(fixedValue)));
			}
			else
			{
				cs.Number(int.Parse(token, Globalization.CultureInfo.InvariantCulture));
			}
		}

		return cs.bytes.ToArray();
	}

	public static byte[] EncodeDictNumber(int v)
	{
		if (v is >= -107 and <= 107)
		{
			return [(byte)(v + 139)];
		}

		if (v is >= 108 and <= 1131)
		{
			v -= 108;
			return [(byte)((v >> 8) + 247), (byte)v];
		}

		if (v is >= -1131 and <= -108)
		{
			v = -v - 108;
			return [(byte)((v >> 8) + 251), (byte)v];
		}

		if (v is >= -32768 and <= 32767)
		{
			return [28, (byte)(v >> 8), (byte)v];
		}

		return [29, (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
	}

	private void Number(int v)
	{
		this.bytes.AddRange(v is >= -32768 and <= 32767 && v is < -1131 or > 1131 ? [28, (byte)(v >> 8), (byte)v] : EncodeDictNumber(v));
	}
}

/// <summary>Builds CFF (TN #5176) and CFF2 tables for tests.</summary>
internal static class TestCffBuilder
{
	public static byte[] Index(IReadOnlyList<byte[]> items, bool cff2 = false)
	{
		var w = new BeWriter();
		if (cff2)
		{
			w.U32(items.Count);
		}
		else
		{
			w.U16(items.Count);
		}

		if (items.Count == 0)
		{
			return w.ToArray();
		}

		w.U8(4);
		int offset = 1;
		w.U32(offset);
		foreach (byte[] item in items)
		{
			offset += item.Length;
			w.U32(offset);
		}

		foreach (byte[] item in items)
		{
			w.Bytes(item);
		}

		return w.ToArray();
	}

	/// <summary>Encodes a DICT from (operator, operands) pairs; operators ≥ 1200 are escaped. Offsets use 5-byte ints.</summary>
	public static byte[] Dict(params (int Op, int[] Operands)[] entries)
	{
		var w = new BeWriter();
		foreach ((int op, int[] operands) in entries)
		{
			foreach (int v in operands)
			{
				w.U8(29).U32(v);
			}

			if (op >= 1200)
			{
				w.U8(12).U8(op - 1200);
			}
			else
			{
				w.U8(op);
			}
		}

		return w.ToArray();
	}

	/// <summary>
	/// Builds a name-keyed CFF table (or a CID-keyed one when <paramref name="fdSelect"/> is given) with the given
	/// charstrings and subroutines; <paramref name="fdDictSuffix"/> is appended to every Font DICT (e.g. a FontMatrix).
	/// </summary>
	public static byte[] Build(
		IReadOnlyList<byte[]> charStrings,
		IReadOnlyList<byte[]>? globalSubrs = null,
		IReadOnlyList<byte[]>? localSubrs = null,
		int[]? charsetSids = null,
		int nominalWidth = 0,
		int defaultWidth = 0,
		IReadOnlyList<IReadOnlyList<byte[]>>? fdLocalSubrs = null,
		byte[]? fdSelect = null,
		byte[]? fdDictSuffix = null)
	{
		globalSubrs ??= [];
		byte[] header = [1, 0, 4, 4];
		byte[] nameIndex = Index([System.Text.Encoding.ASCII.GetBytes("TestCFF")]);
		byte[] stringIndex = Index([]);
		byte[] gsubrs = Index(globalSubrs);
		bool cid = fdSelect is not null;

		// Charset format 0.
		var charset = new BeWriter().U8(0);
		for (int g = 1; g < charStrings.Count; g++)
		{
			charset.U16(charsetSids is not null ? charsetSids[g] : g);
		}

		byte[] charsetBytes = charset.ToArray();
		byte[] charStringsIndex = Index(charStrings);

		// Fixed-size top dict (all operands 5 bytes) so offsets can be computed in one pass.
		int topSize = Dict(Top(0, 0, 0, 0, 0, 0, cid)).Length;
		byte[] topIndexProbe = Index([new byte[topSize]]);
		int baseOffset = header.Length + nameIndex.Length + topIndexProbe.Length + stringIndex.Length + gsubrs.Length;
		int charsetOffset = baseOffset;
		int charStringsOffset = charsetOffset + charsetBytes.Length;
		int after = charStringsOffset + charStringsIndex.Length;

		var tail = new BeWriter();
		int privateSize = 0, privateOffset = 0, fdArrayOffset = 0, fdSelectOffset = 0;
		if (!cid)
		{
			byte[] priv = PrivateDict(nominalWidth, defaultWidth, localSubrs is { Count: > 0 });
			privateOffset = after;
			privateSize = priv.Length;
			tail.Bytes(priv);
			if (localSubrs is { Count: > 0 })
			{
				tail.Bytes(Index(localSubrs));
			}
		}
		else
		{
			// Private dicts (each followed by its subrs), then FDArray, then FDSelect.
			var fdDicts = new List<byte[]>();
			int pos = after;
			foreach (IReadOnlyList<byte[]> subrs in fdLocalSubrs!)
			{
				byte[] priv = PrivateDict(nominalWidth, defaultWidth, subrs.Count > 0);
				fdDicts.Add([.. Dict((18, [priv.Length, pos])), .. fdDictSuffix ?? []]);
				tail.Bytes(priv);
				pos += priv.Length;
				if (subrs.Count > 0)
				{
					byte[] idx = Index(subrs);
					tail.Bytes(idx);
					pos += idx.Length;
				}
			}

			fdArrayOffset = pos;
			byte[] fdArray = Index(fdDicts);
			tail.Bytes(fdArray);
			fdSelectOffset = fdArrayOffset + fdArray.Length;
			tail.Bytes(fdSelect!);
		}

		byte[] top = Dict(Top(charsetOffset, charStringsOffset, privateSize, privateOffset, fdArrayOffset, fdSelectOffset, cid));
		return new BeWriter().Bytes(header).Bytes(nameIndex).Bytes(Index([top])).Bytes(stringIndex).Bytes(gsubrs)
			.Bytes(charsetBytes).Bytes(charStringsIndex).Bytes(tail.ToArray()).ToArray();
	}

	/// <summary>Builds a CFF2 table with one font dict and a variation store with <paramref name="regions"/> regions.</summary>
	public static byte[] BuildCff2(IReadOnlyList<byte[]> charStrings, int regions = 1, IReadOnlyList<byte[]>? localSubrs = null)
	{
		byte[] gsubrs = Index([], cff2: true);

		// Variation store: u16 length + ItemVariationStore (format 1, region list, one ItemVariationData).
		var ivs = new BeWriter();
		int regionListOffset = 8 + 4;
		ivs.U16(1).U32(regionListOffset).U16(1);
		int dataOffsetPos = ivs.Length;
		ivs.U32(0);
		ivs.U16(1).U16(regions);
		for (int r = 0; r < regions; r++)
		{
			ivs.I16(0).I16(16384).I16(16384);
		}

		ivs.PatchU32(dataOffsetPos, (uint)ivs.Length);
		ivs.U16(0).U16(0).U16(regions);
		for (int r = 0; r < regions; r++)
		{
			ivs.U16(r);
		}

		byte[] ivsBytes = ivs.ToArray();
		byte[] vstore = new BeWriter().U16(ivsBytes.Length).Bytes(ivsBytes).ToArray();
		byte[] charStringsIndex = Index(charStrings, cff2: true);
		int topSize = Dict((17, [0]), (1236, [0]), (24, [0])).Length;
		int headerSize = 5;
		int vstoreOffset = headerSize + topSize + gsubrs.Length;
		int charStringsOffset = vstoreOffset + vstore.Length;
		int privateOffset = charStringsOffset + charStringsIndex.Length;
		byte[] priv = localSubrs is { Count: > 0 } ? Dict((19, [0])) : [];
		if (localSubrs is { Count: > 0 })
		{
			priv = Dict((19, [priv.Length]));
		}

		byte[] fd = Dict((18, [priv.Length, privateOffset]));
		int fdArrayOffset = privateOffset + priv.Length + (localSubrs is { Count: > 0 } ? Index(localSubrs, cff2: true).Length : 0);
		byte[] top = Dict((17, [charStringsOffset]), (1236, [fdArrayOffset]), (24, [vstoreOffset]));
		var w = new BeWriter().U8(2).U8(0).U8(headerSize).U16(top.Length).Bytes(top).Bytes(gsubrs).Bytes(vstore).Bytes(charStringsIndex).Bytes(priv);
		if (localSubrs is { Count: > 0 })
		{
			w.Bytes(Index(localSubrs, cff2: true));
		}

		w.Bytes(Index([fd], cff2: true));
		return w.ToArray();
	}

	private static (int, int[])[] Top(int charset, int charStrings, int privateSize, int privateOffset, int fdArray, int fdSelect, bool cid)
	{
		var list = new List<(int, int[])>();
		if (cid)
		{
			list.Add((1230, [391, 392, 0]));
		}

		list.Add((15, [charset]));
		list.Add((17, [charStrings]));
		if (cid)
		{
			list.Add((1236, [fdArray]));
			list.Add((1237, [fdSelect]));
		}
		else
		{
			list.Add((18, [privateSize, privateOffset]));
		}

		return list.ToArray();
	}

	private static byte[] PrivateDict(int nominalWidth, int defaultWidth, bool hasSubrs)
	{
		var entries = new List<(int, int[])> { (20, [defaultWidth]), (21, [nominalWidth]) };
		if (hasSubrs)
		{
			int size = Dict([.. entries, (19, [0])]).Length;
			entries.Add((19, [size]));
		}

		return Dict(entries.ToArray());
	}
}
