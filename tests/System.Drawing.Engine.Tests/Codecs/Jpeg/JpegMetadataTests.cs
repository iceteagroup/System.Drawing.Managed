// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

public class JpegMetadataTests
{
	/// <summary>A TIFF writer for tests: IFDs at chosen offsets, values in either byte order.</summary>
	private sealed class Tiff
	{
		private readonly bool little;
		private readonly byte[] data = new byte[4096];

		public Tiff(bool little, int ifd0 = 8)
		{
			this.little = little;
			this.data[0] = this.data[1] = (byte)(little ? 'I' : 'M');
			this.U16(2, 42);
			this.U32(4, ifd0);
		}

		public int Length { get; set; } = 2048;

		public void U16(int at, int value)
		{
			if (this.little)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(this.data.AsSpan(at), (ushort)value);
			}
			else
			{
				BinaryPrimitives.WriteUInt16BigEndian(this.data.AsSpan(at), (ushort)value);
			}
		}

		public void U32(int at, long value)
		{
			if (this.little)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(this.data.AsSpan(at), (uint)value);
			}
			else
			{
				BinaryPrimitives.WriteUInt32BigEndian(this.data.AsSpan(at), (uint)value);
			}
		}

		/// <summary>Writes an IFD at <paramref name="at"/>; entries are (tag, type, count, value-or-offset writer).</summary>
		public void Ifd(int at, long next, params (int Tag, int Type, long Count, Action<int> Value)[] entries)
		{
			this.U16(at, entries.Length);
			for (int i = 0; i < entries.Length; i++)
			{
				int e = at + 2 + (i * 12);
				this.U16(e, entries[i].Tag);
				this.U16(e + 2, entries[i].Type);
				this.U32(e + 4, entries[i].Count);
				entries[i].Value(e + 8);
			}

			this.U32(at + 2 + (entries.Length * 12), next);
		}

		public void Bytes(int at, byte[] bytes) => bytes.CopyTo(this.data, at);

		public byte[] ToArray() => this.data.AsSpan(0, this.Length).ToArray();
	}

	private static List<PropertyEntry> Read(byte[] tiff)
	{
		var list = new List<PropertyEntry>();
		JpegExif.Read(tiff, list);
		return list;
	}

	private static Tiff Sample(bool little)
	{
		var t = new Tiff(little);
		t.Ifd(
			8,
			900,
			(0x010F, 2, 6, at => t.U32(at, 400)), // Make "Canon\0" out of line
			(0x0112, 3, 1, at => t.U16(at, 6)), // Orientation
			(0x011A, 5, 1, at => t.U32(at, 410)), // XResolution 300/1
			(0x011B, 5, 1, at => t.U32(at, 410)),
			(0x0128, 3, 1, at => t.U16(at, 2)),
			(0x8769, 4, 1, at => t.U32(at, 200)), // EXIF IFD
			(0x8825, 4, 1, at => t.U32(at, 600))); // GPS IFD
		t.Bytes(400, Encoding.ASCII.GetBytes("Canon\0"));
		t.U32(410, 300);
		t.U32(414, 1);

		t.Ifd(
			200,
			0,
			(0x829A, 5, 1, at => t.U32(at, 420)), // ExposureTime 1/250
			(0x8827, 3, 1, at => t.U16(at, 400)), // ISO
			(0x9204, 10, 1, at => t.U32(at, 428)), // ExposureBias -1/3
			(0x9286, 7, 4, at => t.Bytes(at, new byte[] { 1, 2, 3, 4 })), // UserComment
			(0xA005, 4, 1, at => t.U32(at, 700))); // Interop IFD
		t.U32(420, 1);
		t.U32(424, 250);
		t.U32(428, unchecked((uint)-1));
		t.U32(432, 3);

		t.Ifd(
			600,
			0,
			(0x0001, 2, 2, at => t.Bytes(at, new byte[] { (byte)'N', 0 })),
			(0x0002, 5, 3, at => t.U32(at, 440)));
		for (int i = 0; i < 6; i++)
		{
			t.U32(440 + (i * 4), i + 1);
		}

		t.Ifd(700, 0, (0x0001, 2, 4, at => t.Bytes(at, Encoding.ASCII.GetBytes("R98\0"))));

		t.Ifd(
			900,
			0,
			(0x0103, 3, 1, at => t.U16(at, 6)),
			(0x011A, 5, 1, at => t.U32(at, 410)),
			(0x0201, 4, 1, at => t.U32(at, 1000)),
			(0x0202, 4, 1, at => t.U32(at, 4)));
		t.Bytes(1000, new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 });
		return t;
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ReadsAllIfdsInBothByteOrders(bool little)
	{
		List<PropertyEntry> p = Read(Sample(little).ToArray());
		PropertyEntry Get(int id) => Assert.Single(p, e => e.Id == id);

		Assert.Equal("Canon\0", Encoding.ASCII.GetString(Get(0x010F).Value));
		Assert.Equal(2, Get(0x010F).Type);
		Assert.Equal(new byte[] { 6, 0 }, Get(0x0112).Value);
		Assert.Equal(new byte[] { 44, 1, 0, 0, 1, 0, 0, 0 }, Get(0x011A).Value);
		Assert.Equal(new byte[] { 1, 0, 0, 0, 250, 0, 0, 0 }, Get(0x829A).Value);
		Assert.Equal(new byte[] { 0x90, 1 }, Get(0x8827).Value);
		Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 3, 0, 0, 0 }, Get(0x9204).Value);
		Assert.Equal(10, Get(0x9204).Type);
		Assert.Equal(new byte[] { 1, 2, 3, 4 }, Get(0x9286).Value);
		Assert.Equal(new byte[] { (byte)'N', 0 }, Get(0x0001).Value);
		Assert.Equal(24, Get(0x0002).Value.Length);
		Assert.Equal(3, Get(0x0002).Value[8]);
		Assert.Equal("R98\0", Encoding.ASCII.GetString(Get(0x5041).Value));

		// IFD1 maps to the thumbnail ids; the thumbnail bytes become PropertyTagThumbnailData.
		Assert.Equal(new byte[] { 6, 0 }, Get(0x5023).Value);
		Assert.Equal(8, Get(0x502D).Value.Length);
		Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, Get(0x501B).Value);
		Assert.DoesNotContain(p, e => e.Id == 0x0201);
		Assert.Contains(p, e => e.Id == 0x8769);
		Assert.Contains(p, e => e.Id == 0x8825);
	}

	[Fact]
	public void IfdLoopsAreDetected()
	{
		var t = new Tiff(true);

		// IFD0 points to itself as EXIF IFD, GPS IFD and next IFD.
		t.Ifd(8, 8, (0x8769, 4, 1, at => t.U32(at, 8)), (0x8825, 4, 1, at => t.U32(at, 8)), (0x0112, 3, 1, at => t.U16(at, 1)));
		List<PropertyEntry> p = Read(t.ToArray());
		Assert.Single(p, e => e.Id == 0x0112);
	}

	[Fact]
	public void OutOfRangeOffsetsAndCountsAreSkipped()
	{
		var t = new Tiff(false) { Length = 300 };
		t.Ifd(
			8,
			0x7FFFFFF0,
			(0x010F, 2, 50, at => t.U32(at, 290)), // runs past the end
			(0x0110, 2, 0x40000000, at => t.U32(at, 20)), // huge count
			(0x0131, 99, 1, at => t.U32(at, 0)), // unknown type
			(0x8769, 4, 1, at => t.U32(at, 0xFFFFFF00)), // EXIF IFD out of range
			(0x0112, 3, 1, at => t.U16(at, 3)));
		List<PropertyEntry> p = Read(t.ToArray());
		Assert.Equal(new[] { 0x8769, 0x0112 }, p.Select(e => e.Id).ToArray());
	}

	[Fact]
	public void TruncatedIfdKeepsTheEntriesThatFit()
	{
		var t = new Tiff(true);
		t.Ifd(8, 0, (0x0112, 3, 1, at => t.U16(at, 8)), (0x0128, 3, 1, at => t.U16(at, 2)), (0x0131, 3, 1, at => t.U16(at, 2)));
		t.Length = 8 + 2 + 24 + 6;
		Assert.Equal(new[] { 0x0112, 0x0128 }, Read(t.ToArray()).Select(e => e.Id).ToArray());
	}

	[Theory]
	[InlineData(new byte[] { })]
	[InlineData(new byte[] { (byte)'I', (byte)'I', 42 })]
	[InlineData(new byte[] { (byte)'X', (byte)'X', 42, 0, 8, 0, 0, 0 })]
	[InlineData(new byte[] { (byte)'I', (byte)'I', 43, 0, 8, 0, 0, 0 })]
	[InlineData(new byte[] { (byte)'I', (byte)'I', 42, 0, 255, 255, 255, 255 })]
	public void InvalidHeadersYieldNothing(byte[] tiff)
	{
		Assert.Empty(Read(tiff));
	}

	[Fact]
	public void ExifSurvivesEncodeAndDecode()
	{
		List<PropertyEntry> original = Read(Sample(false).ToArray());
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(24, 16), new JpegEncoderOptions { Properties = original });
		DecodedImage image = JpegDecoder.Decode(file);

		// The pixels are not rotated by the orientation tag.
		Assert.Equal(24, image.Frames[0].Pixels.Width);
		foreach (PropertyEntry e in original)
		{
			if (e.Id is 0x8769 or 0x8825 or 0xA005)
			{
				Assert.Contains(image.Properties, p => p.Id == e.Id);
				continue;
			}

			PropertyEntry copy = Assert.Single(image.Properties, p => p.Id == e.Id);
			Assert.Equal(e.Type, copy.Type);
			Assert.Equal(e.Value, copy.Value);
		}

		// EXIF resolution (300 dpi) does not override the JFIF density written from the buffer (96 dpi).
		Assert.Equal(96f, image.Frames[0].Pixels.DpiX);
		Assert.Contains(image.Properties, p => p.Id == 0x5090 && p.Value.Length == 128);
		Assert.Contains(image.Properties, p => p.Id == 0x5091 && p.Value.Length == 128);
	}

	[Fact]
	public void ExifResolutionIsUsedWithoutJfifDensity()
	{
		byte[] exif = Sample(true).ToArray();
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(8, 8));

		// Replace the JFIF APP0 (bytes 2..19) with the EXIF APP1.
		var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)((exif.Length + 8) >> 8), (byte)(exif.Length + 8) };
		bytes.AddRange(Encoding.ASCII.GetBytes("Exif\0\0"));
		bytes.AddRange(exif);
		bytes.AddRange(file.Skip(20));
		DecodedImage image = JpegDecoder.Decode(bytes.ToArray());
		Assert.Equal(300f, image.Frames[0].Pixels.DpiX);
	}

	[Fact]
	public void JfifDensityBecomesResolutionProperties()
	{
		var buffer = JpegTestImages.Colour(8, 8);
		buffer.DpiX = 72;
		buffer.DpiY = 144;
		DecodedImage image = JpegDecoder.Decode(JpegEncoder.Encode(buffer));
		Assert.Equal(new byte[] { 72, 0, 0, 0, 1, 0, 0, 0 }, Assert.Single(image.Properties, p => p.Id == 0x011A).Value);
		Assert.Equal(new byte[] { 144, 0, 0, 0, 1, 0, 0, 0 }, Assert.Single(image.Properties, p => p.Id == 0x011B).Value);
		Assert.Equal(new byte[] { 2, 0 }, Assert.Single(image.Properties, p => p.Id == 0x0128).Value);
		Assert.Equal(144f, image.Frames[0].Pixels.DpiY);
	}

	[Fact]
	public void IccProfileIsSplitAndReassembled()
	{
		byte[] profile = new byte[150_000];
		new Random(3).NextBytes(profile);
		var properties = new List<PropertyEntry> { new(0x8773, 1, profile) };
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(8, 8), new JpegEncoderOptions { Properties = properties });
		DecodedImage image = JpegDecoder.Decode(file);
		PropertyEntry icc = Assert.Single(image.Properties, p => p.Id == 0x8773);
		Assert.Equal(1, icc.Type);
		Assert.Equal(profile, icc.Value);
	}

	[Fact]
	public void IncompleteOrInconsistentIccChunksAreIgnored()
	{
		var m = new JpegMetadata();
		m.AddSegment(0xE2, Chunk(2, 3, 1));
		m.AddSegment(0xE2, Chunk(1, 3, 2));
		Assert.Null(m.GetIccProfile());

		m = new JpegMetadata();
		m.AddSegment(0xE2, Chunk(2, 2, 1));
		m.AddSegment(0xE2, Chunk(1, 2, 2));
		Assert.Equal(new byte[] { 2, 1 }, m.GetIccProfile());

		m = new JpegMetadata();
		m.AddSegment(0xE2, Chunk(1, 2, 1));
		m.AddSegment(0xE2, Chunk(2, 3, 2));
		Assert.Null(m.GetIccProfile());

		static byte[] Chunk(int sequence, int count, byte value) =>
			Encoding.ASCII.GetBytes("ICC_PROFILE\0").Concat(new[] { (byte)sequence, (byte)count, value }).ToArray();
	}

	[Fact]
	public void AdobeAndCommentSegmentsAreRead()
	{
		var m = new JpegMetadata();
		m.AddSegment(0xEE, new byte[] { (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 2 });
		m.AddSegment(0xFE, Encoding.ASCII.GetBytes("hello\0"));
		Assert.True(m.HasAdobe);
		Assert.Equal(2, m.AdobeTransform);
		Assert.Equal("hello", m.Comment);
	}

	[Fact]
	public void WriterPlacesTagsInTheirIfds()
	{
		var properties = new List<PropertyEntry>
		{
			new(0x0112, 3, new byte[] { 3, 0 }),
			new(0x9003, 2, Encoding.ASCII.GetBytes("2024:01:01 10:00:00\0")),
			new(0x0002, 5, new byte[24]),
			new(0x5041, 2, Encoding.ASCII.GetBytes("R98\0")),
			new(0x5090, 3, new byte[128]),
			new(0x501B, 1, new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }),
			new(0x5023, 3, new byte[] { 6, 0 }),
		};
		byte[] tiff = JpegExif.Write(properties)!;
		List<PropertyEntry> read = Read(tiff);
		Assert.Equal(new byte[] { 3, 0 }, Assert.Single(read, p => p.Id == 0x0112).Value);
		Assert.Single(read, p => p.Id == 0x9003);
		Assert.Single(read, p => p.Id == 0x0002);
		Assert.Single(read, p => p.Id == 0x5041);
		Assert.Single(read, p => p.Id == 0x5023);
		Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, Assert.Single(read, p => p.Id == 0x501B).Value);
		Assert.DoesNotContain(read, p => p.Id == 0x5090);
	}

	[Fact]
	public void LargeThumbnailIsDroppedToFitTheSegment()
	{
		var properties = new List<PropertyEntry>
		{
			new(0x0112, 3, new byte[] { 1, 0 }),
			new(0x501B, 1, new byte[70_000]),
		};
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(8, 8), new JpegEncoderOptions { Properties = properties });
		DecodedImage image = JpegDecoder.Decode(file);
		Assert.Contains(image.Properties, p => p.Id == 0x0112);
		Assert.DoesNotContain(image.Properties, p => p.Id == 0x501B);
	}
}
