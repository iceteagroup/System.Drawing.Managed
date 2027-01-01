// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>Takes the rectangles of a shape out of a recording, and puts them into another.</summary>
internal sealed unsafe partial class GpuPicture
{
	private bool keeps;
	private int keptData;
	private Coverage? kept;

	// Whether the rectangles of the shape are joined already.
	private bool known;

	/// <inheritdoc/>
	public override void KeepCoverage() => this.keeps = true;

	/// <inheritdoc/>
	public override object? TakeCoverage(out long size)
	{
		Coverage? coverage = this.kept;
		this.kept = null;
		this.keeps = false;
		size = coverage is null ? 0 : (coverage.Instances.Length * 16L) + coverage.Data.Length;
		return coverage;
	}

	/// <inheritdoc/>
	public override bool TryAddCoverage(object coverage)
	{
		Coverage shape = (Coverage)coverage;
		GpuRecording now = this.recording;
		int start = this.AlignData();
		if (((long)start + shape.Data.Length) / 16 > GpuInstance.MaxCorners)
		{
			return false;
		}

		// First the place: the array may be another one after it.
		int data = now.Data.Extend(shape.Data.Length);
		shape.Data.CopyTo(now.Data.Items, data);
		int first = now.Instances.Extend(shape.Instances.Length);
		Span<GpuInstance> to = now.Instances.Items.AsSpan(first, shape.Instances.Length);
		shape.Instances.CopyTo(to);
		for (int i = 0; i < to.Length; i++)
		{
			ref GpuInstance instance = ref to[i];
			if ((instance.Coverage & GpuInstance.Constant) == 0)
			{
				instance.Coverage += (uint)start;
			}
			else if ((instance.Coverage & GpuInstance.Slanted) != 0)
			{
				instance.Coverage += (uint)(start / 16) << 8;
			}
		}

		this.tilePixels = shape.TilePixels;
		this.known = true;
		return true;
	}

	/// <summary>Makes the next byte of the data one that the corners of a piece can start at.</summary>
	private int AlignData()
	{
		GpuList<byte> data = this.recording.Data;
		data.Extend(-data.Count & 15);
		return data.Count;
	}

	/// <summary>Keeps the rectangles of the shape, with offsets from its own data.</summary>
	private void KeepShape(int count)
	{
		GpuRecording now = this.recording;
		GpuInstance[] instances = now.Instances.Items.AsSpan(this.first, count).ToArray();
		for (int i = 0; i < instances.Length; i++)
		{
			ref GpuInstance instance = ref instances[i];
			if ((instance.Coverage & GpuInstance.Constant) == 0)
			{
				instance.Coverage -= (uint)this.keptData;
			}
			else if ((instance.Coverage & GpuInstance.Slanted) != 0)
			{
				instance.Coverage -= (uint)(this.keptData / 16) << 8;
			}
		}

		this.kept = new Coverage(instances, now.Data.Items.AsSpan(this.keptData, now.Data.Count - this.keptData).ToArray(), this.tilePixels);
		this.keeps = false;
	}

	/// <summary>The rectangles of a shape and their data.</summary>
	private sealed class Coverage(GpuInstance[] instances, byte[] data, long tilePixels)
	{
		public GpuInstance[] Instances { get; } = instances;

		public byte[] Data { get; } = data;

		public long TilePixels { get; } = tilePixels;
	}
}
