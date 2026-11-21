// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using Xunit.Abstractions;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>Escapes, malformed input, limits and fuzzing: playback never throws and never hangs.</summary>
public class RobustnessTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);
	private readonly ITestOutputHelper output;

	public RobustnessTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void EmbeddedEmf_IsReassembledFromTheEscapeChunks()
	{
		byte[] emf = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray();
		WmfWriter w = new();
		w.EmbedEmf(emf, 300);
		w.Escape(0x0001, new byte[] { 1, 2 }); // a printer escape
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 100, 100);
		(byte[] data, WmfHeader header) = w.Build(Frame);
		using Bitmap b = Render(data, header, 100, 100, out WmfPlaybackReport report);
		Assert.Equal(emf, report.EmbeddedEmf);
		Assert.Equal(emf, Imaging.Metafiles.WmfPlayer.GetEmbeddedEmf(data, header.RecordsOffset));
		Assert.Equal(4, report.Count(WmfRecordType.Escape, WmfRecordStatus.Played));
		Assert.Equal(1, report.Count(WmfRecordType.Escape, WmfRecordStatus.Ignored));
		AssertColor(b, 50, 50, 255, 0, 0);
	}

	[Fact]
	public void EmbeddedEmf_IncompleteIsDiscarded()
	{
		byte[] emf = new byte[1000];
		WmfWriter full = new();
		full.EmbedEmf(emf, 300);
		(byte[] data, WmfHeader header) = full.Build(Frame);

		// Drop the second chunk: remove its record from the bytes.
		int first = header.RecordsOffset;
		int firstSize = BitConverter.ToInt32(data, first) * 2;
		int secondSize = BitConverter.ToInt32(data, first + firstSize) * 2;
		byte[] broken = data.Take(first + firstSize).Concat(data.Skip(first + firstSize + secondSize)).ToArray();
		Assert.Null(Imaging.Metafiles.WmfPlayer.GetEmbeddedEmf(broken, header.RecordsOffset));
		using Bitmap b = Render(broken, header, 10, 10, out WmfPlaybackReport report);
		Assert.Null(report.EmbeddedEmf);
	}

	[Fact]
	public void MalformedRecord_StopsPlaybackAndKeepsTheDrawing()
	{
		WmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.Rec(0x0324, 30000, 1, 2); // POLYGON claiming 30000 points
		w.Rectangle(50, 0, 100, 100);
		using Bitmap b = Render(w, Frame, 100, 100, out WmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Theory]
	[InlineData(new byte[] { 2, 0, 0, 0, 0x1B, 0x04 })] // size below 3 words
	[InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 0x1B, 0x04 })] // size beyond the data
	[InlineData(new byte[] { 0, 0, 0, 0, 0, 0 })]
	public void BadRecordSize_StopsPlayback(byte[] record)
	{
		WmfWriter w = new();
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 100);
		w.RawRecord(record);
		w.Rectangle(50, 0, 100, 100);
		using Bitmap b = Render(w, Frame, 100, 100, out WmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Fact]
	public void InvalidRecordsOffset_DrawsNothing()
	{
		(byte[] data, WmfHeader header) = Scenes.Shapes().Build(new Rectangle(0, 0, 5760, 4320));
		WmfHeader bad = new() { Bounds = header.Bounds, UnitsPerInch = header.UnitsPerInch, RecordsOffset = data.Length + 10 };
		using Bitmap b = Render(data, bad, 50, 50, out WmfPlaybackReport report);
		Assert.NotNull(report.StopReason);
		Assert.True(InkBounds(b).IsEmpty);
	}

	[Fact]
	public void Limits_SaveDCDepthAndHugeBitmaps()
	{
		WmfWriter w = new();
		for (int i = 0; i < WmfLimits.MaxSavedStates + 10; i++)
		{
			w.SaveDC();
		}

		w.StretchDib(0, 0, 100, 100, 0, 0, 30000, 30000, WmfWriter.Dib(1, 1, 24, (_, _) => 0).Take(4).Concat(BitConverter.GetBytes(30000)).Concat(BitConverter.GetBytes(30000)).Concat(WmfWriter.Dib(1, 1, 24, (_, _) => 0).Skip(12)).ToArray());
		using Bitmap b = Render(w, Frame, 100, 100, out WmfPlaybackReport report);
		Assert.Null(report.StopReason);
		Assert.Equal(10, report.Count(WmfRecordType.SaveDC, WmfRecordStatus.Ignored));
		Assert.Equal(1, report.Count(WmfRecordType.StretchDib, WmfRecordStatus.Ignored));
	}

	[Fact]
	public void Truncated_AtEveryLength_NeverThrows()
	{
		foreach ((string name, WmfWriter writer, Rectangle? placeable, int inch) in Scenes.All())
		{
			(byte[] data, WmfHeader header) = writer.Build(placeable, inch);
			int step = Math.Max(1, data.Length / 300);
			for (int length = 0; length < data.Length; length += step)
			{
				using Bitmap b = Render(data.AsSpan(0, length).ToArray(), header, 40, 30, out _);
			}
		}
	}

	[Fact]
	public void Mutated_NeverThrowsOrHangs()
	{
		Random random = new(1234);
		List<(byte[] Data, WmfHeader Header)> seeds = Scenes.All().Select(s => s.Writer.Build(s.Placeable, s.Inch)).ToList();
		using Bitmap bitmap = new(64, 48);
		using Graphics g = Graphics.FromImage(bitmap);
		Stopwatch total = Stopwatch.StartNew();
		TimeSpan worst = TimeSpan.Zero;
		int stopped = 0;
		for (int i = 0; i < 600; i++)
		{
			(byte[] seed, WmfHeader header) = seeds[i % seeds.Count];
			byte[] data = (byte[])seed.Clone();
			int mutations = 1 + random.Next(8);
			for (int m = 0; m < mutations; m++)
			{
				int at = header.RecordsOffset + random.Next(data.Length - header.RecordsOffset);
				data[at] = (random.Next(4)) switch
				{
					0 => 0,
					1 => 0xFF,
					2 => (byte)(data[at] ^ (1 << random.Next(8))),
					_ => (byte)random.Next(256),
				};
			}

			Stopwatch sw = Stopwatch.StartNew();
			WmfPlaybackReport report = Imaging.Metafiles.WmfPlayer.PlayWithReport(data, header, g, new RectangleF(0, 0, 64, 48));
			worst = sw.Elapsed > worst ? sw.Elapsed : worst;
			stopped += report.StopReason is null ? 0 : 1;
		}

		this.output.WriteLine($"600 mutated plays: {total.ElapsedMilliseconds} ms, worst {worst.TotalMilliseconds:F0} ms, {stopped} stopped early");
		Assert.True(worst < TimeSpan.FromSeconds(10));
	}

	[Fact]
	public void RandomRecords_NeverThrowOrHang()
	{
		ushort[] functions = Enum.GetValues<WmfRecordType>().Select(t => (ushort)t).Where(f => f != 0).ToArray();
		Random random = new(42);
		using Bitmap bitmap = new(64, 48);
		using Graphics g = Graphics.FromImage(bitmap);
		Stopwatch sw = Stopwatch.StartNew();
		for (int i = 0; i < 300; i++)
		{
			WmfWriter w = new();
			int count = 1 + random.Next(60);
			for (int r = 0; r < count; r++)
			{
				ushort function = functions[random.Next(functions.Length)];
				int words = random.Next(4) == 0 ? random.Next(40) : function >> 8;
				int[] values = new int[words];
				for (int k = 0; k < words; k++)
				{
					values[k] = random.Next(3) switch { 0 => random.Next(-5, 100), 1 => random.Next(short.MinValue, short.MaxValue), _ => random.Next(0, 8) };
				}

				w.Rec(function, values);
			}

			(byte[] data, WmfHeader header) = w.Build(random.Next(2) == 0 ? new Rectangle(0, 0, 100, 100) : null);
			Imaging.Metafiles.WmfPlayer.Play(data, header, g, new RectangleF(0, 0, 64, 48));
		}

		this.output.WriteLine($"300 random metafiles: {sw.ElapsedMilliseconds} ms");
	}

	[Fact]
	public void ManyObjects_TableStaysConsistent()
	{
		WmfWriter w = new();
		for (int i = 0; i < 3000; i++)
		{
			int brush = w.CreateBrush(0, Rgb(i % 256, 0, 0));
			if (i % 3 != 0)
			{
				w.Delete(brush);
			}
		}

		int last = w.CreateBrush(0, Rgb(0, 0, 255));
		w.Select(last);
		w.Rectangle(0, 0, 100, 100);
		using Bitmap b = Render(w, Frame, 100, 100, out WmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 0, 0, 255);
	}
}
