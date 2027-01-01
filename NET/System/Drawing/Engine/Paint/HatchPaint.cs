// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A GDI+ <c>HatchBrush</c>: an 8x8 two-colour pattern repeated in device space.
/// </summary>
/// <remarks>
/// GDI+ draws hatch patterns in device pixels, aligned to the Graphics rendering origin (<c>Graphics.RenderingOrigin</c>,
/// default 0,0): the world transform and the page unit neither scale nor rotate them (the <c>HatchBrush</c> class has no
/// transform, and <c>Graphics.RenderingOrigin</c> is documented as the origin for dither and hatch brushes). The pixel
/// offset mode does not move the pattern either. GDI+ parity: unverified (pixel offset Half moving the pattern by a
/// pixel; check with a golden image).
/// </remarks>
internal sealed class HatchPaint : IPaintSource
{
	// GDI+ goldens: the diagonal styles are drawn antialiased, the line pixels with 234/255 of the foreground and
	// their horizontal neighbours with 64/255 (blended over the background colour).
	private const uint LineWeight = 234;
	private const uint NeighbourWeight = 64;

	private readonly uint[] cells = new uint[64];
	private readonly int originX;
	private readonly int originY;

	/// <summary>Initializes a new instance of the <see cref="HatchPaint"/> class.</summary>
	/// <param name="style">The hatch style.</param>
	/// <param name="foreArgb">The straight colour of the set pattern bits (lines), 0xAARRGGBB.</param>
	/// <param name="backArgb">The straight colour of the clear pattern bits, 0xAARRGGBB.</param>
	/// <param name="renderingOrigin">The device pixel where the pattern's top-left cell corner lies.</param>
	/// <exception cref="ArgumentException">The style is not a GDI+ hatch style.</exception>
	public HatchPaint(PaintHatchStyle style, uint foreArgb, uint backArgb, Point renderingOrigin = default)
	{
		ReadOnlySpan<byte> rows = HatchPatterns.Get(style);
		this.Style = style;
		uint fore = PaintColor.Premultiply(foreArgb);
		uint back = PaintColor.Premultiply(backArgb);
		bool smooth = style is PaintHatchStyle.ForwardDiagonal or PaintHatchStyle.BackwardDiagonal or PaintHatchStyle.DiagonalCross;
		for (int r = 0; r < 8; r++)
		{
			for (int c = 0; c < 8; c++)
			{
				bool set = (rows[r] & (0x80 >> c)) != 0;
				uint weight = set ? 255U : 0U;
				if (smooth)
				{
					bool neighbour = (rows[r] & (0x80 >> ((c + 1) & 7))) != 0 || (rows[r] & (0x80 >> ((c + 7) & 7))) != 0;
					weight = set ? LineWeight : neighbour ? NeighbourWeight : 0U;
				}

				this.cells[(r * 8) + c] = weight == 255 ? fore : weight == 0 ? back : Lerp(back, fore, weight);
			}
		}

		this.IsOpaque = (foreArgb >> 24) == 255 && (backArgb >> 24) == 255;
		this.originX = renderingOrigin.X;
		this.originY = renderingOrigin.Y;
	}

	/// <summary>Gets the hatch style.</summary>
	public PaintHatchStyle Style { get; }

	/// <summary>Gets the premultiplied colours of the eight by eight pixels that repeat, in rows.</summary>
	public uint[] Cells => this.cells;

	/// <summary>Gets the device pixel of the first one.</summary>
	public Point Origin => new(this.originX, this.originY);

	/// <inheritdoc/>
	public bool IsOpaque { get; }

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void GetSpan(int x, int y, Span<uint> destination)
	{
		if (destination.IsEmpty)
		{
			return;
		}

		int row = ((y - this.originY) & 7) * 8;
		int phase = (x - this.originX) & 7;

		// One period of the row, rotated so that it starts at x, as four pixel pairs stored in turn (small stores, not
		// span copies: the Mono JIT calls a memmove for each copy, which made it most of a hatch fill's time).
		ref uint cells = ref this.cells[row];
		Span<uint> period = stackalloc uint[8];
		for (int i = 0; i < 8; i++)
		{
			period[i] = Unsafe.Add(ref cells, (phase + i) & 7);
		}

		int n = destination.Length;
		ref uint d = ref MemoryMarshal.GetReference(destination);
		ref ulong pairs = ref Unsafe.As<uint, ulong>(ref MemoryMarshal.GetReference(period));
		ulong p0 = pairs, p1 = Unsafe.Add(ref pairs, 1), p2 = Unsafe.Add(ref pairs, 2), p3 = Unsafe.Add(ref pairs, 3);
		int k = 0;
		for (; k + 8 <= n; k += 8)
		{
			ref byte o = ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref d, k));
			Unsafe.WriteUnaligned(ref o, p0);
			Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, 8), p1);
			Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, 16), p2);
			Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, 24), p3);
		}

		for (; k < n; k++)
		{
			Unsafe.Add(ref d, k) = period[k & 7];
		}
	}

	private static uint Lerp(uint a, uint b, uint weight)
	{
		uint result = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			uint ca = (a >> shift) & 0xFF, cb = (b >> shift) & 0xFF;
			uint v = (uint)((((int)cb - (int)ca) * (int)weight) + (255 * (int)ca) + 127) / 255;
			result |= v << shift;
		}

		return result;
	}
}
