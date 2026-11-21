// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Runtime.InteropServices;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>
/// <see cref="Graphics.EnumerateMetafile(Metafile, Rectangle, Graphics.EnumerateMetafileProc)"/> and
/// <see cref="Metafile.PlayRecord"/> on WMF metafiles: records are reported as <c>WmfRecordBase | RecordFunction</c>
/// with their parameters as data.
/// </summary>
public class EnumerationTests
{
	public static IEnumerable<object[]> SceneNames() => Scenes.All().Select(s => new object[] { s.Name });

	private static byte[] Scene(string name)
	{
		(string _, WmfWriter writer, Rectangle? placeable, int inch) = Scenes.All().Single(s => s.Name == name);
		return writer.Build(placeable, inch).Data;
	}

	/// <summary>Parses the records independently of the library ([MS-WMF] 2.3).</summary>
	private static List<(int Type, byte[] Data)> Parse(byte[] data)
	{
		int position = BinaryPrimitives.ReadUInt32LittleEndian(data) == 0x9AC6CDD7u ? 22 + 18 : 18;
		List<(int, byte[])> records = new();
		while (position + 6 <= data.Length)
		{
			int words = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
			int function = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 4));
			if (function == 0)
			{
				break;
			}

			records.Add((0x10000 | function, data.AsSpan(position + 6, (words * 2) - 6).ToArray()));
			position += words * 2;
		}

		return records;
	}

	private static List<(int Type, int Flags, byte[] Data)> Enumerate(Metafile metafile)
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		List<(int, int, byte[])> records = new();
		g.EnumerateMetafile(metafile, new Rectangle(0, 0, 10, 10), (type, flags, size, data, _) =>
		{
			byte[] bytes = new byte[size];
			if (size > 0)
			{
				Marshal.Copy(data, bytes, 0, size);
			}

			records.Add(((int)type, flags, bytes));
			return true;
		});
		return records;
	}

	[Theory]
	[MemberData(nameof(SceneNames))]
	public void Enumerate_ReportsTheParsedRecords(string name)
	{
		byte[] data = Scene(name);
		using Metafile metafile = new(new MemoryStream(data));
		List<(int Type, int Flags, byte[] Data)> actual = Enumerate(metafile);
		List<(int Type, byte[] Data)> expected = Parse(data);
		Assert.Equal(expected.Count, actual.Count);
		for (int i = 0; i < expected.Count; i++)
		{
			Assert.Equal(expected[i].Type, actual[i].Type);
			Assert.Equal(0, actual[i].Flags);
			Assert.Equal(expected[i].Data, actual[i].Data);
		}
	}

	[Fact]
	public void Enumerate_TypesAreWmfRecordTypes()
	{
		WmfWriter w = new();
		w.SetBkMode(1);
		w.Select(w.CreateBrush(0, Rgb(1, 2, 3)));
		w.Rectangle(0, 0, 10, 20);
		using Metafile metafile = new(new MemoryStream(w.Build(new Rectangle(0, 0, 100, 100), 1440).Data));
		List<(int Type, int Flags, byte[] Data)> records = Enumerate(metafile);
		Assert.Equal(
			new[] { EmfPlusRecordType.WmfSetBkMode, EmfPlusRecordType.WmfCreateBrushIndirect, EmfPlusRecordType.WmfSelectObject, EmfPlusRecordType.WmfRectangle },
			records.Select(r => (EmfPlusRecordType)r.Type));
		Assert.Equal(new byte[] { 20, 0, 10, 0, 0, 0, 0, 0 }, records[3].Data);
	}

	public static IEnumerable<object[]> SceneDestinations()
	{
		foreach (object[] scene in SceneNames())
		{
			foreach (string destination in new[] { "rect", "points", "src", "attributes" })
			{
				yield return new object[] { scene[0], destination };
			}
		}
	}

	[Theory]
	[MemberData(nameof(SceneDestinations))]
	public void EnumerateAndPlayEveryRecord_EqualsDrawImage(string name, string destination)
	{
		using Metafile metafile = new(new MemoryStream(Scene(name)));
		using Bitmap expected = Draw(metafile, destination, null);
		using Bitmap actual = Draw(metafile, destination, (type, flags, size, ptr, _) =>
		{
			byte[]? bytes = null;
			if (ptr != IntPtr.Zero)
			{
				bytes = new byte[size];
				Marshal.Copy(ptr, bytes, 0, size);
			}

			metafile.PlayRecord(type, flags, size, bytes!);
			return true;
		});
		int differences = 0, ink = 0;
		for (int y = 0; y < expected.Height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				differences += expected.GetPixel(x, y) == actual.GetPixel(x, y) ? 0 : 1;
				ink += expected.GetPixel(x, y).ToArgb() == Color.White.ToArgb() ? 0 : 1;
			}
		}

		Assert.Equal(0, differences);
		Assert.True(ink > 100);
	}

	private static Bitmap Draw(Metafile metafile, string destination, Graphics.EnumerateMetafileProc? callback)
	{
		Bitmap bitmap = new(200, 160);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		Rectangle rect = new(10, 10, 180, 140);
		Point[] points = { new(20, 10), new(190, 30), new(10, 150) };
		Rectangle src = new(metafile.Width / 4, 0, metafile.Width / 2, metafile.Height / 2);
		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix { Matrix22 = 0.25f });
		switch (destination, callback is null)
		{
			case ("rect", true):
				g.DrawImage(metafile, rect);
				break;
			case ("rect", false):
				g.EnumerateMetafile(metafile, rect, callback!);
				break;
			case ("points", true):
				g.DrawImage(metafile, points);
				break;
			case ("points", false):
				g.EnumerateMetafile(metafile, points, callback!);
				break;
			case ("src", true):
				g.DrawImage(metafile, rect, src, GraphicsUnit.Pixel);
				break;
			case ("src", false):
				g.EnumerateMetafile(metafile, rect, src, GraphicsUnit.Pixel, callback!);
				break;
			case ("attributes", true):
				g.DrawImage(metafile, points, new Rectangle(0, 0, metafile.Width, metafile.Height), GraphicsUnit.Pixel, attributes);
				break;
			case ("attributes", false):
				g.EnumerateMetafile(metafile, points, new Rectangle(0, 0, metafile.Width, metafile.Height), GraphicsUnit.Pixel, callback!, IntPtr.Zero, attributes);
				break;
		}

		return bitmap;
	}

	private static Bitmap Render(Metafile metafile, Func<EmfPlusRecordType, byte[], bool> filter)
	{
		Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.EnumerateMetafile(metafile, new Rectangle(0, 0, 100, 100), (type, flags, size, ptr, _) =>
		{
			byte[] data = new byte[size];
			if (size > 0)
			{
				Marshal.Copy(ptr, data, 0, size);
			}

			if (filter(type, data))
			{
				metafile.PlayRecord(type, flags, size, data);
			}

			return true;
		});
		return bitmap;
	}

	private static Metafile TwoShapes()
	{
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowExt(100, 100);
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.Ellipse(50, 0, 100, 100);
		return new Metafile(new MemoryStream(w.Build(new Rectangle(0, 0, 100, 100), 1440).Data));
	}

	[Fact]
	public void SkipRecord_EllipseIsNotDrawn()
	{
		using Metafile metafile = TwoShapes();
		using Bitmap all = Render(metafile, (type, data) => true);
		using Bitmap skipped = Render(metafile, (type, data) => type != EmfPlusRecordType.WmfEllipse);
		AssertColor(all, 75, 50, 255, 0, 0, 0);
		AssertColor(skipped, 25, 50, 255, 0, 0, 0);
		AssertColor(skipped, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void AlterRecord_BrushColour()
	{
		using Metafile metafile = TwoShapes();
		using Bitmap altered = Render(metafile, (type, data) =>
		{
			// META_CREATEBRUSHINDIRECT: LogBrush16 (BrushStyle, ColorRef, BrushHatch).
			if (type == EmfPlusRecordType.WmfCreateBrushIndirect)
			{
				BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), Rgb(0, 0, 255));
			}

			return true;
		});
		AssertColor(altered, 25, 50, 0, 0, 255, 0);
		AssertColor(altered, 75, 50, 0, 0, 255, 0);
	}

	[Fact]
	public void PlayRecord_EofAndForeignRecords()
	{
		using Metafile metafile = TwoShapes();
		using Bitmap bitmap = Render(metafile, (type, data) =>
		{
			// EMF and EMF+ records are ignored in a WMF; nothing is played after META_EOF.
			metafile.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, 16, new byte[16]);
			metafile.PlayRecord(EmfPlusRecordType.FillRects, 0, 0, null!);
			if (type == EmfPlusRecordType.WmfEllipse)
			{
				metafile.PlayRecord(EmfPlusRecordType.WmfRecordBase, 0, 0, null!);
			}

			return true;
		});
		AssertColor(bitmap, 25, 50, 255, 0, 0, 0);
		AssertColor(bitmap, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void Mutation_ReportedRecordsStayWithinTheMetafile()
	{
		Random random = new(99);
		foreach (object[] scene in SceneNames())
		{
			byte[] original = Scene((string)scene[0]);
			for (int round = 0; round < 200; round++)
			{
				byte[] data = (byte[])original.Clone();
				for (int m = random.Next(1, 6); m > 0; m--)
				{
					int at = random.Next(data.Length);
					if (random.Next(2) == 0)
					{
						data[at] = (byte)random.Next(256);
					}
					else
					{
						BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(Math.Min(at, data.Length - 4)), random.Next(0, 0x10000));
					}
				}

				MetafileRecordCursor cursor = new(data, random.Next(0, 64), wmf: true, plusFile: false);
				while (cursor.MoveNext(out MetafileRecordInfo record))
				{
					Assert.InRange(record.Offset, 0, data.Length);
					Assert.InRange(record.Length, 0, data.Length - record.Offset);
				}

				Metafile metafile;
				try
				{
					metafile = new Metafile(new MemoryStream(data));
				}
				catch (ArgumentException)
				{
					continue;
				}

				using (metafile)
				{
					using Bitmap bitmap = Render(metafile, (type, bytes) =>
					{
						Assert.InRange(bytes.Length, 0, data.Length);
						return true;
					});
				}
			}
		}
	}
}
