// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Video.Mp4;

namespace System.Drawing.Video;

/// <summary>
/// Writes a video file from pictures: each frame is an <see cref="Image"/>, or is drawn with a <see cref="Graphics"/>.
/// Sound can be added as 16-bit PCM samples.
/// </summary>
/// <remarks>
/// <para>An AVI file has Motion JPEG pictures, in managed code on every platform. The frames are compressed
/// on the thread pool, several at a time, and written in the order they were added. A file over 1 GiB is written
/// with the OpenDML extensions of the format; its limit is 256 GiB.</para>
/// <para>An MP4 file (a name that ends in ".mp4", or <see cref="VideoWriterOptions.Format"/>) has H.264 pictures, which an
/// encoder of the computer compresses: the ones in Windows and macOS, or OpenH264 on Linux, if it is installed.
/// <see cref="IsSupported"/> tells whether there is one.</para>
/// <para>The file is complete when the writer is closed or disposed. A writer is not thread-safe: call it from one
/// thread at a time.</para>
/// </remarks>
/// <example>
/// <code>
/// using var video = new VideoWriter("chart.avi", 1280, 720, 30);
/// for (int i = 0; i &lt; 90; i++)
/// {
///     video.AddFrame(g =&gt; g.FillEllipse(Brushes.Orange, i * 10, 300, 80, 80));
/// }
/// </code>
/// </example>
public sealed class VideoWriter : IDisposable
{
	/// <summary>The largest side of a frame: the limit of a JPEG picture (ITU-T T.81, B.2.2).</summary>
	private const int MaxSide = 65535;

	/// <summary>The largest H.264 picture, at level 6.2: 139264 macroblocks of 16 x 16 pixels (ITU-T H.264, table A-1).</summary>
	private const int MaxH264Pixels = 139264 * 256;

	/// <summary>The longest side of an H.264 picture: the root of 8 times the macroblocks of level 6.2 (ITU-T H.264, A.3.1).</summary>
	private const int MaxH264Side = 1055 * 16;

	private readonly AviFile? file;
	private readonly Mp4Writer? mp4;
	private readonly JpegEncoderOptions encoder;
	private readonly Color backColor;
	private readonly Queue<PendingFrame> pending = new();
	private readonly int maxPending = Math.Max(1, Environment.ProcessorCount);
	private readonly int audioBlock;
	private Bitmap? canvas;
	private byte[] audio = Array.Empty<byte>();
	private int audioStart;
	private int audioEnd;
	private long audioWritten;
	private int frameCount;
	private bool failed;
	private bool closed;

	/// <summary>
	/// Initializes a new instance of the <see cref="VideoWriter"/> class that writes a file.
	/// </summary>
	/// <param name="path">The file to create. An existing file is replaced.</param>
	/// <param name="width">The width of the video in pixels.</param>
	/// <param name="height">The height of the video in pixels.</param>
	/// <param name="framesPerSecond">The number of frames per second, such as 30, 60 or 29.97.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The size is not from 1 to 65535, or the frame rate is not above 0
	/// and at most 1000.</exception>
	/// <exception cref="ArgumentException">The video is an MP4 file and its width or height is odd.</exception>
	/// <exception cref="NotSupportedException">The video is an MP4 file and the computer has no H.264 encoder
	/// (<see cref="PlatformNotSupportedException"/>), or the encoder does not take the size.</exception>
	public VideoWriter(string path, int width, int height, double framesPerSecond, VideoWriterOptions? options = null)
		: this(CheckPath(path), FormatOf(path, options), width, height, framesPerSecond, options, false, AviFile.DefaultFormLength)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VideoWriter"/> class that writes to a stream.
	/// </summary>
	/// <param name="stream">The stream, which can write and seek. The video starts at its current position.</param>
	/// <param name="width">The width of the video in pixels.</param>
	/// <param name="height">The height of the video in pixels.</param>
	/// <param name="framesPerSecond">The number of frames per second, such as 30, 60 or 29.97.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="leaveOpen"><see langword="true"/> to leave the stream open when the writer is closed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The size is not from 1 to 65535, or the frame rate is not above 0
	/// and at most 1000.</exception>
	/// <exception cref="ArgumentException">The stream cannot write or cannot seek, or the video
	/// is an MP4 file and its width or height is odd.</exception>
	/// <exception cref="NotSupportedException">The video is an MP4 file and the computer has no H.264 encoder
	/// (<see cref="PlatformNotSupportedException"/>), or the encoder does not take the size.</exception>
	public VideoWriter(Stream stream, int width, int height, double framesPerSecond, VideoWriterOptions? options = null, bool leaveOpen = false)
		: this(stream, width, height, framesPerSecond, options, leaveOpen, AviFile.DefaultFormLength)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VideoWriter"/> class whose file is split into parts of a given
	/// length, as a file over 1 GiB is: for tests.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <param name="width">The width of the video in pixels.</param>
	/// <param name="height">The height of the video in pixels.</param>
	/// <param name="framesPerSecond">The number of frames per second.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="leaveOpen"><see langword="true"/> to leave the stream open when the writer is closed.</param>
	/// <param name="partLength">The largest length of a part in bytes.</param>
	internal VideoWriter(Stream stream, int width, int height, double framesPerSecond, VideoWriterOptions? options, bool leaveOpen, long partLength)
		: this(CheckStream(stream), options?.Format ?? VideoFormat.Avi, width, height, framesPerSecond, options, leaveOpen, partLength)
	{
	}

	private VideoWriter(Func<Stream> open, VideoFormat format, int width, int height, double framesPerSecond, VideoWriterOptions? options, bool leaveOpen, long partLength)
	{
		CheckSize(width, height, framesPerSecond);
		if (format == VideoFormat.Mp4 && ((width | height) & 1) != 0)
		{
			throw new ArgumentException($"The width and the height of an MP4 video are even numbers, and the size is {width} x {height}.", (width & 1) != 0 ? nameof(width) : nameof(height));
		}

		if (format == VideoFormat.Mp4 && (long)width * height > MaxH264Pixels)
		{
			throw new NotSupportedException($"An H.264 picture has at most {MaxH264Pixels} pixels, and the size is {width} x {height}.");
		}

		if (format == VideoFormat.Mp4 && Math.Max(width, height) > MaxH264Side)
		{
			throw new NotSupportedException($"A side of an H.264 picture has at most {MaxH264Side} pixels, and the size is {width} x {height}.");
		}

		options ??= new VideoWriterOptions();
		this.Format = format;
		this.Width = width;
		this.Height = height;
		this.FramesPerSecond = framesPerSecond;
		this.backColor = Color.FromArgb(255, options.BackColor);
		this.audioBlock = options.AudioSampleRate > 0 ? options.AudioChannels * 2 : 0;
		this.AudioSampleRate = options.AudioSampleRate;
		this.AudioChannels = options.AudioSampleRate > 0 ? options.AudioChannels : 0;

		// Baseline pictures with the tables of the specification and 4:2:0 color, which every Motion JPEG player reads.
		this.encoder = new JpegEncoderOptions { Quality = options.Quality, Subsampling = JpegChromaSubsampling.Ratio420 };
		if (format == VideoFormat.Mp4)
		{
			// The encoder starts first: without one, an existing file is not touched.
			this.mp4 = new Mp4Writer(open, leaveOpen, new VideoSettings(width, height, framesPerSecond, options.Quality), this.AudioSampleRate, this.AudioChannels);
			return;
		}

		this.file = new AviFile(open(), leaveOpen, width, height, framesPerSecond, this.AudioSampleRate, this.AudioChannels, partLength);
	}

	/// <summary>Gets the file format of the video.</summary>
	public VideoFormat Format { get; }

	/// <summary>Gets the width of the video in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height of the video in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the number of frames per second.</summary>
	public double FramesPerSecond { get; }

	/// <summary>Gets the number of sound samples per second for each channel, or 0 for a video without sound.</summary>
	public int AudioSampleRate { get; }

	/// <summary>Gets the number of sound channels, or 0 for a video without sound.</summary>
	public int AudioChannels { get; }

	/// <summary>Gets the number of frames added so far.</summary>
	public int FrameCount => this.frameCount;

	/// <summary>Gets the playing time of the frames added so far.</summary>
	public TimeSpan Duration => TimeSpan.FromSeconds(this.frameCount / this.FramesPerSecond);

	/// <summary>
	/// Tells whether this computer can write a format. AVI can always be written; MP4 needs an H.264 encoder, which Windows and macOS
	/// contain and Linux has when OpenH264 is installed.
	/// </summary>
	/// <param name="format">The format.</param>
	/// <returns><see langword="true"/> if a video can be written in the format.</returns>
	public static bool IsSupported(VideoFormat format)
	{
		if (format != VideoFormat.Mp4)
		{
			return format == VideoFormat.Avi;
		}

		try
		{
			new Mp4Writer(null, false, new VideoSettings(640, 480, 30, 85), 0, 0).Close();
			return true;
		}
		catch (NotSupportedException)
		{
			return false;
		}
	}

	/// <summary>
	/// Adds a picture as the next frame.
	/// </summary>
	/// <param name="image">The picture. One of another size is scaled to fit the video and centered, keeping its
	/// shape. The picture can be changed or disposed after the call.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	/// <exception cref="IOException">The file could not be written, or would pass the limit of the format, 256 GiB for AVI.</exception>
	public void AddFrame(Image image) => this.AddFrame(image, 1);

	/// <summary>
	/// Adds a picture as the next <paramref name="count"/> frames. The picture is stored at the start and twice at the end
	/// of its time, and the frames between them take a few bytes each.
	/// </summary>
	/// <param name="image">The picture. One of another size is scaled to fit the video and centered, keeping its
	/// shape. The picture can be changed or disposed after the call.</param>
	/// <param name="count">The number of frames that show the picture, at least 1.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	/// <exception cref="IOException">The file could not be written, or would pass the limit of the format, 256 GiB for AVI.</exception>
	public void AddFrame(Image image, int count)
	{
		Arguments.ThrowIfNull(image);
		Arguments.ThrowIfNegativeOrZero(count);
		Arguments.ThrowIfDisposed(this.closed, this);

		PixelBuffer pixels;
		if (image is Bitmap { PixelFormat: PixelFormat.Format24bppRgb or PixelFormat.Format32bppRgb } bitmap && bitmap.Width == this.Width && bitmap.Height == this.Height)
		{
			// Nothing to scale and nothing transparent: the pixels are compressed as they are.
			pixels = bitmap.Raster.Clone();
		}
		else
		{
			Bitmap target = this.Canvas();
			using (Graphics graphics = Graphics.FromImage(target))
			{
				graphics.Clear(this.backColor);
				if (image.Width == this.Width && image.Height == this.Height)
				{
					// The size of the video: pixel for pixel over the back color, whatever resolution the picture has.
					graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
					graphics.PixelOffsetMode = PixelOffsetMode.Half;
					graphics.DrawImage(image, new Rectangle(0, 0, this.Width, this.Height));
				}
				else
				{
					graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
					graphics.PixelOffsetMode = PixelOffsetMode.Half;
					float scale = Math.Min((float)this.Width / image.Width, (float)this.Height / image.Height);
					float width = image.Width * scale;
					float height = image.Height * scale;
					graphics.DrawImage(image, new RectangleF((this.Width - width) / 2, (this.Height - height) / 2, width, height));
				}
			}

			pixels = target.Raster.Clone();
		}

		this.Enqueue(pixels, count);
	}

	/// <summary>
	/// Draws the next frame. The <see cref="Graphics"/> covers the whole frame, filled with
	/// <see cref="VideoWriterOptions.BackColor"/>, and is disposed when <paramref name="draw"/> returns.
	/// </summary>
	/// <param name="draw">Draws the frame.</param>
	/// <exception cref="ArgumentNullException"><paramref name="draw"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	/// <exception cref="IOException">The file could not be written, or would pass the limit of the format, 256 GiB for AVI.</exception>
	public void AddFrame(Action<Graphics> draw) => this.AddFrame(draw, 1);

	/// <summary>
	/// Draws a picture that is shown for the next <paramref name="count"/> frames. The picture is stored at the start
	/// and twice at the end of its time, and the frames between them take a few bytes each.
	/// </summary>
	/// <param name="draw">Draws the frame.</param>
	/// <param name="count">The number of frames that show the picture, at least 1.</param>
	/// <exception cref="ArgumentNullException"><paramref name="draw"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	/// <exception cref="IOException">The file could not be written, or would pass the limit of the format, 256 GiB for AVI.</exception>
	public void AddFrame(Action<Graphics> draw, int count)
	{
		Arguments.ThrowIfNull(draw);
		Arguments.ThrowIfNegativeOrZero(count);
		Arguments.ThrowIfDisposed(this.closed, this);

		Bitmap target = this.Canvas();
		using (Graphics graphics = Graphics.FromImage(target))
		{
			graphics.Clear(this.backColor);
			draw(graphics);
		}

		this.Enqueue(target.Raster.Clone(), count);
	}

	/// <summary>
	/// Adds sound: 16-bit PCM samples, for stereo the left and the right sample in turns. The sound plays from where the
	/// sound added before ends, and is stored beside the frames of its time.
	/// </summary>
	/// <param name="samples">The samples.</param>
	/// <exception cref="ArgumentNullException"><paramref name="samples"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The writer was created without sound
	/// (<see cref="VideoWriterOptions.AudioSampleRate"/> is 0).</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	public void AddAudio(short[] samples)
	{
		Arguments.ThrowIfNull(samples);
		this.AddAudio(samples, 0, samples.Length);
	}

	/// <summary>
	/// Adds sound: 16-bit PCM samples, for stereo the left and the right sample in turns. The sound plays from where the
	/// sound added before ends, and is stored beside the frames of its time.
	/// </summary>
	/// <param name="samples">The array with the samples.</param>
	/// <param name="offset">The index of the first sample.</param>
	/// <param name="count">The number of samples: for stereo an even number.</param>
	/// <exception cref="ArgumentNullException"><paramref name="samples"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The range is not inside the array.</exception>
	/// <exception cref="ArgumentException">For stereo, <paramref name="count"/> is odd.</exception>
	/// <exception cref="InvalidOperationException">The writer was created without sound
	/// (<see cref="VideoWriterOptions.AudioSampleRate"/> is 0).</exception>
	/// <exception cref="ObjectDisposedException">The writer is closed.</exception>
	public void AddAudio(short[] samples, int offset, int count)
	{
		Arguments.ThrowIfNull(samples);
		Arguments.ThrowIfDisposed(this.closed, this);
		if (this.audioBlock == 0)
		{
			throw new InvalidOperationException("The video has no sound: set VideoWriterOptions.AudioSampleRate.");
		}

		if (offset < 0 || count < 0 || offset > samples.Length - count)
		{
			throw new ArgumentOutOfRangeException(nameof(count), "The range is not inside the array.");
		}

		if (count % this.AudioChannels != 0)
		{
			throw new ArgumentException("Stereo sound takes a left and a right sample for each moment.", nameof(count));
		}

		int bytes = checked(count * 2);
		if (this.audio.Length - this.audioEnd < bytes)
		{
			// Make room: drop what was written, then grow.
			int kept = this.audioEnd - this.audioStart;
			byte[] next = this.audio.Length - kept >= bytes ? this.audio : new byte[Math.Max(checked(kept + bytes), this.audio.Length * 2)];
			Buffer.BlockCopy(this.audio, this.audioStart, next, 0, kept);
			this.audio = next;
			this.audioStart = 0;
			this.audioEnd = kept;
		}

		for (int i = 0; i < count; i++)
		{
			short sample = samples[offset + i];
			this.audio[this.audioEnd++] = (byte)sample;
			this.audio[this.audioEnd++] = (byte)(sample >> 8);
		}
	}

	/// <summary>
	/// Completes the file: writes the frames still being compressed, the rest of the sound and the index. Closing a
	/// closed writer does nothing.
	/// </summary>
	/// <remarks>
	/// After <see cref="AddFrame(Image)"/> threw an <see cref="IOException"/>, closing completes the file with the
	/// frames that were written before it.
	/// </remarks>
	public void Close()
	{
		if (this.closed)
		{
			return;
		}

		this.closed = true;
		try
		{
			// After a frame could not be written (the file is full, or the disk is), the caller has had that
			// exception: the rest is dropped without a second one.
			while (this.pending.Count > 0 && !this.failed)
			{
				this.WriteOldest();
			}

			if (!this.failed)
			{
				this.WriteAudio(all: true);
			}
		}
		finally
		{
			// Frames that could not be written are dropped, and what was written is still a file that plays.
			foreach (PendingFrame frame in this.pending)
			{
				frame.Picture.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
			}

			this.pending.Clear();
			this.canvas?.Dispose();
			this.canvas = null;
			this.file?.Close();
			this.CloseMp4();
		}
	}

	/// <summary>Completes the file, as <see cref="Close"/> does.</summary>
	public void Dispose() => this.Close();

	private static Func<Stream> CheckPath(string path)
	{
		Arguments.ThrowIfNull(path);
		return () => new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
	}

	private static Func<Stream> CheckStream(Stream stream)
	{
		Arguments.ThrowIfNull(stream);
		return stream.CanWrite && stream.CanSeek ? () => stream : throw new ArgumentException("The stream must be able to write and to seek.", nameof(stream));
	}

	private static VideoFormat FormatOf(string path, VideoWriterOptions? options)
	{
		string extension = Path.GetExtension(path);
		return options?.Format ?? (extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) || extension.Equals(".m4v", StringComparison.OrdinalIgnoreCase) ? VideoFormat.Mp4 : VideoFormat.Avi);
	}

	private static void CheckSize(int width, int height, double framesPerSecond)
	{
		if (width is < 1 or > MaxSide)
		{
			throw new ArgumentOutOfRangeException(nameof(width), width, "The width is a number from 1 to 65535.");
		}

		if (height is < 1 or > MaxSide)
		{
			throw new ArgumentOutOfRangeException(nameof(height), height, "The height is a number from 1 to 65535.");
		}

		if (!(framesPerSecond > 0 && framesPerSecond <= 1000))
		{
			throw new ArgumentOutOfRangeException(nameof(framesPerSecond), framesPerSecond, "The frame rate is above 0 and at most 1000.");
		}
	}

	/// <summary>The bitmap that frames are drawn on. Its pixels are copied for each frame, so it is used again.</summary>
	private Bitmap Canvas() => this.canvas ??= new Bitmap(this.Width, this.Height, PixelFormat.Format32bppRgb);

	/// <summary>Starts compressing a frame, and writes the oldest ones when enough are under way.</summary>
	private void Enqueue(PixelBuffer pixels, int count)
	{
		if (this.mp4 != null)
		{
			this.EnqueueMp4(this.mp4, pixels, count);
			return;
		}

		JpegEncoderOptions options = this.encoder;
		Task<byte[]> picture = Task.Run(() =>
		{
			try
			{
				return JpegEncoder.Encode(pixels, options);
			}
			finally
			{
				pixels.Release();
			}
		});
		this.pending.Enqueue(new PendingFrame(picture, count));
		this.frameCount = checked(this.frameCount + count);
		while (this.pending.Count >= this.maxPending)
		{
			this.WriteOldest();
		}
	}

	private void EnqueueMp4(Mp4Writer writer, PixelBuffer pixels, int count)
	{
		try
		{
			int total = checked(this.frameCount + count);
			writer.Add(pixels, count, () => this.WriteAudio(all: false));
			this.frameCount = total;
		}
		catch
		{
			this.failed = true;
			throw;
		}
	}

	private void CloseMp4()
	{
		if (this.mp4 == null)
		{
			return;
		}

		try
		{
			this.mp4.Close();
		}
		catch when (this.failed)
		{
			// The caller has had an exception, and the file is complete up to there.
		}
	}

	private void WriteOldest()
	{
		PendingFrame frame = this.pending.Peek();
		byte[] picture = frame.Picture.GetAwaiter().GetResult();
		this.pending.Dequeue();
		try
		{
			this.WriteFrameAndSound(frame, picture);
		}
		catch
		{
			this.failed = true;
			throw;
		}
	}

	private void WriteFrameAndSound(PendingFrame frame, byte[] picture)
	{
		this.file!.WriteFrame(picture);
		this.WriteAudio(all: false);
		for (int i = 1; i < frame.Count; i++)
		{
			// A held picture ends with two copies of itself: players take the time of a frame without data from the frame
			// after it, so one at the very end of a video would be cut off, and some (ffmpeg 9.1) show the last picture for
			// as long as the one before it.
			if (i >= frame.Count - 2)
			{
				this.file!.WriteFrame(picture);
			}
			else
			{
				this.file!.WriteHeldFrame();
			}

			this.WriteAudio(all: false);
		}
	}

	/// <summary>Writes the sound that plays up to the end of the last frame written, or all that is left.</summary>
	private void WriteAudio(bool all)
	{
		int available = this.audioEnd - this.audioStart;
		if (available == 0)
		{
			return;
		}

		int bytes = available;
		if (!all)
		{
			long until = (long)Math.Round((this.mp4?.FramesWritten ?? this.file!.FramesWritten) / this.FramesPerSecond * this.AudioSampleRate) * this.audioBlock;
			bytes = (int)Math.Max(0, Math.Min(available, until - this.audioWritten));
			if (bytes == 0)
			{
				return;
			}
		}

		// Sound that is left over when the video is closed goes in pieces of half a second, as the rest does.
		int piece = Math.Max(this.audioBlock, this.AudioSampleRate / 2 * this.audioBlock);
		while (bytes > 0)
		{
			int count = all ? Math.Min(bytes, piece) : bytes;
			if (this.mp4 != null)
			{
				this.mp4.WriteAudio(this.audio, this.audioStart, count);
			}
			else
			{
				this.file!.WriteAudio(this.audio, this.audioStart, count);
			}

			this.audioStart += count;
			this.audioWritten += count;
			bytes -= count;
		}

		if (this.audioStart == this.audioEnd)
		{
			this.audioStart = this.audioEnd = 0;
		}
	}

	private readonly struct PendingFrame
	{
		public PendingFrame(Task<byte[]> picture, int count)
		{
			this.Picture = picture;
			this.Count = count;
		}

		public Task<byte[]> Picture { get; }

		public int Count { get; }
	}
}
