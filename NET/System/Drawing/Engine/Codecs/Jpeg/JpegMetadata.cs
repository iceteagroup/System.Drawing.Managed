// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Collects the application segments of a JPEG file (JFIF, EXIF, ICC, Adobe, comments).</summary>
internal sealed class JpegMetadata
{
	/// <summary>The largest ICC profile reassembled from APP2 chunks (255 chunks of at most 65519 bytes).</summary>
	private const int MaxIccChunks = 255;

	private byte[]?[]? iccChunks;
	private int iccCount;
	private bool iccInvalid;

	private static ReadOnlySpan<byte> JfifId => "JFIF\0"u8;

	private static ReadOnlySpan<byte> JfxxId => "JFXX\0"u8;

	private static ReadOnlySpan<byte> ExifId => "Exif\0"u8;

	private static ReadOnlySpan<byte> IccId => "ICC_PROFILE\0"u8;

	private static ReadOnlySpan<byte> AdobeId => "Adobe"u8;

	/// <summary>Gets a value indicating whether a JFIF APP0 segment was found.</summary>
	public bool HasJfif { get; private set; }

	/// <summary>Gets the JFIF density units (0 aspect ratio only, 1 dots per inch, 2 dots per cm).</summary>
	public int JfifUnits { get; private set; }

	/// <summary>Gets the JFIF horizontal density.</summary>
	public int JfifDensityX { get; private set; }

	/// <summary>Gets the JFIF vertical density.</summary>
	public int JfifDensityY { get; private set; }

	/// <summary>Gets a value indicating whether an Adobe APP14 segment was found.</summary>
	public bool HasAdobe { get; private set; }

	/// <summary>Gets the Adobe transform flag (0 none, 1 YCbCr, 2 YCCK).</summary>
	public int AdobeTransform { get; private set; }

	/// <summary>Gets the TIFF structure of the first EXIF APP1 segment, or <c>null</c>.</summary>
	public byte[]? Exif { get; private set; }

	/// <summary>Gets the embedded EXIF JPEG thumbnail that <see cref="Build"/> found, or <c>null</c>.</summary>
	public byte[]? Thumbnail { get; private set; }

	/// <summary>Gets the text of the first COM segment (Latin-1), or <c>null</c>.</summary>
	public string? Comment { get; private set; }

	/// <summary>Processes one APPn or COM segment.</summary>
	public void AddSegment(byte marker, ReadOnlySpan<byte> segment)
	{
		switch (marker)
		{
			case JpegTables.APP0:
				if (segment.StartsWith(JfifId) && segment.Length >= 12 && !this.HasJfif)
				{
					this.HasJfif = true;
					this.JfifUnits = segment[7];
					this.JfifDensityX = BinaryPrimitives.ReadUInt16BigEndian(segment[8..]);
					this.JfifDensityY = BinaryPrimitives.ReadUInt16BigEndian(segment[10..]);
				}

				// JFXX (extension thumbnails) is not exposed by GDI+ as far as documented; ignored.
				break;
			case JpegTables.APP1:
				if (this.Exif is null && segment.Length > 6 && segment.StartsWith(ExifId))
				{
					// "Exif\0" followed by a pad byte (normally 0).
					this.Exif = segment[6..].ToArray();
				}

				break;
			case JpegTables.APP2:
				if (segment.Length >= 14 && segment.StartsWith(IccId))
				{
					this.AddIccChunk(segment[12], segment[13], segment[14..]);
				}

				break;
			case JpegTables.APP14:
				if (segment.Length >= 12 && segment.StartsWith(AdobeId) && !this.HasAdobe)
				{
					this.HasAdobe = true;
					this.AdobeTransform = segment[11];
				}

				break;
			case JpegTables.COM:
				if (this.Comment is null)
				{
					this.Comment = RuntimeCompat.Latin1.GetString(segment).TrimEnd('\0');
				}

				break;
		}
	}

	/// <summary>Gets the reassembled ICC profile, or <c>null</c> when absent or incomplete.</summary>
	public byte[]? GetIccProfile()
	{
		if (this.iccChunks is null || this.iccInvalid)
		{
			return null;
		}

		int total = 0;
		foreach (byte[]? chunk in this.iccChunks)
		{
			if (chunk is null)
			{
				return null;
			}

			total += chunk.Length;
		}

		byte[] profile = new byte[total];
		int offset = 0;
		foreach (byte[]? chunk in this.iccChunks)
		{
			chunk!.CopyTo(profile, offset);
			offset += chunk.Length;
		}

		return profile;
	}

	private void AddIccChunk(int sequence, int count, ReadOnlySpan<byte> data)
	{
		// ICC.1 annex B.4: sequence numbers 1..count; every chunk carries the same count.
		if (count == 0 || count > MaxIccChunks || sequence == 0 || sequence > count)
		{
			this.iccInvalid = true;
			return;
		}

		if (this.iccChunks is null)
		{
			this.iccChunks = new byte[]?[count];
			this.iccCount = count;
		}

		if (count != this.iccCount || this.iccChunks[sequence - 1] is not null)
		{
			this.iccInvalid = true;
			return;
		}

		this.iccChunks[sequence - 1] = data.ToArray();
	}

	/// <summary>Builds the GDI+ property items and the resolution of the image.</summary>
	/// <param name="luminance">The quantization table of the first component (natural order), or <c>null</c>.</param>
	/// <param name="chrominance">The quantization table of the second component, or <c>null</c>.</param>
	/// <param name="properties">Receives the property items.</param>
	/// <param name="dpiX">Receives the horizontal resolution.</param>
	/// <param name="dpiY">Receives the vertical resolution.</param>
	public void Build(ushort[]? luminance, ushort[]? chrominance, List<PropertyEntry> properties, out float dpiX, out float dpiY)
	{
		if (this.Exif is not null)
		{
			this.Thumbnail = JpegExif.Read(this.Exif, properties);
		}

		dpiX = 96f;
		dpiY = 96f;

		// GDI+ parity: unverified (JFIF density versus EXIF resolution priority; units 0 reported as 96 dpi; the
		// 0x0128/0x011A/0x011B items GDI+ adds for a JFIF file without EXIF).
		if (this.HasJfif && this.JfifUnits is 1 or 2 && this.JfifDensityX > 0 && this.JfifDensityY > 0)
		{
			float scale = this.JfifUnits == 2 ? 2.54f : 1f;
			dpiX = this.JfifDensityX * scale;
			dpiY = this.JfifDensityY * scale;
			if (!properties.Exists(p => p.Id == 0x0128))
			{
				properties.Add(new PropertyEntry(0x0128, 3, BitConverter.GetBytes((short)(this.JfifUnits == 2 ? 3 : 2))));
				properties.Add(new PropertyEntry(0x011A, 5, Rational(this.JfifDensityX, 1)));
				properties.Add(new PropertyEntry(0x011B, 5, Rational(this.JfifDensityY, 1)));
			}
		}
		else if (TryRational(properties, 0x011A, out double x) && TryRational(properties, 0x011B, out double y) && x > 0 && y > 0)
		{
			int unit = 2;
			PropertyEntry unitEntry = properties.Find(p => p.Id == 0x0128);
			if (unitEntry.Value is { Length: >= 2 } && unitEntry.Type == 3)
			{
				unit = BinaryPrimitives.ReadUInt16LittleEndian(unitEntry.Value);
			}

			if (unit is 2 or 3)
			{
				double scale = unit == 3 ? 2.54 : 1;
				dpiX = (float)Math.Min(x * scale, 1e6);
				dpiY = (float)Math.Min(y * scale, 1e6);
			}
		}

		byte[]? icc = this.GetIccProfile();
		if (icc is not null)
		{
			properties.Add(new PropertyEntry(0x8773, 1, icc));
		}

		// GDI+ parity: unverified (table order: natural or zig-zag; grey images reporting the luminance table twice).
		if (luminance is not null)
		{
			properties.Add(new PropertyEntry(0x5090, 3, Shorts(luminance)));
			properties.Add(new PropertyEntry(0x5091, 3, Shorts(chrominance ?? luminance)));
		}
	}

	private static byte[] Shorts(ushort[] table)
	{
		byte[] value = new byte[table.Length * 2];
		for (int i = 0; i < table.Length; i++)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(value.AsSpan(i * 2), table[i]);
		}

		return value;
	}

	private static byte[] Rational(int numerator, int denominator)
	{
		byte[] value = new byte[8];
		BinaryPrimitives.WriteInt32LittleEndian(value, numerator);
		BinaryPrimitives.WriteInt32LittleEndian(value.AsSpan(4), denominator);
		return value;
	}

	private static bool TryRational(List<PropertyEntry> properties, int id, out double value)
	{
		value = 0;
		PropertyEntry entry = properties.Find(p => p.Id == id);
		if (entry.Value is not { Length: >= 8 } || entry.Type != 5)
		{
			return false;
		}

		uint n = BinaryPrimitives.ReadUInt32LittleEndian(entry.Value);
		uint d = BinaryPrimitives.ReadUInt32LittleEndian(entry.Value.AsSpan(4));
		if (d == 0)
		{
			return false;
		}

		value = (double)n / d;
		return true;
	}
}
