// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;

namespace System.Drawing.Gpu;

/// <summary>Shows pictures in a window.</summary>
internal sealed unsafe class GpuSurface : WindowSurface
{
	private readonly GpuEngine engine;
	private readonly WindowTarget target;
	private nint surface;
	private GpuDevice? configured;
	private bool accepted;
	private Size size;

	/// <summary>Initializes a new instance of the <see cref="GpuSurface"/> class.</summary>
	public GpuSurface(GpuEngine engine, in WindowTarget target)
	{
		this.engine = engine;
		this.target = target;
	}

	/// <inheritdoc/>
	public override PresentResult Show(RemotePixels pixels) => pixels is GpuPicture picture ? picture.Show(this) : PresentResult.InMemory;

	/// <summary>Copies a texture to the window. The caller holds the device.</summary>
	/// <returns><see cref="PresentResult.InMemory"/> when the window takes no pictures now.</returns>
	/// <exception cref="GpuException">The device failed.</exception>
	public PresentResult Show(GpuDevice gpu, GpuTexture picture)
	{
		// A window that was resized or moved to another screen wants to be configured again.
		for (int attempt = 0; attempt < 2; attempt++)
		{
			if (attempt > 0 || !ReferenceEquals(this.configured, gpu) || this.size != new Size(picture.Width, picture.Height))
			{
				this.Configure(gpu, picture);
			}

			if (!this.accepted)
			{
				return PresentResult.InMemory;
			}

			if (gpu.Present(this.surface, picture) is { } shown)
			{
				return shown;
			}
		}

		return PresentResult.InMemory;
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		if (this.surface != 0)
		{
			// No other thread may use the device meanwhile.
			bool taken = this.configured is { } gpu && this.engine.Take(gpu);
			Wgpu.wgpuSurfaceRelease(this.surface);
			this.surface = 0;
			if (taken)
			{
				this.engine.Exit();
			}
		}
	}

	private void Configure(GpuDevice gpu, GpuTexture picture)
	{
		if (this.surface == 0)
		{
			this.surface = GpuDevice.CreateSurface(this.target);
		}

		this.size = new Size(picture.Width, picture.Height);
		this.configured = gpu;
		this.accepted = gpu.Configure(this.surface, picture.Width, picture.Height, this.target.Opaque);
	}
}
