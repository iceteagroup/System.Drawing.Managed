// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>AAC with the encoder of Windows.</summary>
/// <remarks>Written from the Microsoft documentation "AAC Encoder": 44100 or 48000 samples per second, 192 kilobits per second at most.</remarks>
internal sealed class MediaFoundationAacEncoder : AacEncoder
{
	private static readonly Guid Encoder = new("93af0c51-2275-45d2-a35b-f2ba21caed00");
	private static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71");
	private static readonly Guid Pcm = new("00000001-0000-0010-8000-00aa00389b71");
	private static readonly Guid Aac = new("00001610-0000-0010-8000-00aa00389b71");
	private static readonly Guid ChannelCount = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
	private static readonly Guid Rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
	private static readonly Guid Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
	private static readonly Guid BytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
	private static readonly Guid BlockAlignment = new("322de230-9eeb-43bd-ab7a-ff412251541d");

	private readonly MediaFoundation transform;
	private long time;

	private MediaFoundationAacEncoder(MediaFoundation transform, int sampleRate, int channels)
		: base(sampleRate, channels) => this.transform = transform;

	/// <inheritdoc/>
	public override int Priming => PacketLength;

	/// <summary>Creates the encoder.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <param name="channels">The number of channels.</param>
	/// <returns>The encoder, or <see langword="null"/> when Windows has none for this sound.</returns>
	public static MediaFoundationAacEncoder? TryCreate(int sampleRate, int channels)
	{
		if (sampleRate is not (44100 or 48000))
		{
			return null;
		}

		MediaFoundation transform;
		try
		{
			transform = new MediaFoundation(Encoder);
		}
		catch (PlatformNotSupportedException)
		{
			return null;
		}

		IntPtr output = IntPtr.Zero, input = IntPtr.Zero;
		int hr = -1;
		try
		{
			output = MediaFoundation.CreateType(Audio, Aac);
			Describe(output, sampleRate, channels);
			MediaFoundation.Set(output, BytesPerSecond, channels == 1 ? 16000u : 24000u);
			input = MediaFoundation.CreateType(Audio, Pcm);
			Describe(input, sampleRate, channels);
			MediaFoundation.Set(input, BlockAlignment, (uint)channels * 2);
			MediaFoundation.Set(input, BytesPerSecond, (uint)(sampleRate * channels * 2));
			hr = transform.Start(output, input);
		}
		finally
		{
			MediaFoundation.Release(output);
			MediaFoundation.Release(input);
			if (hr < 0)
			{
				transform.Dispose();
			}
		}

		return hr < 0 ? null : new MediaFoundationAacEncoder(transform, sampleRate, channels);
	}

	/// <inheritdoc/>
	public override void Dispose() => this.transform.Dispose();

	/// <inheritdoc/>
	protected override void Encode(byte[] pcm, int count, Mp4File file)
	{
		long start = this.Time();
		this.time += count / (2 * this.Channels);
		this.transform.Process(pcm, count, start, this.Time() - start, packet => file.WriteSound(packet.ToArray(), PacketLength));
	}

	/// <inheritdoc/>
	protected override void Finish(byte[] pcm, int count, Mp4File file)
	{
		// Silence fills the last packet, and one more that brings out what the encoder holds back.
		Array.Clear(pcm, count, pcm.Length - count);
		this.Encode(pcm, pcm.Length, file);
		Array.Clear(pcm, 0, pcm.Length);
		this.Encode(pcm, pcm.Length, file);
		this.transform.Drain(packet => file.WriteSound(packet.ToArray(), PacketLength));
	}

	private static void Describe(IntPtr type, int sampleRate, int channels)
	{
		MediaFoundation.Set(type, Bits, 16);
		MediaFoundation.Set(type, Rate, (uint)sampleRate);
		MediaFoundation.Set(type, ChannelCount, (uint)channels);
	}

	private long Time() => this.time * 10000000 / this.SampleRate;
}
