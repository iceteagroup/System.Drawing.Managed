// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>H.264 with the encoder of Windows.</summary>
/// <remarks>Written from the Microsoft documentation "H.264 Video Encoder": the attributes of its types, and its properties for a
/// fixed quality.</remarks>
internal sealed class MediaFoundationVideoEncoder : VideoEncoder
{
	private static readonly Guid Encoder = new("6ca50344-051a-4ded-9779-a43305165e35");
	private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
	private static readonly Guid H264 = new("34363248-0000-0010-8000-00aa00389b71");
	private static readonly Guid Nv12 = new("3231564e-0000-0010-8000-00aa00389b71");
	private static readonly Guid AverageBitRate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
	private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
	private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
	private static readonly Guid Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
	private static readonly Guid Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
	private static readonly Guid Matrix = new("3e23d450-2c75-4d25-a00e-b91670d12327");
	private static readonly Guid Primaries = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935");
	private static readonly Guid Transfer = new("5fb0fce9-be5c-4935-a811-ec838f8eed93");
	private static readonly Guid NominalRange = new("c21b8ee5-b956-4071-8daf-325edf5cab11");
	private static readonly Guid RateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
	private static readonly Guid Quality = new("fcbf57a3-7ea5-4b0c-9644-69b40c39c391");
	private static readonly Guid EncodeQuantizer = new("2cb5696b-23fb-4ce1-a0f9-ef5b90fd55ca");
	private static readonly Guid KeyInterval = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");
	private static readonly Guid BetweenPictures = new("8d390aac-dc5c-4200-b57f-814d04babab2");

	private readonly MediaFoundation transform;
	private readonly VideoSettings settings;

	/// <summary>Initializes a new instance of the <see cref="MediaFoundationVideoEncoder"/> class.</summary>
	/// <param name="settings">The settings.</param>
	public MediaFoundationVideoEncoder(VideoSettings settings)
	{
		this.settings = settings;
		this.transform = new MediaFoundation(Encoder);
		IntPtr output = IntPtr.Zero, input = IntPtr.Zero;
		try
		{
			// Quality, not a bit rate: eAVEncCommonRateControlMode_Quality.
			this.transform.SetProperty(RateControlMode, 3);
			// The quantizer is the same one as for OpenH264. It is set alone: Windows accepts it beside a quality and then uses the
			// quality. Before Windows 8 there is only the quality.
			if (!this.transform.SetWideProperty(EncodeQuantizer, (ulong)settings.Quantizer))
			{
				this.transform.SetProperty(Quality, (uint)settings.Quality);
			}

			this.transform.SetProperty(BetweenPictures, 0);
			this.transform.SetProperty(KeyInterval, (uint)settings.KeyInterval);

			output = MediaFoundation.CreateType(Video, H264);
			MediaFoundation.Set(output, AverageBitRate, (uint)settings.BitRate);
			MediaFoundation.Set(output, Profile, 100);
			this.Describe(output);
			input = MediaFoundation.CreateType(Video, Nv12);
			this.Describe(input);
			int hr = this.transform.Start(output, input);
			if (hr < 0)
			{
				throw new NotSupportedException($"The H.264 encoder of Windows does not write a video of {settings.Width} x {settings.Height} pixels at {settings.FramesPerSecond} frames per second (HRESULT 0x{hr:X8}).");
			}
		}
		catch
		{
			this.transform.Dispose();
			throw;
		}
		finally
		{
			MediaFoundation.Release(output);
			MediaFoundation.Release(input);
		}
	}

	/// <inheritdoc/>
	public override bool Interleaved => true;

	/// <inheritdoc/>
	public override void Encode(byte[] picture, long time, int frames, Queue<H264Picture> output)
	{
		long start = this.Time(time);
		this.transform.Process(picture, YuvPicture.Length(this.settings.Width, this.settings.Height), start, this.Time(time + frames) - start, packet => this.Add(packet, output));
	}

	/// <inheritdoc/>
	public override void Finish(Queue<H264Picture> output) => this.transform.Drain(packet => this.Add(packet, output));

	/// <inheritdoc/>
	public override void Dispose() => this.transform.Dispose();

	private long Time(long frames) => (long)Math.Round(frames * 10000000m * this.settings.Scale / this.settings.Rate);

	private void Add(ReadOnlySpan<byte> packet, Queue<H264Picture> output) => output.Enqueue(this.Parameters.FromByteStream(packet));

	private void Describe(IntPtr type)
	{
		MediaFoundation.Set(type, FrameSize, (uint)this.settings.Width, (uint)this.settings.Height);
		MediaFoundation.Set(type, FrameRate, this.settings.Rate, this.settings.Scale);
		MediaFoundation.Set(type, Interlace, 2);

		// BT.709 (MFVideoTransferMatrix_BT709, MFVideoPrimaries_BT709, MFVideoTransFunc_709) and luma from 16 to 235.
		MediaFoundation.Set(type, Matrix, 1);
		MediaFoundation.Set(type, Primaries, 2);
		MediaFoundation.Set(type, Transfer, 5);
		MediaFoundation.Set(type, NominalRange, 2);
	}
}
