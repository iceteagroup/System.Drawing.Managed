// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Video;

/// <summary>
/// Writes the chunks of an AVI file with one Motion JPEG video stream and, optionally, one PCM sound stream.
/// </summary>
/// <remarks>
/// <para>Written from Microsoft's "AVI RIFF File Reference" (the RIFF form 'AVI ', the lists 'hdrl', 'strl' and 'movi',
/// the structures AVIMAINHEADER, AVISTREAMHEADER and AVIOLDINDEX), with BITMAPINFOHEADER and WAVEFORMATEX as the stream
/// formats, and from the "OpenDML AVI File Format Extensions" (version 1.02) for files of any length: the file is a
/// row of RIFF forms, 'AVI ' and then 'AVIX', each with a 'movi' list that ends with one index of its chunks per
/// stream (AVISTDINDEX, 'ix00' and 'ix01'); the stream headers hold an index of those indexes (AVISUPERINDEX, 'indx'),
/// and the list 'odml' holds the number of frames of the whole file.</para>
/// <para>The first form is also a complete AVI file of the older kind, with its 'idx1' index, so that a reader that
/// does not know the extensions plays the first part. The headers are written first with their sizes at zero, and
/// again when the file is closed.</para>
/// </remarks>
internal sealed class AviFile
{
	/// <summary>The largest RIFF form: the extensions recommend 1 GiB for the first one, for readers of the older kind.</summary>
	internal const long DefaultFormLength = 1L << 30;

	/// <summary>The entries of an index of indexes, one per RIFF form: the room for them is kept in the headers.</summary>
	internal const int MaxForms = 256;

	private const uint FlagHasIndex = 0x10;
	private const uint FlagIsInterleaved = 0x100;
	private const uint FlagTrustChunkType = 0x800;
	private const uint IndexKeyFrame = 0x10;
	private const uint NotKeyFrame = 0x80000000;

	/// <summary>The chunk ids '00dc' (a picture of stream 0) and '01wb' (sound of stream 1), as little-endian numbers.</summary>
	private const uint VideoChunk = 0x63643030;
	private const uint AudioChunk = 0x62773130;

	private readonly Stream stream;
	private readonly bool leaveOpen;
	private readonly long start;
	private readonly long formLength;
	private readonly int width;
	private readonly int height;
	private readonly int sampleRate;
	private readonly int channels;
	private readonly uint rate;
	private readonly uint scale;
	private readonly List<uint> oldIndex = new();
	private readonly StreamIndex[] indexes = { new StreamIndex(), new StreamIndex() };
	private readonly byte[] scratch = new byte[8];
	private long form;
	private long moviList;
	private int forms;
	private int chunksInForm;
	private int firstFormFrames;
	private long audioBytes;
	private uint largestFrame;
	private uint largestAudio;
	private bool closed;

	/// <summary>Initializes a new instance of the <see cref="AviFile"/> class and writes the headers.</summary>
	/// <param name="stream">A stream that can write and seek.</param>
	/// <param name="leaveOpen">Whether the stream stays open when the file is closed.</param>
	/// <param name="width">The width of the frames.</param>
	/// <param name="height">The height of the frames.</param>
	/// <param name="framesPerSecond">The frame rate.</param>
	/// <param name="sampleRate">The sound samples per second, or 0 for no sound stream.</param>
	/// <param name="channels">The sound channels.</param>
	/// <param name="formLength">The largest RIFF form in bytes; smaller in tests.</param>
	public AviFile(Stream stream, bool leaveOpen, int width, int height, double framesPerSecond, int sampleRate, int channels, long formLength = DefaultFormLength)
	{
		this.stream = stream;
		this.leaveOpen = leaveOpen;
		this.start = stream.Position;
		this.formLength = formLength;
		this.width = width;
		this.height = height;
		this.sampleRate = sampleRate;
		this.channels = channels;
		(this.rate, this.scale) = FrameRate(framesPerSecond);
		this.WriteHeaders();
		this.forms = 1;
	}

	/// <summary>Gets the number of frames written, held frames included.</summary>
	public int FramesWritten { get; private set; }

	/// <summary>
	/// Returns a frame rate as the fraction that the stream header stores: whole rates as n/1, the television rates as
	/// n/1001 (29.97 is 30000/1001), others to a millionth.
	/// </summary>
	/// <param name="framesPerSecond">The frame rate.</param>
	/// <returns>The rate and the scale: rate / scale frames per second.</returns>
	internal static (uint Rate, uint Scale) FrameRate(double framesPerSecond)
	{
		foreach (uint scale in new uint[] { 1, 1001, 1000, 1000000 })
		{
			double rate = framesPerSecond * scale;
			if (scale == 1000000 || Math.Abs(rate - Math.Round(rate)) < (scale == 1001 ? 0.02 * scale : 1e-9 * scale))
			{
				// 29.97 and 23.976 are the usual spellings of 30000/1001 and 24000/1001.
				uint whole = scale == 1001 ? (uint)Math.Round(rate / 1000) * 1000 : (uint)Math.Round(rate);
				if (scale == 1001 && (whole == 0 || Math.Abs(((double)whole / scale) - framesPerSecond) > 0.005))
				{
					continue;
				}

				uint divisor = Gcd(Math.Max(whole, 1), scale);
				return (Math.Max(whole, 1) / divisor, scale / divisor);
			}
		}

		return (1, 1);
	}

	/// <summary>Writes a compressed picture as the next frame.</summary>
	/// <param name="picture">A JPEG file.</param>
	/// <exception cref="IOException">The file would pass its largest length.</exception>
	public void WriteFrame(byte[] picture)
	{
		this.WriteChunk(0, VideoChunk, true, picture, 0, picture.Length);
		this.largestFrame = Math.Max(this.largestFrame, (uint)picture.Length);
		this.indexes[0].Duration++;
		this.FramesWritten++;
	}

	/// <summary>Writes a frame that shows the picture before it again: a chunk without data.</summary>
	/// <exception cref="IOException">The file would pass its largest length.</exception>
	public void WriteHeldFrame()
	{
		this.WriteChunk(0, VideoChunk, false, this.scratch, 0, 0);
		this.indexes[0].Duration++;
		this.FramesWritten++;
	}

	/// <summary>Writes sound samples.</summary>
	/// <param name="samples">16-bit little-endian PCM, the channels in turns.</param>
	/// <param name="offset">The first byte.</param>
	/// <param name="count">The number of bytes.</param>
	/// <exception cref="IOException">The file would pass its largest length.</exception>
	public void WriteAudio(byte[] samples, int offset, int count)
	{
		this.WriteChunk(1, AudioChunk, true, samples, offset, count);
		this.largestAudio = Math.Max(this.largestAudio, (uint)count);
		this.indexes[1].Duration += (uint)(count / (this.channels * 2));
		this.audioBytes += count;
	}

	/// <summary>Writes the indexes and the final headers, and closes the stream unless it stays open.</summary>
	public void Close()
	{
		if (this.closed)
		{
			return;
		}

		this.closed = true;
		try
		{
			this.EndForm();
			long end = this.stream.Position;
			this.stream.Position = this.start;
			this.WriteHeaders();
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

	private static uint Gcd(uint a, uint b)
	{
		while (b != 0)
		{
			(a, b) = (b, a % b);
		}

		return a;
	}

	private static void Put(byte[] target, int at, uint value)
	{
		target[at] = (byte)value;
		target[at + 1] = (byte)(value >> 8);
		target[at + 2] = (byte)(value >> 16);
		target[at + 3] = (byte)(value >> 24);
	}

	private void WriteChunk(int streamIndex, uint id, bool keyFrame, byte[] data, int offset, int count)
	{
		// A form has room for this chunk and for the indexes that end it: 8 bytes per chunk in the index of a stream,
		// and in the first form 16 more in the index of the older kind.
		long indexes = ((8 + 24 + 8) * 2L) + (8L * (this.chunksInForm + 1)) + (this.forms == 1 ? 8 + (16L * (this.chunksInForm + 1)) : 0);
		long after = this.stream.Position - this.form + 8 + count + (count & 1) + indexes;
		if (after > this.formLength && this.chunksInForm > 0)
		{
			if (this.forms == MaxForms)
			{
				throw new IOException("The video is too long for an AVI file. Close it and go on in another file.");
			}

			this.EndForm();
			this.form = this.stream.Position;
			this.Tag("RIFF");
			this.U32(0);
			this.Tag("AVIX");
			this.moviList = this.stream.Position;
			this.Tag("LIST");
			this.U32(4);
			this.Tag("movi");
			this.forms++;
		}

		long position = this.stream.Position;
		if (this.forms == 1)
		{
			// AVIOLDINDEX: the offset counts from the 'movi' list type, and points to the header of the chunk.
			this.oldIndex.Add(id);
			this.oldIndex.Add(keyFrame ? IndexKeyFrame : 0);
			this.oldIndex.Add((uint)(position - (this.moviList + 8)));
			this.oldIndex.Add((uint)count);
			if (streamIndex == 0)
			{
				this.firstFormFrames++;
			}
		}

		// AVISTDINDEX: the offset counts from the base of the index, here the 'movi' list, and points to the data.
		StreamIndex index = this.indexes[streamIndex];
		index.Entries.Add((uint)(position + 8 - this.moviList));
		index.Entries.Add((uint)count | (keyFrame ? 0 : NotKeyFrame));
		this.chunksInForm++;

		this.U32(id);
		this.U32((uint)count);
		this.stream.Write(data, offset, count);
		if ((count & 1) != 0)
		{
			// Chunks start at even offsets.
			this.stream.WriteByte(0);
		}
	}

	/// <summary>
	/// Ends a RIFF form: the index of each stream's chunks goes to the end of the 'movi' list, the first form gets
	/// the index of the older kind after it, and the sizes of the list and of the form are filled in.
	/// </summary>
	private void EndForm()
	{
		for (int i = 0; i < this.indexes.Length; i++)
		{
			StreamIndex index = this.indexes[i];
			if (index.Entries.Count == 0)
			{
				continue;
			}

			long at = this.stream.Position;
			uint size = (uint)(24 + (index.Entries.Count * 4));
			this.Tag(i == 0 ? "ix00" : "ix01");
			this.U32(size);
			this.U16(2); // wLongsPerEntry
			this.U16(0x0100); // bIndexSubType 0, bIndexType AVI_INDEX_OF_CHUNKS
			this.U32((uint)(index.Entries.Count / 2)); // nEntriesInUse
			this.U32(i == 0 ? VideoChunk : AudioChunk); // dwChunkId
			this.U64((ulong)(this.moviList - this.start)); // qwBaseOffset
			this.U32(0);
			this.WriteNumbers(index.Entries);
			index.Forms.Add((at - this.start, size + 8, index.Duration));
			index.Entries.Clear();
			index.Duration = 0;
		}

		long moviEnd = this.stream.Position;
		if (this.forms <= 1)
		{
			this.Tag("idx1");
			this.U32((uint)(this.oldIndex.Count * 4));
			this.WriteNumbers(this.oldIndex);
		}

		long end = this.stream.Position;
		this.stream.Position = this.moviList + 4;
		this.U32((uint)(moviEnd - this.moviList - 8));
		this.stream.Position = this.form + 4;
		this.U32((uint)(end - this.form - 8));
		this.stream.Position = end;
		this.chunksInForm = 0;
	}

	private void WriteNumbers(List<uint> numbers)
	{
		byte[] bytes = new byte[numbers.Count * 4];
		for (int i = 0; i < numbers.Count; i++)
		{
			Put(bytes, i * 4, numbers[i]);
		}

		this.stream.Write(bytes, 0, bytes.Length);
	}

	/// <summary>
	/// Writes everything before the first frame. It is written twice, with the same length: when the file is created,
	/// and with the final numbers when it is closed. The sizes of the first form and of its 'movi' list are kept.
	/// </summary>
	private void WriteHeaders()
	{
		bool sound = this.sampleRate > 0;
		int blockAlign = this.channels * 2;
		uint frames = (uint)this.FramesWritten;
		double seconds = frames * (double)this.scale / this.rate;
		long payload = this.stream.Length - this.start;
		const uint mainHeader = 56;
		const uint streamHeader = 56;
		const uint videoFormat = 40;
		const uint audioFormat = 18;
		const uint superIndex = 24 + (16 * MaxForms);
		const uint extendedList = 4 + 8 + 4;
		uint videoList = 4 + 8 + streamHeader + 8 + videoFormat + 8 + superIndex;
		uint audioList = 4 + 8 + streamHeader + 8 + audioFormat + 8 + superIndex;

		this.form = this.stream.Position;
		this.Tag("RIFF");
		this.Skip();
		this.Tag("AVI ");
		this.Tag("LIST");
		this.U32(4 + 8 + mainHeader + 8 + videoList + (sound ? 8 + audioList : 0) + 8 + extendedList);
		this.Tag("hdrl");

		// AVIMAINHEADER
		this.Tag("avih");
		this.U32(mainHeader);
		this.U32((uint)Math.Round(1000000.0 * this.scale / this.rate)); // dwMicroSecPerFrame
		this.U32(seconds > 0 ? (uint)Math.Min(uint.MaxValue, payload / seconds) : 0); // dwMaxBytesPerSec
		this.U32(0); // dwPaddingGranularity
		this.U32(FlagHasIndex | FlagIsInterleaved | FlagTrustChunkType);
		this.U32((uint)this.firstFormFrames); // dwTotalFrames: those of the first form, the whole file is in 'dmlh'
		this.U32(0); // dwInitialFrames
		this.U32(sound ? 2u : 1u); // dwStreams
		this.U32(Math.Max(this.largestFrame, this.largestAudio)); // dwSuggestedBufferSize
		this.U32((uint)this.width);
		this.U32((uint)this.height);
		this.U32(0);
		this.U32(0);
		this.U32(0);
		this.U32(0);

		// The video stream: AVISTREAMHEADER, BITMAPINFOHEADER and AVISUPERINDEX.
		this.Tag("LIST");
		this.U32(videoList);
		this.Tag("strl");
		this.Tag("strh");
		this.U32(streamHeader);
		this.Tag("vids");
		this.Tag("MJPG");
		this.U32(0); // dwFlags
		this.U32(0); // wPriority, wLanguage
		this.U32(0); // dwInitialFrames
		this.U32(this.scale);
		this.U32(this.rate);
		this.U32(0); // dwStart
		this.U32(frames); // dwLength
		this.U32(this.largestFrame); // dwSuggestedBufferSize
		this.U32(uint.MaxValue); // dwQuality: the default
		this.U32(0); // dwSampleSize: the frames differ in size
		this.U16(0);
		this.U16(0);
		this.U16((ushort)Math.Min(this.width, ushort.MaxValue)); // rcFrame
		this.U16((ushort)Math.Min(this.height, ushort.MaxValue));
		this.Tag("strf");
		this.U32(videoFormat);
		this.U32(videoFormat); // biSize
		this.U32((uint)this.width);
		this.U32((uint)this.height);
		this.U16(1); // biPlanes
		this.U16(24); // biBitCount
		this.Tag("MJPG"); // biCompression
		this.U32((uint)Math.Min(uint.MaxValue, (long)this.width * this.height * 3)); // biSizeImage
		this.U32(0);
		this.U32(0);
		this.U32(0);
		this.U32(0);
		this.WriteSuperIndex(this.indexes[0], VideoChunk);

		if (sound)
		{
			// The sound stream: AVISTREAMHEADER, WAVEFORMATEX and AVISUPERINDEX. Its unit is one sample of all channels.
			this.Tag("LIST");
			this.U32(audioList);
			this.Tag("strl");
			this.Tag("strh");
			this.U32(streamHeader);
			this.Tag("auds");
			this.U32(0); // fccHandler
			this.U32(0); // dwFlags
			this.U32(0); // wPriority, wLanguage
			this.U32(0); // dwInitialFrames
			this.U32(1); // dwScale
			this.U32((uint)this.sampleRate); // dwRate
			this.U32(0); // dwStart
			this.U32((uint)(this.audioBytes / blockAlign)); // dwLength
			this.U32(this.largestAudio); // dwSuggestedBufferSize
			this.U32(uint.MaxValue); // dwQuality
			this.U32((uint)blockAlign); // dwSampleSize
			this.U32(0); // rcFrame
			this.U32(0);
			this.Tag("strf");
			this.U32(audioFormat);
			this.U16(1); // wFormatTag: WAVE_FORMAT_PCM
			this.U16((ushort)this.channels);
			this.U32((uint)this.sampleRate);
			this.U32((uint)(this.sampleRate * blockAlign)); // nAvgBytesPerSec
			this.U16((ushort)blockAlign);
			this.U16(16); // wBitsPerSample
			this.U16(0); // cbSize
			this.WriteSuperIndex(this.indexes[1], AudioChunk);
		}

		// The extended header: the frames of all forms.
		this.Tag("LIST");
		this.U32(extendedList);
		this.Tag("odml");
		this.Tag("dmlh");
		this.U32(4);
		this.U32(frames);

		this.moviList = this.stream.Position;
		this.Tag("LIST");
		this.Skip();
		this.Tag("movi");
	}

	/// <summary>Writes the index of a stream's indexes, with room for one entry per form.</summary>
	private void WriteSuperIndex(StreamIndex index, uint chunkId)
	{
		this.Tag("indx");
		this.U32(24 + (16 * MaxForms));
		this.U16(4); // wLongsPerEntry
		this.U16(0); // bIndexSubType 0, bIndexType AVI_INDEX_OF_INDEXES
		this.U32((uint)index.Forms.Count); // nEntriesInUse
		this.U32(chunkId); // dwChunkId
		this.U32(0);
		this.U32(0);
		this.U32(0);
		for (int i = 0; i < MaxForms; i++)
		{
			(long offset, uint size, uint duration) = i < index.Forms.Count ? index.Forms[i] : default;
			this.U64((ulong)offset); // qwOffset: the index chunk, from the start of the file
			this.U32(size); // dwSize: the index chunk with its header
			this.U32(duration); // dwDuration: its frames, or its samples
		}
	}

	/// <summary>Leaves a size as it is: EndForm fills it in. A new file has zeros there.</summary>
	private void Skip()
	{
		if (this.stream.Position + 4 > this.stream.Length)
		{
			this.U32(0);
		}
		else
		{
			this.stream.Position += 4;
		}
	}

	private void Tag(string fourCharacters)
	{
		Encoding.ASCII.GetBytes(fourCharacters, 0, 4, this.scratch, 0);
		this.stream.Write(this.scratch, 0, 4);
	}

	private void U32(uint value)
	{
		Put(this.scratch, 0, value);
		this.stream.Write(this.scratch, 0, 4);
	}

	private void U64(ulong value)
	{
		Put(this.scratch, 0, (uint)value);
		Put(this.scratch, 4, (uint)(value >> 32));
		this.stream.Write(this.scratch, 0, 8);
	}

	private void U16(ushort value)
	{
		this.scratch[0] = (byte)value;
		this.scratch[1] = (byte)(value >> 8);
		this.stream.Write(this.scratch, 0, 2);
	}

	/// <summary>The index of one stream: the chunks of the form being written, and one entry per form that ended.</summary>
	private sealed class StreamIndex
	{
		/// <summary>Gets pairs of numbers per chunk of the form: the offset of its data, and its size with the key frame bit.</summary>
		public List<uint> Entries { get; } = new();

		/// <summary>Gets the index chunk of each form: its offset, its size and the frames or samples that it covers.</summary>
		public List<(long Offset, uint Size, uint Duration)> Forms { get; } = new();

		/// <summary>Gets or sets the frames or samples of the form being written.</summary>
		public uint Duration { get; set; }
	}
}
