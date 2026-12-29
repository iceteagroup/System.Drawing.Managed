// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>The part that every AAC encoder shares: the configuration in an MP4 file.</summary>
/// <remarks>Written from ISO/IEC 14496-3, 1.6 (AudioSpecificConfig) and ISO/IEC 14496-1, 7.2.6 (the descriptors of 'esds').</remarks>
internal abstract class AacEncoder : SoundEncoder
{
	/// <summary>The samples of each channel in a packet.</summary>
	protected const int PacketLength = 1024;

	private static readonly int[] Rates = { 96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000 };

	/// <summary>Initializes a new instance of the <see cref="AacEncoder"/> class.</summary>
	/// <param name="sampleRate">The samples per second, one of the standard rates.</param>
	/// <param name="channels">The number of channels.</param>
	protected AacEncoder(int sampleRate, int channels)
		: base(sampleRate, channels, PacketLength)
	{
	}

	/// <inheritdoc/>
	public override string EntryType => "mp4a";

	/// <summary>Reads whether a sample rate is one that AAC has a number for.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <returns>Whether it is a standard rate.</returns>
	public static bool IsStandardRate(int sampleRate) => Array.IndexOf(Rates, sampleRate) >= 0;

	/// <inheritdoc/>
	public override void WriteConfiguration(BoxWriter box)
	{
		box.Begin("esds", 0, 0);
		box.Byte(0x03); // ES_Descriptor
		box.Byte(25);
		box.UInt16(0);
		box.Byte(0);
		box.Byte(0x04); // DecoderConfigDescriptor: MPEG-4 audio, an audio stream
		box.Byte(17);
		box.Byte(0x40);
		box.Byte((5 << 2) | 1);
		box.Zeros(3);
		box.UInt32(0);
		box.UInt32(0);
		box.Byte(0x05); // DecoderSpecificInfo: AAC-LC, the rate and the channels
		box.Byte(2);
		box.UInt16((2 << 11) | (Array.IndexOf(Rates, this.SampleRate) << 7) | (this.Channels << 3));
		box.Byte(0x06); // SLConfigDescriptor: as in every MP4 file
		box.Byte(1);
		box.Byte(2);
		box.End();
	}
}
