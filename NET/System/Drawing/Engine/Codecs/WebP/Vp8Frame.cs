// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// The Y'CbCr 4:2:0 planes of a VP8 frame, sized to whole macroblocks, with a one-pixel border above and left that
/// holds the out-of-frame prediction edges (127 above, 129 left) and four spare columns on the right.
/// </summary>
internal sealed class Vp8Frame
{
	/// <summary>Initializes a new instance of the <see cref="Vp8Frame"/> class.</summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	public Vp8Frame(int width, int height)
	{
		this.Width = width;
		this.Height = height;
		this.MacroblocksWide = (width + 15) >> 4;
		this.MacroblocksHigh = (height + 15) >> 4;
		this.YStride = (this.MacroblocksWide * 16) + 8;
		this.UVStride = (this.MacroblocksWide * 8) + 8;
		this.YOrigin = this.YStride + 1;
		this.UVOrigin = this.UVStride + 1;
		this.Y = new byte[checked((((this.MacroblocksHigh * 16) + 1) * this.YStride) + 8)];
		this.U = new byte[checked((((this.MacroblocksHigh * 8) + 1) * this.UVStride) + 8)];
		this.V = new byte[this.U.Length];
		InitializeBorder(this.Y, this.YStride, this.MacroblocksHigh * 16);
		InitializeBorder(this.U, this.UVStride, this.MacroblocksHigh * 8);
		InitializeBorder(this.V, this.UVStride, this.MacroblocksHigh * 8);
		this.FilterLevels = new byte[this.MacroblocksWide * this.MacroblocksHigh];
		this.InnerEdges = new bool[this.FilterLevels.Length];
	}

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the number of macroblock columns.</summary>
	public int MacroblocksWide { get; }

	/// <summary>Gets the number of macroblock rows.</summary>
	public int MacroblocksHigh { get; }

	/// <summary>Gets the luma plane.</summary>
	public byte[] Y { get; }

	/// <summary>Gets the Cb plane.</summary>
	public byte[] U { get; }

	/// <summary>Gets the Cr plane.</summary>
	public byte[] V { get; }

	/// <summary>Gets the luma stride.</summary>
	public int YStride { get; }

	/// <summary>Gets the chroma stride.</summary>
	public int UVStride { get; }

	/// <summary>Gets the offset of luma pixel (0, 0).</summary>
	public int YOrigin { get; }

	/// <summary>Gets the offset of chroma pixel (0, 0).</summary>
	public int UVOrigin { get; }

	/// <summary>Gets the loop filter level of every macroblock.</summary>
	public byte[] FilterLevels { get; }

	/// <summary>Gets whether the inner (subblock) edges of every macroblock are filtered.</summary>
	public bool[] InnerEdges { get; }

	private static void InitializeBorder(byte[] plane, int stride, int rows)
	{
		plane.AsSpan(0, stride).Fill(127);
		for (int r = 0; r < rows; r++)
		{
			plane[stride + (r * stride)] = 129;
		}
	}
}
