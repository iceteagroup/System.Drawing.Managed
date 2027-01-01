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
	private const int MaxFreeReads = 4;

	private static readonly bool IsApple = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

	// The drawings and the uploads of a submission.
	private const int MaxBatchParts = 16;
	private const ulong MaxBatchBytes = 4 << 20;
	private static readonly string[] Programs = { "fsBlend", "fsPlain", "fsReplace", "fsRead", "fsShape", "fsBlend", "fsShape", "fsBlend", "fsCover", "fsSolid", "fsFlat", "fsLinear", "fsLinear", "fsCubic", "fsCubic", "fsSolidShape", "fsSolidShape", "fsPicture", "fsPicture", "fsPicture", "fsGradient", "fsGradient", "fsGradient", "fsRadial", "fsRadial", "fsRadial", "fsRadialSlope", "fsRadialSlope", "fsRadialSlope", "fsGradientShape", "fsGradientShape", "fsRadialShape", "fsRadialShape", "fsStroke" };
	private static readonly string[] SoftenPrograms = { "fsReduce", "fsSoftenX", "fsSoftenY" };

	private readonly List<GpuTexture> free = new();
	private readonly List<GpuRead> reads = new();
	private readonly Dictionary<(GpuProgram Program, GpuTexture? Image), nint> bound = new();
	private readonly (nint Pipeline, nint Layout)[] programs = new (nint, nint)[Programs.Length];
	private readonly (nint Pipeline, nint Layout)[] softening = new (nint, nint)[SoftenPrograms.Length];
	private readonly GpuTexture?[] softened = new GpuTexture?[2];

	// What the first of them has: large ones are compared as long as they take to draw.
	private const int MaxLastCoverage = 1 << 20;
	private readonly GpuList<GpuBlur> lastBlurs = new();
	private readonly GpuList<byte> lastCoverage = new();
	private GpuTexture? noImage;
	private nint sampler;
	private int batch;
	private int batchParts;
	private ulong batchBytes;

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

	/// <summary>Returns whether a picture of this size can be here, and come back to memory in one buffer.</summary>
	public bool Holds(int width, int height)
	{
		// 64 million pixels are 256 MB, and a picture that others read needs them twice.
		const long MaxPixels = 1 << 26;
		long stride = ((width * 4L) + 255) & ~255L;
		return Math.Max(width, height) <= this.MaxTextureSize && (long)width * height <= MaxPixels && (ulong)(stride * height) <= this.limits.MaxBufferSize;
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
		this.CompileFilters();
		nint module = this.Module("picture.wgsl");

		// Premultiplied: one × the source + (1 - its alpha) × the target, or + the target.
		BlendState over = new() { ColorOperation = 1, ColorSource = 2, ColorDestination = 6, AlphaOperation = 1, AlphaSource = 2, AlphaDestination = 6 };
		BlendState add = new() { ColorOperation = 1, ColorSource = 2, ColorDestination = 2, AlphaOperation = 1, AlphaSource = 2, AlphaDestination = 2 };
		BlendState keep = new() { ColorOperation = 1, ColorSource = 1, ColorDestination = 5, AlphaOperation = 1, AlphaSource = 1, AlphaDestination = 5 };
		for (int i = 0; i < Programs.Length; i++)
		{
			BlendState* blend = (GpuProgram)i switch
			{
				GpuProgram.Replace or GpuProgram.Read or GpuProgram.Cover or GpuProgram.Flat or GpuProgram.LinearReplace or GpuProgram.CubicReplace or GpuProgram.PictureCover
					or GpuProgram.GradientCover or GpuProgram.RadialCover or GpuProgram.RadialSlopeCover => null,
				GpuProgram.AddBlend or GpuProgram.AddShape or GpuProgram.AddSolidShape or GpuProgram.PictureAdd or GpuProgram.GradientAdd or GpuProgram.RadialAdd or GpuProgram.RadialSlopeAdd
					or GpuProgram.AddGradientShape or GpuProgram.AddRadialShape => &add,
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
	/// <exception cref="GpuException">The device failed.</exception>
	public void Write(GpuTexture texture, Rectangle area, void* pixels, int stride)
	{
		// The queue writes now, which is before the commands that are not submitted.
		if (texture.Batch == this.batch)
		{
			this.Submit();
		}

		TexturePlace place = new() { Texture = texture.Handle, X = (uint)area.X, Y = (uint)area.Y };
		TextureRows rows = new() { BytesPerRow = (uint)stride, RowsPerImage = (uint)area.Height };
		Extent extent = new() { Width = (uint)area.Width, Height = (uint)area.Height, Depth = 1 };
		wgpuQueueWriteTexture(this.queue, &place, pixels, (nuint)(((long)stride * (area.Height - 1)) + (area.Width * 4L)), &rows, &extent);
	}

	/// <summary>Gets or sets whether <see cref="TryCopy"/> does something, whatever the system.</summary>
	internal static bool? CopiesPartsForTests { get; set; }

	/// <summary>Gets or sets whether the next device uses <see cref="GpuShaderText.ReadInFragments"/>, whatever the system.</summary>
	internal static bool? ReadsInFragmentsForTests { get; set; }

	/// <summary>Gets the recordings whose blurs took passes.</summary>
	internal static int SoftenedForTests { get; private set; }

	/// <summary>Records a copy between two textures, of the same pixels.</summary>
	public void Copy(GpuTexture from, GpuTexture to, Rectangle area) => this.Copy(from, to, area, area.Location);

	/// <summary>Records a copy between two textures.</summary>
	public void Copy(GpuTexture from, GpuTexture to, Rectangle area, Point place)
	{
		to.Batch = this.batch;
		this.Copy(from, to.Handle, area, place);
	}

	/// <summary>Records a copy to a texture that is not a <see cref="GpuTexture"/>.</summary>
	public void Copy(GpuTexture from, nint to, Rectangle area, Point place)
	{
		from.Batch = this.batch;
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

	/// <summary>
	/// Records a picture that is no more than a part of another one, pixel for pixel, as a copy. A GPU that draws in tiles
	/// then has one pass less to start; others may have to expand the whole other picture for it. A reduced image that is
	/// all of the picture goes there at once.
	/// </summary>
	private bool TryCopy(GpuTexture target, GpuRecording recording)
	{
		if (recording.Clear != 0 || recording.Draws.Count != 1 || recording.Reduced.Count > 1 || !(recording.Reduced.Count == 1 || (CopiesPartsForTests ?? IsApple)))
		{
			return false;
		}

		ref readonly GpuDraw draw = ref recording.Draws.Items[0];
		if (draw.Count != 1 || draw.Image is not { } image || draw.Program is not (GpuProgram.Picture or GpuProgram.PictureCover or GpuProgram.Replace))
		{
			return false;
		}

		ref readonly GpuInstance instance = ref recording.Instances.Items[draw.First];
		ref readonly GpuPaint paint = ref recording.Paints.Items[(int)instance.Paint];
		Rectangle all = new(0, 0, target.Width, target.Height), part = new(-paint.AnchorX, -paint.AnchorY, target.Width, target.Height);
		if (instance.Coverage != (GpuInstance.Constant | 255) || instance.Bounds != all || paint.Kind != GpuPaintKind.CopyPicture
			|| !new Rectangle(0, 0, image.Width, image.Height).Contains(part))
		{
			return false;
		}

		if (recording.Reduced.Count == 1)
		{
			if (recording.Reduced.Items[0].Target != image || part != new Rectangle(0, 0, image.Width, image.Height))
			{
				return false;
			}

			this.Reduce(recording, target);
			return true;
		}

		this.Copy(image, target, part, Point.Empty);
		return true;
	}

	/// <summary>Records the drawing of a recording.</summary>
	/// <param name="target">The picture.</param>
	/// <param name="recording">The shapes. Their order in memory changes.</param>
	/// <param name="opaque">Whether the picture has no alpha.</param>
	/// <param name="dataBuffer">A buffer of an operation that takes the place of the data of the recording.</param>
	public void Draw(GpuTexture target, GpuRecording recording, bool opaque, string? dataBuffer = null)
	{
		if (!opaque && this.TryCopy(target, recording))
		{
			return;
		}

		recording.GroupAdded();
		GpuDraw[] draws = recording.Draws.Items;
		int count = recording.Draws.Count;
		GpuInstance[] instances = recording.Instances.Items;
		if (count > 0)
		{
			float[] size = { target.Width, target.Height, 0, 0 };
			int[] globals = new int[4];
			System.Buffer.BlockCopy(size, 0, globals, 0, 8);
			globals[2] = opaque ? 1 : 0;
			this.UploadList("globals", globals, globals.Length);
			this.UploadList("instances", instances, recording.Instances.Count);
			this.UploadList("paints", recording.Paints.Items, recording.Paints.Count);
			this.UploadList("data", recording.Data.Items, Math.Max(16, (recording.Data.Count + 3) & ~3));
		}

		if (recording.Reduced.Count > 0)
		{
			this.Reduce(recording);
		}

		if (recording.Blurs.Count > 0)
		{
			this.Soften(recording);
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

				nint next = this.Bind(program, draw.Image, before, dataBuffer);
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

	/// <summary>Starts recording a part of a picture. The commands follow those of the pictures before.</summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public void BeginPicture()
	{
		if (this.encoder == 0)
		{
			this.Begin();
			this.batch++;
			this.batchParts = 0;
			this.batchBytes = 0;
		}
	}

	/// <summary>
	/// Ends the part. A submission takes the driver longer than most drawings, so several go together: until the pixels are
	/// needed, or there is enough to do for the GPU.
	/// </summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public void EndPicture()
	{
		if (++this.batchParts >= MaxBatchParts || this.batchBytes >= MaxBatchBytes)
		{
			this.Submit();
		}
		else
		{
			this.trimmer.Change(IdleMilliseconds, Timeout.Infinite);
			ThrowIfFailed();
		}
	}

	/// <summary>Submits the commands, if there are any, without waiting.</summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public void Submit()
	{
		if (this.encoder == 0)
		{
			return;
		}

		this.CloseUploads();
		nint commands = wgpuCommandEncoderFinish(this.encoder, 0);
		ThrowIfFailed();
		_ = wgpuQueueSubmitForIndex(this.queue, 1, &commands);
		this.EndCommands(commands);
		_ = wgpuDevicePoll(this.device, 0, null);
		ThrowIfFailed();
	}

	/// <summary>
	/// Submits a copy of an area to memory. <see cref="GpuRead.Wait(bool)"/> then waits for it, and needs no device.
	/// </summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public GpuRead Read(GpuTexture texture, Rectangle area)
	{
		int stride = ((area.Width * 4) + 255) & ~255;
		ulong size = (ulong)stride * (ulong)area.Height;
		GpuRead read = this.RentRead(size);
		this.BeginPicture();
		TexturePlace source = new() { Texture = texture.Handle, X = (uint)area.X, Y = (uint)area.Y };
		BufferPlace target = new() { Buffer = read.Buffer, Rows = new TextureRows { BytesPerRow = (uint)stride, RowsPerImage = (uint)area.Height } };
		Extent extent = new() { Width = (uint)area.Width, Height = (uint)area.Height, Depth = 1 };
		wgpuCommandEncoderCopyTextureToBuffer(this.encoder, &source, &target, &extent);
		this.Submit(read, size, stride);
		return read;
	}

	/// <summary>
	/// Submits the commands, and something to wait for that is there when they are done. Reading a pixel of a picture would
	/// do as well, but many GPUs keep what they draw compressed, and expand all of it for that.
	/// </summary>
	/// <exception cref="GpuException">The device failed.</exception>
	public GpuRead Mark()
	{
		const int Size = 16;
		GpuRead read = this.RentRead(Size);
		this.BeginPicture();
		wgpuCommandEncoderCopyBufferToBuffer(this.encoder, this.Buffer("mark", Size, Storage | CopySrc | CopyDst), 0, read.Buffer, 0, Size);
		this.Submit(read, Size, Size);
		return read;
	}

	private void Submit(GpuRead read, ulong size, int stride)
	{
		this.CloseUploads();
		nint commands = wgpuCommandEncoderFinish(this.encoder, 0);
		ThrowIfFailed();
		ulong submission = wgpuQueueSubmitForIndex(this.queue, 1, &commands);
		this.EndCommands(commands);
		ThrowIfFailed();
		read.Start(submission, size, stride);
	}

	/// <summary>Takes a buffer back whose pixels are no longer needed.</summary>
	public void Return(GpuRead read)
	{
		read.End();
		this.reads.Add(read);
		if (this.reads.Count > MaxFreeReads)
		{
			this.reads[0].Free();
			this.reads.RemoveAt(0);
		}
	}

	private GpuRead RentRead(ulong size)
	{
		int best = -1;
		for (int i = 0; i < this.reads.Count; i++)
		{
			if (this.reads[i].Size >= size && (best < 0 || this.reads[i].Size < this.reads[best].Size))
			{
				best = i;
			}
		}

		if (best >= 0)
		{
			GpuRead known = this.reads[best];
			this.reads.RemoveAt(best);
			return known;
		}

		BufferDescriptor descriptor = new() { Usage = MapRead | CopyDst, Size = size };
		nint handle = wgpuDeviceCreateBuffer(this.device, &descriptor);
		ThrowIfFailed();
		return new GpuRead(this.device, handle, size);
	}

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
	private void Soften(GpuRecording recording)
	{
		// The passes clear the whole texture: it is not larger than the blurs so far needed.
		int width = 256, height = 128;
		foreach (GpuTexture? known in this.softened)
		{
			(width, height) = known is null ? (width, height) : (known.Width, known.Height);
		}

		while (width < recording.BlurColumns)
		{
			width *= 2;
		}

		while (height < recording.BlurRows)
		{
			height *= 2;
		}

		(width, height) = (Math.Min(width, this.BlurTextureSize), Math.Min(height, this.BlurTextureSize));

		for (int i = 0; i < this.softened.Length; i++)
		{
			if (this.softened[i] is null || this.softened[i]!.Width < width || this.softened[i]!.Height < height)
			{
				this.softened[i]?.Free();
				this.softened[i] = this.CreateTexture(width, height, R8, TextureBinding | RenderAttachment);
				this.lastBlurs.Count = 0;
			}
		}

		if (this.IsSoftened(recording))
		{
			return;
		}

		recording.Blurs.Items[0].Texture = (uint)this.softened[0]!.Width | ((uint)this.softened[0]!.Height << 16);
		this.UploadList("blurs", recording.Blurs.Items, recording.Blurs.Count);
		BindGroupEntry* entries = stackalloc BindGroupEntry[3];
		for (int i = 0; i < SoftenPrograms.Length; i++)
		{
			entries[0] = this.Part(0, "blurs");
			int count = 2;
			if (i == 0)
			{
				entries[1] = this.Part(1, "data");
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

	/// <summary>
	/// Returns whether the texture has all blurs of a recording from the last one, and remembers them: the titles of a game
	/// glow in every frame, and the three passes take longer than to compare them.
	/// </summary>
	private bool IsSoftened(GpuRecording recording)
	{
		int count = recording.Blurs.Count;
		bool same = count == this.lastBlurs.Count;
		int at = 0;
		for (int i = 0; same && i < count; i++)
		{
			GpuBlur blur = recording.Blurs.Items[i];
			int bytes = blur.SourceWidth * blur.SourceHeight;
			same = Placed(blur) == this.lastBlurs.Items[i] && at + bytes <= this.lastCoverage.Count
				&& recording.Data.Items.AsSpan((int)blur.Offset, bytes).SequenceEqual(this.lastCoverage.Items.AsSpan(at, bytes));
			at += bytes;
		}

		if (same)
		{
			return true;
		}

		SoftenedForTests++;
		this.lastBlurs.Count = this.lastCoverage.Count = 0;
		for (int i = 0; i < count; i++)
		{
			GpuBlur blur = recording.Blurs.Items[i];
			int bytes = blur.SourceWidth * blur.SourceHeight;
			if (this.lastCoverage.Count + (long)bytes > MaxLastCoverage)
			{
				this.lastBlurs.Count = 0;
				return false;
			}

			int to = this.lastCoverage.Extend(bytes);
			recording.Data.Items.AsSpan((int)blur.Offset, bytes).CopyTo(this.lastCoverage.Items.AsSpan(to));
			this.lastBlurs.Add(Placed(blur));
		}

		return false;

		// Where the coverage is in the data, and the size of the texture, do not change the pixels.
		static GpuBlur Placed(GpuBlur blur) => blur with { Offset = 0, Texture = 0 };
	}

	private nint Module(string file)
	{
		string text = Resource(file);
		if (ReadsInFragmentsForTests ?? IsApple)
		{
			text = GpuShaderText.ReadInFragments(text, keep: "SolidVarying");
		}

		byte[] code = Encoding.UTF8.GetBytes(text);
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
		byte[] vertex = Encoding.UTF8.GetBytes(program switch { "fsShape" => "vsShape", "fsSolidShape" => "vsSolidShape", "fsStroke" => "vsStroke", "fsSolid" or "fsFlat" => "vsSolid", "fsLinear" or "fsCubic" => "vsImage", "fsPicture" => "vsPicture", "fsGradient" or "fsRadial" => "vsRamp", "fsRadialSlope" => "vsRadialSlope", "fsGradientShape" or "fsRadialShape" => "vsRampShape", _ => "vs" }), fragment = Encoding.UTF8.GetBytes(program);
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

	private GpuTexture CreateTexture(int width, int height, int format, ulong usage, int bytesPerPixel = 4)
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
		return new GpuTexture(handle, width, height, bytesPerPixel).Share();
	}

	private nint Bind(GpuProgram program, GpuTexture? image, GpuTexture? before, string? dataBuffer)
	{
		if (this.bound.TryGetValue((program, image), out nint known))
		{
			return known;
		}

		BindGroupEntry* entries = stackalloc BindGroupEntry[7];
		string[] names = { "globals", "instances", "paints", "data" };
		for (int i = 0; i < names.Length; i++)
		{
			entries[i] = this.Part((uint)i, names[i]);
		}

		if (dataBuffer is not null)
		{
			(nint handle, ulong size) = this.buffers[dataBuffer];
			entries[3] = new BindGroupEntry { Binding = 3, Buffer = handle, Size = size };
		}

		if (image is not null)
		{
			image.Batch = this.batch;
		}

		entries[4] = new BindGroupEntry { Binding = 4, TextureView = (image ?? (this.noImage ??= this.Rent(1, 1))).View };
		int count = program is GpuProgram.Flat or GpuProgram.Solid or GpuProgram.SolidShape or GpuProgram.AddSolidShape or >= GpuProgram.Gradient ? 4 : 5;
		if (program == GpuProgram.Read)
		{
			entries[count++] = new BindGroupEntry { Binding = 5, TextureView = before!.View };
		}
		else if (program is GpuProgram.Shape or GpuProgram.AddShape or GpuProgram.SolidShape or GpuProgram.AddSolidShape or (>= GpuProgram.GradientShape and < GpuProgram.Stroke))
		{
			entries[count++] = new BindGroupEntry { Binding = 6, TextureView = (this.softened[0] ?? (this.noImage ??= this.Rent(1, 1))).View };
		}

		if (program is GpuProgram.Linear or GpuProgram.LinearReplace or GpuProgram.Cubic or GpuProgram.CubicReplace or GpuProgram.Shape or GpuProgram.AddShape or GpuProgram.SolidShape or GpuProgram.AddSolidShape or (>= GpuProgram.GradientShape and < GpuProgram.Stroke))
		{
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
		target.Batch = this.batch;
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
		this.encoder = 0;
		this.ReuseUploads();
		foreach (nint group in this.groups)
		{
			wgpuBindGroupRelease(group);
		}

		this.groups.Clear();
		this.trimmer.Change(IdleMilliseconds, Timeout.Infinite);
	}

	private void ReleaseTextures()
	{
		this.ReleaseUploads();
		foreach (GpuRead read in this.reads)
		{
			read.Free();
		}

		this.reads.Clear();
		for (int i = 0; i < this.softened.Length; i++)
		{
			this.softened[i]?.Free();
			this.softened[i] = null;
			this.between[i].ForEach(static texture => texture.Free());
			this.between[i].Clear();
		}

		this.lastBlurs.Count = 0;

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
		Release(this.filters);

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
