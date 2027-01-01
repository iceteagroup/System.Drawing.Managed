// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>
/// What the passes of a submission read, in one buffer. A GPU with the memory of the processor reads what the processor
/// writes: then the buffer stays mapped until the submission, and is mapped again when the GPU is done with it. Otherwise
/// the queue copies it once.
/// </summary>
internal sealed unsafe partial class GpuDevice
{
	// The alignment of a part of a buffer that every GPU takes.
	private const ulong PartAlignment = 256;
	private const ulong MinUploads = 1 << 16;
	private const int MaxFreeUploads = 4;

	private readonly Dictionary<string, GpuBufferPart> parts = new();

	// The mapped buffers of this submission that are full or closed, and those of earlier ones.
	private readonly List<GpuUploads> closed = new();
	private readonly List<GpuUploads> submitted = new();
	private readonly bool mapsUploads;
	private GpuUploads? uploads;
	private ulong uploaded;

	/// <summary>Gets or sets whether the GPU reads the memory of the processor, when it can.</summary>
	internal static bool? MapsUploadsForTests { get; set; }

	/// <summary>Writes the items for the passes that follow: every drawing of a submission has a part of the buffer to itself.</summary>
	private void UploadList<T>(string buffer, T[] items, int count)
		where T : unmanaged
	{
		ulong size = (ulong)count * (ulong)sizeof(T), room = (size + PartAlignment - 1) & ~(PartAlignment - 1);
		if (this.uploads is null || this.uploaded + room > this.uploads.Size)
		{
			// Room for all of the submission the next time.
			ulong before = this.uploads is null ? 0 : this.uploads.Size;
			this.CloseUploads();
			this.uploads = this.RentUploads(room, Math.Max(room, 2 * before));
			this.uploaded = 0;
		}

		fixed (T* p = items)
		{
			System.Buffer.MemoryCopy(p, this.uploads.Bytes + this.uploaded, size, size);
		}

		this.parts[buffer] = new GpuBufferPart { Handle = this.uploads.Buffer, Start = this.uploaded, Size = (size + 15) & ~15UL };
		this.uploaded += room;
		this.batchBytes += size;
	}

	private BindGroupEntry Part(uint binding, string buffer)
	{
		GpuBufferPart part = this.parts[buffer];
		return new BindGroupEntry { Binding = binding, Buffer = part.Handle, Offset = part.Start, Size = part.Size };
	}

	/// <summary>Hands what was written to the GPU: before every submission.</summary>
	private void CloseUploads()
	{
		if (this.uploads is not { } last)
		{
			return;
		}

		this.uploads = null;
		if (this.mapsUploads)
		{
			wgpuBufferUnmap(last.Buffer);
		}
		else
		{
			wgpuQueueWriteBuffer(this.queue, last.Buffer, 0, last.Bytes, (nuint)this.uploaded);
		}

		this.closed.Add(last);
	}

	/// <summary>Makes the memory of a submission available again, after it.</summary>
	private void ReuseUploads()
	{
		foreach (GpuUploads one in this.closed)
		{
			if (this.mapsUploads)
			{
				one.Map();
			}

			this.submitted.Add(one);
		}

		this.closed.Clear();
		while (this.submitted.Count > MaxFreeUploads)
		{
			// The commands keep what they still read. The largest ones stay.
			int least = 0;
			for (int i = 1; i < this.submitted.Count; i++)
			{
				least = this.submitted[i].Size < this.submitted[least].Size ? i : least;
			}

			this.submitted[least].Free();
			this.submitted.RemoveAt(least);
		}
	}

	/// <summary>Returns memory that no submission reads.</summary>
	/// <param name="least">The bytes that it must have.</param>
	/// <param name="wanted">The bytes of a new one.</param>
	private GpuUploads RentUploads(ulong least, ulong wanted)
	{
		GpuUploads? best = null;
		foreach (GpuUploads known in this.submitted)
		{
			if (known.Size >= Math.Max(least, best?.Size + 1 ?? 0) && known.IsReady)
			{
				best = known;
			}
		}

		if (best is not null)
		{
			this.submitted.Remove(best);
			return best;
		}

		ulong size = MinUploads;
		while (size < wanted)
		{
			size *= 2;
		}

		GpuUploads created = new(this.device, size <= this.limits.MaxBufferSize ? size : least, this.mapsUploads);
		ThrowIfFailed();
		return created;
	}

	private void ReleaseUploads()
	{
		this.uploads?.Free();
		this.uploads = null;
		this.closed.ForEach(static one => one.Free());
		this.closed.Clear();
		this.submitted.ForEach(static one => one.Free());
		this.submitted.Clear();
		this.parts.Clear();
	}

	/// <summary>A buffer, and the memory to write what it gets.</summary>
	private sealed class GpuUploads
	{
		// The native code keeps the pointer: the delegate lives as long as the process.
		private static readonly MapCallback Mapped = OnMapped;

		private readonly bool maps;

		// Written by the callback, which a lost device may run late: the memory stays, a few bytes for each.
		private readonly int* state;
		private readonly void* own;

		public GpuUploads(nint device, ulong size, bool maps)
		{
			this.maps = maps;
			this.Size = size;
			BufferDescriptor descriptor = new() { Usage = Storage | Uniform | (maps ? MapWrite : CopyDst), Size = size, Mapped = maps ? 1U : 0U };
			this.Buffer = wgpuDeviceCreateBuffer(device, &descriptor);
			GpuDevice.ThrowIfFailed();
			if (maps)
			{
				this.state = (int*)Marshal.AllocHGlobal(sizeof(int));
				*this.state = 1;
				this.Bytes = (byte*)wgpuBufferGetMappedRange(this.Buffer, 0, (nuint)size);
			}
			else
			{
				this.own = (void*)Marshal.AllocHGlobal(checked((nint)size));
				this.Bytes = (byte*)this.own;
			}
		}

		public nint Buffer { get; }

		public ulong Size { get; }

		public byte* Bytes { get; private set; }

		/// <summary>Gets a value indicating whether the memory can be written.</summary>
		public bool IsReady
		{
			get
			{
				if (this.maps && this.Bytes == null && Volatile.Read(ref *this.state) == 1)
				{
					this.Bytes = (byte*)wgpuBufferGetMappedRange(this.Buffer, 0, (nuint)this.Size);
				}

				return this.Bytes != null;
			}
		}

		/// <summary>Asks for the memory, for when the GPU is done.</summary>
		public void Map()
		{
			this.Bytes = null;
			Volatile.Write(ref *this.state, 0);
			wgpuBufferMapAsync(this.Buffer, MapWrite, 0, (nuint)this.Size, new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(Mapped), User1 = (nint)this.state });
		}

		public void Free()
		{
			wgpuBufferRelease(this.Buffer);
			if (this.own != null)
			{
				Marshal.FreeHGlobal((nint)this.own);
			}
		}

		// A buffer that is released before the GPU is done with it is not mapped any more, which is no failure.
		private static void OnMapped(int status, StringView message, nint user1, nint user2) => Volatile.Write(ref *(int*)user1, status);
	}
}
