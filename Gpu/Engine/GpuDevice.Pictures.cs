// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>The textures of pictures (<see cref="GpuPicture"/>), and drawing to them.</summary>
internal sealed unsafe partial class GpuDevice
{
	private const int MaxFreeTextures = 8;
	private static readonly string[] Programs = { "fsBlend", "fsPlain", "fsReplace", "fsRead", "fsShape", "fsBlend", "fsShape", "fsBlend", "fsCover" };
	private static readonly string[] SoftenPrograms = { "fsReduce", "fsSoftenX", "fsSoftenY" };

	private readonly List<GpuTexture> free = new();
	private readonly Dictionary<(GpuProgram Program, GpuTexture? Image), nint> bound = new();
	private readonly (nint Pipeline, nint Layout)[] programs = new (nint, nint)[Programs.Length];
	private readonly (nint Pipeline, nint Layout)[] softening = new (nint, nint)[SoftenPrograms.Length];
	private readonly GpuTexture?[] softened = new GpuTexture?[2];
	private GpuTexture? noImage;
	private nint sampler;

	/// <summary>Gets the largest width and height of a picture.</summary>
	public int MaxTextureSize
	{
		get
		{
			// maxTextureDimension2D is the second one.
			Limits known = this.limits;
			return (int)Math.Min(known.A[1], 65535);
		}
	}

	/// <summary>Gets the largest width and height of the texture of the blurs.</summary>
	public int BlurTextureSize => Math.Min(4096, this.MaxTextureSize);

	/// <summary>Gets a value indicating whether <see cref="CompilePictures"/> is done.</summary>
	public bool HasPictures => this.programs[Programs.Length - 1].Pipeline != 0;

	/// <summary>Compiles the shaders of pictures.</summary>
	/// <exception cref="GpuException">The driver refused one.</exception>
	public void CompilePictures()
	{
		if (this.HasPictures)
		{
			return;
		}

		this.Pipeline("load");
		SamplerDescriptor linear = new() { AddressU = 1, AddressV = 1, AddressW = 1, MagFilter = 2, MinFilter = 2, MipmapFilter = 1, LodMax = 32, Anisotropy = 1 };
		this.sampler = this.sampler != 0 ? this.sampler : wgpuDeviceCreateSampler(this.device, &linear);
		nint soften = this.Module("soften.wgsl");
		for (int i = 0; i < SoftenPrograms.Length; i++)
		{
			this.softening[i] = this.RenderPipeline(soften, SoftenPrograms[i], R8, null);
		}

		wgpuShaderModuleRelease(soften);
		nint module = this.Module("picture.wgsl");

		// Premultiplied: one × the source + (1 - its alpha) × the target, or + the target.
		BlendState over = new() { ColorOperation = 1, ColorSource = 2, ColorDestination = 6, AlphaOperation = 1, AlphaSource = 2, AlphaDestination = 6 };
		BlendState add = new() { ColorOperation = 1, ColorSource = 2, ColorDestination = 2, AlphaOperation = 1, AlphaSource = 2, AlphaDestination = 2 };
		BlendState keep = new() { ColorOperation = 1, ColorSource = 1, ColorDestination = 5, AlphaOperation = 1, AlphaSource = 1, AlphaDestination = 5 };
		for (int i = 0; i < Programs.Length; i++)
		{
			BlendState* blend = (GpuProgram)i switch
			{
				GpuProgram.Replace or GpuProgram.Read or GpuProgram.Cover => null,
				GpuProgram.AddBlend or GpuProgram.AddShape => &add,
				GpuProgram.Keep => &keep,
				_ => &over,
			};
			this.programs[i] = this.RenderPipeline(module, Programs[i], Bgra8, blend);
		}

		wgpuShaderModuleRelease(module);
	}

	/// <summary>Returns a texture with undefined contents and one reference.</summary>
	public GpuTexture Rent(int width, int height)
	{
		lock (this.free)
		{
			for (int i = this.free.Count - 1; i >= 0; i--)
			{
				GpuTexture known = this.free[i];
				if (known.Width == width && known.Height == height)
				{
					this.free.RemoveAt(i);
					return known.Share();
				}
			}
		}

		return this.CreateTexture(width, height, Bgra8, TextureCopySrc | TextureCopyDst | TextureBinding | RenderAttachment);
	}

	/// <summary>Removes a reference and keeps the texture for the next picture after the last one. Any thread may call it.</summary>
	public void Return(GpuTexture texture)
	{
		if (!texture.Release())
		{
			return;
		}

		GpuTexture? oldest = texture;
		if (!this.released)
		{
			lock (this.free)
			{
				this.free.Add(texture);
				oldest = null;
				if (this.free.Count > MaxFreeTextures)
				{
					oldest = this.free[0];
					this.free.RemoveAt(0);
				}
			}
		}

		oldest?.Free();
	}

	/// <summary>Writes rows of premultiplied pixels to a texture.</summary>
	public void Write(GpuTexture texture, Rectangle area, void* pixels, int stride)
	{
		TexturePlace place = new() { Texture = texture.Handle, X = (uint)area.X, Y = (uint)area.Y };
		TextureRows rows = new() { BytesPerRow = (uint)stride, RowsPerImage = (uint)area.Height };
		Extent extent = new() { Width = (uint)area.Width, Height = (uint)area.Height, Depth = 1 };
		wgpuQueueWriteTexture(this.queue, &place, pixels, (nuint)(((long)stride * (area.Height - 1)) + (area.Width * 4L)), &rows, &extent);
	}

	/// <summary>Records a copy between two textures, of the same pixels.</summary>
	public void Copy(GpuTexture from, GpuTexture to, Rectangle area) => this.Copy(from, to, area, area.Location);

	/// <summary>Records a copy between two textures.</summary>
	public void Copy(GpuTexture from, GpuTexture to, Rectangle area, Point place) => this.Copy(from, to.Handle, area, place);

	/// <summary>Records a copy to a texture that is not a <see cref="GpuTexture"/>.</summary>
	public void Copy(GpuTexture from, nint to, Rectangle area, Point place)
	{
		TexturePlace source = new() { Texture = from.Handle, X = (uint)area.X, Y = (uint)area.Y };
		TexturePlace target = new() { Texture = to, X = (uint)place.X, Y = (uint)place.Y };
		Extent extent = new() { Width = (uint)area.Width, Height = (uint)area.Height, Depth = 1 };
		wgpuCommandEncoderCopyTextureToTexture(this.encoder, &source, &target, &extent);
	}

	/// <summary>Records the copy of an area of a texture to a buffer without gaps.</summary>
	public void Load(GpuTexture texture, Rectangle area, string buffer)
	{
		this.Upload("load-params", new[] { area.X, area.Y, area.Width, area.Height }, uniform: true);
		this.Create(buffer, (long)area.Width * area.Height * 4);
		(nint pipeline, nint layout) = this.Pipeline("load");
		(nint parameters, ulong size) = this.buffers["load-params"];
		(nint result, ulong resultSize) = this.buffers[buffer];
		BindGroupEntry* entries = stackalloc BindGroupEntry[3];
		entries[0] = new BindGroupEntry { Binding = 0, Buffer = parameters, Size = size };
		entries[1] = new BindGroupEntry { Binding = 1, TextureView = texture.View };
		entries[2] = new BindGroupEntry { Binding = 2, Buffer = result, Size = resultSize };
		this.Dispatch(pipeline, layout, entries, 3, (uint)((area.Width + 7) / 8), (uint)((area.Height + 7) / 8));
	}

	/// <summary>Records the drawing of a recording.</summary>
	/// <param name="target">The picture.</param>
	/// <param name="recording">The shapes. Their order in memory changes.</param>
	/// <param name="opaque">Whether the picture has no alpha.</param>
	/// <param name="dataBuffer">A buffer that takes the place of the data of the recording.</param>
	public void Draw(GpuTexture target, GpuRecording recording, bool opaque, string? dataBuffer = null)
	{
		GpuDraw[] draws = recording.Draws.Items;
		int count = recording.Draws.Count;
		GpuInstance[] instances = recording.Instances.Items;
		if (count > 0)
		{
			float[] size = { target.Width, target.Height, 0, 0 };
			int[] globals = new int[4];
			System.Buffer.BlockCopy(size, 0, globals, 0, 8);
			globals[2] = opaque ? 1 : 0;
			this.Upload("globals", globals, uniform: true);
			this.UploadList("instances", instances, recording.Instances.Count);
			this.UploadList("paints", recording.Paints.Items, recording.Paints.Count);
			if (dataBuffer is null)
			{
				this.UploadList("data", recording.Data.Items, Math.Max(16, (recording.Data.Count + 3) & ~3));
			}
		}

		if (recording.Blurs.Count > 0)
		{
			this.Soften(recording, dataBuffer ?? "data");
		}

		GpuTexture? before = null;
		uint? clear = recording.Clear;
		if (clear is not null && count == 0)
		{
			this.EndPass(this.BeginPass(target, clear));
		}

		int[] levels = Order(draws, count, recording.MaxLevel);
		for (int from = 0; from < count;)
		{
			int level = draws[levels[from]].Level, to = from;
			Rectangle read = Rectangle.Empty;
			for (; to < count && draws[levels[to]].Level == level; to++)
			{
				ref GpuDraw draw = ref draws[levels[to]];
				for (int i = draw.Program == GpuProgram.Read ? draw.First : int.MaxValue; i < (long)draw.First + draw.Count; i++)
				{
					read = read.IsEmpty ? instances[i].Bounds : Rectangle.Union(read, instances[i].Bounds);
				}
			}

			if (!read.IsEmpty)
			{
				if (clear is not null)
				{
					this.EndPass(this.BeginPass(target, clear));
					clear = null;
				}

				before ??= this.Rent(target.Width, target.Height);
				this.Copy(target, before, read);
			}

			nint pass = this.BeginPass(target, clear);
			clear = null;
			GpuProgram program = (GpuProgram)(-1);
			nint group = 0;
			for (; from < to; from++)
			{
				ref GpuDraw draw = ref draws[levels[from]];
				if (draw.Program != program)
				{
					program = draw.Program;
					wgpuRenderPassEncoderSetPipeline(pass, this.programs[(int)program].Pipeline);
				}

				nint next = this.Bind(program, draw.Image, before, dataBuffer ?? "data");
				if (next != group)
				{
					group = next;
					wgpuRenderPassEncoderSetBindGroup(pass, 0, group, 0, 0);
				}

				// Shapes in a row that need nothing else are one draw.
				int end = draw.First + draw.Count;
				while (from + 1 < to && draws[levels[from + 1]] is var after && after.First == end && after.Program == program && after.Image == draw.Image)
				{
					end += after.Count;
					from++;
				}

				wgpuRenderPassEncoderDraw(pass, 4, (uint)(end - draw.First), 0, (uint)draw.First);
			}

			this.EndPass(pass);
		}

		this.bound.Clear();
		if (before is not null)
		{
			this.Return(before);
		}
	}

	/// <summary>Submits the commands without waiting.</summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public void Submit()
	{
		nint commands = wgpuCommandEncoderFinish(this.encoder, 0);
		ThrowIfFailed();
		_ = wgpuQueueSubmitForIndex(this.queue, 1, &commands);
		this.EndCommands(commands);
		_ = wgpuDevicePoll(this.device, 0, null);
		ThrowIfFailed();
	}

	/// <summary>
	/// Waits for everything submitted and gives access to the pixels of an area, until <see cref="Unmap"/>.
	/// </summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public byte* Map(GpuTexture texture, Rectangle area, out int stride)
	{
		stride = ((area.Width * 4) + 255) & ~255;
		ulong size = (ulong)stride * (ulong)area.Height;
		this.Begin();
		nint read = this.Buffer("read", size, MapRead | CopyDst);
		TexturePlace source = new() { Texture = texture.Handle, X = (uint)area.X, Y = (uint)area.Y };
		BufferPlace target = new() { Buffer = read, Rows = new TextureRows { BytesPerRow = (uint)stride, RowsPerImage = (uint)area.Height } };
		Extent extent = new() { Width = (uint)area.Width, Height = (uint)area.Height, Depth = 1 };
		wgpuCommandEncoderCopyTextureToBuffer(this.encoder, &source, &target, &extent);
		nint commands = wgpuCommandEncoderFinish(this.encoder, 0);
		ThrowIfFailed();
		ulong submission = wgpuQueueSubmitForIndex(this.queue, 1, &commands);
		this.EndCommands(commands);
		ThrowIfFailed();
		Volatile.Write(ref *this.mapped, 0);
		wgpuBufferMapAsync(read, 1, 0, (nuint)size, new CallbackInfo { Mode = 3, Callback = Marshal.GetFunctionPointerForDelegate(BufferMapped), User1 = (nint)this.mapped });
		this.WaitForMap(submission);
		byte* pixels = (byte*)wgpuBufferGetConstMappedRange(read, 0, (nuint)size);
		return pixels != null ? pixels : throw new GpuException("the result could not be read.");
	}

	/// <summary>Ends the access of <see cref="Map"/>.</summary>
	public void Unmap() => wgpuBufferUnmap(this.buffers["read"].Handle);

	/// <summary>Returns the draws by level, in their order within a level.</summary>
	private static int[] Order(GpuDraw[] draws, int count, int maxLevel)
	{
		int[] order = new int[count];
		int[] next = new int[maxLevel + 2];
		for (int i = 0; i < count; i++)
		{
			next[draws[i].Level + 1]++;
		}

		for (int level = 1; level < next.Length; level++)
		{
			next[level] += next[level - 1];
		}

		for (int i = 0; i < count; i++)
		{
			order[next[draws[i].Level]++] = i;
		}

		return order;
	}

	/// <summary>
	/// Records the blurs of a recording into a texture: every coverage is reduced, then its rows are blurred, then its
	/// columns, all coverages at once.
	/// </summary>
	private void Soften(GpuRecording recording, string data)
	{
		int width = this.BlurTextureSize, height = 256;
		while (height < recording.BlurRows)
		{
			height *= 2;
		}

		for (int i = 0; i < this.softened.Length; i++)
		{
			if (this.softened[i] is null || this.softened[i]!.Height < height)
			{
				this.softened[i]?.Free();
				this.softened[i] = this.CreateTexture(width, Math.Min(height, width), R8, TextureBinding | RenderAttachment);
			}
		}

		recording.Blurs.Items[0].Texture = (uint)this.softened[0]!.Width | ((uint)this.softened[0]!.Height << 16);
		this.UploadList("blurs", recording.Blurs.Items, recording.Blurs.Count);
		BindGroupEntry* entries = stackalloc BindGroupEntry[3];
		for (int i = 0; i < SoftenPrograms.Length; i++)
		{
			(nint blurs, ulong size) = this.buffers["blurs"];
			entries[0] = new BindGroupEntry { Binding = 0, Buffer = blurs, Size = size };
			int count = 2;
			if (i == 0)
			{
				(nint coverage, ulong bytes) = this.buffers[data];
				entries[1] = new BindGroupEntry { Binding = 1, Buffer = coverage, Size = bytes };
			}
			else
			{
				entries[1] = new BindGroupEntry { Binding = 2, TextureView = this.softened[(i + 1) % 2]!.View };
				entries[2] = new BindGroupEntry { Binding = 3, Sampler = this.sampler };
				count = 3;
			}

			BindGroupDescriptor descriptor = new() { Layout = this.softening[i].Layout, Count = (nuint)count, Entries = entries };
			nint group = wgpuDeviceCreateBindGroup(this.device, &descriptor);
			this.groups.Add(group);
			nint pass = this.BeginPass(this.softened[i % 2]!, 0);
			wgpuRenderPassEncoderSetPipeline(pass, this.softening[i].Pipeline);
			wgpuRenderPassEncoderSetBindGroup(pass, 0, group, 0, 0);
			wgpuRenderPassEncoderDraw(pass, 4, (uint)recording.Blurs.Count, 0, 0);
			this.EndPass(pass);
		}
	}

	private nint Module(string file)
	{
		byte[] code = Encoding.UTF8.GetBytes(Resource(file));
		fixed (byte* c = code)
		{
			WgslSource source = new() { SType = 2, Code = new StringView { Data = c, Length = (nuint)code.Length } };
			ModuleDescriptor description = new() { Next = &source };
			nint module = wgpuDeviceCreateShaderModule(this.device, &description);
			ThrowIfFailed();
			return module;
		}
	}

	private (nint Pipeline, nint Layout) RenderPipeline(nint module, string program, int format, BlendState* blend)
	{
		byte[] vertex = Encoding.UTF8.GetBytes(program == "fsShape" ? "vsShape" : "vs"), fragment = Encoding.UTF8.GetBytes(program);
		fixed (byte* vs = vertex, fs = fragment)
		{
			ColorTargetState target = new() { Format = format, Blend = blend, WriteMask = 15 };
			FragmentState stage = new() { Module = module, EntryPoint = new StringView { Data = fs, Length = (nuint)fragment.Length }, TargetCount = 1, Targets = &target };
			RenderPipelineDescriptor descriptor = new()
			{
				Vertex = new VertexState { Module = module, EntryPoint = new StringView { Data = vs, Length = (nuint)vertex.Length } },
				Primitive = new PrimitiveState { Topology = 5, FrontFace = 1, CullMode = 1 },
				Multisample = new MultisampleState { Count = 1, Mask = uint.MaxValue },
				Fragment = &stage,
			};
			nint pipeline = wgpuDeviceCreateRenderPipeline(this.device, &descriptor);
			ThrowIfFailed();
			return (pipeline, wgpuRenderPipelineGetBindGroupLayout(pipeline, 0));
		}
	}

	private GpuTexture CreateTexture(int width, int height, int format, ulong usage)
	{
		TextureDescriptor descriptor = new()
		{
			Usage = usage,
			Dimension = 2,
			Size = new Extent { Width = (uint)width, Height = (uint)height, Depth = 1 },
			Format = format,
			MipLevels = 1,
			Samples = 1,
		};
		nint handle = wgpuDeviceCreateTexture(this.device, &descriptor);
		ThrowIfFailed();
		return new GpuTexture(handle, width, height).Share();
	}

	private void UploadList<T>(string buffer, T[] items, int count)
		where T : unmanaged
	{
		// Room for the next, somewhat larger drawing.
		ulong size = (ulong)count * (ulong)sizeof(T), capacity = 1 << 12;
		while (capacity < size)
		{
			capacity *= 2;
		}

		if (!this.Fits((long)capacity))
		{
			capacity = size;
		}

		fixed (T* p = items)
		{
			wgpuQueueWriteBuffer(this.queue, this.Buffer(buffer, capacity, Storage | CopyDst), 0, p, (nuint)size);
		}
	}

	private nint Bind(GpuProgram program, GpuTexture? image, GpuTexture? before, string data)
	{
		if (this.bound.TryGetValue((program, image), out nint known))
		{
			return known;
		}

		BindGroupEntry* entries = stackalloc BindGroupEntry[7];
		string[] names = { "globals", "instances", "paints", data };
		for (int i = 0; i < names.Length; i++)
		{
			(nint handle, ulong size) = this.buffers[names[i]];
			entries[i] = new BindGroupEntry { Binding = (uint)i, Buffer = handle, Size = size };
		}

		entries[4] = new BindGroupEntry { Binding = 4, TextureView = (image ?? (this.noImage ??= this.Rent(1, 1))).View };
		int count = 5;
		if (program == GpuProgram.Read)
		{
			entries[count++] = new BindGroupEntry { Binding = 5, TextureView = before!.View };
		}
		else if (program is GpuProgram.Shape or GpuProgram.AddShape)
		{
			entries[count++] = new BindGroupEntry { Binding = 6, TextureView = (this.softened[0] ?? (this.noImage ??= this.Rent(1, 1))).View };
			entries[count++] = new BindGroupEntry { Binding = 7, Sampler = this.sampler };
		}

		BindGroupDescriptor descriptor = new() { Layout = this.programs[(int)program].Layout, Count = (nuint)count, Entries = entries };
		nint group = wgpuDeviceCreateBindGroup(this.device, &descriptor);
		this.groups.Add(group);
		this.bound.Add((program, image), group);
		return group;
	}

	private nint BeginPass(GpuTexture target, uint? clear)
	{
		uint c = clear ?? 0;
		ColorAttachment color = new()
		{
			View = target.View,
			DepthSlice = uint.MaxValue,
			LoadOperation = clear is null ? 1 : 2,
			StoreOperation = 1,
			ClearRed = ((c >> 16) & 0xFF) / 255.0,
			ClearGreen = ((c >> 8) & 0xFF) / 255.0,
			ClearBlue = (c & 0xFF) / 255.0,
			ClearAlpha = (c >> 24) / 255.0,
		};
		RenderPassDescriptor descriptor = new() { ColorCount = 1, Colors = &color };
		return wgpuCommandEncoderBeginRenderPass(this.encoder, &descriptor);
	}

	private void EndPass(nint pass)
	{
		wgpuRenderPassEncoderEnd(pass);
		wgpuRenderPassEncoderRelease(pass);
	}

	private void EndCommands(nint commands)
	{
		wgpuCommandBufferRelease(commands);
		wgpuCommandEncoderRelease(this.encoder);
		foreach (nint group in this.groups)
		{
			wgpuBindGroupRelease(group);
		}

		this.groups.Clear();
		this.trimmer.Change(IdleMilliseconds, Timeout.Infinite);
	}

	private void ReleaseTextures()
	{
		for (int i = 0; i < this.softened.Length; i++)
		{
			this.softened[i]?.Free();
			this.softened[i] = null;
		}

		lock (this.free)
		{
			foreach (GpuTexture texture in this.free)
			{
				texture.Free();
			}

			this.free.Clear();
		}
	}

	private void ReleasePictures()
	{
		this.ReleaseTextures();
		this.noImage?.Free();
		if (this.sampler != 0)
		{
			wgpuSamplerRelease(this.sampler);
		}

		Release(this.programs);
		Release(this.softening);

		static void Release((nint Pipeline, nint Layout)[] all)
		{
			foreach ((nint pipeline, nint layout) in all)
			{
				if (pipeline != 0)
				{
					wgpuBindGroupLayoutRelease(layout);
					wgpuRenderPipelineRelease(pipeline);
				}
			}
		}
	}
}
