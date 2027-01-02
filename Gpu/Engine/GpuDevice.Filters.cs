// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Pixels;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <summary>The filters that take several passes.</summary>
internal sealed unsafe partial class GpuDevice
{
	// The textures between two passes: how many of each, and the pixels from which one may be too large.
	private const int MaxBetween = 4;
	private const int MinBetween = 1 << 16;

	private static readonly string[] FilterPrograms = { "fsColumns", "fsRows", "fsReduce", "fsSpreadX", "fsSpreadY", "fsEnlarge", "fsGlass" };

	private readonly (nint Pipeline, nint Layout)[] filters = new (nint, nint)[FilterPrograms.Length];

	// The colours between two passes.
	private readonly List<GpuTexture>[] between = { new(), new() };

	private enum Filter
	{
		Columns,
		Rows,
		Reduce,
		SpreadX,
		SpreadY,
		Enlarge,
		Glass,
	}

	/// <summary>Records the blur of an area of a texture, in place.</summary>
	/// <param name="texture">The picture.</param>
	/// <param name="area">The pixels.</param>
	/// <param name="boxSize">The size of the first two of the three boxes of <see cref="GaussianBlur"/>.</param>
	/// <param name="edge">What is outside the area.</param>
	/// <param name="tint">A premultiplied colour for the alpha, or <see langword="null"/>.</param>
	/// <param name="opaque">Whether the picture has no alpha.</param>
	public void Blur(GpuTexture texture, Rectangle area, int boxSize, BlurEdge edge, uint? tint, bool opaque)
	{
		GpuStep last = new() { Place = area, Flags = (tint is null ? 0 : GpuStep.Tinted) | (opaque ? GpuStep.Opaque : 0) };
		if (tint is { } c)
		{
			last.Tint = Channels(c);
		}

		this.Blur(texture, area, boxSize, edge, Filter.Enlarge, last, texture, Array.Empty<float>());
	}

	/// <summary>Records drawing glass.</summary>
	/// <param name="picture">The picture behind it.</param>
	/// <param name="layer">What gets the glass, in all of its pixels.</param>
	/// <param name="job">The glass; the GPU can do its blur (<see cref="GpuOperations.Supports(float)"/>).</param>
	public void Glass(GpuTexture picture, GpuTexture layer, in GlassJob job)
	{
		GpuStep last = new()
		{
			Place = new Rectangle(Point.Empty, job.Bounds.Size),
			Area = new Rectangle(job.Bounds.X - job.Area.X, job.Bounds.Y - job.Area.Y, job.Area.Width, job.Area.Height),
			Tint = Channels(job.Tint),
		};
		float[] numbers = { job.Radius, job.Edge, job.Depth, job.Highlight, Math.Min(job.Saturation, 16F), job.Scale };
		this.Blur(picture, job.Area, GpuOperations.BoxSize(job.Deviation), BlurEdge.Duplicate, Filter.Glass, last, layer, numbers);
	}

	private static System.Numerics.Vector4 Channels(uint c) => new System.Numerics.Vector4((c >> 16) & 0xFF, (c >> 8) & 0xFF, c & 0xFF, c >> 24) / 255F;

	/// <summary>Records the passes of a blur; the last one takes the reduced result to a target, with numbers of its own.</summary>
	private void Blur(GpuTexture texture, Rectangle area, int boxSize, BlurEdge edge, Filter filter, GpuStep last, GpuTexture target, float[] more)
	{
		int reduction = GpuBlurAxis.Reduction(boxSize);
		GpuBlurAxis x = GpuBlurAxis.Get(area.Width, boxSize, reduction, edge == BlurEdge.Duplicate), y = GpuBlurAxis.Get(area.Height, boxSize, reduction, edge == BlurEdge.Duplicate);
		int padding = x.Padding;
		Rectangle all = new(0, 0, x.Texels + (2 * padding), y.Texels + (2 * padding));
		GpuTexture first = this.Between(0, all.Size), second = this.Between(1, all.Size);
		GpuStep[] steps = new GpuStep[4];
		steps[0] = new GpuStep { ScaleX = reduction, ScaleY = reduction, Padding = padding };
		steps[0].Area = area;
		steps[0].Place = all;
		steps[0].Taps = new Size(Math.Max(1, reduction / 2), Math.Max(1, reduction / 2));
		steps[1] = Spread(x, 0, all);
		steps[2] = Spread(y, x.Numbers.Length, all);
		last.ScaleX = last.ScaleY = reduction;
		last.Padding = padding;
		last.First = x.Numbers.Length + y.Numbers.Length;
		steps[3] = last;
		float[] weights = new float[last.First + more.Length];
		x.Numbers.CopyTo(weights, 0);
		y.Numbers.CopyTo(weights, x.Numbers.Length);
		more.CopyTo(weights, last.First);
		SetTarget(ref steps[0], first);
		SetTarget(ref steps[1], second);
		SetTarget(ref steps[2], first);
		SetTarget(ref steps[3], target);
		this.UploadList("steps", steps, steps.Length);
		this.UploadList("numbers", weights, weights.Length);
		this.Pass(Filter.Reduce, 0, texture, first);
		this.Pass(Filter.SpreadX, 1, first, second);
		this.Pass(Filter.SpreadY, 2, second, first);
		this.Pass(filter, 3, first, target);

		static GpuStep Spread(GpuBlurAxis axis, int first, Rectangle place) => new()
		{
			Place = place,
			Area = new Rectangle(axis.Near, axis.Far, axis.Columns, first + axis.Table),
			Taps = new Size(axis.Texels, 0),
			First = first,
			Count = axis.Pairs,
			Padding = axis.Padding,
		};
	}

	/// <summary>Records the passes that reduce the images of a recording.</summary>
	/// <param name="recording">The recording.</param>
	/// <param name="only">Where the only image goes instead of its own texture, if anywhere.</param>
	private void Reduce(GpuRecording recording, GpuTexture? only = null)
	{
		GpuStep[] steps = recording.Steps.Items;
		Size size = default;
		for (int i = 0; i < recording.Reduced.Count; i++)
		{
			Rectangle place = steps[recording.Reduced.Items[i].Step].Place;
			size = new Size(Math.Max(size.Width, place.Width), Math.Max(size.Height, place.Height));
		}

		GpuTexture columns = this.Between(0, size);
		for (int i = 0; i < recording.Reduced.Count; i++)
		{
			ref GpuReduced image = ref recording.Reduced.Items[i];
			SetTarget(ref steps[image.Step], columns);
			SetTarget(ref steps[image.Step + 1], only ?? image.Target);
		}

		this.UploadList("steps", steps, recording.Steps.Count);
		this.UploadList("numbers", recording.Numbers.Items, recording.Numbers.Count);
		for (int i = 0; i < recording.Reduced.Count; i++)
		{
			ref GpuReduced image = ref recording.Reduced.Items[i];
			this.Pass(Filter.Columns, image.Step, image.Source, columns);
			this.Pass(Filter.Rows, image.Step + 1, columns, only ?? image.Target);
		}
	}

	private static void SetTarget(ref GpuStep step, GpuTexture target)
	{
		step.Width = target.Width;
		step.Height = target.Height;
	}

	private void CompileFilters()
	{
		nint module = this.Module("filter.wgsl");
		for (int i = 0; i < FilterPrograms.Length; i++)
		{
			this.filters[i] = this.RenderPipeline(module, FilterPrograms[i], (Filter)i is Filter.Rows or Filter.Enlarge or Filter.Glass ? Bgra8 : Rgba16Float, null);
		}

		wgpuShaderModuleRelease(module);
	}

	/// <summary>Returns a texture of at least a size for the colours between two passes.</summary>
	private GpuTexture Between(int index, Size size)
	{
		// A pass writes all of its target, whatever it needs of it: one that is much too large takes longer than the filter.
		List<GpuTexture> all = this.between[index];
		long pixels = (long)size.Width * size.Height;
		for (int i = all.Count - 1; i >= 0; i--)
		{
			GpuTexture known = all[i];
			if (known.Width >= size.Width && known.Height >= size.Height && (long)known.Width * known.Height <= Math.Max(MinBetween, 2 * pixels))
			{
				// The last one is the one that stays longest.
				all.RemoveAt(i);
				all.Add(known);
				return known;
			}
		}

		if (all.Count == MaxBetween)
		{
			all[0].Free();
			all.RemoveAt(0);
		}

		// Room for the next, somewhat larger one.
		int width = Math.Min((size.Width + 63) & ~63, this.MaxTextureSize), height = Math.Min((size.Height + 63) & ~63, this.MaxTextureSize);
		GpuTexture texture = this.CreateTexture(width, height, Rgba16Float, TextureBinding | RenderAttachment, bytesPerPixel: 8);
		all.Add(texture);
		return texture;
	}

	private void Pass(Filter filter, int step, GpuTexture source, GpuTexture target)
	{
		(nint pipeline, nint layout) = this.filters[(int)filter];
		BindGroupEntry* entries = stackalloc BindGroupEntry[5];
		int count = 0;
		entries[count++] = this.Part(0, "steps");
		if (filter is Filter.SpreadX or Filter.SpreadY or Filter.Glass)
		{
			entries[count++] = this.Part(1, "numbers");
		}

		source.Batch = this.batch;
		entries[count++] = new BindGroupEntry { Binding = 2, TextureView = source.View };
		entries[count++] = new BindGroupEntry { Binding = 3, Sampler = this.sampler };
		if (filter is Filter.Columns or Filter.Rows)
		{
			entries[count++] = this.Part(4, "numbers");
		}

		BindGroupDescriptor descriptor = new() { Layout = layout, Count = (nuint)count, Entries = entries };
		nint group = wgpuDeviceCreateBindGroup(this.device, &descriptor);
		this.groups.Add(group);

		// Only the last pass of a blur leaves pixels of its target alone.
		nint pass = this.BeginPass(target, filter == Filter.Enlarge ? null : 0);
		wgpuRenderPassEncoderSetPipeline(pass, pipeline);
		wgpuRenderPassEncoderSetBindGroup(pass, 0, group, 0, 0);
		wgpuRenderPassEncoderDraw(pass, 4, 1, 0, (uint)step);
		this.EndPass(pass);
	}
}
