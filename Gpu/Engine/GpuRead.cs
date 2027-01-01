// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>
/// A copy of pixels on its way to memory. Waiting for it needs no device, so other threads can draw meanwhile; it keeps
/// the native objects it uses.
/// </summary>
internal sealed unsafe class GpuRead
{
	// The native code keeps the pointer: the delegate lives as long as the process.
	private static readonly MapCallback Mapped = OnMapped;

	// One of the waiting threads asks the library, which tells it about the copies of all of them.
	private static readonly object Asking = new();
	private static bool asked;
	private static int arrived;

	private readonly nint device;

	// Written by the callback; in native memory, because a lost device may run the callback late.
	private readonly int* state = (int*)Marshal.AllocHGlobal(sizeof(int));
	private ulong submission;
	private ulong used;
	private bool freed;

	/// <summary>Initializes a new instance of the <see cref="GpuRead"/> class that owns the buffer.</summary>
	public GpuRead(nint device, nint buffer, ulong size)
	{
		wgpuDeviceAddRef(device);
		this.device = device;
		this.Buffer = buffer;
		this.Size = size;
	}

	~GpuRead() => this.Free();

	/// <summary>Gets the buffer.</summary>
	public nint Buffer { get; }

	/// <summary>Gets the bytes of the buffer.</summary>
	public ulong Size { get; }

	/// <summary>Gets the bytes from one row to the next.</summary>
	public int Stride { get; private set; }

	/// <summary>Asks for the bytes of a buffer; <paramref name="state"/> changes when they are there.</summary>
	public static void Map(nint buffer, ulong size, int* state)
		=> wgpuBufferMapAsync(buffer, 1, 0, (nuint)size, new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(Mapped), User1 = (nint)state });

	/// <summary>Waits until a submission has ended and its result is mapped.</summary>
	/// <param name="device">The device.</param>
	/// <param name="submission">The submission.</param>
	/// <param name="state">What <see cref="Map"/> writes.</param>
	/// <param name="shared">Whether other threads use the device: the library keeps them from it while it waits.</param>
	/// <exception cref="GpuException">The device failed.</exception>
	public static void Wait(nint device, ulong submission, int* state, bool shared)
	{
		if (shared)
		{
			WaitTogether(device, state);
		}
		else
		{
			// A thread that sleeps wakes up too late for a frame: on Metal the library waits in steps of a whole millisecond,
			// and on Windows a frame took a millisecond longer. Ask without waiting for as long as a short job lasts.
			Ask(device, state, Stopwatch.Frequency / 100);
		}

		while (Volatile.Read(ref *state) == 0)
		{
			GpuDevice.ThrowIfFailed();
			_ = wgpuDevicePoll(device, 1, &submission);
		}

		GpuDevice.ThrowIfFailed();
	}

	/// <summary>Remembers the submission that copies the pixels, and asks for them.</summary>
	public void Start(ulong submission, ulong size, int stride)
	{
		this.submission = submission;
		this.used = size;
		this.Stride = stride;
		Volatile.Write(ref *this.state, 0);
		Map(this.Buffer, size, this.state);
	}

	/// <summary>Waits for the pixels, which stay until the buffer is returned.</summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public byte* Wait(bool shared)
	{
		Wait(this.device, this.submission, this.state, shared);
		byte* pixels = (byte*)wgpuBufferGetConstMappedRange(this.Buffer, 0, (nuint)this.used);
		return pixels != null ? pixels : throw new GpuException("the result could not be read.");
	}

	/// <summary>Ends the access to the pixels.</summary>
	public void End() => wgpuBufferUnmap(this.Buffer);

	/// <summary>Frees the memory.</summary>
	public void Free()
	{
		if (!this.freed)
		{
			this.freed = true;
			wgpuBufferRelease(this.Buffer);
			wgpuDeviceRelease(this.device);
			GC.SuppressFinalize(this);
		}
	}

	/// <summary>Waits while one of the waiting threads asks for all of them.</summary>
	private static void WaitTogether(nint device, int* state)
	{
		lock (Asking)
		{
			while (asked)
			{
				if (Volatile.Read(ref *state) != 0)
				{
					return;
				}

				Monitor.Wait(Asking);
			}

			asked = true;
		}

		try
		{
			Ask(device, state, Stopwatch.Frequency);
		}
		finally
		{
			lock (Asking)
			{
				asked = false;
				Monitor.PulseAll(Asking);
			}
		}
	}

	/// <summary>Asks the library for the pixels again and again, up to a time.</summary>
	private static void Ask(nint device, int* state, long ticks)
	{
		long end = Stopwatch.GetTimestamp() + ticks;
		int before = Volatile.Read(ref arrived);
		while (Volatile.Read(ref *state) == 0 && Stopwatch.GetTimestamp() < end)
		{
			_ = wgpuDevicePoll(device, 0, null);
			GpuDevice.ThrowIfFailed();
			int now = Volatile.Read(ref arrived);
			if (now != before)
			{
				before = now;
				lock (Asking)
				{
					Monitor.PulseAll(Asking);
				}
			}

			Thread.SpinWait(20);
			_ = Thread.Yield();
		}
	}

	private static void OnMapped(int status, StringView message, nint user1, nint user2)
	{
		if (status != 1)
		{
			GpuDevice.Failed(message.ToString());
		}

		Volatile.Write(ref *(int*)user1, status);
		Interlocked.Increment(ref arrived);
	}
}
