// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Emf;
using Xunit;
using Xunit.Abstractions;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>Malformed input, limits, mutation fuzzing (never throw, never hang), scenes and timings.</summary>
public class RobustnessTests
{
	private readonly ITestOutputHelper output;

	public RobustnessTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void MalformedRecord_StopsPlaybackAndKeepsTheDrawing()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.Rec(86, 0, 0, 0, 0, 30000); // POLYGON16 claiming 30000 points
		w.Rectangle(50, 0, 100, 100);
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Theory]
	[InlineData(new byte[] { 43, 0, 0, 0, 4, 0, 0, 0 })] // size below 8
	[InlineData(new byte[] { 43, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F })] // size beyond the data
	public void BadRecordSize_StopsPlayback(byte[] record)
	{
		EmfWriter w = new();
		w.RawRecord(record);
		using Bitmap b = Render(w, 10, out EmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
	}

	[Fact]
	public void MalformedEmfPlusRecord_StopsPlayback()
	{
		byte[] data = PlusFile(p =>
		{
			p.FillRects(Color.Red, new RectangleF(0, 0, 50, 100));
			p.Rec(0x400C, 0x8000, 0, 1000000); // FillPolygon claiming a million points
			p.FillRects(Color.Blue, new RectangleF(50, 0, 50, 100));
		});
		using Bitmap b = Render(data, 100, 100, out EmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Fact]
	public void ObjectIndexes_OutOfRangeAreIgnored()
	{
		EmfWriter w = new();
		w.Rec(39, 70000, 0, 0, 0); // CreateBrushIndirect at an index beyond the table
		w.Rec(37, 12345); // SelectObject of a missing object
		w.Rec(40, 99); // DeleteObject of a missing object
		w.Rec(37, unchecked((int)0x80000063)); // an unknown stock object
		using Bitmap b = Render(w, 10, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
	}

	[Fact]
	public void WmfWithEmbeddedEmf_PlaysTheEmf()
	{
		EmfWriter emf = new();
		emf.Select(emf.CreatePen(5, 0, 0));
		emf.Select(emf.CreateBrush(0, Rgb(0, 0, 255)));
		emf.Rectangle(0, 0, 100, 100);
		byte[] emfBytes = emf.Build(100, 100);

		// A placeable WMF (1440 dpi, 100 x 100 units) that draws red, with the EMF in META_ESCAPE chunks.
		List<byte> wmf = new();
		void Word(int v) => wmf.AddRange(BitConverter.GetBytes((ushort)v));
		void DWord(int v) => wmf.AddRange(BitConverter.GetBytes(v));
		DWord(unchecked((int)0x9AC6CDD7));
		Word(0);
		Word(0);
		Word(0);
		Word(100);
		Word(100);
		Word(1440);
		DWord(0);
		ushort checksum = 0;
		for (int i = 0; i < 20; i += 2)
		{
			checksum ^= BitConverter.ToUInt16(wmf.ToArray(), i);
		}

		Word(checksum);
		List<byte[]> records = new();
		int offset = 0, chunk = 200;
		while (offset < emfBytes.Length)
		{
			int n = Math.Min(chunk, emfBytes.Length - offset);
			List<byte> esc = new();
			esc.AddRange(BitConverter.GetBytes((ushort)0x000F)); // MFCOMMENT
			esc.AddRange(BitConverter.GetBytes((ushort)(34 + n)));
			esc.AddRange(BitConverter.GetBytes(0x43464D57)); // "WMFC"
			esc.AddRange(BitConverter.GetBytes(1)); // CommentType
			esc.AddRange(BitConverter.GetBytes(0x00010000)); // Version
			esc.AddRange(BitConverter.GetBytes((ushort)0)); // Checksum
			esc.AddRange(BitConverter.GetBytes(0)); // Flags
			esc.AddRange(BitConverter.GetBytes(emfBytes.Length / chunk + 1)); // CommentRecordCount
			esc.AddRange(BitConverter.GetBytes(n)); // CurrentRecordSize
			esc.AddRange(BitConverter.GetBytes(emfBytes.Length - offset - n)); // RemainingBytes
			esc.AddRange(BitConverter.GetBytes(emfBytes.Length)); // EnhancedMetafileDataSize
			esc.AddRange(emfBytes.AsSpan(offset, n).ToArray());
			if (esc.Count % 2 != 0)
			{
				esc.Add(0);
			}

			records.Add(WmfRecord(0x0626, esc.ToArray()));
			offset += n;
		}

		records.Add(WmfRecord(0x02FC, new byte[] { 0, 0, 0, 0, 0xFF, 0, 0, 0 })); // CREATEBRUSHINDIRECT red
		records.Add(WmfRecord(0x012D, new byte[] { 0, 0 })); // SELECTOBJECT 0
		records.Add(WmfRecord(0x041B, new byte[] { 100, 0, 100, 0, 0, 0, 0, 0 })); // RECTANGLE
		records.Add(WmfRecord(0x0000, Array.Empty<byte>()));
		int sizeWords = (18 + records.Sum(r => r.Length)) / 2;
		Word(1);
		Word(9);
		Word(0x0300);
		DWord(sizeWords);
		Word(1);
		DWord(records.Max(r => r.Length) / 2);
		Word(0);
		foreach (byte[] r in records)
		{
			wmf.AddRange(r);
		}

		using Image image = Image.FromStream(new MemoryStream(wmf.ToArray()));
		Assert.Equal(ImageFormat.Wmf, image.RawFormat);
		using Bitmap b = new(100, 100);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
			g.DrawImage(image, new Rectangle(0, 0, 100, 100));
		}

		AssertColor(b, 50, 50, 0, 0, 255);

		static byte[] WmfRecord(int function, byte[] parameters)
		{
			List<byte> r = new();
			r.AddRange(BitConverter.GetBytes((3 + (parameters.Length / 2))));
			r.AddRange(BitConverter.GetBytes((ushort)function));
			r.AddRange(parameters);
			return r.ToArray();
		}
	}

	[Fact]
	public void Metafile_DrawImageAndBitmapRasterize()
	{
		byte[] data = Scenes.EmfScene();
		using Metafile metafile = new(new MemoryStream(data));
		Assert.Equal(new Size(400, 300), metafile.Size);
		using Bitmap raster = new(metafile);
		Assert.Equal(new Size(400, 300), raster.Size);
		Assert.True(Count(raster, new Rectangle(0, 0, 400, 300), c => c.A > 0 && !IsWhite(c)) > 10000);
	}

	[Fact]
	public void Scenes_RenderAndTime()
	{
		foreach ((string name, byte[] data) in new[] { ("emf-scene", Scenes.EmfScene()), ("emfplus-scene", Scenes.EmfPlusScene()) })
		{
			using Bitmap warm = Render(data, 800, 600, out EmfPlaybackReport report);
			Assert.Null(report.StopReason);
			this.output.WriteLine($"{name}: {report}");
			foreach (string warning in report.Warnings)
			{
				this.output.WriteLine("  " + warning);
			}

			warm.Save(Path.Combine(OutputDirectory, name + ".png"), ImageFormat.Png);
			Stopwatch watch = Stopwatch.StartNew();
			const int Runs = 5;
			for (int i = 0; i < Runs; i++)
			{
				using Bitmap b = Render(data, 800, 600, out _);
			}

			this.output.WriteLine($"{name}: {watch.Elapsed.TotalMilliseconds / Runs:F1} ms per play at 800x600");
		}
	}

	[Theory]
	[InlineData(false, 6000)]
	[InlineData(true, 6000)]
	public void Mutations_NeverThrowNorHang(bool plus, int iterations)
	{
		// Without text: this test is about the metafile records, and a mutated string would turn it into a test of the
		// text engine with arbitrary characters. (Such strings once crashed it: DrawString of U+A92A in FreeMono Bold
		// exhausted memory on Linux. That is fixed; the text engine's own tests cover these strings.)
		byte[] original = plus ? Scenes.EmfPlusScene(text: false) : Scenes.EmfScene(text: false);
		Random random = new(plus ? 1234 : 4321);
		Stopwatch total = Stopwatch.StartNew();
		double worst = 0;
		using Bitmap b = new(64, 48);
		using Graphics g = Graphics.FromImage(b);
		for (int i = 0; i < iterations; i++)
		{
			byte[] data = (byte[])original.Clone();
			int mutations = 1 + random.Next(8);
			for (int k = 0; k < mutations && data.Length > 112; k++)
			{
				int at = 108 + random.Next(data.Length - 108);
				switch (random.Next(4))
				{
					case 0:
						data[at] = (byte)random.Next(256);
						break;
					case 1:
						data[at] ^= (byte)(1 << random.Next(8));
						break;
					case 2:
						BitConverter.GetBytes(random.Next(4) switch { 0 => int.MaxValue, 1 => -1, 2 => 0, _ => random.Next(-100000, 100000) }).CopyTo(data, Math.Min(at & ~3, data.Length - 4));
						break;
					default:
						data = data[..at];
						break;
				}
			}

			Stopwatch one = Stopwatch.StartNew();
			if (Imaging.Metafiles.EmfHeader.TryRead(data, out Imaging.Metafiles.EmfHeader? header))
			{
				Imaging.Metafiles.EmfPlayer.PlayWithReport(data, header!, g, new RectangleF(0, 0, 64, 48));
			}

			worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
		}

		this.output.WriteLine($"{iterations} mutations in {total.Elapsed.TotalSeconds:F1} s, worst {worst:F0} ms");
		Assert.True(worst < 10000, $"A mutation took {worst} ms.");
	}
}
