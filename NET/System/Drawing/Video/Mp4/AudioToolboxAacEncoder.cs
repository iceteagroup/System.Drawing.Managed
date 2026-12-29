// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace System.Drawing.Video.Mp4;

/// <summary>AAC with AudioToolbox, the encoder of macOS.</summary>
/// <remarks>Written from the Apple documentation of Audio Converter Services: AudioConverterNew, AudioConverterFillComplexBuffer with its
/// callback, and the property kAudioConverterPrimeInfo.</remarks>
internal sealed unsafe class AudioToolboxAacEncoder : AacEncoder
{
	private const uint LinearPcm = 0x6C70636D; // 'lpcm'
	private const uint Mpeg4Aac = 0x61616320; // 'aac '
	private const uint SignedPacked = 4 | 8;
	private const uint PropertyPrime = 0x7072696D; // 'prim'
	private const uint PropertyBitRate = 0x62726174; // 'brat'
	private const uint PropertyMaximumPacket = 0x786F7073; // 'xops'
	private const int NoMoreNow = 0x6D6F7265;
	private const string Framework = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";

	private readonly byte[] packet;
	private IntPtr converter;
	private int priming = -1;

	private AudioToolboxAacEncoder(IntPtr converter, int sampleRate, int channels)
		: base(sampleRate, channels)
	{
		this.converter = converter;
		uint rate = (uint)(channels * (sampleRate >= 32000 ? 96000 : 48000));
		_ = AudioConverterSetProperty(converter, PropertyBitRate, 4, &rate);
		uint largest = 0, length = 4;
		_ = AudioConverterGetProperty(converter, PropertyMaximumPacket, &length, &largest);
		this.packet = new byte[Math.Max(largest, 8192)];
	}

	/// <inheritdoc/>
	public override int Priming
	{
		get
		{
			if (this.priming < 0)
			{
				// AudioConverterPrimeInfo: the samples before the sound and after it. 2112 is the usual number.
				uint* prime = stackalloc uint[2];
				uint length = 8;
				this.priming = this.converter != IntPtr.Zero && AudioConverterGetProperty(this.converter, PropertyPrime, &length, prime) == 0 ? (int)prime[0] : 2112;
			}

			return this.priming;
		}
	}

	/// <summary>Creates the encoder.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <param name="channels">The number of channels.</param>
	/// <returns>The encoder, or <see langword="null"/> when macOS has none for this sound.</returns>
	public static AudioToolboxAacEncoder? TryCreate(int sampleRate, int channels)
	{
		if (!IsStandardRate(sampleRate) || sampleRate > 48000)
		{
			return null;
		}

		var pcm = new Description
		{
			SampleRate = sampleRate,
			Format = LinearPcm,
			Flags = SignedPacked,
			BytesPerPacket = (uint)channels * 2,
			FramesPerPacket = 1,
			BytesPerFrame = (uint)channels * 2,
			Channels = (uint)channels,
			Bits = 16,
		};
		var aac = new Description { SampleRate = sampleRate, Format = Mpeg4Aac, FramesPerPacket = PacketLength, Channels = (uint)channels };
		IntPtr converter;
		try
		{
			if (AudioConverterNew(&pcm, &aac, &converter) != 0)
			{
				return null;
			}
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}

		return new AudioToolboxAacEncoder(converter, sampleRate, channels);
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		if (this.converter != IntPtr.Zero)
		{
			_ = AudioConverterDispose(this.converter);
			this.converter = IntPtr.Zero;
		}
	}

	/// <inheritdoc/>
	protected override void Encode(byte[] pcm, int count, Mp4File file) => this.Convert(pcm, count, false, file);

	/// <inheritdoc/>
	protected override void Finish(byte[] pcm, int count, Mp4File file)
	{
		this.Convert(pcm, count, true, file);
		_ = this.Priming;
	}

	/// <summary>AudioConverterComplexInputDataProc: hands over the block once, and then says that there is no more now, or at all.</summary>
	[UnmanagedCallersOnly]
	private static int Supply(IntPtr converter, uint* packets, BufferList* data, void** descriptions, Input* input)
	{
		if (input->Length == 0)
		{
			*packets = 0;
			data->Length = 0;
			return input->End != 0 ? 0 : NoMoreNow;
		}

		data->Count = 1;
		data->Channels = input->Channels;
		data->Length = input->Length;
		data->Data = input->Data;
		*packets = input->Length / (2 * input->Channels);
		input->Length = 0;
		return 0;
	}

	private void Convert(byte[] pcm, int count, bool end, Mp4File file)
	{
		fixed (byte* source = pcm, target = this.packet)
		{
			var input = new Input { Data = source, Length = (uint)count, Channels = (uint)this.Channels, End = end ? 1 : 0 };
			while (true)
			{
				var output = new BufferList { Count = 1, Channels = (uint)this.Channels, Length = (uint)this.packet.Length, Data = target };
				PacketDescription description;
				uint packets = 1;
				int status = AudioConverterFillComplexBuffer(this.converter, &Supply, &input, &packets, &output, &description);
				if (packets > 0 && output.Length > 0)
				{
					file.WriteSound(this.packet.AsSpan(0, (int)output.Length).ToArray(), PacketLength);
				}

				if (status == NoMoreNow || (status == 0 && packets == 0))
				{
					return;
				}

				if (status != 0)
				{
					throw new InvalidOperationException($"AudioToolbox could not compress the sound (error {status}).");
				}
			}
		}
	}

	[DllImport(Framework)]
	private static extern int AudioConverterNew(Description* source, Description* target, IntPtr* converter);

	[DllImport(Framework)]
	private static extern int AudioConverterDispose(IntPtr converter);

	[DllImport(Framework)]
	private static extern int AudioConverterGetProperty(IntPtr converter, uint property, uint* length, void* value);

	[DllImport(Framework)]
	private static extern int AudioConverterSetProperty(IntPtr converter, uint property, uint length, void* value);

	[DllImport(Framework)]
	private static extern int AudioConverterFillComplexBuffer(IntPtr converter, delegate* unmanaged<IntPtr, uint*, BufferList*, void**, Input*, int> supply, Input* context, uint* packets, BufferList* output, PacketDescription* descriptions);

	/// <summary>AudioStreamBasicDescription.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct Description
	{
		public double SampleRate;
		public uint Format;
		public uint Flags;
		public uint BytesPerPacket;
		public uint FramesPerPacket;
		public uint BytesPerFrame;
		public uint Channels;
		public uint Bits;
		public uint Reserved;
	}

	/// <summary>AudioBufferList with one buffer.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct BufferList
	{
		public ulong Count;
		public uint Channels;
		public uint Length;
		public byte* Data;
	}

	/// <summary>AudioStreamPacketDescription.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct PacketDescription
	{
		public long Start;
		public uint Frames;
		public uint Length;
	}

	/// <summary>The block that the callback hands over.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct Input
	{
		public byte* Data;
		public uint Length;
		public uint Channels;
		public int End;
	}
}
#endif
