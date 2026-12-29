// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Pixels;
using System.Runtime.ExceptionServices;

namespace System.Drawing.Video.Mp4;

/// <summary>
/// Compresses pictures and sound and writes them to an MP4 file, on a thread of its own: an H.264 encoder takes the pictures
/// one after the other. The colors are converted before that on the thread pool, several pictures at a time.
/// </summary>
internal sealed class Mp4Writer
{
	private readonly BlockingCollection<Item> work = new(Math.Max(2, Environment.ProcessorCount));
	private readonly ConcurrentBag<byte[]> buffers = new();
	private readonly TaskCompletionSource<bool> started = new();
	private readonly Thread thread;
	private readonly VideoSettings settings;
	private readonly int pictureLength;
	private readonly int longestRun;
	private readonly byte[] empty = Array.Empty<byte>();
	private bool interleaved;
	private Exception? error;
	private bool reported;

	/// <summary>Initializes a new instance of the <see cref="Mp4Writer"/> class. The encoder is started before the file is opened.</summary>
	/// <param name="open">Opens the file, or returns the stream; <see langword="null"/> only starts the encoder.</param>
	/// <param name="leaveOpen">Whether the stream stays open when the writer is closed.</param>
	/// <param name="settings">The settings of the video.</param>
	/// <param name="sampleRate">The sound samples per second, or 0 for no sound.</param>
	/// <param name="channels">The sound channels.</param>
	public Mp4Writer(Func<Stream>? open, bool leaveOpen, VideoSettings settings, int sampleRate, int channels)
	{
		this.settings = settings;
		this.pictureLength = YuvPicture.Length(settings.Width, settings.Height);
		this.longestRun = Math.Max(1, (int)settings.FramesPerSecond);
		this.thread = new Thread(() => this.Run(open, leaveOpen, sampleRate, channels)) { IsBackground = true, Name = "SDM video encoder" };
		this.thread.Start();
		this.started.Task.GetAwaiter().GetResult();
	}

	/// <summary>Gets the number of frames added.</summary>
	public int FramesWritten { get; private set; }

	/// <summary>Adds a picture as the next frames. It is stored once for each second, and again for the last two frames.</summary>
	/// <param name="pixels">The pixels, released here.</param>
	/// <param name="count">The number of frames.</param>
	/// <param name="stored">Called after each time the picture is stored, to add the sound up to there.</param>
	public void Add(PixelBuffer pixels, int count, Action stored)
	{
		try
		{
			this.ThrowError();
		}
		catch
		{
			pixels.Release();
			throw;
		}

		bool pairs = this.interleaved;
		Task<byte[]> picture = Task.Run(() =>
		{
			try
			{
				if (!this.buffers.TryTake(out byte[]? buffer))
				{
					buffer = new byte[this.pictureLength];
				}

				YuvPicture.Convert(pixels, buffer, pairs);
				return buffer;
			}
			finally
			{
				pixels.Release();
			}
		});
		this.AddPicture(picture, count, stored);
	}

	/// <summary>Adds sound.</summary>
	/// <param name="samples">16-bit little-endian PCM, the channels in turns.</param>
	/// <param name="offset">The first byte.</param>
	/// <param name="count">The number of bytes.</param>
	public void WriteAudio(byte[] samples, int offset, int count)
	{
		this.ThrowError();
		this.work.Add(new Item(null, 0, false, samples.AsSpan(offset, count).ToArray()));
	}

	/// <summary>Compresses what is still waiting, and completes the file.</summary>
	/// <exception cref="IOException">The file could not be written, and no call before has said so.</exception>
	public void Close()
	{
		this.work.CompleteAdding();
		this.thread.Join();
		this.work.Dispose();
		if (!this.reported)
		{
			this.ThrowError();
		}
	}

	private void AddPicture(Task<byte[]> picture, int count, Action stored)
	{
		// The picture is stored each second and for the last two frames: some players show the last picture of a video
		// for as long as the one before it.
		int left = count;
		while (left > 0)
		{
			int run = left <= 2 ? 1 : Math.Min(left - 2, this.longestRun);
			left -= run;
			this.work.Add(new Item(picture, run, left == 0, this.empty));
			this.FramesWritten += run;
			stored();
		}
	}

	private void ThrowError()
	{
		Exception? exception = Volatile.Read(ref this.error);
		if (exception != null)
		{
			this.reported = true;
			ExceptionDispatchInfo.Capture(exception).Throw();
		}
	}

	private void Run(Func<Stream>? open, bool leaveOpen, int sampleRate, int channels)
	{
		VideoEncoder? encoder = null;
		SoundEncoder? sound = null;
		Mp4File? file = null;
		var output = new Queue<H264Picture>();
		var frames = new Queue<int>();
		try
		{
			encoder = VideoEncoder.Create(this.settings);
			this.interleaved = encoder.Interleaved;
			sound = sampleRate > 0 ? VideoEncoder.CreateSound(sampleRate, channels) : null;
			if (open != null)
			{
				Stream stream = open();
				file = new Mp4File(stream, leaveOpen, this.settings.Width, this.settings.Height, this.settings.FramesPerSecond, encoder.Parameters, sound);
			}
		}
		catch (Exception exception)
		{
			sound?.Dispose();
			encoder?.Dispose();
			this.started.SetException(exception);
			return;
		}

		this.started.SetResult(true);
		try
		{
			long time = 0;
			foreach (Item item in this.work.GetConsumingEnumerable())
			{
				if (this.error != null)
				{
					// The file is complete up to here. What still comes in is dropped until the caller has the exception.
					continue;
				}

				try
				{
					if (item.Picture == null)
					{
						sound!.Add(item.Sound, file!);
						continue;
					}

					byte[] picture = item.Picture.GetAwaiter().GetResult();
					frames.Enqueue(item.Frames);
					encoder.Encode(picture, time, item.Frames, output);
					time += item.Frames;
					if (item.Last)
					{
						this.buffers.Add(picture);
					}

					Write(file!, output, frames);
				}
				catch (Exception exception)
				{
					Volatile.Write(ref this.error, exception);
				}
			}

			if (this.error == null && file != null)
			{
				encoder.Finish(output);
				Write(file, output, frames);
				sound?.Finish(file);
			}
		}
		catch (Exception exception)
		{
			Volatile.Write(ref this.error, exception);
		}
		finally
		{
			try
			{
				file?.Close();
			}
			catch (Exception exception)
			{
				this.error ??= exception;
			}

			sound?.Dispose();
			encoder.Dispose();
		}
	}

	private static void Write(Mp4File file, Queue<H264Picture> output, Queue<int> frames)
	{
		while (output.Count > 0)
		{
			file.WritePicture(output.Dequeue(), frames.Dequeue());
		}
	}

	/// <summary>A picture with the number of its frames, or sound.</summary>
	private readonly struct Item
	{
		public Item(Task<byte[]>? picture, int frames, bool last, byte[] sound)
		{
			this.Picture = picture;
			this.Frames = frames;
			this.Last = last;
			this.Sound = sound;
		}

		public Task<byte[]>? Picture { get; }

		public int Frames { get; }

		public bool Last { get; }

		public byte[] Sound { get; }
	}
}
