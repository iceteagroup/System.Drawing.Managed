// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Turns the fields of a TIFF page into GDI+ property items: every field of the page's directory (GDI+ property ids are
/// the TIFF tag numbers), then the fields of its EXIF IFD, Interoperability IFD and GPS IFD (EXIF 2.3 / CIPA DC-008
/// section 4.6). Values are converted to little-endian, the byte order of <c>PropertyItem.Value</c>.
/// </summary>
/// <remarks>
/// GDI+ parity: unverified (whether GDI+ lists the structural fields such as StripOffsets, StripByteCounts and
/// JPEGTables as property items, and the order of the items).
/// </remarks>
internal static class TiffProperties
{
	/// <summary>The largest number of property items read from one page.</summary>
	public const int MaxEntries = 4096;

	/// <summary>The largest total size of the property values read from one page.</summary>
	public const long MaxValueBytes = 64L << 20;

	private const int InteropIndexId = 0x5041;
	private const int InteropVersionId = 0x5042;

	private enum IfdKind
	{
		Main,
		Exif,
		Interop,
		Gps,
	}

	/// <summary>Reads the property items of a page.</summary>
	/// <param name="directory">The page directory.</param>
	/// <returns>The items.</returns>
	public static List<PropertyEntry> Read(TiffDirectory directory)
	{
		var result = new List<PropertyEntry>();
		long total = 0;
		Add(directory, result, ref total, IfdKind.Main);
		uint exif = directory.GetUInt(TiffTags.ExifIfd, 0);
		uint gps = directory.GetUInt(TiffTags.GpsIfd, 0);
		var visited = new HashSet<long> { 0 };
		if (exif != 0 && visited.Add(exif) && TryRead(directory, exif) is TiffDirectory exifDir)
		{
			Add(exifDir, result, ref total, IfdKind.Exif);
			uint interop = exifDir.GetUInt(TiffTags.InteropIfd, 0);
			if (interop != 0 && visited.Add(interop) && TryRead(directory, interop) is TiffDirectory interopDir)
			{
				Add(interopDir, result, ref total, IfdKind.Interop);
			}
		}

		if (gps != 0 && visited.Add(gps) && TryRead(directory, gps) is TiffDirectory gpsDir)
		{
			Add(gpsDir, result, ref total, IfdKind.Gps);
		}

		return result;
	}

	private static TiffDirectory? TryRead(TiffDirectory main, long offset)
	{
		try
		{
			return TiffDirectory.Read(main.Data, main.DataLength, main.LittleEndian, offset);
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	private static void Add(TiffDirectory dir, List<PropertyEntry> result, ref long total, IfdKind kind)
	{
		foreach (TiffEntry e in dir.Entries)
		{
			int id = e.Tag;
			if (kind == IfdKind.Gps && id > 0x001F)
			{
				continue;
			}

			if (kind == IfdKind.Interop)
			{
				if (id == 1)
				{
					id = InteropIndexId;
				}
				else if (id == 2)
				{
					id = InteropVersionId;
				}
				else
				{
					continue;
				}
			}

			if (result.Count >= MaxEntries || total + e.Length > MaxValueBytes)
			{
				return;
			}

			total += e.Length;
			int type = e.Type == 13 ? PropertyTags.TypeLong : e.Type;
			result.Add(new PropertyEntry(id, (short)type, ToLittleEndian(dir.Raw(e), type, dir.LittleEndian)));
		}
	}

	private static byte[] ToLittleEndian(ReadOnlySpan<byte> raw, int type, bool little)
	{
		byte[] value = raw.ToArray();
		if (little)
		{
			return value;
		}

		int unit = type switch
		{
			3 or 8 => 2,
			4 or 9 or 11 or 5 or 10 => 4,
			12 => 8,
			_ => 1,
		};
		if (unit > 1)
		{
			for (int i = 0; i + unit <= value.Length; i += unit)
			{
				value.AsSpan(i, unit).Reverse();
			}
		}

		return value;
	}
}
