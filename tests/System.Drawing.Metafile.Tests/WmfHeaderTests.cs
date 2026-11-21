// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging.Metafiles;
using Xunit;

namespace SdmMetafileTests;

/// <summary>Tests of <see cref="WmfHeader"/>: [MS-WMF] 2.3.2.2 META_HEADER and 2.3.2.3 META_PLACEABLE.</summary>
public class WmfHeaderTests
{
	[Fact]
	public void Placeable_ReadsFrameResolutionAndOffsets()
	{
		byte[] data = TestFiles.Placeable(-10, -20, 2870, 1420, 576);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.NotNull(header);
		Assert.True(header.IsPlaceable);
		Assert.Equal(Rectangle.FromLTRB(-10, -20, 2870, 1420), header.Bounds);
		Assert.Equal(576, header.UnitsPerInch);
		Assert.Equal(40, header.RecordsOffset);
		Assert.Equal(data.Length, header.Size);
		Assert.Equal(1, header.MetafileType);
		Assert.Equal(9, header.HeaderSizeWords);
		Assert.Equal(0x0300, header.Version);
		Assert.Equal((uint)(data.Length - 22) / 2, header.SizeWords);
		Assert.Equal(1, header.NumberOfObjects);
		Assert.True(header.IsChecksumValid);
		Assert.Equal(((short)-10, (short)-20, (short)2870, (short)1420), header.PlaceableBoundingBox);
	}

	[Fact]
	public void Placeable_WrongChecksumIsTolerated()
	{
		byte[] data = TestFiles.Placeable();
		data[20] ^= 0x55;

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.False(header!.IsChecksumValid);
		Assert.Equal(new Rectangle(0, 0, 2880, 1440), header.Bounds);
	}

	[Fact]
	public void Placeable_ReversedBoundingBoxIsNormalized()
	{
		byte[] data = TestFiles.Placeable();
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(6), 2880);
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(10), 0);
		TestFiles.FixChecksum(data);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(new Rectangle(0, 0, 2880, 1440), header!.Bounds);
	}

	[Theory]
	[InlineData(0, 0, 0, 1440, 1440)]
	[InlineData(0, 0, 2880, 0, 1440)]
	[InlineData(0, 0, 2880, 1440, 0)]
	public void Placeable_EmptyFrameOrZeroResolutionIsCorrupt(int left, int top, int right, int bottom, int inch)
	{
		byte[] data = TestFiles.Placeable();
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(6), (short)left);
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(8), (short)top);
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(10), (short)right);
		BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(12), (short)bottom);
		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(14), (ushort)inch);
		TestFiles.FixChecksum(data);

		ArgumentException e = Assert.Throws<ArgumentException>(() => WmfHeader.TryRead(data, out _));
		Assert.Equal("Parameter is not valid.", e.Message);
	}

	[Theory]
	[InlineData(4)]
	[InlineData(22)]
	[InlineData(39)]
	public void Placeable_TruncatedIsCorrupt(int length)
	{
		byte[] data = TestFiles.Placeable()[..length];
		Assert.Throws<ArgumentException>(() => WmfHeader.TryRead(data, out _));
	}

	[Fact]
	public void Placeable_WithoutMetaHeaderIsCorrupt()
	{
		byte[] data = TestFiles.Placeable();
		data[22 + 2] = 7; // HeaderSize must be 9
		Assert.Throws<ArgumentException>(() => WmfHeader.TryRead(data, out _));
	}

	[Fact]
	public void MetaHeader_SizeSmallerThanTheHeaderIsCorrupt()
	{
		byte[] data = TestFiles.PlainWithWindow(0, 0, 100, 100);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(6), 8);
		Assert.Throws<ArgumentException>(() => WmfHeader.TryRead(data, out _));
	}

	[Fact]
	public void MetaHeader_DeclaredSizeLargerThanTheDataIsTolerated()
	{
		byte[] data = TestFiles.PlainWithWindow(0, 0, 100, 100);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(6), uint.MaxValue);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal((long)uint.MaxValue * 2, header!.Size);
		Assert.Equal(new Rectangle(0, 0, 100, 100), header.Bounds);
	}

	[Fact]
	public void Plain_FrameIsTheWindow()
	{
		byte[] data = TestFiles.PlainWithWindow(100, 200, 3000, 1500);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.False(header!.IsPlaceable);
		Assert.Equal(new Rectangle(100, 200, 3000, 1500), header.Bounds);
		Assert.Equal(1440, header.UnitsPerInch);
		Assert.Equal(18, header.RecordsOffset);
		Assert.Equal(data.Length, header.Size);
	}

	[Fact]
	public void Plain_YUpWindowIsNormalized()
	{
		byte[] data = TestFiles.PlainWithWindow(0, 1000, 2000, -1000);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(new Rectangle(0, 0, 2000, 1000), header!.Bounds);
	}

	[Fact]
	public void Plain_WithoutWindowUsesTheDrawnExtent()
	{
		WmfWriter w = new();
		w.Rectangle(10, 20, 110, 70);
		w.Polyline((-5, 30), (50, 90));
		w.PolyPolygon(new[] { (0, 0), (200, 10), (5, 5) });
		byte[] data = w.Build(null);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(Rectangle.FromLTRB(-5, 0, 200, 90), header!.Bounds);
	}

	[Fact]
	public void Plain_WithoutDrawingHasAUnitFrame()
	{
		byte[] data = new WmfWriter().Build(null);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(new Rectangle(0, 0, 1, 1), header!.Bounds);
	}

	[Fact]
	public void Plain_TruncatedHeaderIsCorrupt()
	{
		byte[] data = TestFiles.PlainWithWindow(0, 0, 10, 10)[..10];
		Assert.Throws<ArgumentException>(() => WmfHeader.TryRead(data, out _));
	}

	[Fact]
	public void NotAMetafile_ReturnsFalse()
	{
		foreach (byte[] data in new[] { Array.Empty<byte>(), new byte[] { 1 }, new byte[] { 0xD7, 0xCD, 0xC6 }, TestFiles.Png(), " EMF EMF EMF EMF"u8.ToArray(), new byte[] { 1, 0, 9, 0, 0, 2 } })
		{
			Assert.False(WmfHeader.TryRead(data, out WmfHeader? header));
			Assert.Null(header);
			Assert.False(WmfHeader.HasSignature(data));
		}
	}

	[Fact]
	public void HugeRecordSizeStopsTheScan()
	{
		WmfWriter w = new();
		w.Rectangle(0, 0, 100, 50);
		byte[] data = w.Build(null);

		// the first record claims 4 G words.
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(18), uint.MaxValue);
		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(new Rectangle(0, 0, 1, 1), header!.Bounds);
	}

	[Fact]
	public void HugePointCountsAreBounded()
	{
		WmfWriter w = new();
		w.Rec(0x0325, 0xFFFF, 10, 20, 30, 40); // polyline claiming 65535 points, 2 present
		w.Rec(0x0538, 0x7FFF, 0xFFFF);         // polypolygon claiming 32767 polygons
		byte[] data = w.Build(null);

		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.Equal(Rectangle.FromLTRB(10, 20, 30, 40), header!.Bounds);
	}

	[Fact]
	public void ManyRecordsAreScannedWithinTheLimit()
	{
		WmfWriter w = new();
		for (int i = 0; i < 300_000; i++)
		{
			w.SetBkMode(1);
		}

		w.Rectangle(0, 0, 500, 500); // beyond the scan limit
		byte[] data = w.Build(null);

		Stopwatch watch = Stopwatch.StartNew();
		Assert.True(WmfHeader.TryRead(data, out WmfHeader? header));
		Assert.True(watch.ElapsedMilliseconds < 2000);
		Assert.Equal(new Rectangle(0, 0, 1, 1), header!.Bounds);
	}

	[Fact]
	public void RandomCorruptionOnlyThrowsArgumentException()
	{
		Random random = new(1234);
		byte[][] samples = [TestFiles.Placeable(), TestFiles.PlainWithWindow(0, 0, 300, 200)];
		for (int i = 0; i < 5000; i++)
		{
			byte[] data = (byte[])samples[i % 2].Clone();
			int changes = random.Next(1, 8);
			for (int c = 0; c < changes; c++)
			{
				data[random.Next(data.Length)] = (byte)random.Next(256);
			}

			if (random.Next(4) == 0)
			{
				data = data[..random.Next(data.Length)];
			}

			try
			{
				if (WmfHeader.TryRead(data, out WmfHeader? header))
				{
					Assert.True(header!.Bounds.Width > 0 && header.Bounds.Height > 0);
					Assert.True(header.UnitsPerInch > 0);
				}
			}
			catch (ArgumentException)
			{
			}
		}
	}
}
