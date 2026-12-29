// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>Compresses 16-bit PCM sound to the packets of the sound track of an MP4 file.</summary>
internal abstract class SoundEncoder : IDisposable
{
	private readonly byte[] block;
	private int filled;

	/// <summary>Initializes a new instance of the <see cref="SoundEncoder"/> class.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <param name="channels">The number of channels.</param>
	/// <param name="blockLength">The number of samples of each channel in a packet.</param>
	protected SoundEncoder(int sampleRate, int channels, int blockLength)
	{
		this.SampleRate = sampleRate;
		this.Channels = channels;
		this.block = new byte[blockLength * channels * 2];
	}

	/// <summary>Gets the samples per second.</summary>
	public int SampleRate { get; }

	/// <summary>Gets the number of channels.</summary>
	public int Channels { get; }

	/// <summary>Gets the number of samples of each channel added so far.</summary>
	public long SamplesAdded { get; private set; }

	/// <summary>Gets the number of samples at the start of the track that the encoder added, and that are not played.</summary>
	public virtual int Priming => 0;

	/// <summary>Gets the type of the sample entry.</summary>
	public abstract string EntryType { get; }

	/// <summary>Writes the box that configures the decoder.</summary>
	/// <param name="box">The writer.</param>
	public abstract void WriteConfiguration(BoxWriter box);

	/// <summary>Adds sound and writes the packets that are complete.</summary>
	/// <param name="pcm">16-bit little-endian PCM, the channels in turns.</param>
	/// <param name="file">The file.</param>
	public void Add(byte[] pcm, Mp4File file)
	{
		int offset = 0;
		while (offset < pcm.Length)
		{
			int count = Math.Min(pcm.Length - offset, this.block.Length - this.filled);
			Buffer.BlockCopy(pcm, offset, this.block, this.filled, count);
			offset += count;
			this.filled += count;
			this.SamplesAdded += count / (2 * this.Channels);
			if (this.filled == this.block.Length)
			{
				this.Encode(this.block, this.filled, file);
				this.filled = 0;
			}
		}
	}

	/// <summary>Writes the last packets.</summary>
	/// <param name="file">The file.</param>
	public void Finish(Mp4File file)
	{
		if (this.SamplesAdded > 0)
		{
			this.Finish(this.block, this.filled, file);
			this.filled = 0;
		}
	}

	/// <inheritdoc/>
	public virtual void Dispose()
	{
	}

	/// <summary>Compresses one full block.</summary>
	/// <param name="pcm">The buffer.</param>
	/// <param name="count">The number of bytes in it.</param>
	/// <param name="file">The file that takes the packets.</param>
	protected abstract void Encode(byte[] pcm, int count, Mp4File file);

	/// <summary>Compresses the rest, less than a block, and writes the packets still held.</summary>
	/// <param name="pcm">The buffer.</param>
	/// <param name="count">The number of bytes in it, or 0.</param>
	/// <param name="file">The file that takes the packets.</param>
	protected abstract void Finish(byte[] pcm, int count, Mp4File file);
}
