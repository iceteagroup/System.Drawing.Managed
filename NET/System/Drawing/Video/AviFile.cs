// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Video;

/// <summary>
/// Writes the chunks of an AVI file with one Motion JPEG video stream and, optionally, one PCM sound stream.
/// </summary>
/// <remarks>
/// Written from Microsoft's "AVI RIFF File Reference" (the RIFF form 'AVI ', the lists 'hdrl', 'strl' and 'movi', the
/// structures AVIMAINHEADER, AVISTREAMHEADER and AVIOLDINDEX), with BITMAPINFOHEADER and WAVEFORMATEX as the stream
/// formats. The headers are written first with their sizes at zero, and again when the file is closed.
/// </remarks>
internal sealed class AviFile
{
	/// <summary>RIFF sizes are 32 bits, and readers that take them as signed numbers end at 2 GiB.</summary>
	private const long MaxLength = int.MaxValue;

	private const uint FlagHasIndex = 0x10;
	private const uint FlagIsInterleaved = 0x100;
	private const uint FlagTrustChunkType = 0x800;
	private const uint IndexKeyFrame = 0x10;

	/// <summary>The chunk ids '00dc' (a picture of stream 0) and '01wb' (sound of stream 1), as little-endian numbers.</summary>
	private const uint VideoChunk = 0x63643030;
	private const uint AudioChunk = 0x62773130;

	private readonly Stream stream;
	private readonly bool leaveOpen;
	private readonly long start;
	private readonly int width;
	private readonly int height;
	private readonly int sampleRate;
	private readonly int channels;
	private readonly uint rate;
	private readonly uint scale;
	private readonly List<uint> index = new();
	private readonly byte[] scratch = new byte[8];
	private long moviList;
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
	public AviFile(Stream stream, bool leaveOpen, int width, int height, double framesPerSecond, int sampleRate, int channels)
	{
		this.stream = stream;
		this.leaveOpen = leaveOpen;
		this.start = stream.Position;
		this.width = width;
		this.height = height;
		this.sampleRate = sampleRate;
		this.channels = channels;
		(this.rate, this.scale) = FrameRate(framesPerSecond);
		this.WriteHeaders();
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
	/// <exception cref="IOException">The file would pass 2 GiB.</exception>
	public void WriteFrame(byte[] picture)
	{
		this.WriteChunk(VideoChunk, IndexKeyFrame, picture, 0, picture.Length);
		this.largestFrame = Math.Max(this.largestFrame, (uint)picture.Length);
		this.FramesWritten++;
	}

	/// <summary>Writes a frame that shows the picture before it again: a chunk without data.</summary>
	/// <exception cref="IOException">The file would pass 2 GiB.</exception>
	public void WriteHeldFrame()
	{
		this.WriteChunk(VideoChunk, 0, this.scratch, 0, 0);
		this.FramesWritten++;
	}

	/// <summary>Writes sound samples.</summary>
	/// <param name="samples">16-bit little-endian PCM, the channels in turns.</param>
	/// <param name="offset">The first byte.</param>
	/// <param name="count">The number of bytes.</param>
	/// <exception cref="IOException">The file would pass 2 GiB.</exception>
	public void WriteAudio(byte[] samples, int offset, int count)
	{
		this.WriteChunk(AudioChunk, IndexKeyFrame, samples, offset, count);
		this.largestAudio = Math.Max(this.largestAudio, (uint)count);
		this.audioBytes += count;
	}

	/// <summary>Writes the index and the final headers, and closes the stream unless it stays open.</summary>
	public void Close()
	{
		if (this.closed)
		{
			return;
		}

		this.closed = true;
		try
		{
			long moviEnd = this.stream.Position;
			byte[] entries = new byte[this.index.Count * 4];
			for (int i = 0; i < this.index.Count; i++)
			{
				Put(entries, i * 4, this.index[i]);
			}

			this.Tag("idx1");
			this.U32((uint)entries.Length);
			this.stream.Write(entries, 0, entries.Length);
			long end = this.stream.Position;

			this.stream.Position = this.start;
			this.WriteHeaders((uint)(end - this.start - 8), (uint)(moviEnd - this.moviList - 8));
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

	private void WriteChunk(uint id, uint flags, byte[] data, int offset, int count)
	{
		// Room for this chunk and for the index, which grows by 16 bytes per chunk and is written last.
		long after = this.stream.Position - this.start + 8 + count + (count & 1) + 8 + ((this.index.Count + 4) * 4L);
		if (after > MaxLength)
		{
			throw new IOException("The video would pass 2 GiB, the limit of an AVI file. Close it and go on in another file.");
		}

		// AVIOLDINDEX: the offset counts from the 'movi' list type, and points to the header of the chunk.
		this.index.Add(id);
		this.index.Add(flags);
		this.index.Add((uint)(this.stream.Position - (this.moviList + 8)));
		this.index.Add((uint)count);
		this.U32(id);
		this.U32((uint)count);
		this.stream.Write(data, offset, count);
		if ((count & 1) != 0)
		{
			// Chunks start at even offsets.
			this.stream.WriteByte(0);
		}
	}

	/// <summary>Writes everything before the first frame. The sizes are zero until the file is closed.</summary>
	private void WriteHeaders(uint riffSize = 0, uint moviSize = 4)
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
		uint videoList = 4 + 8 + streamHeader + 8 + videoFormat;
		uint audioList = 4 + 8 + streamHeader + 8 + audioFormat;

		this.Tag("RIFF");
		this.U32(riffSize);
		this.Tag("AVI ");
		this.Tag("LIST");
		this.U32(4 + 8 + mainHeader + 8 + videoList + (sound ? 8 + audioList : 0));
		this.Tag("hdrl");

		// AVIMAINHEADER
		this.Tag("avih");
		this.U32(mainHeader);
		this.U32((uint)Math.Round(1000000.0 * this.scale / this.rate)); // dwMicroSecPerFrame
		this.U32(seconds > 0 ? (uint)Math.Min(uint.MaxValue, payload / seconds) : 0); // dwMaxBytesPerSec
		this.U32(0); // dwPaddingGranularity
		this.U32(FlagHasIndex | FlagIsInterleaved | FlagTrustChunkType);
		this.U32(frames); // dwTotalFrames
		this.U32(0); // dwInitialFrames
		this.U32(sound ? 2u : 1u); // dwStreams
		this.U32(Math.Max(this.largestFrame, this.largestAudio)); // dwSuggestedBufferSize
		this.U32((uint)this.width);
		this.U32((uint)this.height);
		this.U32(0);
		this.U32(0);
		this.U32(0);
		this.U32(0);

		// The video stream: AVISTREAMHEADER and BITMAPINFOHEADER.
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

		if (sound)
		{
			// The sound stream: AVISTREAMHEADER and WAVEFORMATEX. Its unit is one sample of all channels.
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
		}

		this.moviList = this.stream.Position;
		this.Tag("LIST");
		this.U32(moviSize);
		this.Tag("movi");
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

	private void U16(ushort value)
	{
		this.scratch[0] = (byte)value;
		this.scratch[1] = (byte)(value >> 8);
		this.stream.Write(this.scratch, 0, 2);
	}
}
