// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Decodes WOFF 2.0 (W3C Recommendation, 2024) to an sfnt font or collection: Brotli (RFC 7932) through
/// <see cref="T:System.IO.Compression.BrotliDecoder"/>, the transformed <c>glyf</c>/<c>loca</c> tables (section 5.1-5.3) and the transformed
/// <c>hmtx</c> table (section 5.4).
/// </summary>
internal static class Woff2Decoder
{
	/// <summary>The WOFF2 signature <c>wOF2</c>.</summary>
	public const uint Signature = 0x774F4632;

	/// <summary>The known table tags of the table directory flags (section 4.2), indices 0-62.</summary>
	internal static readonly uint[] KnownTags = BuildKnownTags();

	private const int OverlapSimple = 0x40;

	/// <summary>Decodes a WOFF2 file.</summary>
	/// <exception cref="InvalidDataException">The data is not a valid WOFF2 file.</exception>
	public static byte[] Decode(ReadOnlySpan<byte> data)
	{
		if (BigEndian.U32(data, 0) != Signature)
		{
			throw new InvalidDataException("Not a WOFF2 file.");
		}

		uint flavor = BigEndian.U32(data, 4);
		uint length = BigEndian.U32(data, 8);
		int numTables = BigEndian.U16(data, 12);
		uint totalCompressed = BigEndian.U32(data, 20);
		if (length > data.Length || numTables == 0 || numTables > FontLimits.MaxTables || BigEndian.U16(data, 14) != 0)
		{
			throw new InvalidDataException("Invalid WOFF2 header.");
		}

		var entries = new Entry[numTables];
		var r = new BigEndianReader(data, 48);
		long streamSize = 0;
		for (int i = 0; i < numTables; i++)
		{
			byte flags = r.U8();
			uint tag = (flags & 0x3F) == 0x3F ? r.U32() : KnownTags[flags & 0x3F];
			int version = flags >> 6;
			uint origLength = ReadBase128(ref r);
			bool glyfOrLoca = tag is Tags.Glyf or Tags.Loca;
			bool transformed = glyfOrLoca ? version == 0 : version != 0;
			if (transformed && !glyfOrLoca && !(tag == Tags.Hmtx && version == 1))
			{
				throw new InvalidDataException("Unknown WOFF2 table transform.");
			}

			uint transformLength = transformed ? ReadBase128(ref r) : origLength;
			if (tag == Tags.Loca && transformed && transformLength != 0)
			{
				throw new InvalidDataException("A transformed loca table must be empty.");
			}

			entries[i] = new Entry(tag, origLength, transformed, (int)streamSize, (int)Math.Min(transformLength, int.MaxValue));
			streamSize += transformLength;
			if (streamSize > FontLimits.MaxFontFileSize || origLength > FontLimits.MaxFontFileSize)
			{
				throw new InvalidDataException("The decoded font is too large.");
			}
		}

		List<(uint Flavor, int[] Indices)> fonts;
		bool collection = flavor == SfntDirectory.CollectionTag;
		if (collection)
		{
			fonts = ReadCollectionDirectory(ref r, numTables);
		}
		else
		{
			var all = new int[numTables];
			for (int i = 0; i < numTables; i++)
			{
				all[i] = i;
			}

			fonts = [(flavor, all)];
		}

		ReadOnlySpan<byte> compressed = BigEndian.Slice(data, r.Position, (int)Math.Min(totalCompressed, int.MaxValue));
		byte[] stream = Decompress(compressed, (int)streamSize);

		var output = new ReadOnlyMemory<byte>[numTables];
		for (int i = 0; i < numTables; i++)
		{
			if (!entries[i].Transformed)
			{
				if (entries[i].Length != entries[i].OrigLength)
				{
					throw new InvalidDataException("Invalid WOFF2 table length.");
				}

				output[i] = new ReadOnlyMemory<byte>(stream, entries[i].Offset, entries[i].Length);
			}
		}

		// Reconstruct transformed tables, font by font (collections may share them).
		var glyphXMins = new Dictionary<int, short[]>();
		foreach ((uint _, int[] indices) in fonts)
		{
			int glyf = FindTable(indices, entries, Tags.Glyf);
			int loca = FindTable(indices, entries, Tags.Loca);
			if (glyf >= 0 && entries[glyf].Transformed)
			{
				if (loca < 0 || !entries[loca].Transformed)
				{
					throw new InvalidDataException("A transformed glyf table needs a transformed loca table.");
				}

				if (!glyphXMins.ContainsKey(glyf))
				{
					(byte[] g, byte[] l, short[] xMins) = ReconstructGlyf(new ReadOnlySpan<byte>(stream, entries[glyf].Offset, entries[glyf].Length));
					output[glyf] = g;
					output[loca] = l;
					glyphXMins[glyf] = xMins;
				}
			}
			else if (loca >= 0 && entries[loca].Transformed)
			{
				throw new InvalidDataException("A transformed loca table needs a transformed glyf table.");
			}

			int hmtx = FindTable(indices, entries, Tags.Hmtx);
			if (hmtx >= 0 && entries[hmtx].Transformed && output[hmtx].IsEmpty)
			{
				int hhea = FindTable(indices, entries, Tags.Hhea);
				int maxp = FindTable(indices, entries, Tags.Maxp);
				if (glyf < 0 || !glyphXMins.TryGetValue(glyf, out short[]? xMins) || hhea < 0 || maxp < 0)
				{
					throw new InvalidDataException("A transformed hmtx table needs glyf, hhea and maxp tables.");
				}

				int numHMetrics = BigEndian.U16(output[hhea].Span, 34);
				int numGlyphs = BigEndian.U16(output[maxp].Span, 4);
				output[hmtx] = ReconstructHmtx(new ReadOnlySpan<byte>(stream, entries[hmtx].Offset, entries[hmtx].Length), numGlyphs, numHMetrics, xMins);
			}
		}

		var tables = new List<(uint, ReadOnlyMemory<byte>)>(numTables);
		for (int i = 0; i < numTables; i++)
		{
			if (output[i].IsEmpty && entries[i].Transformed)
			{
				throw new InvalidDataException("A transformed WOFF2 table was not reconstructed.");
			}

			tables.Add((entries[i].Tag, output[i]));
		}

		return SfntWriter.WriteCollection(fonts, tables, collection);
	}

	/// <summary>Reads a UIntBase128 (section 4.1).</summary>
	internal static uint ReadBase128(ref BigEndianReader r)
	{
		uint value = 0;
		for (int i = 0; i < 5; i++)
		{
			byte b = r.U8();
			if (i == 0 && b == 0x80)
			{
				throw new InvalidDataException("UIntBase128 with a leading zero.");
			}

			if ((value & 0xFE000000) != 0)
			{
				throw new InvalidDataException("UIntBase128 overflow.");
			}

			value = (value << 7) | (uint)(b & 0x7F);
			if ((b & 0x80) == 0)
			{
				return value;
			}
		}

		throw new InvalidDataException("UIntBase128 longer than 5 bytes.");
	}

	/// <summary>Reads a 255UInt16 (section 4.1).</summary>
	internal static int Read255UInt16(ref BigEndianReader r)
	{
		byte code = r.U8();
		return code switch
		{
			253 => r.U16(),
			255 => r.U8() + 253,
			254 => r.U8() + 506,
			_ => code,
		};
	}

	private static List<(uint Flavor, int[] Indices)> ReadCollectionDirectory(ref BigEndianReader r, int numTables)
	{
		uint version = r.U32();
		if (version is not 0x00010000 and not 0x00020000)
		{
			throw new InvalidDataException("Unsupported WOFF2 collection version.");
		}

		int numFonts = Read255UInt16(ref r);
		if (numFonts == 0 || numFonts > FontLimits.MaxCollectionFaces)
		{
			throw new InvalidDataException("Invalid number of fonts in the WOFF2 collection.");
		}

		var fonts = new List<(uint Flavor, int[] Indices)>(numFonts);
		for (int f = 0; f < numFonts; f++)
		{
			int count = Read255UInt16(ref r);
			uint flavor = r.U32();
			if (count == 0 || count > numTables)
			{
				throw new InvalidDataException("Invalid WOFF2 collection font entry.");
			}

			var indices = new int[count];
			for (int i = 0; i < count; i++)
			{
				indices[i] = Read255UInt16(ref r);
				if (indices[i] >= numTables)
				{
					throw new InvalidDataException("WOFF2 collection table index out of range.");
				}
			}

			fonts.Add((flavor, indices));
		}

		return fonts;
	}

	private static byte[] Decompress(ReadOnlySpan<byte> compressed, int expected)
	{
#if !NET
		throw new NotSupportedException("WOFF2 fonts need Brotli, which .NET Framework does not have.");
#else
		var output = new byte[Math.Min(expected, 1 << 20)];
		int written = 0;
		using BrotliDecoder decoder = default;
		while (true)
		{
			if (written == output.Length && output.Length < expected)
			{
				Array.Resize(ref output, (int)Math.Min((long)output.Length * 2, expected));
			}

			OperationStatus status = decoder.Decompress(compressed, output.AsSpan(written), out int consumed, out int produced);
			compressed = compressed.Slice(consumed);
			written += produced;
			switch (status)
			{
				case OperationStatus.Done:
					if (written != expected)
					{
						throw new InvalidDataException("The WOFF2 data does not decompress to the declared size.");
					}

					return output;

				case OperationStatus.DestinationTooSmall:
					if (written >= expected)
					{
						throw new InvalidDataException("The WOFF2 data decompresses to more than the declared size.");
					}

					break;

				case OperationStatus.NeedMoreData:
					throw new InvalidDataException("The WOFF2 compressed data is truncated.");

				default:
					throw new InvalidDataException("Corrupt WOFF2 compressed data.");
			}
		}
#endif
	}

	private static (byte[] Glyf, byte[] Loca, short[] XMins) ReconstructGlyf(ReadOnlySpan<byte> t)
	{
		var h = new BigEndianReader(t);
		h.U16(); // reserved
		int optionFlags = h.U16();
		int numGlyphs = h.U16();
		int indexFormat = h.U16();
		uint[] sizes = new uint[7];
		for (int i = 0; i < 7; i++)
		{
			sizes[i] = h.U32();
		}

		int pos = h.Position;
		var streams = new int[8];
		for (int i = 0; i < 7; i++)
		{
			streams[i] = pos;
			if (!BigEndian.InRange(t, pos, sizes[i]))
			{
				throw new InvalidDataException("Transformed glyf stream out of range.");
			}

			pos += (int)sizes[i];
		}

		int overlapBitmap = -1;
		if ((optionFlags & 1) != 0)
		{
			overlapBitmap = pos;
			BigEndian.Slice(t, pos, (numGlyphs + 7) / 8);
		}

		ReadOnlySpan<byte> nContourStream = t.Slice(streams[0], (int)sizes[0]);
		ReadOnlySpan<byte> nPointsStream = t.Slice(streams[1], (int)sizes[1]);
		ReadOnlySpan<byte> flagStream = t.Slice(streams[2], (int)sizes[2]);
		ReadOnlySpan<byte> glyphStream = t.Slice(streams[3], (int)sizes[3]);
		ReadOnlySpan<byte> compositeStream = t.Slice(streams[4], (int)sizes[4]);
		ReadOnlySpan<byte> bboxStream = t.Slice(streams[5], (int)sizes[5]);
		ReadOnlySpan<byte> instructionStream = t.Slice(streams[6], (int)sizes[6]);
		int bboxBitmapLength = 4 * ((numGlyphs + 31) / 32);
		ReadOnlySpan<byte> bboxBitmap = BigEndian.Slice(bboxStream, 0, bboxBitmapLength);

		var nContours = new BigEndianReader(nContourStream);
		var nPoints = new BigEndianReader(nPointsStream);
		var flags = new BigEndianReader(flagStream);
		var glyphs = new BigEndianReader(glyphStream);
		var composites = new BigEndianReader(compositeStream);
		var bboxes = new BigEndianReader(bboxStream, bboxBitmapLength);
		var instructions = new BigEndianReader(instructionStream);

		var glyf = new GrowableBuffer();
		var locaOffsets = new long[numGlyphs + 1];
		var xMins = new short[numGlyphs];
		var xs = new List<int>();
		var ys = new List<int>();
		var on = new List<bool>();
		var ends = new List<int>();
		for (int g = 0; g < numGlyphs; g++)
		{
			locaOffsets[g] = glyf.Length;
			short contours = nContours.I16();
			bool hasBBox = (bboxBitmap[g >> 3] & (0x80 >> (g & 7))) != 0;
			if (contours == 0)
			{
				if (hasBBox)
				{
					throw new InvalidDataException("An empty WOFF2 glyph has a bounding box.");
				}

				continue;
			}

			if (contours > 0)
			{
				xs.Clear();
				ys.Clear();
				on.Clear();
				ends.Clear();
				int total = 0;
				for (int c = 0; c < contours; c++)
				{
					total += Read255UInt16(ref nPoints);
					if (total > FontLimits.MaxGlyphPoints || total > flags.Remaining)
					{
						throw new InvalidDataException("Invalid WOFF2 point count.");
					}

					ends.Add(total - 1);
				}

				int x = 0, y = 0;
				for (int p = 0; p < total; p++)
				{
					int flag = flags.U8();
					(int dx, int dy) = ReadTriplet(flag & 0x7F, ref glyphs);
					x += dx;
					y += dy;
					xs.Add(x);
					ys.Add(y);
					on.Add((flag & 0x80) == 0);
				}

				int instructionLength = Read255UInt16(ref glyphs);
				ReadOnlySpan<byte> code = instructions.Bytes(instructionLength);
				short xMin, yMin, xMax, yMax;
				if (hasBBox)
				{
					xMin = bboxes.I16();
					yMin = bboxes.I16();
					xMax = bboxes.I16();
					yMax = bboxes.I16();
				}
				else
				{
					xMin = ToShort(xs.Min());
					yMin = ToShort(ys.Min());
					xMax = ToShort(xs.Max());
					yMax = ToShort(ys.Max());
				}

				xMins[g] = xMin;
				glyf.WriteU16((ushort)contours);
				glyf.WriteU16((ushort)xMin);
				glyf.WriteU16((ushort)yMin);
				glyf.WriteU16((ushort)xMax);
				glyf.WriteU16((ushort)yMax);
				foreach (int e in ends)
				{
					glyf.WriteU16((ushort)e);
				}

				glyf.WriteU16((ushort)instructionLength);
				glyf.Write(code);
				bool overlap = overlapBitmap >= 0 && (t[overlapBitmap + (g >> 3)] & (0x80 >> (g & 7))) != 0;
				for (int p = 0; p < total; p++)
				{
					// Uncompressed flags: 16-bit deltas for x and y.
					glyf.WriteU8((byte)((on[p] ? 1 : 0) | (p == 0 && overlap ? OverlapSimple : 0)));
				}

				int prev = 0;
				for (int p = 0; p < total; p++)
				{
					glyf.WriteU16((ushort)ToShort(xs[p] - prev));
					prev = xs[p];
				}

				prev = 0;
				for (int p = 0; p < total; p++)
				{
					glyf.WriteU16((ushort)ToShort(ys[p] - prev));
					prev = ys[p];
				}
			}
			else
			{
				if (contours != -1 || !hasBBox)
				{
					throw new InvalidDataException("Invalid WOFF2 composite glyph.");
				}

				short xMin = bboxes.I16(), yMin = bboxes.I16(), xMax = bboxes.I16(), yMax = bboxes.I16();
				xMins[g] = xMin;
				int start = composites.Position;
				bool haveInstructions = false;
				int componentFlags;
				int guard = 0;
				do
				{
					if (++guard > FontLimits.MaxCompositeComponents)
					{
						throw new InvalidDataException("Too many composite components.");
					}

					componentFlags = composites.U16();
					haveInstructions |= (componentFlags & 0x0100) != 0;
					int argBytes = (componentFlags & 0x0001) != 0 ? 4 : 2;
					int transformBytes = (componentFlags & 0x0008) != 0 ? 2 : (componentFlags & 0x0040) != 0 ? 4 : (componentFlags & 0x0080) != 0 ? 8 : 0;
					composites.Skip(2 + argBytes + transformBytes);
				}
				while ((componentFlags & 0x0020) != 0);

				ReadOnlySpan<byte> componentData = compositeStream.Slice(start, composites.Position - start);
				glyf.WriteU16(0xFFFF);
				glyf.WriteU16((ushort)xMin);
				glyf.WriteU16((ushort)yMin);
				glyf.WriteU16((ushort)xMax);
				glyf.WriteU16((ushort)yMax);
				glyf.Write(componentData);
				if (haveInstructions)
				{
					int instructionLength = Read255UInt16(ref glyphs);
					glyf.WriteU16((ushort)instructionLength);
					glyf.Write(instructions.Bytes(instructionLength));
				}
			}

			glyf.Align(indexFormat == 0 ? 2 : 4);
		}

		locaOffsets[numGlyphs] = glyf.Length;
		byte[] loca;
		if (indexFormat == 0)
		{
			if (glyf.Length > 0x1FFFE)
			{
				throw new InvalidDataException("The glyf table is too large for short loca offsets.");
			}

			loca = new byte[2 * (numGlyphs + 1)];
			for (int i = 0; i <= numGlyphs; i++)
			{
				BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(2 * i), (ushort)(locaOffsets[i] / 2));
			}
		}
		else
		{
			loca = new byte[4 * (numGlyphs + 1)];
			for (int i = 0; i <= numGlyphs; i++)
			{
				BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(4 * i), (uint)locaOffsets[i]);
			}
		}

		return (glyf.ToArray(), loca, xMins);
	}

	private static short ToShort(int value)
		=> value is >= short.MinValue and <= short.MaxValue ? (short)value : throw new InvalidDataException("Glyph coordinate out of range.");

	/// <summary>Decodes one point of the triplet encoding (section 5.2) for the 7-bit flag index.</summary>
	internal static (int Dx, int Dy) ReadTriplet(int index, ref BigEndianReader glyphs)
	{
		if (index < 10)
		{
			int b = glyphs.U8();
			int dy = ((index & 14) << 7) + b;
			return (0, (index & 1) != 0 ? dy : -dy);
		}

		if (index < 20)
		{
			int b = glyphs.U8();
			int dx = (((index - 10) & 14) << 7) + b;
			return ((index & 1) != 0 ? dx : -dx, 0);
		}

		if (index < 84)
		{
			int i = index - 20;
			int b = glyphs.U8();
			int dx = 1 + (i & 0x30) + (b >> 4);
			int dy = 1 + ((i & 0x0C) << 2) + (b & 0x0F);
			return (Signed(dx, i & 1), Signed(dy, (i >> 1) & 1));
		}

		if (index < 120)
		{
			int i = index - 84;
			int b0 = glyphs.U8(), b1 = glyphs.U8();
			int dx = 1 + ((i / 12) << 8) + b0;
			int dy = 1 + (((i % 12) >> 2) << 8) + b1;
			return (Signed(dx, i & 1), Signed(dy, (i >> 1) & 1));
		}

		if (index < 124)
		{
			int b0 = glyphs.U8(), b1 = glyphs.U8(), b2 = glyphs.U8();
			int dx = (b0 << 4) | (b1 >> 4);
			int dy = ((b1 & 0x0F) << 8) | b2;
			return (Signed(dx, index & 1), Signed(dy, (index >> 1) & 1));
		}

		{
			int dx = glyphs.U16(), dy = glyphs.U16();
			return (Signed(dx, index & 1), Signed(dy, (index >> 1) & 1));
		}
	}

	private static int Signed(int value, int positive) => positive != 0 ? value : -value;

	private static byte[] ReconstructHmtx(ReadOnlySpan<byte> t, int numGlyphs, int numHMetrics, short[] xMins)
	{
		var r = new BigEndianReader(t);
		int flags = r.U8();
		if ((flags & 0xFC) != 0 || numHMetrics < 1 || numHMetrics > numGlyphs)
		{
			throw new InvalidDataException("Invalid transformed hmtx table.");
		}

		var advances = new ushort[numHMetrics];
		for (int i = 0; i < numHMetrics; i++)
		{
			advances[i] = r.U16();
		}

		var lsbs = new short[numGlyphs];
		for (int i = 0; i < numHMetrics; i++)
		{
			lsbs[i] = (flags & 1) != 0 ? XMin(xMins, i) : r.I16();
		}

		for (int i = numHMetrics; i < numGlyphs; i++)
		{
			lsbs[i] = (flags & 2) != 0 ? XMin(xMins, i) : r.I16();
		}

		var output = new byte[(4 * numHMetrics) + (2 * (numGlyphs - numHMetrics))];
		for (int i = 0; i < numHMetrics; i++)
		{
			BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4 * i), advances[i]);
			BinaryPrimitives.WriteInt16BigEndian(output.AsSpan((4 * i) + 2), lsbs[i]);
		}

		for (int i = numHMetrics; i < numGlyphs; i++)
		{
			BinaryPrimitives.WriteInt16BigEndian(output.AsSpan((4 * numHMetrics) + (2 * (i - numHMetrics))), lsbs[i]);
		}

		return output;
	}

	private static int FindTable(int[] indices, Entry[] entries, uint tag)
	{
		foreach (int i in indices)
		{
			if (entries[i].Tag == tag)
			{
				return i;
			}
		}

		return -1;
	}

	private static short XMin(short[] xMins, int glyph) => glyph < xMins.Length ? xMins[glyph] : (short)0;

	private static uint[] BuildKnownTags()
	{
		string[] names =
		[
			"cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca", "prep", "CFF ",
			"VORG", "EBDT", "EBLC", "gasp", "hdmx", "kern", "LTSH", "PCLT", "VDMX", "vhea", "vmtx", "BASE", "GDEF", "GPOS",
			"GSUB", "EBSC", "JSTF", "MATH", "CBDT", "CBLC", "COLR", "CPAL", "SVG ", "sbix", "acnt", "avar", "bdat", "bloc",
			"bsln", "cvar", "fdsc", "feat", "fmtx", "fvar", "gvar", "hsty", "just", "lcar", "mort", "morx", "opbd", "prop",
			"trak", "Zapf", "Silf", "Glat", "Gloc", "Feat", "Sill",
		];
		return Array.ConvertAll(names, Tags.Make);
	}

	private readonly record struct Entry(uint Tag, uint OrigLength, bool Transformed, int Offset, int Length);

	/// <summary>A byte buffer that grows with the data actually written, bounded by the font size limit.</summary>
	private sealed class GrowableBuffer
	{
		private byte[] buffer = new byte[4096];

		public int Length { get; private set; }

		public void WriteU8(byte value)
		{
			this.Ensure(1);
			this.buffer[this.Length++] = value;
		}

		public void WriteU16(ushort value)
		{
			this.Ensure(2);
			BinaryPrimitives.WriteUInt16BigEndian(this.buffer.AsSpan(this.Length), value);
			this.Length += 2;
		}

		public void Write(ReadOnlySpan<byte> data)
		{
			this.Ensure(data.Length);
			data.CopyTo(this.buffer.AsSpan(this.Length));
			this.Length += data.Length;
		}

		public void Align(int alignment)
		{
			while (this.Length % alignment != 0)
			{
				this.WriteU8(0);
			}
		}

		public byte[] ToArray() => this.buffer.AsSpan(0, this.Length).ToArray();

		private void Ensure(int extra)
		{
			long needed = (long)this.Length + extra;
			if (needed > FontLimits.MaxFontFileSize)
			{
				throw new InvalidDataException("The decoded font is too large.");
			}

			if (needed > this.buffer.Length)
			{
				Array.Resize(ref this.buffer, (int)Math.Min(Math.Max(needed, this.buffer.Length * 2L), FontLimits.MaxFontFileSize));
			}
		}
	}
}
