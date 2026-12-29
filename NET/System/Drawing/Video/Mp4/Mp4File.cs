// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>
/// Writes an MP4 file with one H.264 video track and, optionally, one sound track.
/// </summary>
/// <remarks>
/// Written from ISO/IEC 14496-12 (the ISO base media file format: the boxes 'ftyp', 'mdat' and 'moov' with its tracks, sample
/// tables and edit lists), ISO/IEC 14496-14 (MP4) and ISO/IEC 14496-15 (H.264 in it). The samples are written as they come,
/// and the headers behind them when the file is closed. A file over 4 GiB has 64-bit positions.
/// </remarks>
internal sealed class Mp4File
{
	/// <summary>The time units per second of the movie header and the edit lists.</summary>
	private const int MovieScale = 90000;

	private readonly Stream stream;
	private readonly bool leaveOpen;
	private readonly long start;
	private readonly long dataStart;
	private readonly int width;
	private readonly int height;
	private readonly uint frameScale;
	private readonly ParameterSets parameters;
	private readonly SoundEncoder? sound;
	private readonly Track video;
	private readonly Track audio;
	private Track? last;
	private long position;
	private bool closed;

	/// <summary>Initializes a new instance of the <see cref="Mp4File"/> class and writes the start of the file.</summary>
	/// <param name="stream">A stream that can write and seek.</param>
	/// <param name="leaveOpen">Whether the stream stays open when the file is closed.</param>
	/// <param name="width">The width of the pictures.</param>
	/// <param name="height">The height of the pictures.</param>
	/// <param name="framesPerSecond">The frame rate.</param>
	/// <param name="parameters">The parameter sets of the video, complete when the file is closed.</param>
	/// <param name="sound">The encoder of the sound, or <see langword="null"/>.</param>
	public Mp4File(Stream stream, bool leaveOpen, int width, int height, double framesPerSecond, ParameterSets parameters, SoundEncoder? sound)
	{
		this.stream = stream;
		this.leaveOpen = leaveOpen;
		this.start = stream.Position;
		this.width = width;
		this.height = height;
		(uint rate, this.frameScale) = AviFile.FrameRate(framesPerSecond);
		this.parameters = parameters;
		this.sound = sound;
		this.video = new Track(rate);
		this.audio = new Track((uint)(sound?.SampleRate ?? 1));

		var box = new BoxWriter();
		box.Begin("ftyp");
		box.Text("isom");
		box.UInt32(0x200);
		box.Text("isomiso2avc1mp41");
		box.End();

		// The data box has the form with a 64-bit length, filled in at the end.
		box.UInt32(1);
		box.Text("mdat");
		box.UInt64(16);
		box.CopyTo(stream);
		this.dataStart = 24 + 8;
		this.position = this.dataStart + 16;
	}

	/// <summary>Writes a picture.</summary>
	/// <param name="picture">The picture; one without data shows the picture before it for longer.</param>
	/// <param name="frames">The number of frames that show it.</param>
	public void WritePicture(H264Picture picture, int frames)
	{
		long duration = frames * (long)this.frameScale;
		if (picture.Data.Length == 0)
		{
			this.video.Extend(duration);
			return;
		}

		this.Write(this.video, picture.Data, duration, picture.IsKey);
	}

	/// <summary>Writes a packet of compressed sound.</summary>
	/// <param name="packet">The packet.</param>
	/// <param name="duration">The number of samples it plays.</param>
	public void WriteSound(byte[] packet, int duration) => this.Write(this.audio, packet, duration, true);

	/// <summary>Writes the headers and closes the stream, unless it stays open.</summary>
	public void Close()
	{
		if (this.closed)
		{
			return;
		}

		this.closed = true;
		try
		{
			// After a write that failed half way, the headers go behind the last whole sample.
			this.stream.Position = this.start + this.position;
			this.Headers().CopyTo(this.stream);
			long end = this.stream.Position;
			if (this.stream.Length > end)
			{
				this.stream.SetLength(end);
			}

			this.stream.Position = this.start + this.dataStart + 8;
			var length = new BoxWriter();
			length.UInt64((ulong)(this.position - this.dataStart));
			length.CopyTo(this.stream);
			this.stream.Position = end;
			this.stream.Flush();
		}
		finally
		{
			if (!this.leaveOpen)
			{
				this.stream.Dispose();
			}
		}
	}

	private static void Matrix(BoxWriter box)
	{
		foreach (uint value in new uint[] { 0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000 })
		{
			box.UInt32(value);
		}
	}

	private void Write(Track track, byte[] data, long duration, bool isKey)
	{
		this.stream.Write(data, 0, data.Length);
		if (this.last != track)
		{
			track.Chunks.Add((this.position, track.Sizes.Count));
			this.last = track;
		}

		track.Add(data.Length, duration, isKey);
		this.position += data.Length;
	}

	private BoxWriter Headers()
	{
		var tracks = new List<Track>();
		if (this.video.Sizes.Count > 0 && this.parameters.Complete)
		{
			tracks.Add(this.video);
		}

		long skipped = 0, soundPlayed = 0;
		if (this.sound != null && this.audio.Sizes.Count > 0)
		{
			tracks.Add(this.audio);
			skipped = this.sound.Priming;
			soundPlayed = Math.Min(this.sound.SamplesAdded, Math.Max(0, this.audio.Duration - skipped));
		}

		long videoTime = MovieTime(this.video.Duration, this.video.Scale);
		long soundTime = MovieTime(soundPlayed, this.audio.Scale);
		long movie = Math.Max(tracks.Contains(this.video) ? videoTime : 0, soundTime);
		bool wide = movie > uint.MaxValue;

		var box = new BoxWriter();
		box.Begin("moov");
		box.Begin("mvhd", wide ? 1 : 0, 0);
		box.Time(0, wide);
		box.Time(0, wide);
		box.UInt32(MovieScale);
		box.Time(movie, wide);
		box.UInt32(0x10000);
		box.UInt16(0x100);
		box.Zeros(10);
		Matrix(box);
		box.Zeros(24);
		box.UInt32((uint)tracks.Count + 1);
		box.End();
		for (int i = 0; i < tracks.Count; i++)
		{
			Track track = tracks[i];
			bool isVideo = track == this.video;
			this.WriteTrack(box, track, i + 1, isVideo ? videoTime : soundTime, isVideo ? 0 : skipped, isVideo ? track.Duration : soundPlayed);
		}

		box.End();
		return box;
	}

	private static long MovieTime(long duration, uint scale) => (long)Math.Round(duration * (decimal)MovieScale / scale);

	private void WriteTrack(BoxWriter box, Track track, int id, long movieTime, long skipped, long played)
	{
		bool isVideo = track == this.video;
		bool wide = movieTime > uint.MaxValue;
		box.Begin("trak");
		box.Begin("tkhd", wide ? 1 : 0, 3);
		box.Time(0, wide);
		box.Time(0, wide);
		box.UInt32((uint)id);
		box.UInt32(0);
		box.Time(movieTime, wide);
		box.Zeros(12);
		box.UInt16(isVideo ? 0 : 0x100);
		box.UInt16(0);
		Matrix(box);
		box.UInt32(isVideo ? (uint)this.width << 16 : 0);
		box.UInt32(isVideo ? (uint)this.height << 16 : 0);
		box.End();

		if (skipped != 0 || played != track.Duration)
		{
			// What the sound encoder adds before and after the sound is not played.
			box.Begin("edts");
			box.Begin("elst", wide ? 1 : 0, 0);
			box.UInt32(1);
			box.Time(movieTime, wide);
			box.Time(skipped, wide);
			box.UInt32(0x10000);
			box.End();
			box.End();
		}

		bool wideMedia = track.Duration > uint.MaxValue;
		box.Begin("mdia");
		box.Begin("mdhd", wideMedia ? 1 : 0, 0);
		box.Time(0, wideMedia);
		box.Time(0, wideMedia);
		box.UInt32(track.Scale);
		box.Time(track.Duration, wideMedia);
		box.UInt16(0x55C4); // 'und': no language
		box.UInt16(0);
		box.End();
		box.Begin("hdlr", 0, 0);
		box.UInt32(0);
		box.Text(isVideo ? "vide" : "soun");
		box.Zeros(12);
		box.Text(isVideo ? "Video\0" : "Sound\0");
		box.End();
		box.Begin("minf");
		if (isVideo)
		{
			box.Begin("vmhd", 0, 1);
			box.Zeros(8);
			box.End();
		}
		else
		{
			box.Begin("smhd", 0, 0);
			box.Zeros(4);
			box.End();
		}

		box.Begin("dinf");
		box.Begin("dref", 0, 0);
		box.UInt32(1);
		box.Begin("url ", 0, 1);
		box.End();
		box.End();
		box.End();
		box.Begin("stbl");
		box.Begin("stsd", 0, 0);
		box.UInt32(1);
		if (isVideo)
		{
			this.WriteVideoEntry(box);
		}
		else
		{
			this.WriteSoundEntry(box);
		}

		box.End();
		track.WriteTables(box);
		if (!isVideo && this.sound!.EntryType == "mp4a")
		{
			// An AAC packet needs the one before it (ISO/IEC 14496-12, 10.1: a roll distance of -1 for all samples). Without this the
			// decoder of macOS plays the silence that fills the last packet.
			box.Begin("sgpd", 1, 0);
			box.Text("roll");
			box.UInt32(2);
			box.UInt32(1);
			box.UInt16(0xFFFF);
			box.End();
			box.Begin("sbgp", 0, 0);
			box.Text("roll");
			box.UInt32(1);
			box.UInt32((uint)track.Sizes.Count);
			box.UInt32(1);
			box.End();
		}

		box.End();
		box.End();
		box.End();
		box.End();
	}

	private void WriteVideoEntry(BoxWriter box)
	{
		box.Begin("avc1");
		box.Zeros(6);
		box.UInt16(1);
		box.Zeros(16);
		box.UInt16(this.width);
		box.UInt16(this.height);
		box.UInt32(0x480000);
		box.UInt32(0x480000);
		box.UInt32(0);
		box.UInt16(1);
		box.Zeros(32);
		box.UInt16(24);
		box.UInt16(0xFFFF);
		this.parameters.Write(box);

		// The colors: ITU-R BT.709 primaries, transfer and matrix, with luma from 16 to 235.
		box.Begin("colr");
		box.Text("nclx");
		box.UInt16(1);
		box.UInt16(1);
		box.UInt16(1);
		box.Byte(0);
		box.End();
		box.End();
	}

	private void WriteSoundEntry(BoxWriter box)
	{
		SoundEncoder encoder = this.sound!;
		box.Begin(encoder.EntryType);
		box.Zeros(6);
		box.UInt16(1);
		box.Zeros(8);
		box.UInt16(encoder.Channels);
		box.UInt16(16);
		box.Zeros(4);
		box.UInt32((uint)EntrySampleRate(encoder.SampleRate) << 16);
		encoder.WriteConfiguration(box);
		box.End();
	}

	/// <summary>The field has 16 bits: a higher rate is stored as a whole part of it (96000 as 48000), and else as 65535.</summary>
	private static int EntrySampleRate(int rate)
	{
		if (rate <= 65535)
		{
			return rate;
		}

		for (int divisor = 2; divisor <= 8; divisor++)
		{
			if (rate % divisor == 0 && rate / divisor <= 65535)
			{
				return rate / divisor;
			}
		}

		return 65535;
	}

	/// <summary>The samples of a track.</summary>
	private sealed class Track
	{
		private readonly List<(uint Count, uint Duration)> durations = new();
		private readonly List<uint> keys = new();

		public Track(uint scale) => this.Scale = scale;

		/// <summary>Gets the time units per second.</summary>
		public uint Scale { get; }

		/// <summary>Gets the lengths of the samples.</summary>
		public List<uint> Sizes { get; } = new();

		/// <summary>Gets the runs of samples that lie together in the file: the position and the first sample.</summary>
		public List<(long Offset, int First)> Chunks { get; } = new();

		/// <summary>Gets the time of all samples.</summary>
		public long Duration { get; private set; }

		public void Add(int size, long duration, bool isKey)
		{
			this.Sizes.Add((uint)size);
			if (isKey)
			{
				this.keys.Add((uint)this.Sizes.Count);
			}

			this.AddDuration(duration);
		}

		/// <summary>Gives the last sample more time.</summary>
		public void Extend(long duration)
		{
			if (this.durations.Count == 0)
			{
				return;
			}

			(uint count, uint each) = this.durations[this.durations.Count - 1];
			this.durations.RemoveAt(this.durations.Count - 1);
			if (count > 1)
			{
				this.durations.Add((count - 1, each));
			}

			this.Duration -= each;
			this.AddDuration(each + duration);
		}

		/// <summary>Writes the boxes of ISO/IEC 14496-12, 8.6 and 8.7: times, key samples, chunks, lengths and positions.</summary>
		public void WriteTables(BoxWriter box)
		{
			box.Begin("stts", 0, 0);
			box.UInt32((uint)this.durations.Count);
			foreach ((uint count, uint duration) in this.durations)
			{
				box.UInt32(count);
				box.UInt32(duration);
			}

			box.End();
			if (this.keys.Count != this.Sizes.Count)
			{
				box.Begin("stss", 0, 0);
				box.UInt32((uint)this.keys.Count);
				foreach (uint key in this.keys)
				{
					box.UInt32(key);
				}

				box.End();
			}

			var runs = new List<(int Chunk, int Samples)>();
			for (int i = 0; i < this.Chunks.Count; i++)
			{
				int next = i + 1 < this.Chunks.Count ? this.Chunks[i + 1].First : this.Sizes.Count;
				int samples = next - this.Chunks[i].First;
				if (runs.Count == 0 || runs[runs.Count - 1].Samples != samples)
				{
					runs.Add((i + 1, samples));
				}
			}

			box.Begin("stsc", 0, 0);
			box.UInt32((uint)runs.Count);
			foreach ((int chunk, int samples) in runs)
			{
				box.UInt32((uint)chunk);
				box.UInt32((uint)samples);
				box.UInt32(1);
			}

			box.End();
			box.Begin("stsz", 0, 0);
			box.UInt32(0);
			box.UInt32((uint)this.Sizes.Count);
			foreach (uint size in this.Sizes)
			{
				box.UInt32(size);
			}

			box.End();
			bool wide = this.Chunks[this.Chunks.Count - 1].Offset > uint.MaxValue;
			box.Begin(wide ? "co64" : "stco", 0, 0);
			box.UInt32((uint)this.Chunks.Count);
			foreach ((long offset, _) in this.Chunks)
			{
				box.Time(offset, wide);
			}

			box.End();
		}

		private void AddDuration(long duration)
		{
			// A frame of over 2^32 units is longer than any video.
			uint each = (uint)Math.Min(duration, uint.MaxValue);
			this.Duration += each;
			int end = this.durations.Count - 1;
			if (end >= 0 && this.durations[end].Duration == each)
			{
				this.durations[end] = (this.durations[end].Count + 1, each);
			}
			else
			{
				this.durations.Add((1, each));
			}
		}
	}
}
