// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>A parsed CFF/CFF2 DICT: operator to operands (escaped operators are 1200 + second byte).</summary>
internal sealed class CffDict
{
	private readonly Dictionary<int, double[]> entries = new();

	/// <summary>Parses DICT data.</summary>
	/// <param name="data">The DICT bytes.</param>
	/// <param name="cff2">Whether the DICT belongs to a CFF2 table (blend and vsindex allowed).</param>
	/// <param name="regionCount">For CFF2: the number of regions of a variation data index (for blend).</param>
	public static CffDict Parse(ReadOnlySpan<byte> data, bool cff2, Func<int, int>? regionCount = null)
	{
		var dict = new CffDict();
		int vsIndex = 0;
		var operands = new List<double>();
		int i = 0;
		int guard = 0;
		while (i < data.Length)
		{
			if (++guard > 65536)
			{
				throw BigEndian.Invalid("CFF DICT too long.");
			}

			int b0 = data[i];
			if (b0 <= 21 || (cff2 && b0 is 22 or 23 or 24))
			{
				int op = b0;
				i++;
				if (b0 == 12)
				{
					op = 1200 + BigEndian.U8(data, i);
					i++;
				}

				if (cff2 && op == 23)
				{
					// blend in a DICT: keep the n default values (the default instance), drop the deltas and n.
					if (operands.Count < 1)
					{
						throw BigEndian.Invalid("Invalid CFF2 blend.");
					}

					int n = (int)operands[^1];
					if (n < 0 || n > operands.Count - 1)
					{
						throw BigEndian.Invalid("Invalid CFF2 blend.");
					}

					int total = operands.Count - 1;
					int k = regionCount is not null ? regionCount(vsIndex) : (n == 0 ? 0 : (total - n) / n);
					int first = total - (n * (k + 1));
					if (first < 0)
					{
						throw BigEndian.Invalid("Invalid CFF2 blend.");
					}

					operands.RemoveRange(first + n, operands.Count - (first + n));
					continue;
				}

				if (cff2 && op == 22 && operands.Count > 0)
				{
					vsIndex = (int)MathCompat.Clamp(operands[^1], 0, 65535);
				}

				dict.entries[op] = operands.ToArray();
				operands.Clear();
				continue;
			}

			if (operands.Count >= 513)
			{
				throw BigEndian.Invalid("Too many CFF DICT operands.");
			}

			if (b0 == 30)
			{
				operands.Add(ReadReal(data, ref i));
			}
			else
			{
				operands.Add(ReadInteger(data, ref i));
			}
		}

		return dict;
	}

	/// <summary>Returns whether the DICT has <paramref name="op"/>.</summary>
	public bool Has(int op) => this.entries.ContainsKey(op);

	/// <summary>Returns the operands of <paramref name="op"/>, or <see langword="null"/>.</summary>
	public double[]? Get(int op) => this.entries.TryGetValue(op, out double[]? v) ? v : null;

	/// <summary>Returns the first operand of <paramref name="op"/> as an integer, or <paramref name="fallback"/>.</summary>
	public int GetInt(int op, int fallback)
	{
		double[]? v = this.Get(op);
		if (v is null || v.Length == 0)
		{
			return fallback;
		}

		double x = v[^1];
		return x is >= int.MinValue and <= int.MaxValue ? (int)x : throw BigEndian.Invalid("CFF DICT value out of range.");
	}

	/// <summary>Returns the first operand of <paramref name="op"/>, or <paramref name="fallback"/>.</summary>
	public double GetNumber(int op, double fallback)
	{
		double[]? v = this.Get(op);
		return v is { Length: > 0 } ? v[0] : fallback;
	}

	private static double ReadInteger(ReadOnlySpan<byte> d, ref int i)
	{
		int b0 = d[i];
		if (b0 >= 32 && b0 <= 246)
		{
			i++;
			return b0 - 139;
		}

		if (b0 >= 247 && b0 <= 250)
		{
			int v = ((b0 - 247) * 256) + BigEndian.U8(d, i + 1) + 108;
			i += 2;
			return v;
		}

		if (b0 >= 251 && b0 <= 254)
		{
			int v = (-(b0 - 251) * 256) - BigEndian.U8(d, i + 1) - 108;
			i += 2;
			return v;
		}

		if (b0 == 28)
		{
			short v = BigEndian.I16(d, i + 1);
			i += 3;
			return v;
		}

		if (b0 == 29)
		{
			int v = BigEndian.I32(d, i + 1);
			i += 5;
			return v;
		}

		throw BigEndian.Invalid("Invalid CFF DICT operand.");
	}

	private static double ReadReal(ReadOnlySpan<byte> d, ref int i)
	{
		i++;
		var sb = new StringBuilder();
		while (true)
		{
			if (sb.Length > 64)
			{
				throw BigEndian.Invalid("CFF real number too long.");
			}

			int b = BigEndian.U8(d, i++);
			for (int shift = 4; shift >= 0; shift -= 4)
			{
				int nibble = (b >> shift) & 0xF;
				switch (nibble)
				{
					case <= 9:
						sb.Append((char)('0' + nibble));
						break;
					case 0xA:
						sb.Append('.');
						break;
					case 0xB:
						sb.Append('E');
						break;
					case 0xC:
						sb.Append("E-");
						break;
					case 0xE:
						sb.Append('-');
						break;
					case 0xF:
						return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && MathCompat.IsFinite(r) ? r : 0;
					default:
						break;
				}
			}
		}
	}
}

/// <summary>Per-font-dict data used while interpreting charstrings.</summary>
internal sealed class CffPrivate
{
	/// <summary>Gets or sets the local subroutines.</summary>
	public CffIndex LocalSubrs { get; set; }

	/// <summary>Gets or sets the default width.</summary>
	public double DefaultWidthX { get; set; }

	/// <summary>Gets or sets the nominal width.</summary>
	public double NominalWidthX { get; set; }

	/// <summary>Gets or sets the default CFF2 variation store data index.</summary>
	public int VsIndex { get; set; }

	/// <summary>Gets or sets the FD font matrix, or <see langword="null"/>.</summary>
	public double[]? FontMatrix { get; set; }
}
