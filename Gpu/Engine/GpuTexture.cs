// Copyright (c) Ice Tea Group LLC.

using System.Threading;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>
/// A texture with the pixels of a picture. The picture and the drawings that read it hold references; it is written only
/// while the picture has the only one.
/// </summary>
internal sealed class GpuTexture
{
	private readonly long bytes;
	private int references;
	private int freed;

	/// <summary>Initializes a new instance of the <see cref="GpuTexture"/> class, without a reference.</summary>
	public GpuTexture(nint handle, int width, int height, int bytesPerPixel = 4)
	{
		this.Handle = handle;
		this.View = wgpuTextureCreateView(handle, 0);
		this.Width = width;
		this.Height = height;
		this.bytes = (long)width * height * bytesPerPixel;

		// The collector sees only this small object, and has to find the bitmaps nobody disposed.
		GC.AddMemoryPressure(this.bytes);
	}

	~GpuTexture() => this.Free();

	public nint Handle { get; }

	public nint View { get; }

	public int Width { get; }

	public int Height { get; }

	/// <summary>Gets or sets the last submission whose commands use the texture (<see cref="GpuDevice.Write"/>).</summary>
	public int Batch { get; set; }

	public bool IsShared => Volatile.Read(ref this.references) > 1;

	/// <summary>Adds a reference.</summary>
	public GpuTexture Share()
	{
		Interlocked.Increment(ref this.references);
		return this;
	}

	/// <summary>Removes a reference.</summary>
	/// <returns>Whether it was the last one.</returns>
	public bool Release() => Interlocked.Decrement(ref this.references) == 0;

	/// <summary>Frees the memory. The library allows it from any thread, also after the device is released.</summary>
	public void Free()
	{
		if (Interlocked.Exchange(ref this.freed, 1) == 0)
		{
			wgpuTextureViewRelease(this.View);
			wgpuTextureRelease(this.Handle);
			GC.RemoveMemoryPressure(this.bytes);
			GC.SuppressFinalize(this);
		}
	}
}
