// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A single colour (GDI+ <c>SolidBrush</c>). Independent of the transform and the pixel offset.
/// </summary>
internal sealed class SolidPaint : IPaintSource
{
	/// <summary>Initializes a new instance of the <see cref="SolidPaint"/> class.</summary>
	/// <param name="argb">The straight (non-premultiplied) colour, 0xAARRGGBB.</param>
	public SolidPaint(uint argb)
	{
		this.Argb = argb;
		this.Premultiplied = PaintColor.Premultiply(argb);
	}

	/// <summary>Gets the straight colour.</summary>
	public uint Argb { get; }

	/// <summary>Gets the premultiplied colour written to every pixel.</summary>
	public uint Premultiplied { get; }

	/// <inheritdoc/>
	public bool IsOpaque => (this.Argb >> 24) == 255;

	/// <inheritdoc/>
	public void GetSpan(int x, int y, Span<uint> destination) => destination.Fill(this.Premultiplied);
}
