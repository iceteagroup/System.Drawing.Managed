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
	private nint handle;
	private int references;

	/// <summary>Initializes a new instance of the <see cref="GpuTexture"/> class, without a reference.</summary>
	public GpuTexture(nint handle, int width, int height)
	{
		this.handle = handle;
		this.View = wgpuTextureCreateView(handle, 0);
		this.Width = width;
		this.Height = height;
		this.bytes = (long)width * height * 4;

		// The collector sees only this small object, and has to find the bitmaps nobody disposed.
		GC.AddMemoryPressure(this.bytes);
	}

	~GpuTexture() => this.Free();

	public nint Handle => this.handle;

	public nint View { get; }

	public int Width { get; }

	public int Height { get; }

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
		nint texture = Interlocked.Exchange(ref this.handle, 0);
		if (texture != 0)
		{
			wgpuTextureViewRelease(this.View);
			wgpuTextureRelease(texture);
			GC.RemoveMemoryPressure(this.bytes);
			GC.SuppressFinalize(this);
		}
	}
}
