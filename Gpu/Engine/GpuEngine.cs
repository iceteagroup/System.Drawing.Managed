// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Threading;

namespace System.Drawing.Gpu;

/// <summary>
/// Decides which operations run on the GPU, starts it, and gives it up for the rest of the process when it fails.
/// </summary>
internal sealed class GpuEngine : PixelAccelerator
{
	/// <summary>Smaller results never start or use the GPU: the CPU needs less time than a job on any GPU.</summary>
	private const int MinimumPixels = 1 << 16;

	/// <summary>Larger bitmaps are drawn in memory: their pixels would not fit one buffer of many GPUs.</summary>
	public const int MaxPixels = 1 << 24;

	// Flags of AcceleratorTiming.Slot, above the slots of GpuSpeed.
	private const int GpuFlag = 1 << 16;
	private const int MeasuringFlag = 1 << 17;

	// While this thread measures the speed: where the operations run, and what the last one was.
	[ThreadStatic]
	private static bool? measureOnGpu;
	[ThreadStatic]
	private static GpuWork measuredWork;
	[ThreadStatic]
	private static double measuredTime;

	private readonly object sync = new();
	private GpuDevice? device;
	private volatile GpuSpeed? speed;
	private volatile State state;
	private volatile string message = string.Empty;
	private volatile string? lastFallback;
	private volatile AcceleratorMode mode;
	private volatile bool allCompiled;
	private int busy;
	private long completed;
	private int kept;
	private int starting;
	private Thread? starter;
	private Thread? compiler;

	private enum State
	{
		NotStarted,
		Starting,
		Ready,
		Unavailable,
		Failed,
	}

	public static GpuEngine Instance { get; } = new();

	/// <summary>
	/// Gets or sets a value indicating whether every operation that has a shader runs on the GPU, whatever its speed: for
	/// the tests of the pixels.
	/// </summary>
	public static bool ForceForTests { get; set; }

	/// <summary>Gets or sets a value indicating whether software renderers count as GPUs.</summary>
	public static bool AllowSoftwareForTests { get; set; }

	/// <summary>Gets or sets the setting of the process.</summary>
	public AcceleratorMode Mode
	{
		get => this.mode;
		set
		{
			this.mode = value;
			if (value is AcceleratorMode.Auto or AcceleratorMode.Full)
			{
				this.StartInBackground();
			}
		}
	}

	/// <summary>Gets the number of operations that ran on the GPU.</summary>
	public long Completed => Interlocked.Read(ref this.completed);

	public string Status
	{
		get
		{
			State now = this.state;
			string text = now switch
			{
				State.NotStarted when Volatile.Read(ref this.starting) == 0 => "Not started: no setting asks for the GPU.",
				State.NotStarted => "Starting.",
				State.Starting => "Starting.",
				State.Ready => $"Ready: {this.message}. {this.speed?.Summary() ?? "Speed not measured"}.",
				State.Unavailable => $"Not available, the CPU does the work: {this.message}",
				_ => $"Stopped, the CPU does the work: {this.message}",
			};
			if (this.mode == AcceleratorMode.Off)
			{
				text = "Off. " + text;
			}

			long count = this.Completed;
			if (count > 0)
			{
				text += $" Operations on the GPU: {count}.";
			}

			return now == State.Ready && this.lastFallback is { } reason ? $"{text} Last one on the CPU: {reason}." : text;
		}
	}

	/// <summary>
	/// Converts a public setting. <see cref="GpuMode.Auto"/> and <see cref="GpuMode.Full"/> connect the package to SDM and
	/// start the GPU, once, unless the process rules it out.
	/// </summary>
	public static AcceleratorMode Register(GpuMode mode, string parameter)
	{
		if (mode is < GpuMode.Default or > GpuMode.Full)
		{
			throw new ArgumentOutOfRangeException(parameter);
		}

		if (mode is GpuMode.Auto or GpuMode.Full)
		{
			Current = Instance;
			if (Instance.mode != AcceleratorMode.Off)
			{
				Instance.StartInBackground();
				PixelBuffer.DeferMemory |= mode == GpuMode.Full;
			}
		}

		return (AcceleratorMode)mode;
	}

	/// <inheritdoc/>
	public override bool TryBlur(in BlurJob job, AcceleratorMode mode, out AcceleratorTiming timing)
	{
		timing = default;
		if (!this.Allows(mode))
		{
			return false;
		}

		if (!GpuOperations.Supports(job.Deviation))
		{
			return this.Reject("the blur radius was outside the range of the shader");
		}

		if (!this.Enter(GpuWork.Blur(job.Size, job.Alpha != null), out timing))
		{
			return false;
		}

		if (this.CompileFirst(GpuOperations.Shaders(job), ref timing))
		{
			return false;
		}

		try
		{
			return this.Done(GpuOperations.Blur(this.device!, job), ref timing);
		}
		catch (Exception e) when (e is GpuException or OutOfMemoryException)
		{
			return this.Fail(e);
		}
		finally
		{
			this.Exit();
		}
	}

	/// <inheritdoc/>
	public override bool TryResample(ImageSampler sampler, Rectangle region, uint[] result, AcceleratorMode mode, out AcceleratorTiming timing)
	{
		timing = default;
		if (!this.Allows(mode))
		{
			return false;
		}

		if (!GpuOperations.Supports(sampler, region, out SamplerKernel kernel, out GpuWork work))
		{
			return this.Reject("the image had an interpolation mode, a wrap mode or a reduction that has no shader");
		}

		if (!this.Enter(work, out timing))
		{
			return false;
		}

		if (this.CompileFirst(GpuOperations.Shaders(kernel), ref timing))
		{
			return false;
		}

		try
		{
			return this.Done(GpuOperations.Resample(this.device!, sampler, kernel, region, result), ref timing);
		}
		catch (Exception e) when (e is GpuException or OutOfMemoryException)
		{
			return this.Fail(e);
		}
		finally
		{
			this.Exit();
		}
	}

	/// <inheritdoc/>
	public override PictureCanvas? TryOpen(PixelBuffer buffer, Rectangle area, AcceleratorMode mode)
	{
		if ((mode == AcceleratorMode.Default ? this.mode : mode) != AcceleratorMode.Full || this.mode == AcceleratorMode.Off || measureOnGpu != null)
		{
			return null;
		}

		return this.Picture(buffer, area);
	}

	/// <summary>Returns the picture of a bitmap, and takes its pixels to the GPU when they are not there.</summary>
	private GpuPicture? Picture(PixelBuffer buffer, Rectangle area)
	{
		GpuDevice? gpu = this.device;
		bool ready = this.state == State.Ready && gpu != null;
		if (buffer.Remote is GpuPicture open)
		{
			return ready && ReferenceEquals(open.Device, gpu) ? open : null;
		}

		// A small part of a bitmap is drawn faster than its pixels are copied.
		if (!ForceForTests && (long)area.Width * area.Height < MinimumPixels)
		{
			return null;
		}

		if (!ready)
		{
			if (this.state == State.NotStarted)
			{
				this.StartInBackground();
			}

			return null;
		}

		if (area.Width <= 0 || area.Height <= 0 || buffer.IsLocked
			|| buffer.Layout is not (PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb or PixelLayout.Format32bppRgb)
			|| Math.Max(buffer.Width, buffer.Height) > gpu!.MaxTextureSize || (long)buffer.Width * buffer.Height > MaxPixels)
		{
			return null;
		}

		if (!gpu.HasPictures)
		{
			if (!ForceForTests)
			{
				if (Interlocked.CompareExchange(ref this.busy, 1, 0) == 0)
				{
					this.Compile(static device => device.CompilePictures());
				}

				return null;
			}

			if (!this.Take(gpu))
			{
				return null;
			}

			try
			{
				if (!this.Run(gpu.CompilePictures))
				{
					return null;
				}
			}
			finally
			{
				this.Exit();
			}
		}

		return new GpuPicture(this, gpu, buffer);
	}

	/// <inheritdoc/>
	public override PictureCanvas? TryKeep(PixelBuffer buffer, ImageSampler sampler, Rectangle region, AcceleratorMode mode)
		=> this.Allows(mode) && GpuOperations.Supports(sampler, region, out _, out GpuWork work) ? this.Keep(buffer, work, mode, new Rectangle(0, 0, buffer.Width, buffer.Height)) : null;

	/// <summary>
	/// Returns the picture for one operation that Auto gives to the GPU, or <see langword="null"/> when it does not, or the
	/// result is better copied to memory at once.
	/// </summary>
	private GpuPicture? Keep(PixelBuffer buffer, in GpuWork work, AcceleratorMode mode, Rectangle area)
	{
		// Every 16th operation is measured as always, so that the choice stays right. One whose results are read again and
		// again is not kept, except once in a while.
		const int Measured = 16, MaxReads = 4, Retry = 64;
		if (measureOnGpu != null || this.state != State.Ready || (buffer.IsExternal && !buffer.IsPresented) || (work.Pixels < MinimumPixels && !ForceForTests)
			|| (mode == AcceleratorMode.Default ? this.mode : mode) != AcceleratorMode.Auto
			|| (this.speed is { } known && !known.GpuWins(work, out _)))
		{
			return null;
		}

		if (buffer.Remote is null)
		{
			// Without a window the shaders of pictures are not worth compiling.
			if (!buffer.IsPresented && this.device is not { HasPictures: true } && !ForceForTests)
			{
				return null;
			}

			if (buffer.KeptReads >= MaxReads)
			{
				buffer.KeptReads = buffer.KeptReads >= Retry ? MaxReads - 1 : buffer.KeptReads + 1;
				return null;
			}

			if (this.speed is not null && (Interlocked.Increment(ref this.kept) % Measured) == 0)
			{
				return null;
			}
		}

		GpuPicture? picture = this.Picture(buffer, area);
		picture?.IsKept = true;
		return picture;
	}

	/// <inheritdoc/>
	public override bool TryBlurRemote(PixelBuffer buffer, Rectangle area, float deviation, BlurEdge edge, uint? tint, AcceleratorMode mode)
	{
		if (!GpuOperations.Supports(deviation))
		{
			return false;
		}

		GpuPicture? picture = buffer.Remote as GpuPicture;
		if (picture is null && tint is null && this.Allows(mode)
			&& (ForceForTests || this.device?.HasPipelines(GpuOperations.Shaders(deviation, alphaOnly: false)) == true))
		{
			picture = this.Keep(buffer, GpuWork.Blur(area.Size, shadow: false), mode, area);
		}

		return picture is not null && picture.Blur(area, deviation, edge, tint);
	}

	/// <inheritdoc/>
	public override WindowSurface CreateSurface(in WindowTarget target) => new GpuSurface(this, target);

	/// <summary>Takes a device for a picture, after the operations of other threads.</summary>
	/// <returns><see langword="false"/> when the device is gone: nothing is held then.</returns>
	public bool Take(GpuDevice gpu)
	{
		SpinWait wait = default;
		while (Interlocked.CompareExchange(ref this.busy, 1, 0) != 0)
		{
			wait.SpinOnce();
		}

		if (this.state == State.Ready && ReferenceEquals(this.device, gpu))
		{
			return true;
		}

		this.Exit();
		return false;
	}

	/// <summary>Gives the device back.</summary>
	public void Exit() => Volatile.Write(ref this.busy, 0);

	/// <summary>Does some work with the device, which the caller has taken.</summary>
	/// <returns><see langword="false"/> when it failed: nothing uses the GPU any more.</returns>
	public bool Run(Action work)
	{
		try
		{
			work();
			return true;
		}
		catch (Exception e) when (e is GpuException or OutOfMemoryException)
		{
			return this.Fail(e);
		}
	}

	/// <summary>Counts an operation.</summary>
	public void Count() => Interlocked.Increment(ref this.completed);

	/// <inheritdoc/>
	public override void Record(in AcceleratorTiming timing, double milliseconds)
	{
		if ((timing.Slot & MeasuringFlag) != 0)
		{
			measuredTime = milliseconds;
		}
		else if (this.state == State.Ready)
		{
			this.speed?.Learn(timing.Slot & (GpuFlag - 1), (timing.Slot & GpuFlag) != 0, timing.Expected, milliseconds);
		}
	}

	/// <summary>Starts the GPU on this thread; waits when another thread already does.</summary>
	public bool WarmUp()
	{
		if (this.mode == AcceleratorMode.Off)
		{
			return false;
		}

		this.Start();

		// With saved speeds the shaders are compiled when they are needed: now, for a caller that waits.
		SpinWait wait = default;
		while (this.state == State.Ready && !(this.allCompiled && (!PixelBuffer.DeferMemory || this.device is { HasPictures: true })))
		{
			if (Interlocked.CompareExchange(ref this.busy, 1, 0) != 0)
			{
				wait.SpinOnce();
				continue;
			}

			try
			{
				GpuOperations.CompileAll(this.device!);
				if (PixelBuffer.DeferMemory)
				{
					this.device!.CompilePictures();
				}

				this.allCompiled = true;
			}
			catch (Exception e) when (e is GpuException or OutOfMemoryException)
			{
				this.Fail(e);
			}
			finally
			{
				this.Exit();
			}
		}

		return this.state == State.Ready;
	}

	/// <summary>Runs <paramref name="action"/> while no operation uses the device; not at all when one does.</summary>
	public void RunIdle(Action action)
	{
		if (this.state == State.Ready && Interlocked.CompareExchange(ref this.busy, 1, 0) == 0)
		{
			try
			{
				action();
			}
			finally
			{
				this.Exit();
			}
		}
	}

	/// <summary>Loses the device, as a driver reset does.</summary>
	internal void LoseDeviceForTests() => this.device!.Destroy();

	/// <summary>Forgets the device and everything that happened.</summary>
	internal void ResetForTests()
	{
		this.compiler?.Join();
		this.compiler = null;
		this.starter?.Join();
		this.starter = null;
		this.starting = 0;
		lock (this.sync)
		{
			this.ReleaseDevice();
			this.speed = null;
			this.allCompiled = false;
			this.state = State.NotStarted;
			this.message = string.Empty;
			this.lastFallback = null;
			this.mode = AcceleratorMode.Default;
			this.completed = 0;
			PixelBuffer.DeferMemory = false;
			Current = null;
		}
	}

	/// <summary>Replaces the measured speed.</summary>
	internal void SetSpeedForTests(GpuSpeed value) => this.speed = value;

	/// <summary>Holds the device like an operation of another thread.</summary>
	internal bool TryHoldForTests() => Interlocked.CompareExchange(ref this.busy, 1, 0) == 0;

	internal void ReleaseForTests() => this.Exit();

	private bool Allows(AcceleratorMode mode)
	{
		if (measureOnGpu != null)
		{
			return true;
		}

		return this.mode != AcceleratorMode.Off
			&& (mode == AcceleratorMode.Default ? this.mode : mode) is AcceleratorMode.Auto or AcceleratorMode.Full
			&& this.state is not (State.Unavailable or State.Failed);
	}

	/// <summary>
	/// Takes the device for one operation when the GPU is the faster one, without waiting for anything. Either way
	/// <paramref name="timing"/> measures the operation.
	/// </summary>
	private bool Enter(in GpuWork work, out AcceleratorTiming timing)
	{
		if (measureOnGpu is { } onGpu)
		{
			measuredWork = work;
			timing = new AcceleratorTiming(this, Stopwatch.GetTimestamp(), MeasuringFlag, 0);
			return onGpu;
		}

		timing = default;
		if (work.Pixels < MinimumPixels && !ForceForTests)
		{
			return this.Reject("the operation was too small");
		}

		if (this.state != State.Ready)
		{
			if (this.state == State.NotStarted)
			{
				this.StartInBackground();
			}

			return this.Reject("the GPU was starting");
		}

		int slot = GpuSpeed.Slot(work);
		double expected = 0;
		if (this.speed is { } known && !known.Choose(work, out expected))
		{
			timing = new AcceleratorTiming(this, Stopwatch.GetTimestamp(), slot, expected);
			return this.Reject(known.GpuWins(work, out _) ? "to check its time" : "the CPU was expected to be faster");
		}

		if (Interlocked.CompareExchange(ref this.busy, 1, 0) != 0)
		{
			return this.Reject("the GPU was busy with another operation");
		}

		if (this.state != State.Ready)
		{
			this.Exit();
			return false;
		}

		timing = new AcceleratorTiming(this, Stopwatch.GetTimestamp(), slot | GpuFlag, expected);
		return true;
	}

	/// <summary>
	/// Returns whether a shader is not compiled yet. The CPU then does the operation, and the device, which this one has
	/// taken, is given to a thread that compiles: no drawing call waits for a compiler.
	/// </summary>
	private bool CompileFirst(string[] shaders, ref AcceleratorTiming timing)
	{
		GpuDevice gpu = this.device!;
		if (ForceForTests || measureOnGpu != null || gpu.HasPipelines(shaders))
		{
			return false;
		}

		timing = default;
		this.Reject("its shader was being compiled");
		this.Compile(device =>
		{
			foreach (string shader in shaders)
			{
				device.Pipeline(shader);
			}
		});
		return true;
	}

	/// <summary>Compiles on another thread, which gives back the device this one has taken.</summary>
	private void Compile(Action<GpuDevice> work)
	{
		GpuDevice gpu = this.device!;
		this.compiler = new Thread(() =>
		{
			try
			{
				work(gpu);
			}
			catch (Exception e) when (e is GpuException or OutOfMemoryException)
			{
				this.Fail(e);
			}
			finally
			{
				this.Exit();
			}
		})
		{
			IsBackground = true,
			Name = "System.Drawing GPU shaders",
		};
		this.compiler.Start();
	}

	private bool Reject(string? reason)
	{
		this.lastFallback = reason;
		return false;
	}

	private bool Done(bool fits, ref AcceleratorTiming timing)
	{
		if (!fits)
		{
			timing = default;
			return this.Reject("the pixels did not fit a buffer of the GPU");
		}

		if (measureOnGpu == null)
		{
			Interlocked.Increment(ref this.completed);
		}

		return true;
	}

	/// <summary>
	/// The operation in progress is done again on the CPU (it has written nothing), and no other one tries the GPU.
	/// </summary>
	private bool Fail(Exception e)
	{
		this.message = e.Message;
		this.state = State.Failed;
		PixelBuffer.DeferMemory = false;

		// While the GPU starts, its measurement goes on: Start releases it.
		if (measureOnGpu == null)
		{
			this.ReleaseDevice();
		}

		return false;
	}

	private void ReleaseDevice()
	{
		this.device?.Release();
		this.device = null;
	}

	/// <summary>
	/// Starts the GPU, and measures it unless its speeds are saved, on a thread of its own, once in the process: when a
	/// setting asks for it, so the choice is ready as early as possible.
	/// </summary>
	private void StartInBackground()
	{
		if (this.state == State.NotStarted && Interlocked.Exchange(ref this.starting, 1) == 0)
		{
			this.starter = new Thread(this.Start) { IsBackground = true, Name = "System.Drawing GPU start" };
			this.starter.Start();
		}
	}

	private void Start()
	{
		lock (this.sync)
		{
			if (this.state != State.NotStarted)
			{
				return;
			}

			this.state = State.Starting;
			try
			{
				GpuDevice created = GpuDevice.Create(AllowSoftwareForTests);
				this.device = created;
				this.message = created.Description;
				this.speed = ForceForTests ? null : GpuSpeedCache.Load(created.Identity);
				if (this.speed == null)
				{
					GpuOperations.CompileAll(created);
					this.allCompiled = true;
				}

				if (this.speed == null && !ForceForTests)
				{
					this.speed = this.MeasureSpeed(created);
					if (this.state == State.Starting)
					{
						GpuSpeedCache.Save(created.Identity, this.speed);
					}
				}

				// A failure while measuring has set the state already.
				if (this.state == State.Starting)
				{
					this.state = State.Ready;
				}
				else
				{
					this.ReleaseDevice();
				}
			}
			catch (Exception e) when (e is GpuException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or PlatformNotSupportedException)
			{
				this.message = e is GpuException ? e.Message : "the native library wgpu_native cannot be loaded. " + e.Message;
				this.state = State.Unavailable;
				PixelBuffer.DeferMemory = false;
				this.ReleaseDevice();
			}
		}
	}

	/// <summary>Measures the speed through the public calls, so the times include everything an application waits for.</summary>
	private GpuSpeed MeasureSpeed(GpuDevice gpu)
	{
		Current = this;
		return GpuSpeed.Measure(gpu, static (onGpu, operation) =>
		{
			measureOnGpu = onGpu;
			try
			{
				operation();
			}
			finally
			{
				measureOnGpu = null;
			}

			return (measuredWork, measuredTime);
		});
	}
}
