// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Video.Mp4;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Video.Tests;

/// <summary>
/// MP4 files. The tests of the file format and of the FLAC sound run everywhere. The tests of whole videos need the
/// H.264 encoder of the system: without one they check that the writer says so.
/// </summary>
public class Mp4WriterTests
{
	private static readonly Color[] Colors = [Color.Red, Color.Lime, Color.Blue, Color.Yellow, Color.White, Color.Black];

	private static readonly bool HasEncoder = VideoWriter.IsSupported(VideoFormat.Mp4);

	private static byte[] Write(int width, int height, double framesPerSecond, VideoWriterOptions? options, Action<VideoWriter> add)
	{
		options ??= new VideoWriterOptions();
		options.Format = VideoFormat.Mp4;
		using MemoryStream stream = new();
		using (VideoWriter video = new(stream, width, height, framesPerSecond, options, leaveOpen: true))
		{
			Assert.Equal(VideoFormat.Mp4, video.Format);
			add(video);
		}

		Assert.Equal(stream.Length, stream.Position);
		return stream.ToArray();
	}

	private static short[] Tone(int count, int channels, int rate, int noise = 0)
	{
		Random random = new(5);
		return Enumerable.Range(0, count * channels)
			.Select(i => (short)((9000 * Math.Sin((i / channels) * 2 * Math.PI * (440 + (110 * (i % channels))) / rate)) + random.Next(-noise, noise + 1))).ToArray();
	}

	private static byte[] Bytes(short[] samples) => MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();

	private static void InDirectory(Action<string> action)
	{
		string directory = Path.Combine(Path.GetTempPath(), "sdm-mp4-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			action(directory);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static string? Run(string program, string arguments)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
			Task<string> error = process.StandardError.ReadToEndAsync();
			string output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
			return output + error.Result;
		}
		catch (System.ComponentModel.Win32Exception)
		{
			return null;
		}
	}

	private static bool HasFfmpeg() => Run("ffprobe", "-version") is not null && Run("ffmpeg", "-version") is not null;

	private static void AssertNear(Color expected, Color actual, int tolerance = 8) => Assert.True(
		Math.Abs(expected.R - actual.R) <= tolerance && Math.Abs(expected.G - actual.G) <= tolerance && Math.Abs(expected.B - actual.B) <= tolerance,
		$"Expected {expected}, got {actual}.");

	[SkippableFact]
	public void WithoutAnEncoderTheWriterSaysSoAndLeavesTheFile()
	{
		if (HasEncoder)
		{
			throw new SkipException("This system has an MP4 encoder.");
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "kept.mp4");
			File.WriteAllText(path, "kept");
			PlatformNotSupportedException exception = Assert.Throws<PlatformNotSupportedException>(() => new VideoWriter(path, 64, 48, 30));
			Assert.Contains("H.264", exception.Message);
			Assert.Equal("kept", File.ReadAllText(path));
		});
	}

	[Fact]
	public void TheNameGivesTheFormat()
	{
		Assert.True(VideoWriter.IsSupported(VideoFormat.Avi));
		Assert.False(VideoWriter.IsSupported((VideoFormat)7));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriterOptions { Format = (VideoFormat)7 });
		InDirectory(directory =>
		{
			VideoFormat Format(string name, VideoFormat? format)
			{
				using VideoWriter video = new(Path.Combine(directory, name), 64, 48, 30, new VideoWriterOptions { Format = format });
				return video.Format;
			}

			Assert.Equal(VideoFormat.Avi, Format("a.avi", null));
			Assert.Equal(VideoFormat.Avi, Format("a", null));
			Assert.Equal(VideoFormat.Avi, Format("a.mp4", VideoFormat.Avi));
			if (HasEncoder)
			{
				Assert.Equal(VideoFormat.Mp4, Format("b.mp4", null));
				Assert.Equal(VideoFormat.Mp4, Format("b.M4V", null));
				Assert.Equal(VideoFormat.Mp4, Format("b.avi", VideoFormat.Mp4));
			}
		});
	}

	[Fact]
	public void OddSizesAreRefusedBeforeTheFileIsTouched() => InDirectory(directory =>
	{
		string path = Path.Combine(directory, "odd.mp4");
		Assert.Equal("width", Assert.Throws<ArgumentException>(() => new VideoWriter(path, 63, 48, 30)).ParamName);
		Assert.Equal("height", Assert.Throws<ArgumentException>(() => new VideoWriter(path, 64, 47, 30)).ParamName);
		Assert.False(File.Exists(path));
	});

	[Fact]
	public void ASizeTheEncoderDoesNotTakeIsRefused()
	{
		if (HasEncoder)
		{
			InDirectory(directory =>
			{
				string path = Path.Combine(directory, "large.mp4");
				Assert.Throws<NotSupportedException>(() => new VideoWriter(path, 60000, 60000, 30));
				Assert.Throws<NotSupportedException>(() => new VideoWriter(path, 17000, 2000, 30));
				Assert.False(File.Exists(path));
			});
		}
	}

	[SkippableFact]
	public void TheTablesDescribeThePictures()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		byte[] file = Write(96, 64, 29.97, null, video =>
		{
			for (int i = 0; i < 150; i++)
			{
				video.AddFrame(g => g.Clear(Colors[i / 10 % Colors.Length]));
			}

			Assert.Equal(150, video.FrameCount);
		});
		Mp4Reader mp4 = new(file);
		Assert.Equal(["ftyp", "mdat", "moov"], mp4.Boxes.Select(b => b.Type));
		Mp4Reader.Track track = Assert.Single(mp4.Tracks);
		Assert.Equal("avc1", track.Entry);
		Assert.Equal(30000u, track.Scale);
		Assert.Equal(150, track.Samples.Count);
		Assert.All(track.Durations, d => Assert.Equal(1001u, d));
		Assert.NotNull(track.Keys);
		Assert.Equal(0, track.Keys[0]);
		Assert.True(track.Keys.Count >= 2, "There is a picture to start at every two seconds.");

		// Every sample is a row of NAL units with their lengths, and the key samples hold an IDR slice.
		for (int i = 0; i < track.Samples.Count; i++)
		{
			(long at, uint size) = track.Samples[i];
			long end = at + size;
			bool key = false;
			while (at < end)
			{
				key |= (file[at + 4] & 0x1F) == 5;
				at += 4 + mp4.U32(at);
			}

			Assert.Equal(end, at);
			Assert.Equal(track.Keys.Contains(i), key);
		}
	}

	[SkippableFact]
	public void AHeldPictureIsStoredEverySecondAndAtItsEnd()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		Mp4Reader mp4 = new(Write(64, 48, 10, null, video =>
		{
			video.AddFrame(g => g.Clear(Color.Red), 25);
			video.AddFrame(g => g.Clear(Color.Blue));
			Assert.Equal(26, video.FrameCount);
		}));
		Assert.Equal([10u, 10u, 3u, 1u, 1u, 1u], mp4.Video.Durations);
		Assert.Equal(2.6, mp4.Video.Seconds, 6);
	}

	[Fact]
	public void AVideoWithoutFramesIsStillAFile()
	{
		if (HasEncoder)
		{
			Mp4Reader mp4 = new(Write(64, 48, 30, new VideoWriterOptions { AudioSampleRate = 48000 }, _ => { }));
			Assert.Empty(mp4.Tracks);
		}
	}

	[SkippableFact]
	public void TheFileStartsWhereTheStreamIs()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		using MemoryStream stream = new();
		stream.Write(new byte[10]);
		using (VideoWriter video = new(stream, 64, 48, 30, new VideoWriterOptions { Format = VideoFormat.Mp4 }, leaveOpen: true))
		{
			video.AddFrame(g => g.Clear(Color.Gray));
		}

		Assert.True(stream.CanWrite);
		byte[] file = stream.ToArray().AsSpan(10).ToArray();
		Mp4Reader mp4 = new(file);
		(long at, uint size) = Assert.Single(mp4.Video.Samples);
		Assert.True(mp4.U32(at) <= size - 4);
	}

	[SkippableFact]
	public void ClosingClosesTheStreamAndTheWriter()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		MemoryStream stream = new();
		VideoWriter video = new(stream, 64, 48, 30, new VideoWriterOptions { Format = VideoFormat.Mp4 });
		video.AddFrame(g => g.Clear(Color.Gray));
		video.Close();
		video.Close();
		video.Dispose();
		Assert.False(stream.CanWrite);
		Assert.Throws<ObjectDisposedException>(() => video.AddFrame(g => g.Clear(Color.Gray)));
	}

	[Fact]
	public void AnExceptionWhileDrawingLeavesAFileThatPlays()
	{
		if (HasEncoder)
		{
			Mp4Reader mp4 = new(Write(64, 48, 30, null, video =>
			{
				video.AddFrame(g => g.Clear(Color.Gray));
				Assert.Throws<InvalidOperationException>(() => video.AddFrame(_ => throw new InvalidOperationException()));
				Assert.Equal(1, video.FrameCount);
			}));
			Assert.Single(mp4.Video.Samples);
		}
	}

	[SkippableFact]
	public void AFullDiskIsReportedAndTheFileIsCompleted()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		using LimitedStream stream = new() { Limit = 20000 };
		VideoWriter video = new(stream, 320, 240, 30, new VideoWriterOptions { Format = VideoFormat.Mp4 }, leaveOpen: true);
		Random random = new(1);
		Assert.Throws<IOException>(() =>
		{
			for (int i = 0; i < 2000; i++)
			{
				video.AddFrame(g =>
				{
					for (int j = 0; j < 40; j++)
					{
						using SolidBrush brush = new(Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
						g.FillRectangle(brush, random.Next(320), random.Next(240), 40, 40);
					}
				});
			}
		});

		// There is room again for the headers, and closing does not throw a second time.
		stream.Limit = int.MaxValue;
		video.Close();
		Mp4Reader mp4 = new(stream.ToArray());
		Assert.NotEmpty(mp4.Video.Samples);
		Assert.All(mp4.Video.Samples, s => Assert.True(s.Offset + s.Size <= 20000));
	}

	[SkippableFact]
	public void HigherQualityGivesLargerPictures()
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		static void Draw(Graphics g)
		{
			using var brush = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.DiagonalCross, Color.Red, Color.Khaki);
			g.FillRectangle(brush, 0, 0, 320, 240);
			g.DrawEllipse(Pens.White, 20, 20, 200, 160);
		}

		int low = Write(320, 240, 30, new VideoWriterOptions { Quality = 20 }, v => v.AddFrame(Draw)).Length;
		int high = Write(320, 240, 30, new VideoWriterOptions { Quality = 95 }, v => v.AddFrame(Draw)).Length;
		Assert.True(high > low * 1.3, $"{low} and {high} bytes");
	}

	[SkippableTheory]
	[InlineData(48000, 2)]
	[InlineData(44100, 1)]
	[InlineData(22050, 2)]
	[InlineData(96000, 2)]
	public void SoundIsStoredBesideThePictures(int rate, int channels)
	{
		if (!HasEncoder)
		{
			throw new SkipException("No MP4 encoder on this system.");
		}

		byte[] file = Write(64, 48, 10, new VideoWriterOptions { AudioSampleRate = rate, AudioChannels = channels }, video =>
		{
			video.AddAudio(Tone(rate * 3, channels, rate));
			video.AddFrame(g => g.Clear(Color.Red), 20);
			video.AddFrame(g => g.Clear(Color.Blue), 10);
		});
		Mp4Reader mp4 = new(file);
		Assert.Contains(mp4.Sound.Entry, new[] { "mp4a", "fLaC" });
		Assert.Equal((uint)rate, mp4.Sound.Scale);
		Assert.InRange(mp4.Sound.Seconds, 3, 3.2);

		// AAC packets depend on the one before: players need to know it to end the sound at the right sample.
		Assert.Equal(mp4.Sound.Entry == "mp4a", mp4.Sound.Box.Find("sgpd") != null);
		Assert.Equal(mp4.Sound.Entry == "mp4a", mp4.Sound.Box.Find("sbgp") != null);

		// The sound does not all lie behind the pictures.
		Assert.True(mp4.Sound.Samples[0].Offset < mp4.Video.Samples[^1].Offset);
		if (!HasFfmpeg())
		{
			return;
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "sound.mp4"), raw = Path.Combine(directory, "sound.raw");
			File.WriteAllBytes(path, file);
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -f s16le -c:a pcm_s16le \"{raw}\""));
			short[] expected = Tone(rate * 3, channels, rate);
			short[] actual = MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(raw)).ToArray();
			if (mp4.Sound.Entry == "fLaC")
			{
				Assert.Equal(expected, actual);
				return;
			}

			// AAC changes the samples, and keeps their time: the difference is small only when nothing is shifted.
			Assert.InRange(actual.Length, expected.Length - (1024 * channels), expected.Length + (1024 * channels));
			double error = 0;
			int from = rate / 10 * channels, to = rate * 2 * channels;
			for (int i = from; i < to; i++)
			{
				error += Math.Pow(expected[i] - actual[i], 2);
			}

			Assert.InRange(Math.Sqrt(error / (to - from)), 0, 400);
		});
	}

	[SkippableFact]
	public void FfmpegReadsThePicturesInOrder()
	{
		if (!HasEncoder || !HasFfmpeg())
		{
			throw new SkipException("No MP4 encoder on this system, or ffmpeg is not installed.");
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "test.mp4");
			using (VideoWriter video = new(path, 160, 120, 29.97))
			{
				for (int i = 0; i < 90; i++)
				{
					video.AddFrame(g =>
					{
						g.Clear(Colors[i % Colors.Length]);
						g.FillRectangle(Brushes.Gray, 0, 0, i + 2, 20);
					});
				}
			}

			string? streams = Run("ffprobe", $"-v error -count_frames -show_entries stream=codec_name,width,height,r_frame_rate,nb_read_frames,pix_fmt,color_space,color_range,duration -of default=nw=1 \"{path}\"");
			Assert.NotNull(streams);
			Assert.Contains("codec_name=h264", streams);
			Assert.Contains("width=160", streams);
			Assert.Contains("height=120", streams);
			Assert.Contains("pix_fmt=yuv420p", streams);
			Assert.Contains("color_range=tv", streams);
			Assert.Contains("color_space=bt709", streams);
			Assert.Contains("r_frame_rate=30000/1001", streams);
			Assert.Contains("nb_read_frames=90", streams);
			Assert.Contains("duration=3.003000", streams);

			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" \"{Path.Combine(directory, "f%02d.png")}\""));
			for (int i = 0; i < 90; i++)
			{
				using Bitmap picture = new(Path.Combine(directory, $"f{i + 1:00}.png"));
				AssertNear(Colors[i % Colors.Length], picture.GetPixel(130, 80));
				AssertNear(Color.Gray, picture.GetPixel(Math.Max(0, i - 6), 8), 16);
			}
		});
	}

	[SkippableFact]
	public void FfmpegHoldsAHeldPicture()
	{
		if (!HasEncoder || !HasFfmpeg())
		{
			throw new SkipException("No MP4 encoder on this system, or ffmpeg is not installed.");
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "held.mp4");
			using (VideoWriter video = new(path, 64, 48, 10))
			{
				video.AddFrame(g => g.Clear(Color.Red), 15);
				video.AddFrame(g => g.Clear(Color.Blue), 15);
			}

			Assert.Contains("duration=3.000000", Run("ffprobe", $"-v error -show_entries format=duration -of default=nw=1 \"{path}\""));
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -vf fps=10 \"{Path.Combine(directory, "f%02d.png")}\""));
			Assert.Equal(30, Directory.GetFiles(directory, "f*.png").Length);
			for (int i = 0; i < 30; i++)
			{
				using Bitmap picture = new(Path.Combine(directory, $"f{i + 1:00}.png"));
				AssertNear(i < 15 ? Color.Red : Color.Blue, picture.GetPixel(32, 24));
			}
		});
	}

	/// <summary>A small shape that moves over a plain background leaves nothing behind.</summary>
	[SkippableFact]
	public void AMovingShapeLeavesNoTrail()
	{
		if (!HasEncoder || !HasFfmpeg())
		{
			throw new SkipException("No MP4 encoder on this system, or ffmpeg is not installed.");
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "trail.mp4"), last = Path.Combine(directory, "last.png");
			using (VideoWriter video = new(path, 640, 360, 30))
			{
				for (int i = 0; i < 100; i++)
				{
					video.AddFrame(g =>
					{
						g.Clear(Color.CornflowerBlue);
						g.FillEllipse(Brushes.Orange, i * 4, 100, 120, 120);
					});
				}
			}

			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -vf \"select=eq(n\\,99)\" -frames:v 1 \"{last}\""));
			using Bitmap picture = new(last);

			// The shape is at 396 to 516. The 16 pixels beside it are left out: its edge is in the same blocks.
			int worst = 0;
			Point at = default;
			for (int y = 90; y < 230; y++)
			{
				for (int x = 0; x < 380; x++)
				{
					Color c = picture.GetPixel(x, y), b = Color.CornflowerBlue;
					int difference = Math.Max(Math.Abs(c.R - b.R), Math.Max(Math.Abs(c.G - b.G), Math.Abs(c.B - b.B)));
					(worst, at) = difference > worst ? (difference, new Point(x, y)) : (worst, at);
				}
			}

			Assert.True(worst <= 24, $"The background differs by {worst} at {at}: {picture.GetPixel(at.X, at.Y)}.");
		});
	}

	[Fact]
	public void ParameterSetsMoveFromTheStreamToTheHeaders()
	{
		ParameterSets sets = new();
		byte[] stream =
		[
			0, 0, 0, 1, 0x09, 0xF0, // a delimiter
			0, 0, 0, 1, 0x67, 100, 0, 31, 0xAC, 0x80, 0, 0, // a sequence parameter set, and zeros behind it
			0, 0, 1, 0x68, 0xEE, 0x3C,
			0, 0, 1, 0x65, 0x88, 0, 0, 3, 1, 0x80,
			0, 0, 0, 1, 0x65, 0x11, 0x80,
		];
		H264Picture picture = sets.FromByteStream(stream);
		Assert.True(picture.IsKey);
		Assert.True(sets.Complete);
		Assert.Equal([0, 0, 0, 7, 0x65, 0x88, 0, 0, 3, 1, 0x80, 0, 0, 0, 3, 0x65, 0x11, 0x80], picture.Data);
		Assert.True(ParameterSets.IsKey(picture.Data));
		Assert.False(sets.FromByteStream([0, 0, 1, 0x41, 0x9A, 0x80]).IsKey);
		Assert.Empty(sets.FromByteStream([]).Data);

		BoxWriter box = new();
		sets.Write(box);
		byte[] expected = [0, 0, 0, 32, .. "avcC"u8, 1, 100, 0, 31, 0xFF, 0xE1, 0, 6, 0x67, 100, 0, 31, 0xAC, 0x80, 1, 0, 3, 0x68, 0xEE, 0x3C, 0xFD, 0xF8, 0xF8, 0];
		Assert.Equal(32, expected.Length);
		Assert.Equal(expected, box.ToArray());
	}

	/// <summary>FLAC gives every sample back, whatever the sound is: checked with ffmpeg on a file with sound only.</summary>
	[Theory]
	[InlineData("tone", 1, 48000, 20000)]
	[InlineData("tone", 2, 44100, 20000)]
	[InlineData("noise", 1, 8000, 9000)]
	[InlineData("noise", 2, 192000, 9000)]
	[InlineData("silence", 2, 48000, 5000)]
	[InlineData("extremes", 1, 48000, 8192)]
	[InlineData("extremes", 2, 48000, 8192)]
	[InlineData("quiet", 2, 48000, 4096)]
	[InlineData("tone", 1, 48000, 2)]
	[InlineData("tone", 2, 11025, 4)]
	[InlineData("tone", 2, 50000, 4097)]
	[InlineData("quiet", 1, 384000, 700000)]
	public void FlacKeepsEverySample(string kind, int channels, int rate, int length)
	{
		Random random = new(length);
		short[] sound = kind switch
		{
			"tone" => Tone(length, channels, rate, 20),
			"noise" => Enumerable.Range(0, length * channels).Select(_ => (short)random.Next(short.MinValue, short.MaxValue + 1)).ToArray(),
			"extremes" => Enumerable.Range(0, length * channels).Select(i => ((i / 7) ^ (i * channels)) % 2 == 0 ? short.MinValue : short.MaxValue).ToArray(),
			"quiet" => Enumerable.Range(0, length * channels).Select(i => (short)(i % 1000 == 0 ? random.Next(-3000, 3000) : random.Next(-1, 2))).ToArray(),
			_ => new short[length * channels],
		};

		using MemoryStream stream = new();
		using (FlacEncoder encoder = new(rate, channels))
		{
			Mp4File file = new(stream, true, 64, 48, 30, new ParameterSets(), encoder);
			byte[] bytes = Bytes(sound);
			int half = bytes.Length / (4 * channels) * 2 * channels;
			encoder.Add(bytes.AsSpan(0, half).ToArray(), file);
			encoder.Add(bytes.AsSpan(half).ToArray(), file);
			encoder.Finish(file);
			file.Close();
		}

		Mp4Reader mp4 = new(stream.ToArray());
		Assert.Equal("fLaC", mp4.Sound.Entry);
		Assert.Equal(length, mp4.Sound.Durations.Sum(d => d));
		if (kind == "tone" && length > 4096)
		{
			Assert.True(mp4.Sound.Samples.Sum(s => s.Size) < length * channels * 2 * 0.8, "The sound is not smaller.");
		}

		if (!HasFfmpeg())
		{
			return;
		}

		InDirectory(directory =>
		{
			string path = Path.Combine(directory, "sound.mp4"), raw = Path.Combine(directory, "sound.raw");
			File.WriteAllBytes(path, stream.ToArray());
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -err_detect explode -i \"{path}\" -f s16le -c:a pcm_s16le \"{raw}\""));
			Assert.Equal(sound, MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(raw)).ToArray());
		});
	}

	[Fact]
	public void AFileOver4GigabytesHas64BitPositions()
	{
		using HoleStream stream = new();
		ParameterSets sets = new();
		sets.Add([0x67, 66, 0, 31, 0x80]);
		sets.Add([0x68, 0xEE]);
		Mp4File file = new(stream, true, 64, 48, 30, sets, null);
		byte[] large = new byte[300 << 20];
		for (int i = 0; i < 15; i++)
		{
			file.WritePicture(new H264Picture(large, i == 0), 1);
		}

		file.Close();
		Assert.True(stream.Length > 4L << 30);
		long data = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(stream.Small(40));
		byte[] headers = stream.Small(32 + data);
		Assert.Equal("moov"u8.ToArray(), headers.AsSpan(4, 4).ToArray());
		Assert.Equal(-1, headers.AsSpan().IndexOf("co64"u8)); // one run of pictures, which starts at the beginning

		// With sound between the pictures the last run starts behind 4 GiB.
		using HoleStream second = new();
		using FlacEncoder sound = new(48000, 1);
		file = new Mp4File(second, true, 64, 48, 30, sets, sound);
		for (int i = 0; i < 15; i++)
		{
			file.WritePicture(new H264Picture(large, i == 0), 1);
			file.WriteSound(new byte[4], 1);
		}

		file.Close();
		data = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(second.Small(40));
		headers = second.Small(32 + data);
		int table = headers.AsSpan().IndexOf("co64"u8);
		Assert.True(table > 0);
		byte[] last = headers.AsSpan(table + 12 + (14 * 8), 8).ToArray();
		Assert.Equal(48 + (14 * (large.LongLength + 4)), System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(last));
	}

	/// <summary>A stream that keeps small writes by their position and only counts large ones.</summary>
	private sealed class HoleStream : Stream
	{
		private readonly Dictionary<long, byte[]> small = [];
		private long length;

		public override bool CanRead => false;

		public override bool CanSeek => true;

		public override bool CanWrite => true;

		public override long Length => this.length;

		public override long Position { get; set; }

		public byte[] Small(long position) => this.small[position];

		public override void Write(byte[] buffer, int offset, int count)
		{
			if (count < 1 << 20)
			{
				this.small[this.Position] = buffer.AsSpan(offset, count).ToArray();
			}

			this.Position += count;
			this.length = Math.Max(this.length, this.Position);
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => this.length = value;
	}

	/// <summary>A stream that is full at a length.</summary>
	private sealed class LimitedStream : MemoryStream
	{
		public int Limit { get; set; }

		public override void Write(byte[] buffer, int offset, int count)
		{
			if (this.Position + count > this.Limit)
			{
				throw new IOException("The disk is full.");
			}

			base.Write(buffer, offset, count);
		}
	}
}
