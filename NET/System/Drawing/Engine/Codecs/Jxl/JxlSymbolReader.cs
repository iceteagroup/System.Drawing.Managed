// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>Reads the integers of one entropy coded stream with a <see cref="JxlEntropyCode"/>.</summary>
internal sealed class JxlSymbolReader
{
	private const uint FinalState = 0x130000;
	private const int MaxWindow = 1 << 20;

	private static readonly sbyte[] SpecialDistances =
	{
		0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0, 1, 2, -1, 2, 2, 1, -2, 1, 2, 2, -2, 2, 0, 3, 3, 0, 1, 3, -1, 3,
		3, 1, -3, 1, 2, 3, -2, 3, 3, 2, -3, 2, 0, 4, 4, 0, 1, 4, -1, 4, 4, 1, -4, 1, 3, 3, -3, 3, 2, 4, -2, 4,
		4, 2, -4, 2, 0, 5, 3, 4, -3, 4, 4, 3, -4, 3, 5, 0, 1, 5, -1, 5, 5, 1, -5, 1, 2, 5, -2, 5, 5, 2, -5, 2,
		4, 4, -4, 4, 3, 5, -3, 5, 5, 3, -5, 3, 0, 6, 6, 0, 1, 6, -1, 6, 6, 1, -6, 1, 2, 6, -2, 6, 6, 2, -6, 2,
		4, 5, -4, 5, 5, 4, -5, 4, 3, 6, -3, 6, 6, 3, -6, 3, 0, 7, 7, 0, 1, 7, -1, 7, 5, 5, -5, 5, 7, 1, -7, 1,
		4, 6, -4, 6, 6, 4, -6, 4, 2, 7, -2, 7, 7, 2, -7, 2, 3, 7, -3, 7, 7, 3, -7, 3, 5, 6, -5, 6, 6, 5, -6, 5,
		8, 0, 4, 7, -4, 7, 7, 4, -7, 4, 8, 1, 8, 2, 6, 6, -6, 6, 8, 3, 5, 7, -5, 7, 7, 5, -7, 5, 8, 4, 6, 7,
		-6, 7, 7, 6, -7, 6, 8, 5, 7, 7, -7, 7, 8, 6, 8, 7,
	};

	private readonly JxlEntropyCode code;
	private readonly JxlBitReader reader;
	private readonly byte[] contextMap;
	private readonly JxlEntropyCode.HybridUint[] configs;
	private readonly ulong[] aliasTables;
	private readonly uint[] prefixTables;
	private readonly int logAlphabetSize;
	private readonly int logEntrySize;
	private readonly bool usePrefixCode;
	private readonly int distanceMultiplier;
	private uint state;
	private uint[] window = Array.Empty<uint>();
	private uint decoded;
	private uint copyFrom;
	private uint copyLeft;

	/// <summary>Starts a stream.</summary>
	/// <param name="code">The entropy code.</param>
	/// <param name="reader">The reader, at the start of the stream.</param>
	/// <param name="distanceMultiplier">The image width the short LZ77 distances are relative to, 0 when there is none.</param>
	public JxlSymbolReader(JxlEntropyCode code, JxlBitReader reader, int distanceMultiplier = 0)
	{
		this.code = code;
		this.reader = reader;
		this.contextMap = code.ContextMap;
		this.configs = code.Configs;
		this.aliasTables = code.AliasTables;
		this.prefixTables = code.PrefixTables;
		this.logAlphabetSize = code.LogAlphabetSize;
		this.logEntrySize = JxlEntropyCode.AnsBits - code.LogAlphabetSize;
		this.usePrefixCode = code.UsePrefixCode;
		this.distanceMultiplier = distanceMultiplier;
		this.state = code.UsePrefixCode ? FinalState : reader.ReadBits(32);
	}

	/// <summary>Gets the reader the stream is read from.</summary>
	public JxlBitReader Reader => this.reader;

	/// <summary>Reads an integer.</summary>
	/// <param name="context">The context.</param>
	/// <returns>The integer.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public uint ReadUint(int context) => this.ReadClustered(this.contextMap[context]);

	/// <summary>Reads an integer.</summary>
	/// <param name="cluster">The cluster of its context.</param>
	/// <returns>The integer.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public uint ReadClustered(int cluster)
	{
		if (this.code.UseLz77)
		{
			return this.ReadWithCopies(cluster);
		}

		this.reader.Refill();
		uint token = this.usePrefixCode ? this.ReadPrefixSymbol(cluster) : this.ReadAnsSymbol(cluster);
		return this.configs[cluster].Read(token, this.reader);
	}

	/// <summary>Reads an integer whose sign is in its lowest bit.</summary>
	/// <param name="cluster">The cluster of its context.</param>
	/// <returns>The integer.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int ReadSignedClustered(int cluster) => UnpackSigned(this.ReadClustered(cluster));

	/// <summary>Returns the signed integer whose sign is in the lowest bit of a value.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The integer.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int UnpackSigned(uint value) => (int)((value >> 1) ^ (uint)-(int)(value & 1));

	/// <summary>
	/// Returns whether all integers of a cluster are the same and take no bits, so that they need not be read one by one.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <param name="value">Receives the integer.</param>
	/// <returns>True for a constant cluster.</returns>
	public bool IsConstant(int cluster, out uint value)
	{
		value = 0;
		if (this.usePrefixCode || this.code.UseLz77)
		{
			return false;
		}

		ulong entry = this.aliasTables[cluster << this.logAlphabetSize];
		value = (uint)(entry >> 8) & 0xFF;
		return (entry >> 48) == 1 << JxlEntropyCode.AnsBits && this.configs[cluster].IsLiteral(value);
	}

	/// <summary>Throws when the stream didn't end in the state a valid one ends in.</summary>
	public void CheckFinalState()
	{
		this.reader.CheckEnd();
		if (this.state != FinalState)
		{
			throw new InvalidDataException("A JPEG XL entropy coded stream is damaged.");
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private uint ReadAnsSymbol(int cluster)
	{
		uint state = this.state;
		uint position = state & ((1 << JxlEntropyCode.AnsBits) - 1);
		uint index = position >> this.logEntrySize;
		uint inEntry = position & ((1u << this.logEntrySize) - 1);
		ulong entry = this.aliasTables[(cluster << this.logAlphabetSize) + (int)index];
		uint symbol;
		if (inEntry >= (byte)entry)
		{
			symbol = (byte)(entry >> 8);
			state = ((uint)(entry >> 48) * (state >> JxlEntropyCode.AnsBits)) + (ushort)(entry >> 32) + inEntry;
		}
		else
		{
			symbol = index;
			state = ((ushort)(entry >> 16) * (state >> JxlEntropyCode.AnsBits)) + inEntry;
		}

		if (state < 1 << 16)
		{
			state = (state << 16) | this.reader.Peek(16);
			this.reader.Consume(16);
		}

		this.state = state;
		return symbol;
	}

	private uint ReadPrefixSymbol(int cluster)
	{
		int index = this.code.PrefixOffsets[cluster] + (int)this.reader.Peek(JxlEntropyCode.PrefixRootBits);
		uint entry = this.prefixTables[index];
		int bits = (int)(entry & 0xFF);
		if (bits > JxlEntropyCode.PrefixRootBits)
		{
			this.reader.Consume(JxlEntropyCode.PrefixRootBits);
			entry = this.prefixTables[index + (int)(entry >> 8) + (int)this.reader.Peek(bits - JxlEntropyCode.PrefixRootBits)];
			bits = (int)(entry & 0xFF);
		}

		this.reader.Consume(bits);
		return entry >> 8;
	}

	private uint ReadWithCopies(int cluster)
	{
		if (this.copyLeft == 0)
		{
			this.reader.Refill();
			uint token = this.usePrefixCode ? this.ReadPrefixSymbol(cluster) : this.ReadAnsSymbol(cluster);
			if (token < this.code.Lz77MinSymbol)
			{
				uint value = this.configs[cluster].Read(token, this.reader);
				this.Append(value);
				return value;
			}

			this.StartCopy(token - this.code.Lz77MinSymbol);
		}

		this.copyLeft--;
		this.EnsureWindow();
		uint copied = this.window[this.copyFrom++ & (uint)(this.window.Length - 1)];
		this.Append(copied);
		return copied;
	}

	private void StartCopy(uint token)
	{
		uint length = this.code.Lz77LengthConfig.Read(token, this.reader);
		this.copyLeft = checked(length + this.code.Lz77MinLength);
		this.reader.Refill();
		int cluster = this.contextMap[this.contextMap.Length - 1];
		uint distanceToken = this.usePrefixCode ? this.ReadPrefixSymbol(cluster) : this.ReadAnsSymbol(cluster);
		uint distance = this.configs[cluster].Read(distanceToken, this.reader);
		if (this.distanceMultiplier == 0)
		{
			distance = distance == uint.MaxValue ? distance : distance + 1;
		}
		else if (distance < SpecialDistances.Length / 2)
		{
			distance = (uint)Math.Max(1, SpecialDistances[2 * distance] + ((long)this.distanceMultiplier * SpecialDistances[(2 * distance) + 1]));
		}
		else
		{
			distance -= (uint)(SpecialDistances.Length / 2) - 1;
		}

		// With nothing decoded yet the distance is 0 and the copy reads the zeros of the new window.
		this.copyFrom = this.decoded - Math.Min(distance, Math.Min(this.decoded, MaxWindow));
	}

	private void EnsureWindow()
	{
		if (this.decoded >= this.window.Length && this.window.Length < MaxWindow)
		{
			Array.Resize(ref this.window, Math.Max(1024, this.window.Length * 2));
		}
	}

	private void Append(uint value)
	{
		this.EnsureWindow();
		this.window[this.decoded++ & (uint)(this.window.Length - 1)] = value;
	}
}
