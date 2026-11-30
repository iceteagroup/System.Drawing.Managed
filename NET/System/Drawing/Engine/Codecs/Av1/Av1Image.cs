// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>The decoded planes of an AV1 frame and their format.</summary>
internal sealed class Av1Image
{
	/// <summary>Initializes a new instance of the <see cref="Av1Image"/> class.</summary>
	/// <param name="sequence">The sequence header.</param>
	/// <param name="header">The frame header.</param>
	/// <param name="planes">The planes, each the visible size of its plane.</param>
	public Av1Image(Av1SequenceHeader sequence, Av1FrameHeader header, Av1Plane[] planes)
		: this(sequence, header, planes, header.UpscaledWidth, header.FrameHeight)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="Av1Image"/> class with an explicit size (a grid of frames).</summary>
	/// <param name="sequence">The sequence header.</param>
	/// <param name="header">The frame header.</param>
	/// <param name="planes">The planes.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	public Av1Image(Av1SequenceHeader sequence, Av1FrameHeader header, Av1Plane[] planes, int width, int height)
	{
		this.Sequence = sequence;
		this.Header = header;
		this.Planes = planes;
		this.Width = width;
		this.Height = height;
	}

	public Av1SequenceHeader Sequence { get; }

	public Av1FrameHeader Header { get; }

	/// <summary>Gets the planes: Y, then U and V unless monochrome; each exactly the visible size of its plane.</summary>
	public Av1Plane[] Planes { get; }

	/// <summary>Gets the width of the image (UpscaledWidth).</summary>
	public int Width { get; }

	/// <summary>Gets the height of the image (FrameHeight).</summary>
	public int Height { get; }
}
