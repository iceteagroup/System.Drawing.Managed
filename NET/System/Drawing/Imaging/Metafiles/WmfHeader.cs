// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>
/// Header of a Windows Metafile ([MS-WMF] 2.3.2.2 META_HEADER, optionally preceded by the 2.3.2.3 placeable header).
/// </summary>
/// <remarks>
/// <para>
/// Contract between the WMF streams: the Metafile/Image stream (42/wmf) implements this file; the player stream
/// (42/wmf-player) only reads it and may construct instances in its tests. Changes go through the coordinator.
/// </para>
/// <para>
/// The checksum of the placeable header (the XOR of its first ten 16-bit words, [MS-WMF] 2.3.2.3) is computed and
/// exposed by <see cref="IsChecksumValid"/> but a mismatch is tolerated: Windows (GDI and GDI+) does not reject placeable
/// metafiles with a wrong checksum, and many files in the wild have one, so a strict check would refuse files that
/// GDI+ displays.
/// </para>
/// <para>
/// A metafile without a placeable header stores no frame and no resolution. Like the placeable files written by most
/// producers (and the twips that the MM_ANISOTROPIC playback of such files assumes), its logical units are taken as
/// 1440 per inch, and the frame is the first window set by META_SETWINDOWORG/META_SETWINDOWEXT ([MS-WMF] 3.1.3: the
/// metafile defines the window, the player defines the viewport), or else the extent of the coordinates drawn by the
/// first records (bounded scan).
/// </para>
/// </remarks>
internal sealed class WmfHeader
{
	/// <summary>The key that starts a placeable metafile ([MS-WMF] 2.3.2.3).</summary>
	public const uint PlaceableKey = 0x9AC6CDD7;

	/// <summary>The size in bytes of the placeable header.</summary>
	public const int PlaceableHeaderSize = 22;

	/// <summary>The size in bytes of the META_HEADER record (HeaderSize 9 WORDs).</summary>
	public const int MetaHeaderSize = 18;

	/// <summary>The logical units per inch assumed for a metafile without a placeable header (twips).</summary>
	public const int DefaultUnitsPerInch = 1440;

	/// <summary>The maximum number of records read to infer the frame of a metafile without a placeable header.</summary>
	internal const int MaxInferenceRecords = 100_000;

	/// <summary>The maximum number of points read from one record to infer the frame.</summary>
	private const int MaxInferencePoints = 1_000_000;

	/// <summary>Gets a value indicating whether the file starts with the placeable header (key 0x9AC6CDD7).</summary>
	public bool IsPlaceable { get; init; }

	/// <summary>
	/// Gets the picture frame in logical units: the placeable header's bounding box, or for a plain WMF the frame
	/// inferred from SETWINDOWORG/SETWINDOWEXT (or the drawn extent). The width and height are positive.
	/// </summary>
	public Rectangle Bounds { get; init; }

	/// <summary>Gets the logical units per inch (placeable header <c>Inch</c>; 1440 when inferred).</summary>
	public int UnitsPerInch { get; init; }

	/// <summary>Gets the total size of the metafile in bytes (header included), as declared.</summary>
	public long Size { get; init; }

	/// <summary>Gets the byte offset of the first record (after the placeable header and META_HEADER).</summary>
	public int RecordsOffset { get; init; }

	/// <summary>Gets the META_HEADER <c>Type</c>: 1 (memory metafile) or 2 (disk metafile).</summary>
	public short MetafileType { get; init; }

	/// <summary>Gets the META_HEADER <c>HeaderSize</c> in WORDs (always 9).</summary>
	public short HeaderSizeWords { get; init; }

	/// <summary>Gets the META_HEADER <c>Version</c>: 0x0100 or 0x0300.</summary>
	public short Version { get; init; }

	/// <summary>Gets the META_HEADER <c>Size</c>: the size of the metafile in WORDs, without the placeable header.</summary>
	public uint SizeWords { get; init; }

	/// <summary>Gets the META_HEADER <c>NumberOfObjects</c>: the size of the object table.</summary>
	public ushort NumberOfObjects { get; init; }

	/// <summary>Gets the META_HEADER <c>MaxRecord</c>: the size in WORDs of the largest record.</summary>
	public uint MaxRecord { get; init; }

	/// <summary>Gets the META_HEADER <c>NumberOfMembers</c> (unused, should be 0).</summary>
	public ushort NumberOfMembers { get; init; }

	/// <summary>Gets the placeable header <c>HWmf</c> field (0 in a file).</summary>
	public short PlaceableHmf { get; init; }

	/// <summary>Gets the placeable header bounding box as stored (left, top, right, bottom), not normalized.</summary>
	public (short Left, short Top, short Right, short Bottom) PlaceableBoundingBox { get; init; }

	/// <summary>Gets the placeable header <c>Reserved</c> field.</summary>
	public int PlaceableReserved { get; init; }

	/// <summary>Gets the placeable header <c>Checksum</c> field as stored.</summary>
	public short PlaceableChecksum { get; init; }

	/// <summary>
	/// Gets a value indicating whether the placeable header checksum matches its first ten WORDs (always true without
	/// one).
	/// </summary>
	public bool IsChecksumValid { get; init; } = true;

	/// <summary>
	/// Returns whether the bytes start like a Windows Metafile (the placeable key, or a META_HEADER with Type 1 or 2,
	/// HeaderSize 9 and Version 0x0100 or 0x0300), without validating the rest of the header.
	/// </summary>
	/// <param name="data">The first bytes of the file (at least 4 for the placeable key, 6 for a META_HEADER).</param>
	/// <returns><see langword="true"/> when the data has a WMF signature.</returns>
	public static bool HasSignature(ReadOnlySpan<byte> data)
	{
		if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == PlaceableKey)
		{
			return true;
		}

		return IsMetaHeader(data);
	}

	/// <summary>
	/// Reads the header. Returns <c>false</c> (and <c>null</c>) when the bytes are not a WMF; throws
	/// <see cref="ArgumentException"/> ("Parameter is not valid.") when they are a WMF with a corrupt header.
	/// </summary>
	public static bool TryRead(ReadOnlySpan<byte> data, out WmfHeader? header)
	{
		header = null;
		if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == PlaceableKey)
		{
			header = ReadPlaceable(data);
			return true;
		}

		if (!IsMetaHeader(data))
		{
			return false;
		}

		if (data.Length < MetaHeaderSize)
		{
			throw Invalid();
		}

		(short type, short headerSize, short version, uint sizeWords, ushort objects, uint maxRecord, ushort members) = ReadMetaHeader(data);
		Rectangle bounds = InferBounds(data, MetaHeaderSize);
		header = new WmfHeader
		{
			IsPlaceable = false,
			Bounds = bounds,
			UnitsPerInch = DefaultUnitsPerInch,
			Size = (long)sizeWords * 2,
			RecordsOffset = MetaHeaderSize,
			MetafileType = type,
			HeaderSizeWords = headerSize,
			Version = version,
			SizeWords = sizeWords,
			NumberOfObjects = objects,
			MaxRecord = maxRecord,
			NumberOfMembers = members,
		};
		return true;
	}

	/// <summary>Returns the exception GDI+ throws for invalid image data.</summary>
	internal static ArgumentException Invalid() => new("Parameter is not valid.");

	private static bool IsMetaHeader(ReadOnlySpan<byte> data)
	{
		if (data.Length < 6)
		{
			return false;
		}

		ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data);
		ushort headerSize = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
		ushort version = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
		return type is 1 or 2 && headerSize == 9 && version is 0x0100 or 0x0300;
	}

	private static WmfHeader ReadPlaceable(ReadOnlySpan<byte> data)
	{
		if (data.Length < PlaceableHeaderSize + MetaHeaderSize)
		{
			throw Invalid();
		}

		short hmf = BinaryPrimitives.ReadInt16LittleEndian(data[4..]);
		short left = BinaryPrimitives.ReadInt16LittleEndian(data[6..]);
		short top = BinaryPrimitives.ReadInt16LittleEndian(data[8..]);
		short right = BinaryPrimitives.ReadInt16LittleEndian(data[10..]);
		short bottom = BinaryPrimitives.ReadInt16LittleEndian(data[12..]);
		ushort inch = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
		int reserved = BinaryPrimitives.ReadInt32LittleEndian(data[16..]);
		ushort checksum = BinaryPrimitives.ReadUInt16LittleEndian(data[20..]);

		ushort computed = 0;
		for (int i = 0; i < 20; i += 2)
		{
			computed ^= BinaryPrimitives.ReadUInt16LittleEndian(data[i..]);
		}

		// an empty frame or a zero resolution cannot be mapped anywhere.
		Rectangle bounds = Normalize(left, top, right, bottom);
		if (bounds.Width == 0 || bounds.Height == 0 || inch == 0)
		{
			throw Invalid();
		}

		ReadOnlySpan<byte> meta = data[PlaceableHeaderSize..];
		if (!IsMetaHeader(meta))
		{
			throw Invalid();
		}

		(short type, short headerSize, short version, uint sizeWords, ushort objects, uint maxRecord, ushort members) = ReadMetaHeader(meta);
		return new WmfHeader
		{
			IsPlaceable = true,
			Bounds = bounds,
			UnitsPerInch = inch,
			Size = PlaceableHeaderSize + ((long)sizeWords * 2),
			RecordsOffset = PlaceableHeaderSize + MetaHeaderSize,
			MetafileType = type,
			HeaderSizeWords = headerSize,
			Version = version,
			SizeWords = sizeWords,
			NumberOfObjects = objects,
			MaxRecord = maxRecord,
			NumberOfMembers = members,
			PlaceableHmf = hmf,
			PlaceableBoundingBox = (left, top, right, bottom),
			PlaceableReserved = reserved,
			PlaceableChecksum = unchecked((short)checksum),
			IsChecksumValid = checksum == computed,
		};
	}

	private static (short Type, short HeaderSize, short Version, uint SizeWords, ushort Objects, uint MaxRecord, ushort Members) ReadMetaHeader(ReadOnlySpan<byte> meta)
	{
		short type = BinaryPrimitives.ReadInt16LittleEndian(meta);
		short headerSize = BinaryPrimitives.ReadInt16LittleEndian(meta[2..]);
		short version = BinaryPrimitives.ReadInt16LittleEndian(meta[4..]);
		uint sizeWords = BinaryPrimitives.ReadUInt32LittleEndian(meta[6..]);
		ushort objects = BinaryPrimitives.ReadUInt16LittleEndian(meta[10..]);
		uint maxRecord = BinaryPrimitives.ReadUInt32LittleEndian(meta[12..]);
		ushort members = BinaryPrimitives.ReadUInt16LittleEndian(meta[16..]);

		// the declared size must at least hold the header itself. A declared size that differs from the length of the
		// data is tolerated (many writers get it wrong): the records are read up to META_EOF or the end of the data.
		if (sizeWords < 9)
		{
			throw Invalid();
		}

		return (type, headerSize, version, sizeWords, objects, maxRecord, members);
	}

	private static Rectangle Normalize(int left, int top, int right, int bottom)
		=> Rectangle.FromLTRB(Math.Min(left, right), Math.Min(top, bottom), Math.Max(left, right), Math.Max(top, bottom));

	/// <summary>
	/// Infers the frame of a metafile without a placeable header: the first window set by META_SETWINDOWORG and
	/// META_SETWINDOWEXT, or else the bounds of the coordinates of the drawing records. At most
	/// <see cref="MaxInferenceRecords"/> records are read. Returns a 1x1 frame at the origin when nothing is found.
	/// </summary>
	private static Rectangle InferBounds(ReadOnlySpan<byte> data, int offset)
	{
		const ushort SetWindowOrg = 0x020B;
		const ushort SetWindowExt = 0x020C;

		int? orgX = null, orgY = null, extX = null, extY = null;
		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

		for (int count = 0; count < MaxInferenceRecords; count++)
		{
			if (offset > data.Length - 6)
			{
				break;
			}

			uint sizeWords = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
			ushort function = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 4)..]);
			if (function == 0 || sizeWords < 3 || sizeWords > (uint)(data.Length - offset) / 2)
			{
				// META_EOF, or a malformed or truncated record.
				break;
			}

			int length = (int)sizeWords * 2;
			ReadOnlySpan<byte> p = data.Slice(offset + 6, length - 6);
			offset += length;

			switch (function)
			{
				case SetWindowOrg when orgX is null && p.Length >= 4:
					orgY = I16(p, 0);
					orgX = I16(p, 1);
					break;

				case SetWindowExt when extX is null && p.Length >= 4:
					extY = I16(p, 0);
					extX = I16(p, 1);
					break;

				default:
					AccumulateExtent(function, p, ref minX, ref minY, ref maxX, ref maxY);
					break;
			}
		}

		if (extX is int ex && extY is int ey && ex != 0 && ey != 0)
		{
			int ox = orgX ?? 0;
			int oy = orgY ?? 0;
			return Normalize(ox, oy, ox + ex, oy + ey);
		}

		if (minX <= maxX && minY <= maxY && maxX > minX && maxY > minY)
		{
			return Rectangle.FromLTRB(minX, minY, maxX, maxY);
		}

		return new Rectangle(0, 0, 1, 1);
	}

	/// <summary>Adds the coordinates of a drawing record ([MS-WMF] 2.3.3; parameters in reverse order) to the extent.</summary>
	private static void AccumulateExtent(ushort function, ReadOnlySpan<byte> p, ref int minX, ref int minY, ref int maxX, ref int maxY)
	{
		void Add(int x, int y, ref int minX, ref int minY, ref int maxX, ref int maxY)
		{
			minX = Math.Min(minX, x);
			minY = Math.Min(minY, y);
			maxX = Math.Max(maxX, x);
			maxY = Math.Max(maxY, y);
		}

		switch (function)
		{
			// META_LINETO, META_MOVETO: y, x.
			case 0x0213:
			case 0x0214:
				if (p.Length >= 4)
				{
					Add(I16(p, 1), I16(p, 0), ref minX, ref minY, ref maxX, ref maxY);
				}

				break;

			// META_RECTANGLE, META_ELLIPSE, META_ROUNDRECT, META_ARC, META_PIE, META_CHORD: the box is the last
			// four parameters (bottom, right, top, left).
			case 0x041B:
			case 0x0418:
			case 0x061C:
			case 0x0817:
			case 0x081A:
			case 0x0830:
				if (p.Length >= 8)
				{
					int n = p.Length / 2;
					Add(I16(p, n - 1), I16(p, n - 2), ref minX, ref minY, ref maxX, ref maxY);
					Add(I16(p, n - 3), I16(p, n - 4), ref minX, ref minY, ref maxX, ref maxY);
				}

				break;

			// META_POLYGON, META_POLYLINE: count, then x/y pairs.
			case 0x0324:
			case 0x0325:
				if (p.Length >= 2)
				{
					int points = Math.Min(Math.Min((int)(ushort)I16(p, 0), (p.Length - 2) / 4), MaxInferencePoints);
					for (int i = 0; i < points; i++)
					{
						Add(I16(p, 1 + (i * 2)), I16(p, 2 + (i * 2)), ref minX, ref minY, ref maxX, ref maxY);
					}
				}

				break;

			// META_POLYPOLYGON: polygon count, point counts, then x/y pairs.
			case 0x0538:
				if (p.Length >= 2)
				{
					int polygons = (ushort)I16(p, 0);
					long total = 0;
					if (2 + ((long)polygons * 2) > p.Length)
					{
						break;
					}

					for (int i = 0; i < polygons; i++)
					{
						total += (ushort)I16(p, 1 + i);
					}

					int first = 1 + polygons;
					long available = ((p.Length / 2) - first) / 2;
					int points = (int)Math.Min(Math.Min(total, available), MaxInferencePoints);
					for (int i = 0; i < points; i++)
					{
						Add(I16(p, first + (i * 2)), I16(p, first + 1 + (i * 2)), ref minX, ref minY, ref maxX, ref maxY);
					}
				}

				break;

			// META_SETPIXEL: color (2 WORDs), y, x.
			case 0x041F:
				if (p.Length >= 8)
				{
					Add(I16(p, 3), I16(p, 2), ref minX, ref minY, ref maxX, ref maxY);
				}

				break;
		}
	}

	private static short I16(ReadOnlySpan<byte> p, int word) => BinaryPrimitives.ReadInt16LittleEndian(p[(word * 2)..]);
}
