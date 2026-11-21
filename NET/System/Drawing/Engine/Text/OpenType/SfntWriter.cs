// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Writes sfnt fonts and collections from table data (used to rebuild WOFF/WOFF2 input).</summary>
internal static class SfntWriter
{
	/// <summary>Writes a single sfnt font.</summary>
	/// <param name="flavor">The sfnt version.</param>
	/// <param name="tables">The tables (any order; written sorted by tag).</param>
	public static byte[] Write(uint flavor, IReadOnlyList<(uint Tag, ReadOnlyMemory<byte> Data)> tables)
	{
		var indices = new int[tables.Count];
		for (int i = 0; i < indices.Length; i++)
		{
			indices[i] = i;
		}

		return WriteCollection([(flavor, indices)], tables, collection: false);
	}

	/// <summary>
	/// Writes a collection (or a single font when <paramref name="collection"/> is false and there is one font).
	/// Tables shared by several fonts are stored once.
	/// </summary>
	public static byte[] WriteCollection(IReadOnlyList<(uint Flavor, int[] TableIndices)> fonts, IReadOnlyList<(uint Tag, ReadOnlyMemory<byte> Data)> tables, bool collection = true)
	{
		long headerSize = collection ? 12 + (4L * fonts.Count) : 0;
		long directoriesSize = 0;
		foreach ((uint _, int[] indices) in fonts)
		{
			directoriesSize += 12 + (16L * indices.Length);
		}

		long size = headerSize + directoriesSize;
		var tableOffsets = new long[tables.Count];
		for (int i = 0; i < tables.Count; i++)
		{
			tableOffsets[i] = size;
			size += (tables[i].Data.Length + 3L) & ~3L;
		}

		if (size > FontLimits.MaxFontFileSize)
		{
			throw new InvalidDataException("The decoded font is too large.");
		}

		var output = new byte[size];
		Span<byte> o = output;
		long dir = headerSize;
		if (collection)
		{
			BinaryPrimitives.WriteUInt32BigEndian(o, SfntDirectory.CollectionTag);
			BinaryPrimitives.WriteUInt32BigEndian(o.Slice(4), 0x00010000);
			BinaryPrimitives.WriteUInt32BigEndian(o.Slice(8), (uint)fonts.Count);
		}

		for (int f = 0; f < fonts.Count; f++)
		{
			(uint flavor, int[] indices) = fonts[f];
			if (collection)
			{
				BinaryPrimitives.WriteUInt32BigEndian(o.Slice(12 + (4 * f)), (uint)dir);
			}

			int n = indices.Length;
			int pow = 1, log = 0;
			while (pow * 2 <= n)
			{
				pow *= 2;
				log++;
			}

			Span<byte> d = o.Slice((int)dir);
			BinaryPrimitives.WriteUInt32BigEndian(d, flavor);
			BinaryPrimitives.WriteUInt16BigEndian(d.Slice(4), (ushort)n);
			BinaryPrimitives.WriteUInt16BigEndian(d.Slice(6), (ushort)(pow * 16));
			BinaryPrimitives.WriteUInt16BigEndian(d.Slice(8), (ushort)log);
			BinaryPrimitives.WriteUInt16BigEndian(d.Slice(10), (ushort)((n - pow) * 16));
			int[] sorted = (int[])indices.Clone();
			Array.Sort(sorted, (a, b) => tables[a].Tag.CompareTo(tables[b].Tag));
			for (int i = 0; i < n; i++)
			{
				(uint tag, ReadOnlyMemory<byte> data) = tables[sorted[i]];
				Span<byte> r = d.Slice(12 + (16 * i));
				BinaryPrimitives.WriteUInt32BigEndian(r, tag);
				BinaryPrimitives.WriteUInt32BigEndian(r.Slice(4), SfntDirectory.ComputeChecksum(data.Span, tag == Tags.Head));
				BinaryPrimitives.WriteUInt32BigEndian(r.Slice(8), (uint)tableOffsets[sorted[i]]);
				BinaryPrimitives.WriteUInt32BigEndian(r.Slice(12), (uint)data.Length);
			}

			dir += 12 + (16 * n);
		}

		for (int i = 0; i < tables.Count; i++)
		{
			tables[i].Data.Span.CopyTo(o.Slice((int)tableOffsets[i]));
		}

		return output;
	}
}
