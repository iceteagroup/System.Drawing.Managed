// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>
/// One device with its compute pipelines and the buffers of its operations. One operation at a time uses it
/// (<see cref="GpuEngine"/>).
/// </summary>
internal sealed unsafe partial class GpuDevice
{
	// Buffers no operation used for this long are released: those of a 4K blur take about 170 MB.
	private const int IdleMilliseconds = 10_000;

	// The native code keeps the pointers: the delegates live as long as the process.
	private static readonly ObjectCallback ObjectReceived = OnObject;
	private static readonly ErrorCallback ErrorReported = OnError;
	private static readonly MapCallback BufferMapped = OnMapped;

	// One for the process: every further one would load and start the graphics driver again.
	private static nint instance;

	private static string? error;

	private readonly nint device;
	private readonly nint queue;
	private readonly Limits limits;
	private readonly Dictionary<string, (nint Pipeline, nint Layout)> pipelines = new();
	private nint adapter;
	private readonly Dictionary<string, (nint Handle, ulong Size)> buffers = new();
	private readonly List<nint> groups = new();
	private readonly Timer trimmer;

	// Written by the map callback; in native memory, because a lost device may run the callback late.
	private readonly int* mapped = (int*)Marshal.AllocHGlobal(sizeof(int));
	private nint encoder;
	private bool released;

	private GpuDevice(nint device, string description, Limits limits)
	{
		this.device = device;
		this.queue = wgpuDeviceGetQueue(device);
		this.Description = description;
		this.limits = limits;
		this.trimmer = new Timer(static state => ((GpuDevice)state!).Trim(), this, Timeout.Infinite, Timeout.Infinite);
	}

	/// <summary>Gets the name of the GPU and the graphics API.</summary>
	public string Description { get; }

	/// <summary>Gets the name, the driver and the ids of the GPU, separated by tabs.</summary>
	public string Identity { get; private set; } = string.Empty;

	/// <summary>Opens the fastest GPU of the system.</summary>
	/// <param name="allowSoftware">Whether a software implementation is good enough (tests).</param>
	/// <exception cref="GpuException">There is none.</exception>
	public static GpuDevice Create(bool allowSoftware)
	{
		(int backend, ulong instanceBackend, string api) = Backend();
		NativeLibraryLoader.Load();
		error = null;
		if (instance == 0)
		{
			// Only the API used: by default wgpu starts all of them, OpenGL with a hidden window too.
			// wgpu aborts the process unless the structure is aligned to 8 bytes, which locals are not in 32 bit.
			byte* memory = stackalloc byte[sizeof(InstanceExtras) + 8];
			InstanceExtras* extras = (InstanceExtras*)(((nuint)memory + 7) & ~(nuint)7);
			*extras = new InstanceExtras { SType = 0x00030004, Backends = instanceBackend, Dx12Swapchain = SwapchainFromVisual };
			InstanceDescriptor settings = new() { Next = extras };
			instance = wgpuCreateInstance(&settings);
			if (instance == 0)
			{
				throw new GpuException($"{api} cannot be started.");
			}
		}

		nint adapter = 0;
		AdapterOptions options = new() { PowerPreference = 2, Backend = backend };
		wgpuInstanceRequestAdapter(instance, &options, new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(ObjectReceived), User1 = (nint)(&adapter) });
		wgpuInstanceProcessEvents(instance);
		if (adapter == 0)
		{
			throw new GpuException($"no GPU with {api}.");
		}

		try
		{
			return Open(adapter, api, allowSoftware);
		}
		catch
		{
			wgpuAdapterRelease(adapter);
			throw;
		}
	}

	private static GpuDevice Open(nint adapter, string api, bool allowSoftware)
	{
		AdapterInfo info;
		_ = wgpuAdapterGetInfo(adapter, &info);
		string name = info.Device.ToString();
		if (info.Type == 3 && !allowSoftware)
		{
			throw new GpuException($"{name} is a software renderer, not a GPU.");
		}

		Limits limits;
		_ = wgpuAdapterGetLimits(adapter, &limits);
		limits.Next = 0;
		DeviceDescriptor descriptor = new() { Limits = &limits };
		nint onError = Marshal.GetFunctionPointerForDelegate(ErrorReported);
		descriptor.Lost = new CallbackInfo { Mode = 3, Callback = onError };
		descriptor.Error = new ErrorCallbackInfo { Callback = onError };
		nint device = 0;
		wgpuAdapterRequestDevice(adapter, &descriptor, new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(ObjectReceived), User1 = (nint)(&device) });
		wgpuInstanceProcessEvents(instance);
		if (device == 0)
		{
			throw new GpuException($"{name} gave no device. {error}");
		}

		string driver = info.Description.ToString();
		return new GpuDevice(device, $"{name} ({api})", limits)
		{
			adapter = adapter,
			Identity = $"{name} ({api})\t{(driver.Length == 0 ? GpuSpeedCache.WindowsDrivers() : driver)}\t{info.VendorId:x4}:{info.DeviceId:x4}",
		};
	}

	/// <summary>Returns whether a buffer of this size can be bound.</summary>
	public bool Fits(long bytes) => (ulong)bytes <= Math.Min(this.limits.MaxStorageBufferBindingSize, this.limits.MaxBufferSize);

	/// <summary>Ends the device: every later operation fails.</summary>
	public void Destroy() => wgpuDeviceDestroy(this.device);

	/// <summary>Ends the device and frees its memory. No operation may use it any more.</summary>
	public void Release()
	{
		this.released = true;
		this.trimmer.Dispose();
		wgpuDeviceDestroy(this.device);
		foreach ((nint handle, _) in this.buffers.Values)
		{
			wgpuBufferRelease(handle);
		}

		this.ReleasePictures();
		foreach ((nint pipeline, nint layout) in this.pipelines.Values)
		{
			wgpuBindGroupLayoutRelease(layout);
			wgpuComputePipelineRelease(pipeline);
		}

		this.buffers.Clear();
		this.pipelines.Clear();
		wgpuQueueRelease(this.queue);
		_ = wgpuDevicePoll(this.device, 0, null);
		wgpuDeviceRelease(this.device);
		wgpuAdapterRelease(this.adapter);
	}

	/// <summary>Starts recording an operation.</summary>
	public void Begin()
	{
		ThrowIfFailed();
		this.trimmer.Change(Timeout.Infinite, Timeout.Infinite);
		this.encoder = wgpuDeviceCreateCommandEncoder(this.device, 0);
	}

	/// <summary>Uploads rows of <paramref name="rowBytes"/> bytes, <paramref name="stride"/> bytes apart, to a buffer without gaps.</summary>
	public void Upload(string buffer, void* data, long stride, int rowBytes, int rows)
	{
		nint b = this.Buffer(buffer, (ulong)rowBytes * (ulong)rows, Storage | CopyDst | CopySrc);
		if (stride == rowBytes)
		{
			wgpuQueueWriteBuffer(this.queue, b, 0, data, (nuint)rowBytes * (nuint)rows);
			return;
		}

		for (int y = 0; y < rows; y++)
		{
			wgpuQueueWriteBuffer(this.queue, b, (ulong)y * (ulong)rowBytes, (byte*)data + (y * stride), (nuint)rowBytes);
		}
	}

	/// <summary>Uploads an array.</summary>
	public void Upload<T>(string buffer, T[] data, bool uniform = false)
		where T : unmanaged
	{
		ulong size = (ulong)data.Length * (ulong)sizeof(T);
		fixed (T* p = data)
		{
			wgpuQueueWriteBuffer(this.queue, this.Buffer(buffer, size, (uniform ? Uniform : Storage) | CopyDst), 0, p, (nuint)size);
		}
	}

	/// <summary>Makes sure a buffer exists.</summary>
	public void Create(string buffer, long bytes) => this.Buffer(buffer, (ulong)bytes, Storage | CopySrc | CopyDst);

	/// <summary>Records a compute pass over <paramref name="x"/> × <paramref name="y"/> workgroups.</summary>
	public void Dispatch(string shader, uint x, uint y, params string[] bindings)
	{
		(nint pipeline, nint layout) = this.Pipeline(shader);
		BindGroupEntry* entries = stackalloc BindGroupEntry[bindings.Length];
		for (int i = 0; i < bindings.Length; i++)
		{
			(nint handle, ulong size) = this.buffers[bindings[i]];
			entries[i] = new BindGroupEntry { Binding = (uint)i, Buffer = handle, Size = size };
		}

		this.Dispatch(pipeline, layout, entries, bindings.Length, x, y);
	}

	private void Dispatch(nint pipeline, nint layout, BindGroupEntry* entries, int count, uint x, uint y)
	{
		BindGroupDescriptor descriptor = new() { Layout = layout, Count = (nuint)count, Entries = entries };
		nint group = wgpuDeviceCreateBindGroup(this.device, &descriptor);
		this.groups.Add(group);
		nint pass = wgpuCommandEncoderBeginComputePass(this.encoder, 0);
		wgpuComputePassEncoderSetPipeline(pass, pipeline);
		wgpuComputePassEncoderSetBindGroup(pass, 0, group, 0, 0);
		wgpuComputePassEncoderDispatchWorkgroups(pass, x, y, 1);
		wgpuComputePassEncoderEnd(pass);
		wgpuComputePassEncoderRelease(pass);
	}

	/// <summary>
	/// Submits the commands, waits, and copies the result to rows <paramref name="stride"/> bytes apart. The target is
	/// written only after everything succeeded.
	/// </summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public void Finish(string buffer, void* target, long stride, int rowBytes, int rows)
	{
		ulong size = (ulong)rowBytes * (ulong)rows;
		nint read = this.Buffer("read", size, MapRead | CopyDst);
		wgpuCommandEncoderCopyBufferToBuffer(this.encoder, this.buffers[buffer].Handle, 0, read, 0, (size + 3) & ~3UL);
		nint commands = wgpuCommandEncoderFinish(this.encoder, 0);
		ThrowIfFailed();
		ulong submission = wgpuQueueSubmitForIndex(this.queue, 1, &commands);
		ThrowIfFailed();
		Volatile.Write(ref *this.mapped, 0);
		wgpuBufferMapAsync(read, 1, 0, (nuint)((size + 15) & ~15UL), new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(BufferMapped), User1 = (nint)this.mapped });
		this.WaitForMap(submission);
		ThrowIfFailed();
		byte* source = (byte*)wgpuBufferGetConstMappedRange(read, 0, (nuint)((size + 15) & ~15UL));
		if (source == null)
		{
			throw new GpuException("the result could not be read.");
		}

		if (stride == rowBytes)
		{
			System.Buffer.MemoryCopy(source, target, size, size);
		}
		else
		{
			for (int y = 0; y < rows; y++)
			{
				System.Buffer.MemoryCopy(source + ((long)y * rowBytes), (byte*)target + (y * stride), rowBytes, rowBytes);
			}
		}

		wgpuBufferUnmap(read);
		wgpuCommandBufferRelease(commands);
		wgpuCommandEncoderRelease(this.encoder);
		foreach (nint group in this.groups)
		{
			wgpuBindGroupRelease(group);
		}

		this.groups.Clear();
		this.trimmer.Change(IdleMilliseconds, Timeout.Infinite);
	}

	/// <summary>Returns the milliseconds a copy to the GPU and back takes: the fastest of a few.</summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public double TimeCopy(int bytes)
	{
		byte[] data = new byte[bytes];
		double best = double.MaxValue;
		fixed (byte* p = data)
		{
			for (int i = 0; i < 6; i++)
			{
				Stopwatch watch = Stopwatch.StartNew();
				this.Begin();
				this.Upload("source", p, bytes, bytes, 1);
				this.Finish("source", p, bytes, bytes, 1);
				best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
			}
		}

		return best;
	}

	/// <summary>Returns whether all these shaders are compiled.</summary>
	public bool HasPipelines(string[] shaders) => Array.TrueForAll(shaders, this.pipelines.ContainsKey);

	/// <summary>Compiles "name" or "name:KEY=value,KEY=value" (constants substituted in the text), once.</summary>
	/// <exception cref="GpuException">The driver refused it.</exception>
	public (nint Pipeline, nint Layout) Pipeline(string shader)
	{
		if (this.pipelines.TryGetValue(shader, out (nint, nint) known))
		{
			return known;
		}

		string[] parts = shader.Split(':');
		string text = Resource(parts[0] + ".wgsl").Replace("$PACK", Resource("pack.inc")).Replace("$CORE", Resource("blur-core.inc"));
		if (parts.Length > 1)
		{
			foreach (string define in parts[1].Split(','))
			{
				string[] pair = define.Split('=');
				text = text.Replace("$" + pair[0], pair[1]);
			}
		}

		byte[] code = Encoding.UTF8.GetBytes(text);
		byte[] entry = Encoding.UTF8.GetBytes("main");
		fixed (byte* c = code, main = entry)
		{
			WgslSource source = new() { SType = 2, Code = new StringView { Data = c, Length = (nuint)code.Length } };
			ModuleDescriptor module = new() { Next = &source };
			PipelineDescriptor descriptor = new() { Module = wgpuDeviceCreateShaderModule(this.device, &module), EntryPoint = new StringView { Data = main, Length = (nuint)entry.Length } };
			ThrowIfFailed();
			nint pipeline = wgpuDeviceCreateComputePipeline(this.device, &descriptor);
			wgpuShaderModuleRelease(descriptor.Module);
			ThrowIfFailed();
			(nint, nint) compiled = (pipeline, wgpuComputePipelineGetBindGroupLayout(pipeline, 0));
			this.pipelines.Add(shader, compiled);
			return compiled;
		}
	}

	/// <summary>Returns the API of the system: WGPUBackendType, WGPUInstanceBackend and its name.</summary>
	private static (int Backend, ulong InstanceBackend, string Name) Backend()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return (4, 1 << 3, "Direct3D 12");
		}

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
		{
			return (6, 1 << 0, "Vulkan");
		}

		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			return (5, 1 << 2, "Metal");
		}

		throw new GpuException("only Windows, Linux and macOS are supported.");
	}

	private static void ThrowIfFailed()
	{
		if (Volatile.Read(ref error) is { } text)
		{
			throw new GpuException(text);
		}
	}

	private static string Resource(string name)
	{
		using StreamReader reader = new(typeof(GpuDevice).Assembly.GetManifestResourceStream("System.Drawing.Gpu.Shaders." + name)!);
		return reader.ReadToEnd();
	}

	private static void OnObject(int status, nint handle, StringView message, nint user1, nint user2)
	{
		if (status != 1)
		{
			Interlocked.CompareExchange(ref error, message.ToString(), null);
		}

		*(nint*)user1 = handle;
	}

	private static void OnError(nint device, int type, StringView message, nint user1, nint user2)
		=> Interlocked.CompareExchange(ref error, message.ToString(), null);

	private static void OnMapped(int status, StringView message, nint user1, nint user2)
	{
		if (status != 1)
		{
			Interlocked.CompareExchange(ref error, message.ToString(), null);
		}

		Volatile.Write(ref *(int*)user1, status);
	}

	private void Trim() => GpuEngine.Instance.RunIdle(this.ReleaseBuffers);

	private void ReleaseBuffers()
	{
		GpuRecording.ReleaseKept();

		// The timer can fire once more after it is disposed.
		if (this.released)
		{
			return;
		}

		foreach ((nint handle, _) in this.buffers.Values)
		{
			wgpuBufferRelease(handle);
		}

		this.buffers.Clear();
		this.ReleaseTextures();
		_ = wgpuDevicePoll(this.device, 0, null);
	}

	/// <summary>Waits for the end of a submission and the mapping of its result.</summary>
	private void WaitForMap(ulong submission)
	{
		// On Metal the library waits in steps of a whole millisecond, longer than most frames take: ask without waiting
		// for as long as a short job lasts.
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			long end = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 100);
			while (Volatile.Read(ref *this.mapped) == 0 && Stopwatch.GetTimestamp() < end)
			{
				_ = wgpuDevicePoll(this.device, 0, null);
				ThrowIfFailed();
				Thread.SpinWait(20);
			}
		}

		while (Volatile.Read(ref *this.mapped) == 0)
		{
			ThrowIfFailed();
			_ = wgpuDevicePoll(this.device, 1, &submission);
		}

		ThrowIfFailed();
	}

	private nint Buffer(string name, ulong size, ulong usage)
	{
		size = (size + 15) & ~15UL;
		if (this.buffers.TryGetValue(name, out (nint Handle, ulong Size) b))
		{
			if (b.Size == size || (b.Size > size && (usage & Uniform) == 0))
			{
				return b.Handle;
			}

			this.buffers.Remove(name);
			wgpuBufferRelease(b.Handle);
		}

		BufferDescriptor descriptor = new() { Usage = usage, Size = size };
		nint handle = wgpuDeviceCreateBuffer(this.device, &descriptor);
		ThrowIfFailed();
		this.buffers[name] = (handle, size);
		return handle;
	}
}
