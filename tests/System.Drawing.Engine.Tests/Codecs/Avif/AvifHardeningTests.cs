// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Heif;
using System.Drawing.Engine.Pixels;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Avif;

/// <summary>
/// Hostile HEIF and AVIF files: sizes and locations in a few bytes that ask for gigabytes (item extents, grid output
/// sizes, alpha items, repeated grid cells) are refused before the allocation, with <see cref="InvalidDataException"/>.
/// </summary>
public class AvifHardeningTests
{
	private const long AllocationBudget = 8L << 20;
	private static readonly string Corpus = Path.Combine(AppContext.BaseDirectory, "Codecs", "Avif", "Corpus");

	[Fact]
	public void AnExtentLongerThanTheFileIsRefusedBeforeAllocating()
	{
		byte[] file = new Builder().Item(1, "av01", new Extent(0, int.MaxValue)).Build(1);
		HeifFile heif = HeifFile.Read(file);
		AssertFailsCheaply<InvalidDataException>(() => heif.GetData(heif.Items[1]));
	}

	[Fact]
	public void AnExtentOutsideTheFileIsRefused()
	{
		byte[] file = new Builder().Item(1, "av01", new Extent(100_000, 10)).Build(1);
		HeifFile heif = HeifFile.Read(file);
		AssertFailsCheaply<InvalidDataException>(() => heif.GetData(heif.Items[1]));
	}

	[Fact]
	public void AnExtentThatWrapsAroundTheOffsetIsRefused()
	{
		byte[] file = new Builder().Item(1, "av01", new Extent(long.MaxValue, 16)).Build(1, eightByteFields: true);
		HeifFile heif = HeifFile.Read(file);
		AssertFailsCheaply<InvalidDataException>(() => heif.GetData(heif.Items[1]));
	}

	[Fact]
	public void RepeatedExtentsCannotAmplifyTheFile()
	{
		// 65,535 extents of 4 KB of the same bytes would be 256 MB from a 600 KB file.
		var extents = new Extent[65535];
		Array.Fill(extents, new Extent(0, 4096));
		byte[] file = new Builder().Item(1, "Exif", extents).Build(1);
		HeifFile heif = HeifFile.Read(file);
		AssertFailsCheaply<InvalidDataException>(() => heif.GetData(heif.Items[1]));
	}

	[Fact]
	public void ExifOfAnItemWithHugeExtentsIsRefused()
	{
		byte[] file = new Builder()
			.Item(1, "av01", new Extent(0, 16))
			.Item(2, "Exif", new Extent(0, int.MaxValue))
			.Reference("cdsc", 2, 1)
			.Build(1);
		HeifFile heif = HeifFile.Read(file);
		AssertFailsCheaply<InvalidDataException>(() => heif.ExifOf(heif.Items[1]));
	}

	[Fact]
	public void ExtentsThatTakeNoBytesToDescribeAreCounted()
	{
		// Fields of 0 bytes make 65,535 extents per item free to write: a few items would be billions.
		var builder = new Builder();
		for (uint id = 1; id <= 3; id++)
		{
			builder.Item(id, "av01", Enumerable.Repeat(new Extent(0, 0), 65535).ToArray());
		}

		byte[] file = builder.Build(1, emptyFields: true);
		AssertFailsCheaply<InvalidDataException>(() => HeifFile.Read(file));
	}

	[Fact]
	public void AGridWithAHugeOutputIsRefusedBeforeAllocating()
	{
		byte[] file = new Builder()
			.Item(1, "grid", 1, 1, 65535, 65535)
			.Item(2, "av01", new Extent(0, 16))
			.Reference("dimg", 1, 2)
			.Build(1);
		AssertFailsCheaply<InvalidDataException>(() => AvifDecoder.Decode(file));
	}

	[Fact]
	public void TheGridOfAnAlphaItemIsCheckedAgainstTheLimits()
	{
		byte[] file = new Builder()
			.Item(1, "av01", new Extent(0, 16))
			.Item(2, "grid", 1, 1, 60000, 60000)
			.Item(3, "av01", new Extent(0, 16))
			.Property(1, "ispe", Ispe(16, 16))
			.Property(2, "auxC", AuxAlpha())
			.Reference("auxl", 2, 1)
			.Reference("dimg", 2, 3)
			.Build(1);
		AssertFailsCheaply<InvalidDataException>(() => AvifDecoder.Decode(file));
	}

	[Fact]
	public void AnAlphaItemMustHaveTheSizeOfTheImage()
	{
		byte[] file = new Builder()
			.Item(1, "av01", new Extent(0, 16))
			.Item(2, "av01", new Extent(0, 16))
			.Property(1, "ispe", Ispe(16, 16))
			.Property(2, "ispe", Ispe(8, 8))
			.Property(2, "auxC", AuxAlpha())
			.Reference("auxl", 2, 1)
			.Build(1);
		AssertFailsCheaply<InvalidDataException>(() => AvifDecoder.Decode(file));
	}

	[Fact]
	public void AnAlphaItemWithAHugeIspeIsRefused()
	{
		byte[] file = new Builder()
			.Item(1, "av01", new Extent(0, 16))
			.Item(2, "av01", new Extent(0, 16))
			.Property(1, "ispe", Ispe(16, 16))
			.Property(2, "ispe", Ispe(100_000, 100_000))
			.Property(2, "auxC", AuxAlpha())
			.Reference("auxl", 2, 1)
			.Build(1);
		AssertFailsCheaply<InvalidDataException>(() => AvifDecoder.Decode(file));
	}

	[Fact]
	public void AGridWithACellOutsideItsOutputIsRefused()
	{
		// aom-grid.avif has cells that cover the output; shrinking the output to the first columns leaves cells outside.
		byte[] file = File.ReadAllBytes(Path.Combine(Corpus, "aom-grid.avif"));
		HeifFile heif = HeifFile.Read(file);
		HeifItem grid = heif.Items[heif.PrimaryItemId];
		Assert.Equal("grid", grid.Type);
		(long offset, _) = Assert.Single(grid.Extents);
		int rows = file[offset + 2] + 1, columns = file[offset + 3] + 1;
		Assert.True(columns > 1);
		Size cell = heif.Items[grid.References["dimg"][0]].Size;
		Assert.True((file[offset + 1] & 1) == 0);
		BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan((int)offset + 4), (ushort)(cell.Width * (columns - 1)));
		Assert.True(rows > 0);
		Assert.Throws<InvalidDataException>(() => AvifDecoder.Decode(file));
	}

	[Fact]
	public void ACellReferencedSeveralTimesIsDecodedOnceAndShown()
	{
		byte[] file = File.ReadAllBytes(Path.Combine(Corpus, "aom-grid.avif"));
		HeifFile heif = HeifFile.Read(file);
		HeifItem grid = heif.Items[heif.PrimaryItemId];
		List<uint> cells = grid.References["dimg"];
		Assert.True(cells.Count > 1);
		Size cell = heif.Items[cells[0]].Size;

		// Point every cell of the grid to the first one: the iref entries are 16-bit ids after the count of the box.
		int at = IndexOf(file, "dimg"u8);
		int refs = at + 4 + 2 + 2;
		bool wide = false;
		for (int i = 0; i < cells.Count; i++)
		{
			ushort id = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(refs + (i * 2)));
			wide |= id != cells[i];
		}

		Assert.False(wide, "The iref box is expected to have 16-bit ids.");
		for (int i = 1; i < cells.Count; i++)
		{
			BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(refs + (i * 2)), (ushort)cells[0]);
		}

		DecodedImage image = AvifDecoder.Decode(file);
		PixelBuffer pixels = image.Frames[0].Pixels;
		int columns = (pixels.Width + cell.Width - 1) / cell.Width;
		Assert.True(columns > 1);
		// Away from the cell edges, where the chroma is interpolated across the boundary.
		for (int y = 2; y < Math.Min(cell.Height, pixels.Height) - 2; y += 3)
		{
			for (int x = 2; x < Math.Min(cell.Width, pixels.Width - cell.Width) - 2; x += 3)
			{
				Assert.Equal(Rgb(pixels, x, y), Rgb(pixels, x + cell.Width, y));
			}
		}
	}

	[Fact]
	public void TheCorpusStillDecodes()
	{
		foreach (string path in Directory.GetFiles(Corpus, "*.avif"))
		{
			DecodedImage image = AvifDecoder.Decode(File.ReadAllBytes(path));
			Assert.NotEmpty(image.Frames);
		}
	}

	private static uint Rgb(PixelBuffer pixels, int x, int y)
	{
		ReadOnlySpan<byte> row = pixels.Row(y);
		int bytes = pixels.Layout == PixelLayout.Format32bppArgb ? 4 : 3;
		return (uint)(row[(x * bytes) + 0] | (row[(x * bytes) + 1] << 8) | (row[(x * bytes) + 2] << 16));
	}

	private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern)
	{
		int i = data.AsSpan().IndexOf(pattern);
		Assert.True(i >= 0);
		return i;
	}

	private static byte[] Ispe(int width, int height)
		=> new byte[] { 0, 0, 0, 0 }.Concat(Be32(width)).Concat(Be32(height)).ToArray();

	private static byte[] AuxAlpha() => new byte[] { 0, 0, 0, 0 }.Concat(Encoding.ASCII.GetBytes("urn:mpeg:mpegB:cicp:systems:auxiliary:alpha\0")).ToArray();

	private static byte[] Be32(long value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

	private static byte[] Be16(int value) => new[] { (byte)(value >> 8), (byte)value };

	private static byte[] Be64(long value) => Be32(value >> 32).Concat(Be32(value & 0xFFFFFFFF)).ToArray();

	private static void AssertFailsCheaply<TException>(Action action)
		where TException : Exception
	{
		long before = GC.GetAllocatedBytesForCurrentThread();
		Assert.Throws<TException>(action);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.True(allocated < AllocationBudget, $"Allocated {allocated:N0} bytes.");
	}

	private readonly record struct Extent(long Offset, long Length);

	/// <summary>Writes a HEIF file: items with extents (or a grid description), properties and references.</summary>
	private sealed class Builder
	{
		private readonly List<(uint Id, string Type, Extent[] Extents, byte[]? Body)> items = new();
		private readonly List<(string Type, byte[] Body)> properties = new();
		private readonly List<(uint Item, int Property)> associations = new();
		private readonly List<(string Type, uint From, uint To)> references = new();

		public Builder Item(uint id, string type, params Extent[] extents)
		{
			this.items.Add((id, type, extents, null));
			return this;
		}

		/// <summary>Adds a grid item whose description (rows, columns, output size) is in the file.</summary>
		public Builder Item(uint id, string type, int rows, int columns, int width, int height)
		{
			byte[] body = new byte[] { 0, 1, (byte)(rows - 1), (byte)(columns - 1) }.Concat(Be32(width)).Concat(Be32(height)).ToArray();
			this.items.Add((id, type, new[] { new Extent(-1, body.Length) }, body));
			return this;
		}

		public Builder Property(uint item, string type, byte[] body)
		{
			this.properties.Add((type, body));
			this.associations.Add((item, this.properties.Count));
			return this;
		}

		public Builder Reference(string type, uint from, uint to)
		{
			this.references.Add((type, from, to));
			return this;
		}

		public byte[] Build(uint primary, bool eightByteFields = false, bool emptyFields = false)
		{
			byte[] ftyp = Box("ftyp", Encoding.ASCII.GetBytes("avif"), Be32(0), Encoding.ASCII.GetBytes("avifmif1"));
			byte[] hdlr = Box("hdlr", Be32(0), Be32(0), Encoding.ASCII.GetBytes("pict"), new byte[13]);
			byte[] pitm = Box("pitm", Be32(0), Be16((int)primary));
			var infe = new List<byte>();
			foreach ((uint id, string type, _, _) in this.items)
			{
				infe.AddRange(Box("infe", Be32(2 << 24), Be16((int)id), Be16(0), Encoding.ASCII.GetBytes(type), new byte[] { 0 }));
			}

			byte[] iinf = Box("iinf", Be32(0), Be16(this.items.Count), infe.ToArray());
			byte[] ipco = Box("ipco", this.properties.Select(p => Box(p.Type, p.Body)).SelectMany(b => b).ToArray());
			var ipmaBody = new List<byte>();
			var byItem = this.associations.GroupBy(a => a.Item).ToList();
			ipmaBody.AddRange(Be32(0));
			ipmaBody.AddRange(Be32(byItem.Count));
			foreach (var group in byItem)
			{
				ipmaBody.AddRange(Be16((int)group.Key));
				ipmaBody.Add((byte)group.Count());
				ipmaBody.AddRange(group.Select(a => (byte)a.Property));
			}

			byte[] iprp = Box("iprp", ipco, Box("ipma", ipmaBody.ToArray()));
			var irefBody = new List<byte>();
			foreach (var group in this.references.GroupBy(r => (r.Type, r.From)))
			{
				irefBody.AddRange(Box(group.Key.Type, Be16((int)group.Key.From), Be16(group.Count()), group.SelectMany(g => Be16((int)g.To)).ToArray()));
			}

			byte[] iref = Box("iref", Be32(0), irefBody.ToArray());

			// iloc version 0: the offset and length fields are 4 bytes (8, or 0, as asked); the grid bodies follow the boxes.
			int fieldSize = emptyFields ? 0 : eightByteFields ? 8 : 4;
			var ilocFixed = new List<(uint Id, Extent[] Extents, byte[]? Body)>();
			foreach ((uint id, _, Extent[] extents, byte[]? body) in this.items)
			{
				ilocFixed.Add((id, extents, body));
			}

			byte[] Iloc(long bodiesAt)
			{
				var body = new List<byte> { (byte)((fieldSize << 4) | fieldSize), 0 };
				body.InsertRange(0, Be32(0));
				body.AddRange(Be16(ilocFixed.Count));
				long at = bodiesAt;
				foreach ((uint id, Extent[] extents, byte[]? gridBody) in ilocFixed)
				{
					body.AddRange(Be16((int)id));
					body.AddRange(Be16(0));
					body.AddRange(Be16(extents.Length));
					foreach (Extent e in extents)
					{
						long offset = e.Offset;
						if (offset < 0)
						{
							offset = at;
							at += gridBody!.Length;
						}

						body.AddRange(fieldSize == 8 ? Be64(offset) : fieldSize == 4 ? Be32(offset) : Array.Empty<byte>());
						body.AddRange(fieldSize == 8 ? Be64(e.Length) : fieldSize == 4 ? Be32(e.Length) : Array.Empty<byte>());
					}
				}

				return Box("iloc", body.ToArray());
			}

			int metaSize = 12 + hdlr.Length + pitm.Length + iinf.Length + Iloc(0).Length + iprp.Length + (this.references.Count > 0 ? iref.Length : 0);
			long bodiesStart = ftyp.Length + metaSize;
			byte[] meta = Box("meta", Be32(0), hdlr, pitm, iinf, Iloc(bodiesStart), iprp, this.references.Count > 0 ? iref : Array.Empty<byte>());
			var file = new List<byte>();
			file.AddRange(ftyp);
			file.AddRange(meta);
			foreach ((_, _, _, byte[]? body) in this.items)
			{
				if (body is not null)
				{
					file.AddRange(body);
				}
			}

			// Some payload for the extents that lie in the file.
			file.AddRange(new byte[200]);
			return file.ToArray();
		}

		private static byte[] Box(string type, params byte[][] parts)
		{
			int size = 8 + parts.Sum(p => p.Length);
			return Be32(size).Concat(Encoding.ASCII.GetBytes(type)).Concat(parts.SelectMany(p => p)).ToArray();
		}
	}
}
