// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Ico;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// Icon resources of PE files (<see cref="PeIconReader"/>) and the icon size selection (<see cref="IcoDecoder.SelectBest"/>).
/// </summary>
public class IconResourceTests
{
	private static readonly byte[] Multi = IcoEncoder.Encode(new IcoImage[]
	{
		new(PixelTestHelper.Random(16, 16, PixelLayout.Format32bppArgb, 1)),
		new(PixelTestHelper.Random(32, 32, PixelLayout.Format8bppIndexed, 2)),
		new(PixelTestHelper.Random(48, 48, PixelLayout.Format32bppArgb, 3)),
	}, pngThreshold: 48);

	private static readonly byte[] Single = IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(24, 24, PixelLayout.Format4bppIndexed, 4)) });

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ExtractsGroupsAsIcoFiles(bool pe32Plus)
	{
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (5, null, Multi), (9, null, Single) }, pe32Plus);
		Assert.True(PeIconReader.IsPe(pe));
		Assert.Equal(2, PeIconReader.CountIconGroups(pe));

		byte[] first = PeIconReader.ExtractIconGroup(pe, 0)!;
		AssertSameImages(Multi, first);
		AssertSameImages(Single, PeIconReader.ExtractIconGroup(pe, 1)!);
		AssertSameImages(Single, PeIconReader.ExtractIconGroup(pe, -9)!);
		AssertSameImages(Multi, PeIconReader.ExtractIconGroup(pe, -5)!);

		// the PNG entry stays PNG.
		IReadOnlyList<IcoEntry> entries = IcoDecoder.ReadDirectory(first, null, out _);
		Assert.Equal(new[] { false, false, true }, entries.Select(e => e.IsPng));
		Assert.Equal(new[] { 32, 8, 32 }, entries.Select(e => e.BitCount));
	}

	[Fact]
	public void MissingGroupsReturnNull()
	{
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (5, null, Multi) });
		Assert.Null(PeIconReader.ExtractIconGroup(pe, 1));
		Assert.Null(PeIconReader.ExtractIconGroup(pe, 100));
		Assert.Null(PeIconReader.ExtractIconGroup(pe, -6));
		Assert.Null(PeIconReader.ExtractIconGroup(pe, int.MinValue));
		Assert.Null(PeIconReader.ExtractIconGroup(pe, -70000));
	}

	[Fact]
	public void NamedGroupsComeFirst()
	{
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (1, null, Single), (0, "MAINICON", Multi) });
		Assert.Equal(2, PeIconReader.CountIconGroups(pe));
		AssertSameImages(Multi, PeIconReader.ExtractIconGroup(pe, 0)!);
		AssertSameImages(Single, PeIconReader.ExtractIconGroup(pe, 1)!);
		AssertSameImages(Single, PeIconReader.ExtractIconGroup(pe, -1)!);
	}

	[Fact]
	public void MissingImagesAreSkipped()
	{
		// RT_ICON 2 (the 32 x 32 image) is missing.
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (1, null, Multi) }, skipIconId: 2);
		byte[] ico = PeIconReader.ExtractIconGroup(pe, 0)!;
		Assert.Equal(new[] { 16, 48 }, IcoDecoder.ReadDirectory(ico, null, out _).Select(e => e.Width));

		// a group whose only image is missing has no icon.
		byte[] none = PeTestWriter.Build(new (int, string?, byte[])[] { (1, null, Single) }, skipIconId: 1);
		Assert.Null(PeIconReader.ExtractIconGroup(none, 0));
	}

	[Fact]
	public void PeWithoutResources()
	{
		byte[] pe = PeTestWriter.Image(new byte[16]);

		// a zero root directory: no types.
		Assert.Equal(0, PeIconReader.CountIconGroups(pe));
		Assert.Null(PeIconReader.ExtractIconGroup(pe, 0));

		// no resource data directory at all.
		byte[] bare = (byte[])pe.Clone();
		int directories = 0x44 + 20 + 96;
		BinaryPrimitives.WriteUInt32LittleEndian(bare.AsSpan(directories + 16), 0);
		Assert.Null(PeIconReader.ExtractIconGroup(bare, 0));
	}

	[Fact]
	public void NotPeOrMalformed()
	{
		Assert.False(PeIconReader.IsPe(Multi));
		Assert.False(PeIconReader.IsPe(new byte[] { (byte)'M', (byte)'Z' }));
		Assert.Throws<InvalidDataException>(() => PeIconReader.ExtractIconGroup(Multi, 0));

		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (5, null, Multi) });

		// e_lfanew outside the file.
		byte[] bad = (byte[])pe.Clone();
		BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(0x3C), int.MaxValue);
		Assert.False(PeIconReader.IsPe(bad));

		// a resource data entry pointing past the end.
		bad = (byte[])pe.Clone();
		for (int i = PeTestWriter.SectionOffset; i < bad.Length - 16; i += 4)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(bad.AsSpan(i)) is >= PeTestWriter.SectionRva + 0x40 and < PeTestWriter.SectionRva + 0x1000
				&& BinaryPrimitives.ReadUInt32LittleEndian(bad.AsSpan(i + 4)) is > 0 and < 0x10000)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(i + 4), 0x7FFFFFF0);
				break;
			}
		}

		Assert.Throws<InvalidDataException>(() => PeIconReader.ExtractIconGroup(bad, 0));

		// a directory claiming too many entries.
		bad = (byte[])pe.Clone();
		BinaryPrimitives.WriteUInt16LittleEndian(bad.AsSpan(PeTestWriter.SectionOffset + 14), 0xFFFF);
		Assert.Throws<InvalidDataException>(() => PeIconReader.ExtractIconGroup(bad, 0));

		// too many sections.
		bad = (byte[])pe.Clone();
		BinaryPrimitives.WriteUInt16LittleEndian(bad.AsSpan(0x46), 5000);
		Assert.Throws<InvalidDataException>(() => PeIconReader.ExtractIconGroup(bad, 0));
	}

	[Fact]
	public void MutatedResourceSections()
	{
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (0, "A", Single), (3, null, Multi), (4, null, Single) });
		Random random = new(77);
		int found = 0;
		for (int i = 0; i < 4000; i++)
		{
			byte[] data = (byte[])pe.Clone();
			int count = 1 + random.Next(3);
			for (int k = 0; k < count; k++)
			{
				// the directory tables and data entries are in the first 0x100 bytes of the section.
				int at = PeTestWriter.SectionOffset + (random.Next(3) == 0 ? random.Next(data.Length - PeTestWriter.SectionOffset) : random.Next(0x100));
				data[at] = random.Next(3) switch { 0 => (byte)random.Next(256), 1 => 0xFF, _ => (byte)(data[at] ^ (1 << random.Next(8))) };
			}

			foreach (int id in new[] { 0, 1, 2, -3, -4 })
			{
				try
				{
					if (PeIconReader.ExtractIconGroup(data, id) is byte[] ico)
					{
						found++;
						Assert.True(ico.Length <= PeIconReader.MaxIconBytes + 4096);
					}
				}
				catch (InvalidDataException)
				{
				}
			}
		}

		Assert.True(found > 0);
	}

	[Fact]
	public void SelectionRule()
	{
		IcoEntry E(int i, int size, int bits) => new(i, size, size, 0, bits, 0, 0, 0, 1, false);

		// closest size wins; an exact size has distance 0.
		IcoEntry[] sizes = { E(0, 16, 32), E(1, 24, 32), E(2, 32, 32), E(3, 48, 32), E(4, 256, 32) };
		Assert.Equal(2, IcoDecoder.SelectBest(sizes, 32, 32));
		Assert.Equal(0, IcoDecoder.SelectBest(sizes, 20, 20)); // 16 and 24 equally close, same depth: the first
		Assert.Equal(2, IcoDecoder.SelectBest(sizes, 40, 40)); // 32 and 48 equally close, same depth: the first (GDI+)
		Assert.Equal(0, IcoDecoder.SelectBest(new[] { E(0, 48, 32), E(1, 32, 32) }, 40, 40)); // directory order, not size
		Assert.Equal(3, IcoDecoder.SelectBest(sizes, 64, 64));
		Assert.Equal(4, IcoDecoder.SelectBest(sizes, 200, 200));
		Assert.Equal(0, IcoDecoder.SelectBest(sizes, 1, 1));

		// at the same size: the deepest colour up to the display depth, then shallower, deeper last.
		IcoEntry[] depths = { E(0, 32, 4), E(1, 32, 8), E(2, 32, 24), E(3, 32, 32), E(4, 16, 32) };
		Assert.Equal(3, IcoDecoder.SelectBest(depths, 32, 32));
		Assert.Equal(1, IcoDecoder.SelectBest(depths, 32, 32, 8));
		Assert.Equal(0, IcoDecoder.SelectBest(depths, 32, 32, 4));
		Assert.Equal(0, IcoDecoder.SelectBest(depths, 32, 32, 1)); // all deeper: the shallowest of them

		// size beats depth.
		Assert.Equal(4, IcoDecoder.SelectBest(depths, 16, 16));

		// identical entries: the first in the directory.
		Assert.Equal(0, IcoDecoder.SelectBest(new[] { E(0, 32, 32), E(1, 32, 32) }, 32, 32));

		// non-square requests use both dimensions.
		IcoEntry[] rect = { new(0, 16, 32, 0, 32, 0, 0, 0, 1, false), new(1, 32, 16, 0, 32, 0, 0, 0, 1, false) };
		Assert.Equal(1, IcoDecoder.SelectBest(rect, 30, 18));
	}

	[Fact]
	public void LargeImagesAreWrittenAsPng()
	{
		byte[] ico = IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(300, 260, PixelLayout.Format32bppArgb, 9)) });
		Assert.Equal(0, ico[6]);
		Assert.Equal(0, ico[7]);
		IcoDecodeResult decoded = IcoDecoder.Decode(ico);
		Assert.True(decoded.Entries[0].IsPng);
		Assert.Equal(300, decoded.Image.Frames[0].Pixels.Width);
		Assert.Equal(260, decoded.Image.Frames[0].Pixels.Height);
	}

	private static void AssertSameImages(byte[] expected, byte[] actual)
	{
		IcoDecodeResult a = IcoDecoder.Decode(expected);
		IcoDecodeResult b = IcoDecoder.Decode(actual);
		Assert.Equal(a.Entries.Count, b.Entries.Count);
		for (int i = 0; i < a.Entries.Count; i++)
		{
			Assert.True(PixelTestHelper.SamePixels(a.Image.Frames[i].Pixels, b.Image.Frames[i].Pixels));
		}
	}
}
