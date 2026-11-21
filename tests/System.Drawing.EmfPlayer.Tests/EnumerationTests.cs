// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Runtime.InteropServices;
using Xunit;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>
/// <see cref="Graphics.EnumerateMetafile(Metafile, PointF, Graphics.EnumerateMetafileProc)"/> and
/// <see cref="Metafile.PlayRecord"/> on EMF, EMF+ dual and EMF+ only metafiles.
/// </summary>
public class EnumerationTests
{
	/// <summary>A record as the tests expect it.</summary>
	/// <param name="Type">The type.</param>
	/// <param name="Flags">The flags.</param>
	/// <param name="Data">The data.</param>
	public sealed record Expected(int Type, int Flags, byte[] Data);

	public static IEnumerable<object[]> Files()
	{
		yield return new object[] { "emf" };
		yield return new object[] { "emf-plus-dual" };
		yield return new object[] { "emf-plus-only" };
		yield return new object[] { "emf-plus-getdc" };
	}

	internal static byte[] File(string name) => name switch
	{
		"emf" => Scenes.EmfScene(),
		"emf-plus-dual" => Scenes.EmfPlusScene(),
		"emf-plus-only" => PlusOnlyScene(),
		"emf-plus-getdc" => GetDCScene(),
		_ => throw new ArgumentException(name),
	};

	/// <summary>
	/// An EMF+ dual metafile with down-level EMF records (state and drawing), EmfPlusGetDC and EMF records after it,
	/// which do not use the state the down-level records selected.
	/// </summary>
	internal static byte[] GetDCScene()
	{
		EmfWriter w = new();
		EmfPlusWriter p = new();
		p.Header(dual: true);
		w.EmfPlus(p.Build());
		p.FillRects(Color.LightBlue, new RectangleF(0, 0, 100, 100));
		p.FillEllipse(Color.Red, new RectangleF(10, 10, 40, 40));
		w.EmfPlus(p.Build());

		// The down-level copy: neither reported nor played, state records included.
		int brush = w.CreateBrush(0, Rgb(0, 128, 0));
		w.Select(brush);
		w.Select(w.CreatePen(5, 0, 0));
		w.Rectangle(0, 0, 100, 100);
		p.GetDC();
		w.EmfPlus(p.Build());

		// After EmfPlusGetDC: played with the default pen and brush of the DC.
		w.Rectangle(60, 60, 90, 90);
		p.FillRects(Color.Navy, new RectangleF(60, 10, 30, 30));
		p.EndOfFile();
		w.EmfPlus(p.Build());
		return w.Build(100, 100);
	}

	internal static byte[] PlusOnlyScene() => PlusFile(
		p =>
		{
			p.SetAntiAlias(true);
			p.FillRects(Color.Beige, new RectangleF(0, 0, 100, 100));
			p.Object(0, 2, EmfPlusWriter.Pen(3, EmfPlusWriter.SolidBrush(Color.DarkBlue)));
			p.DrawEllipse(0, new RectangleF(10, 10, 80, 60));
			p.FillEllipse(Color.Crimson, new RectangleF(30, 30, 40, 40));
			p.TranslateWorldTransform(5, 5);
			p.FillRects(Color.FromArgb(128, Color.Green), new RectangleF(50, 50, 40, 40));
		},
		dual: false);

	/// <summary>Parses the records independently of the library ([MS-EMF] 2.3, [MS-EMFPLUS] 2.3).</summary>
	internal static List<Expected> Parse(byte[] data)
	{
		List<Expected> records = new();
		bool plusFile = false, plusSeen = false, afterGetDC = false;
		int position = 0;
		while (position + 8 <= data.Length)
		{
			int type = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
			int size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position + 4));
			byte[] body = data.AsSpan(position + 8, size - 8).ToArray();
			position += size;
			bool plusComment = type == 70 && body.Length >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(4)) == 0x2B464D45;
			if (plusComment && plusFile)
			{
				int dataSize = BinaryPrimitives.ReadInt32LittleEndian(body);
				int p = 8, end = 4 + dataSize;
				while (p + 12 <= end)
				{
					int ptype = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(p));
					int flags = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(p + 2));
					int psize = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(p + 4));
					int pdata = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(p + 8));
					records.Add(new Expected(ptype, flags, body.AsSpan(p + 12, pdata).ToArray()));
					plusSeen = true;
					afterGetDC = ptype == 0x4004;
					p += psize;
				}

				continue;
			}

			if (type == 1)
			{
				// The EMF+ header follows the EMR_HEADER in the first EMR_COMMENT.
				plusFile = position + 20 <= data.Length && BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position)) == 70
					&& BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 12)) == 0x2B464D45;
			}

			if (!plusFile || type is 1 or 14 || !plusSeen || afterGetDC)
			{
				records.Add(new Expected(type, 0, body));
			}

			if (type == 14)
			{
				break;
			}
		}

		return records;
	}

	internal static List<Expected> Enumerate(Metafile metafile, Graphics g, Func<Expected, bool>? play = null)
	{
		List<Expected> records = new();
		g.EnumerateMetafile(
			metafile,
			new Rectangle(0, 0, 10, 10),
			(type, flags, size, data, callbackData) =>
			{
				Assert.Null(callbackData);
				byte[] bytes = new byte[size];
				if (size > 0)
				{
					Assert.NotEqual(IntPtr.Zero, data);
					Marshal.Copy(data, bytes, 0, size);
				}
				else
				{
					Assert.Equal(IntPtr.Zero, data);
				}

				Expected record = new((int)type, flags, bytes);
				records.Add(record);
				return play?.Invoke(record) ?? true;
			});
		return records;
	}

	[Theory]
	[MemberData(nameof(Files))]
	public void Enumerate_ReportsTheParsedRecords(string name)
	{
		byte[] data = File(name);
		using Metafile metafile = new(new MemoryStream(data));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		List<Expected> actual = Enumerate(metafile, g);
		List<Expected> expected = Parse(data);
		Assert.Equal(expected.Count, actual.Count);
		for (int i = 0; i < expected.Count; i++)
		{
			Assert.Equal(expected[i].Type, actual[i].Type);
			Assert.Equal(expected[i].Flags, actual[i].Flags);
			Assert.Equal(expected[i].Data, actual[i].Data);
		}

		Assert.Equal((int)EmfPlusRecordType.EmfHeader, actual[0].Type);
		Assert.Equal((int)EmfPlusRecordType.EmfEof, actual[^1].Type);
	}

	[Fact]
	public void Enumerate_DualMetafile_ReportsEmfPlusRecordsAndGetDCRecords()
	{
		using Metafile metafile = new(new MemoryStream(GetDCScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		EmfPlusRecordType[] types = Enumerate(metafile, g).Select(r => (EmfPlusRecordType)r.Type).ToArray();
		Assert.Equal(
			new[]
			{
				EmfPlusRecordType.EmfHeader, EmfPlusRecordType.Header, EmfPlusRecordType.FillRects, EmfPlusRecordType.FillEllipse,
				EmfPlusRecordType.GetDC, EmfPlusRecordType.EmfRectangle, EmfPlusRecordType.FillRects, EmfPlusRecordType.EndOfFile,
				EmfPlusRecordType.EmfEof,
			},
			types);

		// The EMF rectangle after EmfPlusGetDC uses the default pen and brush (black, white), not the ones the
		// down-level records selected, as GDI+ (corpus cases metafiles/*-emfplus-getdc); the down-level rectangle is
		// not drawn.
		using Bitmap played = Render(metafile, (type, flags, data) => true);
		AssertColor(played, 75, 75, Color.White, 0);
		AssertColor(played, 60, 75, Color.Black, 0);
		AssertColor(played, 5, 95, Color.LightBlue, 0);
		AssertColor(played, 30, 30, Color.Red, 0);
		AssertColor(played, 75, 25, Color.Navy, 0);
	}

	[Fact]
	public void Enumerate_WmfThatEmbedsAnEmf_ReportsTheEmfRecords()
	{
		// GDI+ plays the EMF a WMF embeds (META_ESCAPE_ENHANCED_METAFILE) instead of its WMF records.
		byte[] emf = Scenes.EmfScene();
		WmfPlayer.Tests.WmfWriter w = new();
		w.EmbedEmf(emf, 4000);
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 100, 100);
		using Metafile metafile = new(new MemoryStream(w.Build(new Rectangle(0, 0, 100, 100), 96).Data));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		List<Expected> actual = Enumerate(metafile, g);
		Assert.Equal(Parse(emf).Select(r => r.Type), actual.Select(r => r.Type));

		using Bitmap expectedPixels = Draw(metafile, "rect", null);
		using Bitmap actualPixels = Draw(metafile, "rect", (type, flags, size, ptr, _) =>
		{
			byte[] bytes = new byte[size];
			if (size > 0)
			{
				Marshal.Copy(ptr, bytes, 0, size);
			}

			metafile.PlayRecord(type, flags, size, bytes);
			return true;
		});
		AssertSamePixels(expectedPixels, actualPixels);
	}

	[Fact]
	public void Enumerate_EmfRecords_ReportFlagsZeroAndDataWithoutHeader()
	{
		EmfWriter w = new();
		w.SetBkMode(2);
		w.Rectangle(1, 2, 3, 4);
		using Metafile metafile = new(new MemoryStream(w.Build(10, 10)));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		List<Expected> records = Enumerate(metafile, g);
		Assert.Equal(new[] { 1, 18, 43, 14 }, records.Select(r => r.Type));
		Assert.All(records, r => Assert.Equal(0, r.Flags));
		Assert.Equal(EmfWriter.Fields(2), records[1].Data);
		Assert.Equal(EmfWriter.Fields(1, 2, 3, 4), records[2].Data);
		Assert.Equal(100, records[0].Data.Length); // EMR_HEADER of 108 bytes
	}

	public static IEnumerable<object[]> Destinations()
	{
		foreach (object[] file in Files())
		{
			foreach (string destination in new[] { "rect", "rectf", "point", "pointf", "points", "src-rect", "src-points", "transform", "attributes" })
			{
				yield return new object[] { file[0], destination };
			}
		}
	}

	[Theory]
	[MemberData(nameof(Destinations))]
	public void EnumerateAndPlayEveryRecord_EqualsDrawImage(string name, string destination)
	{
		byte[] data = File(name);
		using Metafile metafile = new(new MemoryStream(data));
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
		AssertSamePixels(expected, actual);
		Assert.True(CountNonWhite(expected) > 100, "The metafile draws.");
	}

	/// <summary>Draws the metafile with DrawImage (<paramref name="callback"/> null) or with EnumerateMetafile.</summary>
	internal static Bitmap Draw(Metafile metafile, string destination, Graphics.EnumerateMetafileProc? callback)
	{
		Bitmap bitmap = new(240, 200);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		RectangleF src = new(metafile.Width / 4f, metafile.Height / 5f, metafile.Width / 2f, metafile.Height / 2f);
		PointF[] points = { new(20, 30), new(200, 50), new(40, 180) };
		switch (destination)
		{
			case "rect":
				Do(new Rectangle(10, 20, 200, 150), (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c));
				break;
			case "rectf":
				Do(new RectangleF(10.5f, 20.25f, 199.5f, 150.75f), (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c, IntPtr.Zero));
				break;
			case "point":
				g.ScaleTransform(0.25f, 0.25f);
				Do(new Point(10, 20), (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c, IntPtr.Zero, null));
				break;
			case "pointf":
				g.ScaleTransform(0.3f, 0.2f);
				Do(new PointF(10.5f, 20.5f), (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c));
				break;
			case "points":
				Do(points, (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c));
				break;
			case "src-rect":
				Do(new RectangleF(10, 20, 200, 150), (m, d) => g.DrawImage(m, d, src, GraphicsUnit.Pixel), (m, d, c) => g.EnumerateMetafile(m, d, src, GraphicsUnit.Pixel, c));
				break;
			case "src-points":
				Do(points, (m, d) => g.DrawImage(m, d, src, GraphicsUnit.Pixel), (m, d, c) => g.EnumerateMetafile(m, d, src, GraphicsUnit.Pixel, c, IntPtr.Zero));
				break;
			case "transform":
				g.RotateTransform(15);
				g.SetClip(new Rectangle(30, 0, 150, 160));
				g.SmoothingMode = SmoothingMode.AntiAlias;
				Do(new RectangleF(40, -10, 180, 160), (m, d) => g.DrawImage(m, d), (m, d, c) => g.EnumerateMetafile(m, d, c));
				break;
			case "attributes":
				using (ImageAttributes attributes = new())
				{
					attributes.SetColorMatrix(new ColorMatrix { Matrix00 = 0.5f, Matrix11 = 0.7f });
					Rectangle dest = new(10, 20, 200, 150);
					Do(
						dest,
						(m, d) => g.DrawImage(m, d, 0, 0, m.Width, m.Height, GraphicsUnit.Pixel, attributes),
						(m, d, c) => g.EnumerateMetafile(m, d, new Rectangle(0, 0, m.Width, m.Height), GraphicsUnit.Pixel, c, IntPtr.Zero, attributes));
				}

				break;
			default:
				throw new ArgumentException(destination);
		}

		return bitmap;

		void Do<T>(T dest, Action<Metafile, T> draw, Action<Metafile, T, Graphics.EnumerateMetafileProc> enumerate)
		{
			if (callback is null)
			{
				draw(metafile, dest);
			}
			else
			{
				enumerate(metafile, dest, callback);
			}
		}
	}

	internal static void AssertSamePixels(Bitmap expected, Bitmap actual)
	{
		Assert.Equal(expected.Size, actual.Size);
		int differences = 0;
		string? first = null;
		for (int y = 0; y < expected.Height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				Color e = expected.GetPixel(x, y), a = actual.GetPixel(x, y);
				if (e.ToArgb() != a.ToArgb())
				{
					differences++;
					first ??= $"({x},{y}) expected {e}, actual {a}";
				}
			}
		}

		Assert.True(differences == 0, $"{differences} pixels differ, first {first}.");
	}

	internal static int CountNonWhite(Bitmap bitmap)
	{
		int count = 0;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				count += bitmap.GetPixel(x, y).ToArgb() == Color.White.ToArgb() ? 0 : 1;
			}
		}

		return count;
	}

	[Fact]
	public void SkipRecord_FillEllipseIsNotDrawn()
	{
		using Metafile metafile = new(new MemoryStream(PlusOnlyScene()));
		using Bitmap all = Render(metafile, (type, flags, data) => true);
		using Bitmap skipped = Render(metafile, (type, flags, data) => type != EmfPlusRecordType.FillEllipse);

		// The crimson ellipse (centre at 50, 50 in a 100 x 100 frame) is gone; the rest is drawn.
		AssertColor(all, 50, 50, Color.Crimson);
		Assert.NotEqual(Color.Crimson.ToArgb(), skipped.GetPixel(50, 50).ToArgb());
		AssertColor(skipped, 50, 50, Color.Beige, 10);
		AssertColor(skipped, 5, 5, Color.Beige, 10);
		AssertColor(skipped, 80, 80, all.GetPixel(80, 80), 0);
	}

	[Fact]
	public void SkipRecord_EmfRecords()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.Ellipse(50, 0, 100, 100);
		using Metafile metafile = new(new MemoryStream(w.Build(100, 100)));
		using Bitmap skipped = Render(metafile, (type, flags, data) => type != EmfPlusRecordType.EmfEllipse);
		AssertColor(skipped, 25, 50, 255, 0, 0, 0);
		AssertColor(skipped, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void AlterRecord_BrushColourChangedBeforePlaying()
	{
		using Metafile metafile = new(new MemoryStream(PlusOnlyScene()));
		using Bitmap altered = Render(
			metafile,
			(type, flags, data) =>
			{
				// FillEllipse with a solid colour (flag 0x8000): BrushId is the ARGB colour.
				if (type == EmfPlusRecordType.FillEllipse && (flags & 0x8000) != 0)
				{
					BinaryPrimitives.WriteInt32LittleEndian(data, Color.Lime.ToArgb());
				}

				return true;
			});
		AssertColor(altered, 50, 50, Color.Lime);
	}

	[Fact]
	public void AlterRecord_EmfBrushColour()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 100, 100);
		using Metafile metafile = new(new MemoryStream(w.Build(100, 100)));
		using Bitmap altered = Render(
			metafile,
			(type, flags, data) =>
			{
				// EMR_CREATEBRUSHINDIRECT: ihBrush, LogBrush (BrushStyle, Color, BrushHatch).
				if (type == EmfPlusRecordType.EmfCreateBrushIndirect)
				{
					BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), Rgb(0, 0, 255));
				}

				return true;
			});
		AssertColor(altered, 50, 50, 0, 0, 255, 0);
	}

	/// <summary>Enumerates onto a white 100 x 100 bitmap and plays the records <paramref name="filter"/> accepts.</summary>
	internal static Bitmap Render(Metafile metafile, Func<EmfPlusRecordType, int, byte[], bool> filter)
	{
		Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.EnumerateMetafile(
			metafile,
			new Rectangle(0, 0, 100, 100),
			(type, flags, size, ptr, _) =>
			{
				byte[] data = new byte[size];
				if (size > 0)
				{
					Marshal.Copy(ptr, data, 0, size);
				}

				if (filter(type, flags, data))
				{
					metafile.PlayRecord(type, flags, size, data);
				}

				return true;
			});
		return bitmap;
	}

	[Fact]
	public void ReturningFalse_StopsTheEnumeration()
	{
		using Metafile metafile = new(new MemoryStream(Scenes.EmfScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		int total = Parse(Scenes.EmfScene()).Count;
		int calls = 0;
		g.TranslateTransform(3, 4);

		// GDI+ ends a stopped enumeration with the Aborted status: ExternalException "Function was ended.".
		ExternalException e = Assert.Throws<ExternalException>(() => g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, _) => ++calls < 5));
		Assert.Equal("Function was ended.", e.Message);
		Assert.Equal(5, calls);
		Assert.True(total > 5);

		// The graphics state is restored, the Graphics remains usable and the enumeration is over.
		Assert.Equal(new[] { 1F, 0F, 0F, 1F, 3F, 4F }, g.Transform.Elements);
		g.FillRectangle(Brushes.Red, 0, 0, 2, 2);
		Assert.Throws<ArgumentException>(() => metafile.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, 4, new byte[4]));
	}

	[Fact]
	public void StopEarly_DrawsOnlyThePlayedRecords()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.Rectangle(50, 0, 100, 100);
		using Metafile metafile = new(new MemoryStream(w.Build(100, 100)));
		using Bitmap bitmap = new(100, 100);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			int rectangles = 0;
			Assert.Throws<ExternalException>(() => g.EnumerateMetafile(metafile, new Rectangle(0, 0, 100, 100), (type, flags, size, ptr, _) =>
			{
				byte[] data = new byte[size];
				Marshal.Copy(ptr, data, 0, size);
				metafile.PlayRecord(type, flags, size, data);
				return type != EmfPlusRecordType.EmfRectangle || ++rectangles < 1;
			}));
		}

		AssertColor(bitmap, 25, 50, 255, 0, 0, 0);
		AssertColor(bitmap, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void PlayRecord_OutsideAnEnumeration_Throws()
	{
		using Metafile metafile = new(new MemoryStream(Scenes.EmfScene()));
		Assert.Throws<ArgumentException>(() => metafile.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, 16, new byte[16]));
		Assert.Throws<ArgumentException>(() => metafile.PlayRecord(EmfPlusRecordType.EmfSaveDC, 0, 0, null!));

		// Another metafile being enumerated does not make it valid.
		using Metafile other = new(new MemoryStream(PlusOnlyScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ExternalException>(() => g.EnumerateMetafile(other, new Point(0, 0), (type, flags, size, data, _) =>
		{
			Assert.Throws<ArgumentException>(() => metafile.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, 16, new byte[16]));
			return false;
		}));
	}

	[Fact]
	public void PlayRecord_ValidatesTheSize()
	{
		using Metafile metafile = new(new MemoryStream(Scenes.EmfScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ExternalException>(() => g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, _) =>
		{
			Assert.Throws<ArgumentException>(() => metafile.PlayRecord(type, flags, 17, new byte[16]));
			Assert.Throws<ArgumentException>(() => metafile.PlayRecord(type, flags, -1, new byte[16]));
			Assert.Throws<ArgumentException>(() => metafile.PlayRecord(type, flags, 4, null!));
			metafile.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, 0, null!);
			metafile.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, 2, new byte[64]);
			return false;
		}));
	}

	[Fact]
	public void PlayRecord_MalformedOrForeignRecords_DoNotThrow()
	{
		using Metafile metafile = new(new MemoryStream(Scenes.EmfPlusScene()));
		using Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		Random random = new(7);
		g.EnumerateMetafile(metafile, new Rectangle(0, 0, 100, 100), (type, flags, size, data, _) =>
		{
			for (int i = 0; i < 200; i++)
			{
				byte[] junk = new byte[random.Next(0, 64)];
				random.NextBytes(junk);
				int junkType = random.Next(4) switch
				{
					0 => random.Next(1, 123),
					1 => 0x4000 + random.Next(0, 0x40),
					2 => 0x10000 + random.Next(0, 0x1000),
					_ => random.Next(),
				};
				metafile.PlayRecord((EmfPlusRecordType)junkType, random.Next(), junk.Length, junk);
			}

			return true;
		});
	}

	[Fact]
	public void NestedEnumeration_OfAnotherMetafile()
	{
		using Metafile outer = new(new MemoryStream(Scenes.EmfScene()));
		using Metafile inner = new(new MemoryStream(PlusOnlyScene()));
		using Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		int innerRecords = 0, outerRecords = 0;
		g.EnumerateMetafile(outer, new Rectangle(0, 0, 100, 100), (type, flags, size, data, _) =>
		{
			outerRecords++;
			if (outerRecords == 3)
			{
				g.EnumerateMetafile(inner, new Rectangle(0, 0, 50, 50), (t, f, s, d, c) =>
				{
					innerRecords++;
					byte[] bytes = new byte[s];
					if (s > 0)
					{
						Marshal.Copy(d, bytes, 0, s);
					}

					inner.PlayRecord(t, f, s, bytes);
					return true;
				});
			}

			// The outer metafile is still being enumerated.
			outer.PlayRecord(type, flags, 0, null!);
			return true;
		});
		Assert.Equal(Parse(PlusOnlyScene()).Count, innerRecords);
		Assert.Equal(Parse(Scenes.EmfScene()).Count, outerRecords);
	}

	[Fact]
	public void CallbackData_IsPassedAsPlayRecordCallback()
	{
		int calls = 0;
		PlayRecordCallback target = (type, flags, size, data) => calls++;
		IntPtr pointer = Marshal.GetFunctionPointerForDelegate(target);
		using Metafile metafile = new(new MemoryStream(Scenes.EmfScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ExternalException>(() => g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
		{
			Assert.NotNull(callbackData);
			callbackData!(type, flags, size, data);
			return false;
		}, pointer));
		GC.KeepAlive(target);
		Assert.Equal(1, calls);
	}

	[Fact]
	public void Arguments_AreValidated()
	{
		using Metafile metafile = new(new MemoryStream(Scenes.EmfScene()));
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Graphics.EnumerateMetafileProc callback = (type, flags, size, data, _) => true;
		Assert.Throws<ArgumentNullException>(() => g.EnumerateMetafile(null!, new Point(0, 0), callback));
		Assert.Throws<ArgumentNullException>(() => g.EnumerateMetafile(metafile, new Point(0, 0), null!));
		Assert.Throws<ArgumentNullException>(() => g.EnumerateMetafile(metafile, (PointF[])null!, callback));
		Assert.Throws<ArgumentException>(() => g.EnumerateMetafile(metafile, new PointF[2], callback));
	}

	[Fact]
	public void SixteenThreads_EnumerateTheirOwnMetafiles()
	{
		byte[][] files = Files().Select(f => File((string)f[0])).ToArray();
		Exception? failure = null;
		Thread[] threads = new Thread[16];
		for (int t = 0; t < threads.Length; t++)
		{
			byte[] data = files[t % files.Length];
			threads[t] = new Thread(() =>
			{
				try
				{
					using Metafile metafile = new(new MemoryStream(data));
					using Bitmap expected = Draw(metafile, "rect", null);
					for (int i = 0; i < 4; i++)
					{
						using Bitmap actual = Draw(metafile, "rect", (type, flags, size, ptr, _) =>
						{
							byte[] bytes = new byte[size];
							if (size > 0)
							{
								Marshal.Copy(ptr, bytes, 0, size);
							}

							metafile.PlayRecord(type, flags, size, bytes);
							return true;
						});
						AssertSamePixels(expected, actual);
					}
				}
				catch (Exception e)
				{
					failure ??= e;
				}
			});
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Null(failure);
	}

	[Fact]
	public void Mutation_ReportedRecordsStayWithinTheMetafile()
	{
		Random random = new(1234);
		foreach (object[] file in Files())
		{
			byte[] original = File((string)file[0]);
			for (int round = 0; round < 300; round++)
			{
				byte[] data = (byte[])original.Clone();
				int mutations = random.Next(1, 8);
				for (int m = 0; m < mutations; m++)
				{
					int at = random.Next(data.Length);
					switch (random.Next(3))
					{
						case 0:
							data[at] = (byte)random.Next(256);
							break;
						case 1:
							// A size field claiming more than there is.
							BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(Math.Min(at, data.Length - 4) & ~3), random.Next(2) == 0 ? int.MaxValue : random.Next(0, data.Length * 2));
							break;
						default:
							data[at] ^= 0x80;
							break;
					}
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
					// The cursor: every record within the bytes.
					MetafileRecordCursor cursor = new(data, 0, wmf: false, plusFile: true);
					while (cursor.MoveNext(out MetafileRecordInfo record))
					{
						Assert.InRange(record.Offset, 0, data.Length);
						Assert.InRange(record.Length, 0, data.Length - record.Offset);
					}

					// The public API: dataSize matches the bytes the record holds, and playing everything never throws.
					using Bitmap bitmap = new(32, 32);
					using Graphics g = Graphics.FromImage(bitmap);
					g.EnumerateMetafile(metafile, new Rectangle(0, 0, 32, 32), (type, flags, size, ptr, _) =>
					{
						Assert.InRange(size, 0, data.Length);
						byte[] bytes = new byte[size];
						if (size > 0)
						{
							Marshal.Copy(ptr, bytes, 0, size);
							Assert.True(data.AsSpan().IndexOf(bytes) >= 0, "The data is a copy of bytes of the metafile.");
						}

						metafile.PlayRecord(type, flags, size, bytes);
						return true;
					});
				}
			}
		}
	}
}
