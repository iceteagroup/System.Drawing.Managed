// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using DrawingCorpus.Cases;
using Xunit;

namespace SdmMetafileTests;

/// <summary>Recording on many threads, and the reader against mutations of recorded files.</summary>
public class RecordingRobustnessTests
{
	[Fact]
	public void SixteenThreads_RecordIndependently()
	{
		IReadOnlyList<(string Name, Action<Graphics> Draw)> scripts = MetafileRecordingScripts.All;
		Dictionary<string, byte[]> expected = scripts.ToDictionary(s => s.Name, s => RecordingTestUtil.Record(s.Draw));
		Dictionary<string, int[]> pixels = scripts.ToDictionary(s => s.Name, s => RecordingTestUtil.DrawDirect(s.Draw));
		List<string> failures = new();
		Thread[] threads = new Thread[16];
		for (int t = 0; t < threads.Length; t++)
		{
			int seed = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					for (int i = 0; i < scripts.Count; i++)
					{
						(string name, Action<Graphics> draw) = scripts[(i + (seed * 5)) % scripts.Count];
						byte[] bytes = RecordingTestUtil.Record(draw);
						if (!bytes.AsSpan().SequenceEqual(expected[name]))
						{
							lock (failures)
							{
								failures.Add($"{name}: bytes differ on thread {seed}");
							}
						}

						if ((i + seed) % 4 == 0)
						{
							using Metafile metafile = new(new MemoryStream(bytes));
							if (!RecordingTestUtil.Play(metafile).AsSpan().SequenceEqual(pixels[name]))
							{
								lock (failures)
								{
									failures.Add($"{name}: pixels differ on thread {seed}");
								}
							}
						}
					}
				}
				catch (Exception e)
				{
					lock (failures)
					{
						failures.Add(e.ToString());
					}
				}
			});
		}

		foreach (Thread thread in threads)
		{
			thread.Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Empty(failures);
	}

	[Fact]
	public void RecordingWhileAnotherThreadPlaysTheSameMetafile()
	{
		Action<Graphics> draw = MetafileRecordingScripts.All.First(s => s.Name == "scene").Draw;
		byte[] bytes = RecordingTestUtil.Record(draw);
		using Metafile shared = new(new MemoryStream(bytes));
		int[] expected = RecordingTestUtil.DrawDirect(draw);
		Exception? error = null;
		using CancellationTokenSource stop = new();
		Thread player = new(() =>
		{
			try
			{
				while (!stop.IsCancellationRequested)
				{
					using Metafile copy = new(new MemoryStream(bytes));
					Assert.Equal(expected, RecordingTestUtil.Play(copy));
				}
			}
			catch (Exception e)
			{
				error = e;
			}
		});
		player.Start();
		try
		{
			for (int i = 0; i < 20; i++)
			{
				// Record a metafile that draws the same metafile, nested, while the other thread plays it.
				byte[] nested = RecordingTestUtil.Record(g => g.DrawImage(shared, new Rectangle(0, 0, MetafileRecordingScripts.Width, MetafileRecordingScripts.Height)));
				using Metafile outer = new(new MemoryStream(nested));
				Assert.Equal(expected, RecordingTestUtil.Play(outer));
				Assert.Equal(bytes, RecordingTestUtil.Record(draw));
			}
		}
		finally
		{
			stop.Cancel();
			player.Join();
		}

		Assert.Null(error);
	}

	[Fact]
	public void MutatedRecordings_NeverThrowFromPlayback()
	{
		List<byte[]> files = MetafileRecordingScripts.All.Select(s => RecordingTestUtil.Record(s.Draw)).ToList();
		Random random = new(12345);
		using Bitmap bitmap = new(60, 42, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		int loaded = 0;
		for (int i = 0; i < 1500; i++)
		{
			byte[] data = (byte[])files[i % files.Count].Clone();
			switch (random.Next(4))
			{
				case 0:
					// Flip bytes anywhere after the EMR_HEADER.
					for (int k = 0; k < 1 + random.Next(8); k++)
					{
						data[108 + random.Next(data.Length - 108)] ^= (byte)(1 << random.Next(8));
					}

					break;
				case 1:
					// Set a 32-bit value to a boundary value (sizes, counts, IDs).
					int at = 108 + (random.Next((data.Length - 112) / 4) * 4);
					BitConverter.TryWriteBytes(data.AsSpan(at), random.Next(5) switch { 0 => -1, 1 => 0, 2 => int.MaxValue, 3 => 0x8000, _ => random.Next() });
					break;
				case 2:
					// Truncate.
					Array.Resize(ref data, 108 + random.Next(data.Length - 108));
					break;
				default:
					// Change a record type or flags (16-bit values).
					int pos = 108 + (random.Next((data.Length - 110) / 2) * 2);
					data[pos] = (byte)random.Next(256);
					data[pos + 1] = (byte)(0x40 | random.Next(4));
					break;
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
				loaded++;
				g.DrawImage(metafile, new Rectangle(0, 0, 60, 42));
				g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, ptr, callbackData) =>
				{
					byte[] record = new byte[size];
					if (size > 0)
					{
						System.Runtime.InteropServices.Marshal.Copy(ptr, record, 0, size);
					}

					metafile.PlayRecord(type, flags, size, record);
					return true;
				});
			}
		}

		Assert.True(loaded > 1000, $"{loaded} mutated files loaded");
	}
}
