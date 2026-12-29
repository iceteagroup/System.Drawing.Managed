// Copyright (c) Ice Tea Group LLC.

#if !NETFRAMEWORK
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace System.Drawing.Video.Mp4;

/// <summary>H.264 with VideoToolbox, the encoder of macOS.</summary>
/// <remarks>Written from the Apple documentation of VTCompressionSession, CVPixelBuffer, CMSampleBuffer and CMBlockBuffer, and the article
/// "Encoding video for offline transcoding".</remarks>
internal sealed unsafe class VideoToolboxEncoder : VideoEncoder
{
	private const uint CodecH264 = 0x61766331; // 'avc1'
	private const uint Nv12VideoRange = 0x34323076; // '420v'

	private static readonly Lazy<Functions?> Library = new(Functions.Load, LazyThreadSafetyMode.ExecutionAndPublication);

	private readonly Functions functions;
	private readonly VideoSettings settings;
	private readonly ConcurrentQueue<H264Picture> ready = new();
	private GCHandle self;
	private IntPtr session;
	private volatile int failure;

	/// <summary>Initializes a new instance of the <see cref="VideoToolboxEncoder"/> class.</summary>
	/// <param name="settings">The settings.</param>
	public VideoToolboxEncoder(VideoSettings settings)
	{
		this.functions = Library.Value ?? throw new PlatformNotSupportedException("MP4 videos need VideoToolbox, the H.264 encoder of macOS, and it could not be loaded.");
		this.settings = settings;
		this.self = GCHandle.Alloc(this);
		try
		{
			IntPtr created;
			int status = this.functions.SessionCreate(IntPtr.Zero, settings.Width, settings.Height, CodecH264, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, &PictureReady, GCHandle.ToIntPtr(this.self), &created);
			if (status != 0)
			{
				throw new NotSupportedException($"The H.264 encoder of macOS does not write a video of {settings.Width} x {settings.Height} pixels (error {status}).");
			}

			this.session = created;
			this.Set("kVTCompressionPropertyKey_RealTime", this.functions.Constant("kCFBooleanFalse"));
			this.Set("kVTCompressionPropertyKey_AllowFrameReordering", this.functions.Constant("kCFBooleanFalse"));
			this.Set("kVTCompressionPropertyKey_ProfileLevel", this.functions.Constant("kVTProfileLevel_H264_High_AutoLevel"));
			this.Set("kVTCompressionPropertyKey_ColorPrimaries", this.functions.Constant("kCVImageBufferColorPrimaries_ITU_R_709_2"));
			this.Set("kVTCompressionPropertyKey_TransferFunction", this.functions.Constant("kCVImageBufferTransferFunction_ITU_R_709_2"));
			this.Set("kVTCompressionPropertyKey_YCbCrMatrix", this.functions.Constant("kCVImageBufferYCbCrMatrix_ITU_R_709_2"));
			this.SetNumber("kVTCompressionPropertyKey_MaxKeyFrameInterval", settings.KeyInterval);
			this.SetNumber("kVTCompressionPropertyKey_ExpectedFrameRate", settings.FramesPerSecond);
			if (this.SetNumber("kVTCompressionPropertyKey_Quality", settings.Quality / 100.0) != 0)
			{
				// An encoder without a quality takes a bit rate.
				this.SetNumber("kVTCompressionPropertyKey_AverageBitRate", settings.BitRate);
			}
		}
		catch
		{
			this.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public override bool Interleaved => true;

	/// <inheritdoc/>
	public override void Encode(byte[] picture, long time, int frames, Queue<H264Picture> output)
	{
		int width = this.settings.Width, height = this.settings.Height;
		IntPtr buffer;
		Check(this.functions.BufferCreate(IntPtr.Zero, (nuint)width, (nuint)height, Nv12VideoRange, IntPtr.Zero, &buffer), "create a picture");
		try
		{
			Check(this.functions.BufferLock(buffer, 0), "lock a picture");
			for (int plane = 0; plane < 2; plane++)
			{
				byte* target = this.functions.BufferPlane(buffer, (nuint)plane);
				long stride = (long)this.functions.BufferStride(buffer, (nuint)plane);
				int start = plane * width * height;
				for (int y = 0; y < height / (plane + 1); y++)
				{
					picture.AsSpan(start + (y * width), width).CopyTo(new Span<byte>(target + (y * stride), width));
				}
			}

			Check(this.functions.BufferUnlock(buffer, 0), "unlock a picture");
			var at = new Time(time * this.settings.Scale, (int)this.settings.Rate);
			var duration = new Time(frames * (long)this.settings.Scale, (int)this.settings.Rate);
			Check(this.functions.SessionEncode(this.session, buffer, at, duration, IntPtr.Zero, IntPtr.Zero, null), "compress a picture");
		}
		finally
		{
			this.functions.Release(buffer);
		}

		this.Take(output);
	}

	/// <inheritdoc/>
	public override void Finish(Queue<H264Picture> output)
	{
		Check(this.functions.SessionComplete(this.session, default), "compress the last pictures");
		this.Take(output);
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		if (this.session != IntPtr.Zero)
		{
			// No callback comes after this.
			this.functions.SessionInvalidate(this.session);
			this.functions.Release(this.session);
			this.session = IntPtr.Zero;
		}

		if (this.self.IsAllocated)
		{
			this.self.Free();
		}
	}

	private static void Check(int status, string action)
	{
		if (status != 0)
		{
			throw new InvalidOperationException($"VideoToolbox could not {action} (error {status}).");
		}
	}

	/// <summary>VTCompressionOutputCallback: called on a thread of VideoToolbox, in the order of the pictures.</summary>
	[UnmanagedCallersOnly]
	private static void PictureReady(IntPtr context, IntPtr frame, int status, uint flags, IntPtr sample)
	{
		if (GCHandle.FromIntPtr(context).Target is not VideoToolboxEncoder encoder)
		{
			return;
		}

		try
		{
			if (status != 0)
			{
				encoder.failure = status;
			}

			encoder.ready.Enqueue(status == 0 && sample != IntPtr.Zero ? encoder.Read(sample) : new H264Picture(Array.Empty<byte>(), false));
		}
		catch (Exception)
		{
			// An exception must not leave a callback.
			encoder.failure = -1;
		}
	}

	private H264Picture Read(IntPtr sample)
	{
		Functions f = this.functions;
		IntPtr format = f.SampleFormat(sample);
		nuint count = 1;
		for (nuint i = 0; i < count; i++)
		{
			byte* set;
			nuint length;
			int header;
			if (f.FormatParameterSet(format, i, &set, &length, &count, &header) != 0 || header != 4)
			{
				throw new InvalidDataException();
			}

			this.Parameters.Add(new ReadOnlySpan<byte>(set, (int)length));
		}

		IntPtr block = f.SampleData(sample);
		byte[] data = new byte[(int)f.BlockLength(block)];
		fixed (byte* p = data)
		{
			if (f.BlockCopy(block, 0, (nuint)data.Length, p) != 0)
			{
				throw new InvalidDataException();
			}
		}

		return new H264Picture(data, ParameterSets.IsKey(data));
	}

	private void Take(Queue<H264Picture> output)
	{
		if (this.failure != 0)
		{
			Check(this.failure, "compress a picture");
		}

		while (this.ready.TryDequeue(out H264Picture picture))
		{
			output.Enqueue(picture);
		}
	}

	private int Set(string key, IntPtr value)
	{
		IntPtr name = this.functions.Constant(key);
		return name == IntPtr.Zero || value == IntPtr.Zero ? -1 : this.functions.SessionSet(this.session, name, value);
	}

	private int SetNumber(string key, double value)
	{
		IntPtr number = this.functions.NumberCreate(IntPtr.Zero, 13 /* kCFNumberDoubleType */, &value);
		int status = this.Set(key, number);
		this.functions.Release(number);
		return status;
	}

	/// <summary>CMTime: a number of units, the units per second, whether it is valid, and an epoch.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private readonly struct Time
	{
		private readonly long value;
		private readonly int scale;
		private readonly uint flags;
		private readonly long epoch;

		public Time(long value, int scale)
		{
			this.value = value;
			this.scale = scale;
			this.flags = 1;
			this.epoch = 0;
		}
	}

	private sealed class Functions
	{
		private readonly IntPtr[] libraries;

		private Functions(IntPtr[] libraries)
		{
			this.libraries = libraries;
			this.Release = (delegate* unmanaged<IntPtr, void>)this.Export("CFRelease");
			this.NumberCreate = (delegate* unmanaged<IntPtr, nint, void*, IntPtr>)this.Export("CFNumberCreate");
			this.SessionCreate = (delegate* unmanaged<IntPtr, int, int, uint, IntPtr, IntPtr, IntPtr, delegate* unmanaged<IntPtr, IntPtr, int, uint, IntPtr, void>, IntPtr, IntPtr*, int>)this.Export("VTCompressionSessionCreate");
			this.SessionSet = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, int>)this.Export("VTSessionSetProperty");
			this.SessionEncode = (delegate* unmanaged<IntPtr, IntPtr, Time, Time, IntPtr, IntPtr, uint*, int>)this.Export("VTCompressionSessionEncodeFrame");
			this.SessionComplete = (delegate* unmanaged<IntPtr, Time, int>)this.Export("VTCompressionSessionCompleteFrames");
			this.SessionInvalidate = (delegate* unmanaged<IntPtr, void>)this.Export("VTCompressionSessionInvalidate");
			this.BufferCreate = (delegate* unmanaged<IntPtr, nuint, nuint, uint, IntPtr, IntPtr*, int>)this.Export("CVPixelBufferCreate");
			this.BufferLock = (delegate* unmanaged<IntPtr, ulong, int>)this.Export("CVPixelBufferLockBaseAddress");
			this.BufferUnlock = (delegate* unmanaged<IntPtr, ulong, int>)this.Export("CVPixelBufferUnlockBaseAddress");
			this.BufferPlane = (delegate* unmanaged<IntPtr, nuint, byte*>)this.Export("CVPixelBufferGetBaseAddressOfPlane");
			this.BufferStride = (delegate* unmanaged<IntPtr, nuint, nuint>)this.Export("CVPixelBufferGetBytesPerRowOfPlane");
			this.SampleFormat = (delegate* unmanaged<IntPtr, IntPtr>)this.Export("CMSampleBufferGetFormatDescription");
			this.SampleData = (delegate* unmanaged<IntPtr, IntPtr>)this.Export("CMSampleBufferGetDataBuffer");
			this.FormatParameterSet = (delegate* unmanaged<IntPtr, nuint, byte**, nuint*, nuint*, int*, int>)this.Export("CMVideoFormatDescriptionGetH264ParameterSetAtIndex");
			this.BlockLength = (delegate* unmanaged<IntPtr, nuint>)this.Export("CMBlockBufferGetDataLength");
			this.BlockCopy = (delegate* unmanaged<IntPtr, nuint, nuint, void*, int>)this.Export("CMBlockBufferCopyDataBytes");
		}

		public delegate* unmanaged<IntPtr, void> Release { get; }

		public delegate* unmanaged<IntPtr, nint, void*, IntPtr> NumberCreate { get; }

		public delegate* unmanaged<IntPtr, int, int, uint, IntPtr, IntPtr, IntPtr, delegate* unmanaged<IntPtr, IntPtr, int, uint, IntPtr, void>, IntPtr, IntPtr*, int> SessionCreate { get; }

		public delegate* unmanaged<IntPtr, IntPtr, IntPtr, int> SessionSet { get; }

		public delegate* unmanaged<IntPtr, IntPtr, Time, Time, IntPtr, IntPtr, uint*, int> SessionEncode { get; }

		public delegate* unmanaged<IntPtr, Time, int> SessionComplete { get; }

		public delegate* unmanaged<IntPtr, void> SessionInvalidate { get; }

		public delegate* unmanaged<IntPtr, nuint, nuint, uint, IntPtr, IntPtr*, int> BufferCreate { get; }

		public delegate* unmanaged<IntPtr, ulong, int> BufferLock { get; }

		public delegate* unmanaged<IntPtr, ulong, int> BufferUnlock { get; }

		public delegate* unmanaged<IntPtr, nuint, byte*> BufferPlane { get; }

		public delegate* unmanaged<IntPtr, nuint, nuint> BufferStride { get; }

		public delegate* unmanaged<IntPtr, IntPtr> SampleFormat { get; }

		public delegate* unmanaged<IntPtr, IntPtr> SampleData { get; }

		public delegate* unmanaged<IntPtr, nuint, byte**, nuint*, nuint*, int*, int> FormatParameterSet { get; }

		public delegate* unmanaged<IntPtr, nuint> BlockLength { get; }

		public delegate* unmanaged<IntPtr, nuint, nuint, void*, int> BlockCopy { get; }

		public static Functions? Load()
		{
			string[] names = { "CoreFoundation", "CoreMedia", "CoreVideo", "VideoToolbox" };
			var loaded = new IntPtr[names.Length];
			for (int i = 0; i < names.Length; i++)
			{
				if (!NativeLibrary.TryLoad($"/System/Library/Frameworks/{names[i]}.framework/{names[i]}", out loaded[i]))
				{
					return null;
				}
			}

			try
			{
				return new Functions(loaded);
			}
			catch (EntryPointNotFoundException)
			{
				return null;
			}
		}

		/// <summary>Reads a constant of the frameworks: a string or a Boolean object.</summary>
		public IntPtr Constant(string name)
		{
			foreach (IntPtr library in this.libraries)
			{
				if (NativeLibrary.TryGetExport(library, name, out IntPtr address))
				{
					return *(IntPtr*)address;
				}
			}

			return IntPtr.Zero;
		}

		private IntPtr Export(string name)
		{
			foreach (IntPtr library in this.libraries)
			{
				if (NativeLibrary.TryGetExport(library, name, out IntPtr address))
				{
					return address;
				}
			}

			throw new EntryPointNotFoundException(name);
		}
	}
}
#endif
