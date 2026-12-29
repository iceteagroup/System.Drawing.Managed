// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Video.Mp4;

/// <summary>
/// A Media Foundation transform of Windows: an encoder that takes samples and returns samples.
/// </summary>
/// <remarks>
/// <para>Written from the Microsoft documentation "Basic MFT Processing Model", IMFTransform, IMFAttributes, IMFSample,
/// IMFMediaBuffer and ICodecAPI. COM is called through its vtables (no COM interop types), so it also works trimmed and on .NET
/// Framework.</para>
/// <para>A transform is used from the thread that created it.</para>
/// </remarks>
internal sealed unsafe class MediaFoundation : IDisposable
{
	private const int Version = 0x00020070;
	private const int StartupLite = 1;
	private const int NeedMoreInput = unchecked((int)0xC00D6D72);
	private const int StreamChange = unchecked((int)0xC00D6D61);
	private const int NotAccepting = unchecked((int)0xC00D36B5);
	private const int ProvidesSamples = 0x100;
	private const int MessageDrain = 1;
	private const int MessageBeginStreaming = 0x10000000;
	private const int MessageStartOfStream = 0x10000003;
	private const int MessageEndOfStream = 0x10000002;

	private static readonly Guid IidTransform = new("bf94c121-5b05-4e6f-8000-ba598961414d");
	private static readonly Guid IidCodecApi = new("901db4c7-31ce-41a2-85dc-8fa0bf41b8da");

	private readonly bool uninitialize;
	private readonly bool started;
	private IntPtr transform;
	private uint outputLength;
	private bool providesSamples;
	private byte[] data = Array.Empty<byte>();

	/// <summary>Initializes a new instance of the <see cref="MediaFoundation"/> class.</summary>
	/// <param name="clsid">The class of the transform.</param>
	/// <exception cref="PlatformNotSupportedException">Windows does not have it.</exception>
	public MediaFoundation(Guid clsid)
	{
		this.uninitialize = CoInitializeEx(IntPtr.Zero, 0) >= 0;
		try
		{
			int hr = MFStartup(Version, StartupLite);
			this.started = hr >= 0;
			IntPtr instance = IntPtr.Zero;
			Guid iid = IidTransform;
			if (hr >= 0)
			{
				hr = CoCreateInstance(&clsid, IntPtr.Zero, 1 /* CLSCTX_INPROC_SERVER */, &iid, &instance);
			}

			if (hr < 0)
			{
				throw Missing(hr);
			}

			this.transform = instance;
		}
		catch (DllNotFoundException)
		{
			this.Dispose();
			throw Missing(unchecked((int)0x8007007E));
		}
		catch
		{
			this.Dispose();
			throw;
		}
	}

	/// <summary>Takes a packet that the transform returned.</summary>
	/// <param name="packet">The bytes.</param>
	public delegate void PacketHandler(ReadOnlySpan<byte> packet);

	/// <summary>Creates a media type.</summary>
	/// <param name="major">The major type.</param>
	/// <param name="subtype">The subtype.</param>
	/// <returns>The type, released with <see cref="Release"/>.</returns>
	public static IntPtr CreateType(Guid major, Guid subtype)
	{
		IntPtr type;
		Check(MFCreateMediaType(&type), "create a media type");
		SetGuid(type, new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), major);
		SetGuid(type, new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), subtype);
		return type;
	}

	/// <summary>Sets a number of a media type (IMFAttributes::SetUINT32).</summary>
	/// <param name="type">The type.</param>
	/// <param name="key">The attribute.</param>
	/// <param name="value">The value.</param>
	public static void Set(IntPtr type, Guid key, uint value) =>
		Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Method(type, 21))(type, &key, value), "set an attribute");

	/// <summary>Sets a pair of numbers of a media type (IMFAttributes::SetUINT64).</summary>
	/// <param name="type">The type.</param>
	/// <param name="key">The attribute.</param>
	/// <param name="first">The high half.</param>
	/// <param name="second">The low half.</param>
	public static void Set(IntPtr type, Guid key, uint first, uint second) =>
		Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Method(type, 22))(type, &key, ((ulong)first << 32) | second), "set an attribute");

	/// <summary>Releases a COM object.</summary>
	/// <param name="instance">The object, or zero.</param>
	public static void Release(IntPtr instance)
	{
		if (instance != IntPtr.Zero)
		{
			((delegate* unmanaged[Stdcall]<IntPtr, uint>)Method(instance, 2))(instance);
		}
	}

	/// <summary>Sets a property of the encoder (ICodecAPI::SetValue).</summary>
	/// <param name="property">The property.</param>
	/// <param name="value">The value.</param>
	/// <returns>Whether the encoder took it.</returns>
	public bool SetProperty(Guid property, uint value) => this.SetProperty(property, 19 /* VT_UI4 */, value);

	/// <summary>Sets a property of the encoder that is a 64-bit number.</summary>
	/// <param name="property">The property.</param>
	/// <param name="value">The value.</param>
	/// <returns>Whether the encoder took it.</returns>
	public bool SetWideProperty(Guid property, ulong value) => this.SetProperty(property, 21 /* VT_UI8 */, value);

	private bool SetProperty(Guid property, int type, ulong value)
	{
		IntPtr codec = IntPtr.Zero;
		Guid iid = IidCodecApi;
		if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Method(this.transform, 0))(this.transform, &iid, &codec) < 0)
		{
			return false;
		}

		// A VARIANT: its type and its value.
		long* variant = stackalloc long[3];
		variant[0] = type;
		variant[1] = (long)value;
		variant[2] = 0;
		int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, void*, int>)Method(codec, 9))(codec, &property, variant);
		Release(codec);
		return hr >= 0;
	}

	/// <summary>Sets the types of the transform and starts it.</summary>
	/// <param name="output">The type of its output.</param>
	/// <param name="input">The type of its input.</param>
	/// <returns>The error, or a number that is not negative.</returns>
	public int Start(IntPtr output, IntPtr input)
	{
		int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Method(this.transform, 16))(this.transform, 0, output, 0);
		if (hr >= 0)
		{
			hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Method(this.transform, 15))(this.transform, 0, input, 0);
		}

		if (hr >= 0)
		{
			this.ReadOutputInfo();
			this.Message(MessageBeginStreaming);
			this.Message(MessageStartOfStream);
		}

		return hr;
	}

	/// <summary>Gives the transform a sample, and takes what is ready.</summary>
	/// <param name="input">The buffer.</param>
	/// <param name="length">The number of bytes in it.</param>
	/// <param name="time">The time in units of 100 nanoseconds.</param>
	/// <param name="duration">The duration in the same units.</param>
	/// <param name="packets">Called for each packet.</param>
	public void Process(byte[] input, int length, long time, long duration, PacketHandler packets)
	{
		IntPtr sample = CreateSample(length);
		try
		{
			IntPtr buffer;
			Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Method(sample, 40))(sample, 0, &buffer), "read a sample");
			try
			{
				byte* pointer;
				Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &pointer, null, null), "lock a buffer");
				input.AsSpan(0, length).CopyTo(new Span<byte>(pointer, length));
				Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Method(buffer, 4))(buffer), "unlock a buffer");
				Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Method(buffer, 6))(buffer, (uint)length), "set the length of a buffer");
			}
			finally
			{
				Release(buffer);
			}

			Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Method(sample, 36))(sample, time), "set a time");
			Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Method(sample, 38))(sample, duration), "set a duration");
			int hr = this.Input(sample);
			if (hr == NotAccepting)
			{
				this.Take(packets);
				hr = this.Input(sample);
			}

			Check(hr, "compress");
		}
		finally
		{
			Release(sample);
		}

		this.Take(packets);
	}

	/// <summary>Takes the packets still held by the transform.</summary>
	/// <param name="packets">Called for each packet.</param>
	public void Drain(PacketHandler packets)
	{
		this.Message(MessageEndOfStream);
		this.Message(MessageDrain);
		this.Take(packets);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Release(this.transform);
		this.transform = IntPtr.Zero;
		if (this.started)
		{
			MFShutdown();
		}

		if (this.uninitialize)
		{
			CoUninitialize();
		}
	}

	private static PlatformNotSupportedException Missing(int hr) => new(
		$"This Windows has no H.264 encoder (HRESULT 0x{hr:X8}), which MP4 videos need. An N edition of Windows gets it with the Media Feature Pack, in the optional features of the settings. AVI videos can be written without it.");

	private static void Check(int hr, string action)
	{
		if (hr < 0)
		{
			throw new InvalidOperationException($"Media Foundation could not {action} (HRESULT 0x{hr:X8}).");
		}
	}

	private static IntPtr Method(IntPtr instance, int index) => (*(IntPtr**)instance)[index];

	private static void SetGuid(IntPtr type, Guid key, Guid value) =>
		Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Method(type, 24))(type, &key, &value), "set an attribute");

	private static IntPtr CreateSample(int length)
	{
		IntPtr sample, buffer;
		Check(MFCreateSample(&sample), "create a sample");
		int hr = MFCreateMemoryBuffer((uint)length, &buffer);
		if (hr >= 0)
		{
			hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Method(sample, 42))(sample, buffer);
			Release(buffer);
		}

		if (hr < 0)
		{
			Release(sample);
			Check(hr, "create a buffer");
		}

		return sample;
	}

	private int Input(IntPtr sample) =>
		((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Method(this.transform, 24))(this.transform, 0, sample, 0);

	private void Message(int message) =>
		Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, int>)Method(this.transform, 23))(this.transform, message, IntPtr.Zero), "start or end");

	private void ReadOutputInfo()
	{
		// MFT_OUTPUT_STREAM_INFO: flags, length and alignment.
		uint* info = stackalloc uint[3];
		Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint*, int>)Method(this.transform, 7))(this.transform, 0, info), "read the output");
		this.providesSamples = (info[0] & ProvidesSamples) != 0;
		this.outputLength = Math.Max(info[1], 1024);
	}

	private void Take(PacketHandler packets)
	{
		while (true)
		{
			OutputBuffer output = default;
			output.Sample = this.providesSamples ? IntPtr.Zero : CreateSample((int)this.outputLength);
			try
			{
				uint status;
				int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, OutputBuffer*, uint*, int>)Method(this.transform, 25))(this.transform, 0, 1, &output, &status);
				if (hr == NeedMoreInput)
				{
					return;
				}

				if (hr == StreamChange)
				{
					// The encoder offers a new output type, such as one with its sequence header: take it.
					IntPtr type;
					Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)Method(this.transform, 14))(this.transform, 0, 0, &type), "read the new output type");
					hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Method(this.transform, 16))(this.transform, 0, type, 0);
					Release(type);
					Check(hr, "change the output type");
					this.ReadOutputInfo();
					continue;
				}

				Check(hr, "compress");
				this.Read(output.Sample, packets);
			}
			finally
			{
				Release(output.Sample);
				Release(output.Events);
			}
		}
	}

	private void Read(IntPtr sample, PacketHandler packets)
	{
		if (sample == IntPtr.Zero)
		{
			return;
		}

		IntPtr buffer;
		Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Method(sample, 41))(sample, &buffer), "read a sample");
		try
		{
			byte* pointer;
			uint length;
			Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &pointer, null, &length), "lock a buffer");
			if (this.data.Length < length)
			{
				this.data = new byte[length * 2];
			}

			new ReadOnlySpan<byte>(pointer, (int)length).CopyTo(this.data);
			Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Method(buffer, 4))(buffer), "unlock a buffer");
			packets(this.data.AsSpan(0, (int)length));
		}
		finally
		{
			Release(buffer);
		}
	}

	[DllImport("ole32.dll")]
	private static extern int CoInitializeEx(IntPtr reserved, int coInit);

	[DllImport("ole32.dll")]
	private static extern void CoUninitialize();

	[DllImport("ole32.dll")]
	private static extern int CoCreateInstance(Guid* clsid, IntPtr outer, int context, Guid* iid, IntPtr* instance);

	[DllImport("mfplat.dll")]
	private static extern int MFStartup(int version, int flags);

	[DllImport("mfplat.dll")]
	private static extern int MFShutdown();

	[DllImport("mfplat.dll")]
	private static extern int MFCreateMediaType(IntPtr* type);

	[DllImport("mfplat.dll")]
	private static extern int MFCreateSample(IntPtr* sample);

	[DllImport("mfplat.dll")]
	private static extern int MFCreateMemoryBuffer(uint length, IntPtr* buffer);

	/// <summary>MFT_OUTPUT_DATA_BUFFER.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct OutputBuffer
	{
		public uint Stream;
		public IntPtr Sample;
		public uint Status;
		public IntPtr Events;
	}
}
