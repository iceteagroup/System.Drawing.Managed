// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>
/// The decoder releases every pin it takes (<see cref="ArrayPins"/>): on .NET Framework each pin is a GC handle, and a
/// pin left behind keeps its array pinned and alive for the life of the process. The count is the same on every
/// target (only the handles are .NET Framework's), so these tests run the release logic of the net48 build.
/// </summary>
public class JpegPinTests
{
	private static int Sample(int x, int y) => ((x * 7) + (y * 3)) & 255;

	public static TheoryData<string, bool, int> Files() => new()
	{
		{ "2x2,1x1,1x1", false, 0 },
		{ "2x2,1x1,1x1", true, 0 },
		{ "1x1,1x1,1x1", false, 4 },
		{ "1x1", true, 0 },
		{ "2x1,1x1,1x1", false, 0 },
	};

	private static byte[] Build(string factors, bool progressive, int restartInterval, bool separateScans = false)
	{
		var b = new JpegStreamBuilder(70, 45) { Progressive = progressive, RestartInterval = restartInterval };
		Array.Fill(b.Quantization[0], (ushort)3);
		Array.Fill(b.Quantization[1], (ushort)5);
		string[] parts = factors.Split(',');
		for (int i = 0; i < parts.Length; i++)
		{
			b.Add(i + 1, parts[i][0] - '0', parts[i][2] - '0', i == 0 ? 0 : 1, Sample);
		}

		if (progressive)
		{
			return b.AddProgressiveScript().Build();
		}

		if (separateScans)
		{
			// Several sequential scans: whole planes, the tables prepared again per scan.
			for (int i = 0; i < parts.Length; i++)
			{
				b.AddScan(0, 63, 0, 0, i);
			}

			return b.Build();
		}

		return b.AddSequentialScan().Build();
	}

	[Theory]
	[MemberData(nameof(Files))]
	public void EveryDecodeReleasesItsPins(string factors, bool progressive, int restartInterval)
	{
		byte[] file = Build(factors, progressive, restartInterval);
		int before = ArrayPins.LiveOnThread;
		for (int i = 0; i < 20; i++)
		{
			JpegDecoder.Decode(file);
			Assert.Equal(before, ArrayPins.LiveOnThread);

			JpegHeader header = JpegDecoder.ReadHeader(file, file.Length, null);
			Assert.Equal(before, ArrayPins.LiveOnThread);

			foreach (int scale in new[] { 1, 2, 8 })
			{
				JpegDecoder.DecodePixels(file, file.Length, null, header, scale).Release();
				Assert.Equal(before, ArrayPins.LiveOnThread);
			}
		}
	}

	[Fact]
	public void SeveralSequentialScansReleaseTheirPins()
	{
		byte[] file = Build("1x1,1x1,1x1", progressive: false, restartInterval: 0, separateScans: true);
		int before = ArrayPins.LiveOnThread;
		JpegDecoder.Decode(file);
		Assert.Equal(before, ArrayPins.LiveOnThread);
	}

	[Fact]
	public void FailedAndTruncatedDecodesReleaseTheirPins()
	{
		byte[] file = Build("2x2,1x1,1x1", progressive: true, restartInterval: 0);
		int before = ArrayPins.LiveOnThread;
		for (int cut = 2; cut < file.Length; cut += 7)
		{
			try
			{
				JpegDecoder.Decode(file.AsSpan(0, cut));
			}
			catch (Exception e) when (e is InvalidDataException or NotSupportedException)
			{
				// Truncated before the first scan: the decode throws, after taking pins (tables, planes, coefficients).
			}

			Assert.Equal(before, ArrayPins.LiveOnThread);
		}

		var random = new Random(5);
		for (int n = 0; n < 200; n++)
		{
			byte[] corrupt = (byte[])file.Clone();
			for (int k = 0; k < 4; k++)
			{
				corrupt[random.Next(2, corrupt.Length)] = (byte)random.Next(256);
			}

			try
			{
				JpegDecoder.Decode(corrupt);
			}
			catch (Exception e) when (e is InvalidDataException or NotSupportedException)
			{
			}

			Assert.Equal(before, ArrayPins.LiveOnThread);
		}
	}

	[Fact]
	public void PinsAreReleasedOnceAndRefusedAfterwards()
	{
		int before = ArrayPins.LiveOnThread;
		var pins = new ArrayPins();
		float[] table = pins.Allocate<float>(64);
		pins.Pin(table);
		Assert.Equal(2, pins.Count);
		Assert.Equal(before + 2, ArrayPins.LiveOnThread);

		pins.Dispose();
		pins.Dispose();
		Assert.Equal(0, pins.Count);
		Assert.Equal(before, ArrayPins.LiveOnThread);
		Assert.Throws<ObjectDisposedException>(() => pins.Pin(table));
		Assert.Throws<ObjectDisposedException>(() => pins.Allocate<short>(64));
	}
}
