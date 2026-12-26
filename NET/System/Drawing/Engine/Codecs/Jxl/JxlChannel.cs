// Copyright (c) Ice Tea Group LLC.

using System.Threading;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>A channel of a modular image.</summary>
internal sealed class JxlChannel
{
	private int[]? samples;

	/// <summary>Creates a channel.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="hShift">The logarithm of the horizontal subsampling; -1 for channels that aren't part of the picture.</param>
	/// <param name="vShift">The logarithm of the vertical subsampling; -1 for channels that aren't part of the picture.</param>
	public JxlChannel(int width, int height, int hShift = 0, int vShift = 0)
	{
		this.Width = width;
		this.Height = height;
		this.HShift = hShift;
		this.VShift = vShift;
	}

	/// <summary>Gets the width.</summary>
	public int Width { get; private set; }

	/// <summary>Gets the height.</summary>
	public int Height { get; private set; }

	/// <summary>Gets or sets the logarithm of the horizontal subsampling.</summary>
	public int HShift { get; set; }

	/// <summary>Gets or sets the logarithm of the vertical subsampling.</summary>
	public int VShift { get; set; }

	/// <summary>Gets a value indicating whether the channel has no samples.</summary>
	public bool IsEmpty => this.Width == 0 || this.Height == 0;

	/// <summary>Gets the samples, row by row. They are allocated when they are first used, by any thread.</summary>
	public int[] Samples => this.samples ?? this.Allocate();

	/// <summary>Returns whether another channel has the same size and subsampling.</summary>
	/// <param name="other">The other channel.</param>
	/// <returns>True for the same layout.</returns>
	public bool HasLayoutOf(JxlChannel other) => this.Width == other.Width && this.Height == other.Height && this.HShift == other.HShift && this.VShift == other.VShift;

	/// <summary>Changes the size of a channel whose samples weren't used yet.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	public void Resize(int width, int height)
	{
		this.Width = width;
		this.Height = height;
		this.samples = null;
	}

	/// <summary>Replaces the samples by those of a channel of the same size.</summary>
	/// <param name="other">The other channel.</param>
	public void TakeSamples(JxlChannel other)
	{
		this.Width = other.Width;
		this.Height = other.Height;
		this.samples = other.samples;
	}

	/// <summary>Frees the samples.</summary>
	public void Release() => this.samples = null;

	private int[] Allocate()
	{
		int[] created = new int[checked(this.Width * this.Height)];
		return Interlocked.CompareExchange(ref this.samples, created, null) ?? created;
	}
}
