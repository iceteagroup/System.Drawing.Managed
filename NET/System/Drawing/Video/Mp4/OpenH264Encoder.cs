// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace System.Drawing.Video.Mp4;

/// <summary>
/// H.264 with OpenH264 by Cisco on Linux and FreeBSD, loaded at run time if the user has installed it. SDM never contains or
/// downloads it.
/// </summary>
/// <remarks>Written from the documentation of its interface: the pages "ISVCEncoder", "TypesAndStructures" and "UsageExampleForEncoder" of
/// the project, and the reference of its C interface at docs.rs (openh264-sys2). Only fields that are the same in every
/// version 2 are set; the length of the layer records, which version 2.6 changed, is found from the first picture.</remarks>
internal sealed unsafe class OpenH264Encoder : VideoEncoder
{
	private const int CameraVideoRealTime = 0;
	private const int RateControlOff = -1;
	private const int FormatI420 = 23;
	private const int OptionDataFormat = 0;
	private const int OptionTraceLevel = 25;
	private const int ProfileHigh = 100;
	private const int MaxLayers = 128;

	/// <summary>The offsets in SEncParamExt, whose spatial layers have <see cref="LayerSize"/> bytes each.</summary>
	private const int UsageType = 0;
	private const int PictureWidth = 4;
	private const int PictureHeight = 8;
	private const int TargetBitrate = 12;
	private const int RateControlMode = 16;
	private const int MaxFrameRate = 20;
	private const int TemporalLayers = 24;
	private const int SpatialLayers = 28;
	private const int FirstLayer = 32;
	private const int LayerSize = 200;
	private const int AfterLayers = FirstLayer + (4 * LayerSize);
	private const int Complexity = AfterLayers;
	private const int IntraPeriod = AfterLayers + 4;
	private const int ParameterSetStrategy = AfterLayers + 12;
	private const int EntropyCoding = AfterLayers + 24;
	private const int FrameSkip = AfterLayers + 28;
	private const int BackgroundDetection = AfterLayers + 77;

	private static readonly Lazy<Functions?> Library = new(Functions.Load, LazyThreadSafetyMode.ExecutionAndPublication);

	private readonly Functions functions;
	private readonly VideoSettings settings;
	private readonly byte[] information = new byte[1 << 14];
	private readonly byte[] source = new byte[128];
	private IntPtr encoder;
	private int recordSize;
	private bool initialized;
	private byte[] stream = Array.Empty<byte>();

	/// <summary>Initializes a new instance of the <see cref="OpenH264Encoder"/> class.</summary>
	/// <param name="settings">The settings.</param>
	public OpenH264Encoder(VideoSettings settings)
	{
		this.functions = Library.Value ?? throw new PlatformNotSupportedException(
			"MP4 videos need an H.264 encoder. On Linux install OpenH264 (package libopenh264-7, libopenh264-8 or openh264). AVI videos can be written without it.");
		this.settings = settings;
		IntPtr instance;
		if (this.functions.Create(&instance) != 0 || instance == IntPtr.Zero)
		{
			throw new PlatformNotSupportedException("OpenH264 is installed and could not be started.");
		}

		this.encoder = instance;
		try
		{
			this.Initialize();
		}
		catch
		{
			this.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public override bool Interleaved => false;

	/// <inheritdoc/>
	public override void Encode(byte[] picture, long time, int frames, Queue<H264Picture> output)
	{
		int width = this.settings.Width, height = this.settings.Height;
		fixed (byte* data = picture, picture0 = this.source, info = this.information)
		{
			// SSourcePicture: the format, four strides, four planes, the size, and the time in milliseconds.
			new Span<byte>(picture0, this.source.Length).Clear();
			int* numbers = (int*)picture0;
			numbers[0] = FormatI420;
			numbers[1] = width;
			numbers[2] = numbers[3] = width / 2;
			int planes = IntPtr.Size == 8 ? 24 : 20;
			byte** plane = (byte**)(picture0 + planes);
			plane[0] = data;
			plane[1] = data + (width * (long)height);
			plane[2] = plane[1] + (width * (long)height / 4);
			int* size = (int*)(picture0 + planes + (4 * IntPtr.Size));
			size[0] = width;
			size[1] = height;
			*(long*)(size + 2) = (long)(time * 1000.0 * this.settings.Scale / this.settings.Rate);

			new Span<byte>(info, this.information.Length).Clear();
			int result = ((delegate* unmanaged<IntPtr, void*, void*, int>)this.Method(4))(this.encoder, picture0, info);
			if (result != 0)
			{
				throw new InvalidOperationException($"OpenH264 could not compress a picture (error {result}).");
			}

			output.Enqueue(this.Read(info));
		}
	}

	/// <inheritdoc/>
	public override void Finish(Queue<H264Picture> output)
	{
		// Every picture comes out of the call it goes in with.
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		if (this.encoder != IntPtr.Zero)
		{
			if (this.initialized)
			{
				((delegate* unmanaged<IntPtr, int>)this.Method(3))(this.encoder);
			}

			this.functions.Destroy(this.encoder);
			this.encoder = IntPtr.Zero;
		}
	}

	private IntPtr Method(int index) => (*(IntPtr**)this.encoder)[index];

	private void Initialize()
	{
		int level = 0;
		((delegate* unmanaged<IntPtr, int, void*, int>)this.Method(7))(this.encoder, OptionTraceLevel, &level);

		byte[] parameters = new byte[4096];
		fixed (byte* p = parameters)
		{
			if (((delegate* unmanaged<IntPtr, void*, int>)this.Method(2))(this.encoder, p) != 0 || *(int*)(p + SpatialLayers) != 1)
			{
				throw new PlatformNotSupportedException("This version of OpenH264 is not supported.");
			}

			*(int*)(p + UsageType) = CameraVideoRealTime;
			*(int*)(p + PictureWidth) = this.settings.Width;
			*(int*)(p + PictureHeight) = this.settings.Height;
			*(int*)(p + TargetBitrate) = this.settings.BitRate;
			*(int*)(p + RateControlMode) = RateControlOff;
			*(float*)(p + MaxFrameRate) = (float)Math.Min(this.settings.FramesPerSecond, 60);
			*(int*)(p + TemporalLayers) = 1;
			*(uint*)(p + IntraPeriod) = (uint)this.settings.KeyInterval;
			*(int*)(p + ParameterSetStrategy) = 0;
			*(int*)(p + EntropyCoding) = 1;
			p[FrameSkip] = 0;

			// A picture that moves over a still background leaves dots behind with the detection on.
			p[BackgroundDetection] = 0;
			*(int*)(p + Complexity) = 2;

			// SSpatialLayerConfig: the size, the rate, the bit rate, the profile (High, with CABAC), and the quantizer.
			byte* layer = p + FirstLayer;
			*(int*)layer = this.settings.Width;
			*(int*)(layer + 4) = this.settings.Height;
			*(float*)(layer + 8) = (float)Math.Min(this.settings.FramesPerSecond, 60);
			*(int*)(layer + 12) = this.settings.BitRate;
			*(int*)(layer + 20) = ProfileHigh;
			*(int*)(layer + 28) = Quantizer(this.settings.Quality);

			// The colors: a video signal type (5: not a television standard) with BT.709 primaries, transfer and matrix.
			new ReadOnlySpan<byte>(new byte[] { 1, 5, 0, 1, 1, 1, 1 }).CopyTo(new Span<byte>(layer + 184, 7));
			int result = ((delegate* unmanaged<IntPtr, void*, int>)this.Method(1))(this.encoder, p);
			if (result != 0)
			{
				throw new NotSupportedException($"OpenH264 does not write a video of {this.settings.Width} x {this.settings.Height} pixels (error {result}).");
			}
		}

		this.initialized = true;
		int format = FormatI420;
		((delegate* unmanaged<IntPtr, int, void*, int>)this.Method(7))(this.encoder, OptionDataFormat, &format);
	}

	/// <summary>The quantizer for a quality: 15 for 100, 20 for 85 and 51 for the lowest.</summary>
	private static int Quantizer(int quality) => (int)Math.Round(51 - (quality * 0.36));

	/// <summary>
	/// Reads SFrameBSInfo: the number of layers, 128 records of a layer, the type of the picture and its length in bytes.
	/// A record has 40 bytes in versions up to 2.5 and 56 with the three numbers that 2.6 added (on 64-bit systems).
	/// </summary>
	private H264Picture Read(byte* info)
	{
		if (this.recordSize == 0)
		{
			// The first picture always has data: its length is where the records end.
			int shorter = IntPtr.Size == 8 ? 40 : 28, longer = IntPtr.Size == 8 ? 56 : 40;
			this.recordSize = FrameLength(info, shorter) > 0 ? shorter : FrameLength(info, longer) > 0 ? longer
				: throw new PlatformNotSupportedException("This version of OpenH264 is not supported.");
		}

		int layers = *(int*)info, total = FrameLength(info, this.recordSize), filled = 0;
		if (layers < 0 || layers > MaxLayers || total < 0)
		{
			throw new InvalidOperationException("OpenH264 returned a picture that is not valid.");
		}

		if (this.stream.Length < total)
		{
			this.stream = new byte[total * 2];
		}

		for (int i = 0; i < layers; i++)
		{
			byte* record = info + IntPtr.Size + (i * this.recordSize);
			int units = *(int*)(record + 16);
			int* lengths = *(int**)(record + (IntPtr.Size == 8 ? 24 : 20));
			byte* data = *(byte**)(record + (IntPtr.Size == 8 ? 32 : 24));
			int length = 0;
			for (int unit = 0; unit < units; unit++)
			{
				length += lengths[unit];
			}

			if (length < 0 || length > total - filled)
			{
				throw new InvalidOperationException("OpenH264 returned a picture that is not valid.");
			}

			new ReadOnlySpan<byte>(data, length).CopyTo(this.stream.AsSpan(filled));
			filled += length;
		}

		return this.Parameters.FromByteStream(this.stream.AsSpan(0, filled));
	}

	private static int FrameLength(byte* info, int record) => *(int*)(info + IntPtr.Size + (MaxLayers * record) + 4);

	private sealed class Functions
	{
		private Functions(IntPtr library)
		{
			this.Create = (delegate* unmanaged<IntPtr*, int>)NativeLibrary.GetExport(library, "WelsCreateSVCEncoder");
			this.Destroy = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(library, "WelsDestroySVCEncoder");
			this.Version = (delegate* unmanaged<uint*, void>)NativeLibrary.GetExport(library, "WelsGetCodecVersionEx");
		}

		public delegate* unmanaged<IntPtr*, int> Create { get; }

		public delegate* unmanaged<IntPtr, void> Destroy { get; }

		public delegate* unmanaged<uint*, void> Version { get; }

		public static Functions? Load()
		{
			uint* version = stackalloc uint[4];
			foreach (string name in new[] { "libopenh264.so.8", "libopenh264.so.7", "libopenh264.so.6", "libopenh264.so" })
			{
				if (NativeLibrary.TryLoad(name, out IntPtr library))
				{
					try
					{
						var functions = new Functions(library);
						functions.Version(version);
						if (version[0] == 2)
						{
							return functions;
						}
					}
					catch (EntryPointNotFoundException)
					{
						// Another library of this name.
					}
				}
			}

			return null;
		}
	}
}
#endif
