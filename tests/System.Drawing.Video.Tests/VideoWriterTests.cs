// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Video.Tests;

public class VideoWriterTests
{
	private static readonly Color[] Colors = [Color.Red, Color.Lime, Color.Blue, Color.Yellow, Color.White];

	private static byte[] Write(int width, int height, double framesPerSecond, VideoWriterOptions? options, Action<VideoWriter> add)
	{
		using MemoryStream stream = new();
		using (VideoWriter video = new(stream, width, height, framesPerSecond, options, leaveOpen: true))
		{
			add(video);
		}

		return stream.ToArray();
	}

	private static void AssertNear(Color expected, Color actual, int tolerance = 6)
	{
		Assert.True(
			Math.Abs(expected.R - actual.R) <= tolerance && Math.Abs(expected.G - actual.G) <= tolerance && Math.Abs(expected.B - actual.B) <= tolerance,
			$"Expected {expected}, got {actual}.");
	}

	[Fact]
	public void DrawnFramesAreJpegPicturesInOrder()
	{
		byte[] file = Write(64, 48, 10, null, video =>
		{
			foreach (Color color in Colors)
			{
				video.AddFrame(g => g.Clear(color));
			}

			Assert.Equal(5, video.FrameCount);
			Assert.Equal(TimeSpan.FromSeconds(0.5), video.Duration);
		});

		AviReader avi = new(file);
		Assert.Equal(1, avi.Forms);
		Assert.Equal(100000u, avi.MainHeader[0]);
		Assert.Equal(0x910u, avi.MainHeader[3]);
		Assert.Equal(5u, avi.MainHeader[4]);
		Assert.Equal(1u, avi.MainHeader[6]);
		Assert.Equal(64u, avi.MainHeader[8]);
		Assert.Equal(48u, avi.MainHeader[9]);

		(string type, string handler, uint[] fields) = Assert.Single(avi.Streams);
		Assert.Equal("vids", type);
		Assert.Equal("MJPG", handler);
		Assert.Equal(1u, fields[3]);
		Assert.Equal(10u, fields[4]);
		Assert.Equal(5u, fields[6]);
		Assert.Equal((uint)avi.Frames.Max(f => f.Length), fields[7]);
		Assert.Equal("MJPG", System.Text.Encoding.ASCII.GetString(avi.Formats[0], 16, 4));

		byte[][] frames = avi.Frames.ToArray();
		Assert.Equal(5, frames.Length);
		for (int i = 0; i < frames.Length; i++)
		{
			using MemoryStream stream = new(frames[i]);
			using Bitmap picture = new(stream);
			Assert.Equal(ImageFormat.Jpeg, picture.RawFormat);
			Assert.Equal(new Size(64, 48), picture.Size);
			AssertNear(Colors[i], picture.GetPixel(32, 24));
		}
	}

	[Fact]
	public void ManyFramesKeepTheirOrder()
	{
		// More frames than are compressed at a time, each with its number as a gray level.
		byte[] file = Write(32, 32, 30, new VideoWriterOptions { Quality = 95 }, video =>
		{
			for (int i = 0; i < 100; i++)
			{
				using Bitmap frame = new(32, 32, PixelFormat.Format24bppRgb);
				using (Graphics g = Graphics.FromImage(frame))
				{
					g.Clear(Color.FromArgb(i * 2, i * 2, i * 2));
				}

				video.AddFrame(frame);
			}
		});

		byte[][] frames = new AviReader(file).Frames.ToArray();
		Assert.Equal(100, frames.Length);
		for (int i = 0; i < frames.Length; i++)
		{
			using MemoryStream stream = new(frames[i]);
			using Bitmap picture = new(stream);
			AssertNear(Color.FromArgb(i * 2, i * 2, i * 2), picture.GetPixel(16, 16), 1);
		}
	}

	[Fact]
	public void APictureOfAnotherShapeIsFittedAndCentered()
	{
		using Bitmap wide = new(200, 50, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(wide))
		{
			g.Clear(Color.Red);
		}

		byte[] file = Write(100, 100, 25, new VideoWriterOptions { BackColor = Color.Blue }, video => video.AddFrame(wide));

		using MemoryStream stream = new(new AviReader(file).Frames.Single());
		using Bitmap picture = new(stream);
		Assert.Equal(new Size(100, 100), picture.Size);
		AssertNear(Color.Red, picture.GetPixel(50, 50));
		AssertNear(Color.Red, picture.GetPixel(4, 50));
		AssertNear(Color.Blue, picture.GetPixel(50, 10));
		AssertNear(Color.Blue, picture.GetPixel(50, 90));
	}

	[Fact]
	public void TransparentPixelsShowTheBackColor()
	{
		using Bitmap clear = new(40, 40, PixelFormat.Format32bppArgb);
		byte[] file = Write(40, 40, 25, new VideoWriterOptions { BackColor = Color.FromArgb(0, 255, 255, 255) }, video => video.AddFrame(clear));

		using MemoryStream stream = new(new AviReader(file).Frames.Single());
		using Bitmap picture = new(stream);
		AssertNear(Color.White, picture.GetPixel(20, 20));
	}

	[Theory]
	[InlineData(PixelFormat.Format24bppRgb)]
	[InlineData(PixelFormat.Format32bppRgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format16bppRgb565)]
	[InlineData(PixelFormat.Format8bppIndexed)]
	public void APictureOfTheVideoSizeKeepsItsPixelsInEveryFormat(PixelFormat format)
	{
		// Sharp columns of two colors: scaling or a shift by a pixel would blur them.
		using Bitmap source = new(64, 48, PixelFormat.Format32bppArgb);
		for (int y = 0; y < 48; y++)
		{
			for (int x = 0; x < 64; x++)
			{
				source.SetPixel(x, y, x < 32 ? Color.Black : Color.White);
			}
		}

		using Bitmap frame = source.Clone(new Rectangle(0, 0, 64, 48), format);

		// The resolution of a picture is for printing: a frame is its pixels.
		frame.SetResolution(300, 300);
		byte[] file = Write(64, 48, 25, new VideoWriterOptions { Quality = 100 }, video => video.AddFrame(frame));

		using MemoryStream stream = new(new AviReader(file).Frames.Single());
		using Bitmap picture = new(stream);
		for (int x = 0; x < 64; x++)
		{
			AssertNear(x < 32 ? Color.Black : Color.White, picture.GetPixel(x, 20), 12);
		}
	}

	[Fact]
	public void AHeldPictureIsStoredAtItsStartAndEnd()
	{
		byte[] file = Write(64, 48, 10, null, video =>
		{
			video.AddFrame(g => g.Clear(Color.Red), 30);
			video.AddFrame(g => g.Clear(Color.Blue));
			video.AddFrame(g => g.Clear(Color.Lime), 2);
			Assert.Equal(33, video.FrameCount);
		});

		AviReader avi = new(file);
		Assert.Equal(33u, avi.MainHeader[4]);
		Assert.Equal(33u, avi.Streams[0].Fields[6]);
		Assert.Equal(33, avi.Chunks.Count);
		Assert.Equal(new[] { 0, 28, 29, 30, 31, 32 }, Enumerable.Range(0, 33).Where(i => avi.Chunks[i].Size > 0));
		Assert.Equal(avi.Frames.ElementAt(0), avi.Frames.ElementAt(28));
		Assert.Equal(avi.Frames.ElementAt(0), avi.Frames.ElementAt(29));
	}

	[Theory]
	[InlineData(30, 30u, 1u)]
	[InlineData(29.97, 30000u, 1001u)]
	[InlineData(23.976, 24000u, 1001u)]
	[InlineData(59.94, 60000u, 1001u)]
	[InlineData(12.5, 25u, 2u)]
	[InlineData(0.5, 1u, 2u)]
	[InlineData(1000, 1000u, 1u)]
	public void TheFrameRateIsStoredAsAFraction(double framesPerSecond, uint rate, uint scale)
	{
		AviReader avi = new(Write(16, 16, framesPerSecond, null, video => video.AddFrame(g => g.Clear(Color.Gray))));
		Assert.Equal(scale, avi.Streams[0].Fields[3]);
		Assert.Equal(rate, avi.Streams[0].Fields[4]);
		Assert.Equal((uint)Math.Round(1000000.0 * scale / rate), avi.MainHeader[0]);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void SoundIsStoredBesideTheFramesOfItsTime(int channels)
	{
		// One second of sound and ten frames: each frame is followed by its tenth of a second.
		short[] samples = Enumerable.Range(0, 8000 * channels).Select(i => (short)((i * 37) - 20000)).ToArray();
		byte[] file = Write(32, 32, 10, new VideoWriterOptions { AudioSampleRate = 8000, AudioChannels = channels }, video =>
		{
			Assert.Equal(8000, video.AudioSampleRate);
			Assert.Equal(channels, video.AudioChannels);
			video.AddAudio(samples, 0, 4000 * channels);
			video.AddAudio(samples.AsSpan(4000 * channels).ToArray());
			for (int i = 0; i < 10; i++)
			{
				video.AddFrame(g => g.Clear(Color.Green));
			}
		});

		AviReader avi = new(file);
		Assert.Equal(2u, avi.MainHeader[6]);
		Assert.Equal(2, avi.Streams.Count);
		(string type, _, uint[] fields) = avi.Streams[1];
		Assert.Equal("auds", type);
		Assert.Equal(1u, fields[3]);
		Assert.Equal(8000u, fields[4]);
		Assert.Equal(8000u, fields[6]);
		Assert.Equal((uint)(channels * 2), fields[9]);
		Assert.Equal(new byte[] { 1, 0, (byte)channels, 0, 0x40, 0x1F, 0, 0 }, avi.Formats[1].AsSpan(0, 8).ToArray());

		Assert.Equal(samples, System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(avi.Audio).ToArray());
		Assert.Equal(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? "00dc" : "01wb"), avi.Chunks.Select(c => c.Id));
		Assert.All(avi.Chunks.Where(c => c.Id == "01wb"), c => Assert.Equal(800 * channels * 2, c.Size));
	}

	[Fact]
	public void SoundLongerThanTheFramesIsKept()
	{
		short[] samples = new short[16000];
		samples[^1] = 1234;
		byte[] file = Write(32, 32, 10, new VideoWriterOptions { AudioSampleRate = 8000, AudioChannels = 1 }, video =>
		{
			video.AddFrame(g => g.Clear(Color.Green));
			video.AddAudio(samples);
		});

		AviReader avi = new(file);
		Assert.Equal(16000u, avi.Streams[1].Fields[6]);
		Assert.Equal(32000, avi.Audio.Length);
		Assert.Equal(1234, BitConverter.ToInt16(avi.Audio, 31998));
	}

	[Fact]
	public void AVideoWithoutFramesIsStillAFile()
	{
		AviReader avi = new(Write(32, 32, 30, null, _ => { }));
		Assert.Equal(0u, avi.MainHeader[4]);
		Assert.Empty(avi.Chunks);
		Assert.Equal(1, avi.Forms);
	}

	[Fact]
	public void TheFileStartsWhereTheStreamIs()
	{
		using MemoryStream stream = new();
		stream.Write(new byte[10]);
		using (VideoWriter video = new(stream, 16, 16, 30, null, leaveOpen: true))
		{
			video.AddFrame(g => g.Clear(Color.Gray));
		}

		Assert.True(stream.CanWrite);
		Assert.Equal(stream.Length, stream.Position);
		Assert.Single(new AviReader(stream.ToArray().AsSpan(10).ToArray()).Frames);
	}

	[Fact]
	public void ClosingClosesTheStreamAndTheWriter()
	{
		MemoryStream stream = new();
		VideoWriter video = new(stream, 16, 16, 30);
		video.AddFrame(g => g.Clear(Color.Gray));
		video.Close();
		video.Close();
		video.Dispose();

		Assert.False(stream.CanWrite);
		Assert.Throws<ObjectDisposedException>(() => video.AddFrame(g => g.Clear(Color.Gray)));
		using Bitmap picture = new(16, 16);
		Assert.Throws<ObjectDisposedException>(() => video.AddFrame(picture));
		Assert.Single(new AviReader(stream.ToArray()).Frames);
	}

	[Fact]
	public void WrongArgumentsAreRefused()
	{
		using MemoryStream stream = new();
		Assert.Throws<ArgumentNullException>(() => new VideoWriter((Stream)null!, 16, 16, 30));
		Assert.Throws<ArgumentNullException>(() => new VideoWriter((string)null!, 16, 16, 30));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter(stream, 0, 16, 30));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter(stream, 16, 65536, 30));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter(stream, 16, 16, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter(stream, 16, 16, double.NaN));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter(stream, 16, 16, 1001));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriter("/nowhere/at/all.avi", -1, 16, 30));
		using (MemoryStream readOnly = new(new byte[4], writable: false))
		{
			Assert.Throws<ArgumentException>(() => new VideoWriter(readOnly, 16, 16, 30));
		}

		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriterOptions { Quality = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriterOptions { Quality = 101 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriterOptions { AudioChannels = 3 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new VideoWriterOptions { AudioSampleRate = -1 });

		using VideoWriter silent = new(stream, 16, 16, 30, null, leaveOpen: true);
		Assert.Throws<ArgumentNullException>(() => silent.AddFrame((Image)null!));
		Assert.Throws<ArgumentNullException>(() => silent.AddFrame((Action<Graphics>)null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => silent.AddFrame(g => { }, 0));
		Assert.Throws<InvalidOperationException>(() => silent.AddAudio(new short[2]));
		Assert.Equal(0, silent.FrameCount);

		using MemoryStream other = new();
		using VideoWriter stereo = new(other, 16, 16, 30, new VideoWriterOptions { AudioSampleRate = 44100 }, leaveOpen: true);
		Assert.Throws<ArgumentException>(() => stereo.AddAudio(new short[3]));
		Assert.Throws<ArgumentOutOfRangeException>(() => stereo.AddAudio(new short[4], 2, 4));
		Assert.Throws<ArgumentNullException>(() => stereo.AddAudio(null!));
	}

	[Fact]
	public void AnExceptionWhileDrawingLeavesAFileThatPlays()
	{
		using MemoryStream stream = new();
		using (VideoWriter video = new(stream, 16, 16, 30, null, leaveOpen: true))
		{
			video.AddFrame(g => g.Clear(Color.Gray));
			Assert.Throws<InvalidOperationException>(() => video.AddFrame(_ => throw new InvalidOperationException()));
			Assert.Equal(1, video.FrameCount);
		}

		Assert.Single(new AviReader(stream.ToArray()).Frames);
	}

	[Fact]
	public void HigherQualityGivesLargerPictures()
	{
		static void Draw(Graphics g)
		{
			using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 160, 120), Color.Red, Color.Blue, 45f);
			g.FillRectangle(brush, 0, 0, 160, 120);
			g.DrawEllipse(Pens.White, 20, 20, 100, 80);
		}

		int low = new AviReader(Write(160, 120, 30, new VideoWriterOptions { Quality = 20 }, v => v.AddFrame(Draw))).Frames.Single().Length;
		int high = new AviReader(Write(160, 120, 30, new VideoWriterOptions { Quality = 95 }, v => v.AddFrame(Draw))).Frames.Single().Length;
		Assert.True(high > low * 2, $"{low} and {high} bytes");
	}

	/// <summary>A noisy picture with its number in the corner, so that each frame takes a few thousand bytes.</summary>
	private static void DrawNumbered(Graphics g, int number)
	{
		var random = new Random(number);
		for (int i = 0; i < 300; i++)
		{
			using var brush = new SolidBrush(Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
			g.FillRectangle(brush, random.Next(160), random.Next(120), 12, 12);
		}

		using var gray = new SolidBrush(Color.FromArgb(number, number, number));
		g.FillRectangle(gray, 0, 0, 32, 32);
	}

	private static byte[] WriteInParts(int frames, long partLength)
	{
		using MemoryStream stream = new();
		using (VideoWriter video = new(stream, 160, 120, 25, new VideoWriterOptions { AudioSampleRate = 8000, AudioChannels = 1 }, leaveOpen: true, partLength))
		{
			for (int i = 0; i < frames; i++)
			{
				int number = i;
				video.AddFrame(g => DrawNumbered(g, number));
				video.AddAudio(Enumerable.Range(i * 320, 320).Select(n => (short)n).ToArray());
			}
		}

		return stream.ToArray();
	}

	[Fact]
	public void ALongVideoIsWrittenInParts()
	{
		// Parts of 64 KiB stand for the parts of 1 GiB of a real file.
		const int Part = 64 * 1024;
		AviReader avi = new(WriteInParts(200, Part));

		Assert.True(avi.Forms > 5, $"{avi.Forms} parts");
		Assert.All(avi.FormLengths, length => Assert.True(length <= Part, $"A part of {length} bytes"));
		Assert.All(avi.FormLengths.Take(avi.Forms - 1), length => Assert.True(length > Part * 3 / 4, $"A part of only {length} bytes"));
		Assert.Equal(200u, avi.TotalFrames);
		Assert.Equal(200u, avi.Streams[0].Fields[6]);
		Assert.Equal(64000u, avi.Streams[1].Fields[6]);
		Assert.True(avi.MainHeader[4] is > 0 and < 100, $"{avi.MainHeader[4]} frames in the first part");
		Assert.Equal(avi.Forms, avi.SuperIndexes[0].Count);
		Assert.Equal(200L, avi.SuperIndexes[0].Sum(e => e.Duration));
		Assert.Equal(64000L, avi.SuperIndexes[1].Sum(e => e.Duration));

		byte[][] frames = avi.Frames.ToArray();
		for (int i = 0; i < frames.Length; i++)
		{
			using MemoryStream stream = new(frames[i]);
			using Bitmap picture = new(stream);
			AssertNear(Color.FromArgb(i, i, i), picture.GetPixel(8, 8), 3);
		}

		Assert.Equal(Enumerable.Range(0, 64000).Select(n => (short)n), System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(avi.Audio).ToArray());
	}

	[Fact]
	public void TooManyPartsEndTheFileWhereItIsFull()
	{
		// 256 parts with room for one frame each.
		using MemoryStream stream = new();
		VideoWriter video = new(stream, 16, 16, 25, null, leaveOpen: true, partLength: 1);
		IOException? full = null;
		for (int i = 0; i < 300 && full is null; i++)
		{
			full = Record.Exception(() => video.AddFrame(g => g.Clear(Color.Gray))) as IOException;
		}

		Assert.NotNull(full);
		video.Dispose();
		AviReader avi = new(stream.ToArray());
		Assert.Equal(256, avi.Forms);
		Assert.Equal(256u, avi.TotalFrames);
	}

	/// <summary>Another program plays all parts of a long video, not only the first.</summary>
	[SkippableFact]
	public void FfmpegReadsALongVideo()
	{
		if (Run("ffprobe", "-version") is null || Run("ffmpeg", "-version") is null)
		{
			throw new SkipException("ffmpeg is not installed.");
		}

		string directory = Path.Combine(Path.GetTempPath(), "sdm-video-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			string path = Path.Combine(directory, "parts.avi");
			File.WriteAllBytes(path, WriteInParts(200, 64 * 1024));

			string? streams = Run("ffprobe", $"-v error -count_frames -show_entries stream=codec_name,nb_frames,nb_read_frames -of default=nw=1 \"{path}\"");
			Assert.NotNull(streams);
			Assert.Contains("nb_frames=200", streams);
			Assert.Contains("nb_read_frames=200", streams);
			Assert.Contains("nb_frames=64000", streams);
			Assert.Contains("duration=8.000000", Run("ffprobe", $"-v error -show_entries format=duration -of default=nw=1 \"{path}\""));

			// Seeking uses the indexes: the frame at second 6 is frame 150, in one of the last parts.
			string picture = Path.Combine(directory, "f150.png");
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -ss 6 -i \"{path}\" -frames:v 1 \"{picture}\""));
			using (Bitmap frame = new(picture))
			{
				AssertNear(Color.FromArgb(150, 150, 150), frame.GetPixel(8, 8), 3);
			}

			string raw = Path.Combine(directory, "sound.raw");
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -f s16le -c:a pcm_s16le \"{raw}\""));
			Assert.Equal(Enumerable.Range(0, 64000).Select(n => (short)n), System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(raw)).ToArray());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>
	/// What another program makes of the file: ffprobe reads the streams and counts the frames, ffmpeg decodes them. The
	/// test does nothing on a machine without them.
	/// </summary>
	[SkippableFact]
	public void FfmpegReadsTheFile()
	{
		if (Run("ffprobe", "-version") is null || Run("ffmpeg", "-version") is null)
		{
			throw new SkipException("ffmpeg is not installed.");
		}

		string directory = Path.Combine(Path.GetTempPath(), "sdm-video-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			string path = Path.Combine(directory, "test.avi");
			using (VideoWriter video = new(path, 160, 120, 29.97, new VideoWriterOptions { AudioSampleRate = 22050, AudioChannels = 2 }))
			{
				video.AddAudio(Enumerable.Range(0, 22050 * 2).Select(i => (short)(8000 * Math.Sin(i / 2 * 0.1))).ToArray());
				for (int i = 0; i < 30; i++)
				{
					video.AddFrame(g => g.Clear(Colors[i % Colors.Length]));
				}
			}

			string? streams = Run("ffprobe", $"-v error -count_frames -show_entries stream=codec_name,width,height,r_frame_rate,nb_read_frames,sample_rate,channels,duration -of default=nw=1 \"{path}\"");
			Assert.NotNull(streams);
			Assert.Contains("codec_name=mjpeg", streams);
			Assert.Contains("width=160", streams);
			Assert.Contains("height=120", streams);
			Assert.Contains("r_frame_rate=30000/1001", streams);
			Assert.Contains("nb_read_frames=30", streams);
			Assert.Contains("codec_name=pcm_s16le", streams);
			Assert.Contains("sample_rate=22050", streams);
			Assert.Contains("channels=2", streams);
			Assert.Contains("duration=1.001000", streams);

			// ffmpeg decodes every frame without an error, and the pictures are the ones that were drawn.
			string? decoded = Run("ffmpeg", $"-v error -i \"{path}\" \"{Path.Combine(directory, "f%02d.png")}\"");
			Assert.Equal(string.Empty, decoded);
			for (int i = 0; i < 30; i++)
			{
				using Bitmap picture = new(Path.Combine(directory, $"f{i + 1:00}.png"));
				AssertNear(Colors[i % Colors.Length], picture.GetPixel(80, 60));
			}

			// The sound comes back sample for sample.
			string raw = Path.Combine(directory, "sound.raw");
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -f s16le -c:a pcm_s16le \"{raw}\""));
			short[] samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(raw)).ToArray();
			Assert.Equal(Enumerable.Range(0, 22050 * 2).Select(i => (short)(8000 * Math.Sin(i / 2 * 0.1))), samples);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>A held picture plays for its whole time in another program.</summary>
	[SkippableFact]
	public void FfmpegHoldsAHeldPicture()
	{
		if (Run("ffprobe", "-version") is null || Run("ffmpeg", "-version") is null)
		{
			throw new SkipException("ffmpeg is not installed.");
		}

		string directory = Path.Combine(Path.GetTempPath(), "sdm-video-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			string path = Path.Combine(directory, "held.avi");
			using (VideoWriter video = new(path, 64, 48, 10))
			{
				video.AddFrame(g => g.Clear(Color.Red), 10);
				video.AddFrame(g => g.Clear(Color.Blue), 10);
			}

			Assert.Contains("duration=2.000000", Run("ffprobe", $"-v error -show_entries format=duration -of default=nw=1 \"{path}\""));

			// At a constant 10 frames per second ffmpeg gives 20 pictures: 10 red, then 10 blue.
			Assert.Equal(string.Empty, Run("ffmpeg", $"-v error -i \"{path}\" -vf fps=10 \"{Path.Combine(directory, "f%02d.png")}\""));
			Assert.Equal(20, Directory.GetFiles(directory, "f*.png").Length);
			for (int i = 0; i < 20; i++)
			{
				using Bitmap picture = new(Path.Combine(directory, $"f{i + 1:00}.png"));
				AssertNear(i < 10 ? Color.Red : Color.Blue, picture.GetPixel(32, 24));
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>Runs a program and returns what it printed, or <see langword="null"/> when it is not installed.</summary>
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
}
