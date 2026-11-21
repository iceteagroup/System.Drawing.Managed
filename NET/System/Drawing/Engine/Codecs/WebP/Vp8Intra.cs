// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// VP8 intra prediction (RFC 6386 section 12): the 16×16 luma and 8×8 chroma modes and the ten 4×4 subblock modes.
/// </summary>
/// <remarks>
/// Predictors read their edges from a bordered plane: the row above the frame holds 127 (including the corner) and
/// the column left of the frame holds 129, as the RFC specifies for out-of-frame pixels. Only DC prediction needs to
/// know which edges really exist.
/// </remarks>
[SkipLocalsInit]
internal static class Vp8Intra
{
	/// <summary>Luma/chroma mode DC_PRED.</summary>
	public const int DcPred = 0;

	/// <summary>Luma/chroma mode V_PRED.</summary>
	public const int VPred = 1;

	/// <summary>Luma/chroma mode H_PRED.</summary>
	public const int HPred = 2;

	/// <summary>Luma/chroma mode TM_PRED.</summary>
	public const int TmPred = 3;

	/// <summary>Luma mode B_PRED (each 4×4 subblock predicted on its own).</summary>
	public const int BPred = 4;

	/// <summary>Subblock mode B_DC_PRED.</summary>
	public const int BDc = 0;

	/// <summary>Subblock mode B_TM_PRED.</summary>
	public const int BTm = 1;

	/// <summary>Subblock mode B_VE_PRED.</summary>
	public const int BVe = 2;

	/// <summary>Subblock mode B_HE_PRED.</summary>
	public const int BHe = 3;

	/// <summary>Subblock mode B_LD_PRED.</summary>
	public const int BLd = 4;

	/// <summary>Subblock mode B_RD_PRED.</summary>
	public const int BRd = 5;

	/// <summary>Subblock mode B_VR_PRED.</summary>
	public const int BVr = 6;

	/// <summary>Subblock mode B_VL_PRED.</summary>
	public const int BVl = 7;

	/// <summary>Subblock mode B_HD_PRED.</summary>
	public const int BHd = 8;

	/// <summary>Subblock mode B_HU_PRED.</summary>
	public const int BHu = 9;

	/// <summary>The number of subblock modes.</summary>
	public const int BModeCount = 10;

	/// <summary>
	/// Predicts a <paramref name="size"/>×<paramref name="size"/> block (16 for luma, 8 for chroma) with a whole-block mode.
	/// </summary>
	/// <param name="mode">DC_PRED, V_PRED, H_PRED or TM_PRED.</param>
	/// <param name="size">16 or 8.</param>
	/// <param name="plane">The bordered plane holding the edges.</param>
	/// <param name="offset">The offset of the block's top-left pixel in <paramref name="plane"/>.</param>
	/// <param name="stride">The plane stride.</param>
	/// <param name="hasTop">Whether the block is below the top row of macroblocks.</param>
	/// <param name="hasLeft">Whether the block is right of the left column of macroblocks.</param>
	/// <param name="destination">Receives the prediction.</param>
	/// <param name="destinationOffset">The offset of the prediction's top-left pixel.</param>
	/// <param name="destinationStride">The destination stride.</param>
	public static void PredictBlock(int mode, int size, byte[] plane, int offset, int stride, bool hasTop, bool hasLeft, byte[] destination, int destinationOffset, int destinationStride)
	{
		int above = offset - stride;
		switch (mode)
		{
			case DcPred:
			{
				int shift = size == 16 ? 3 : 2;
				int sum = 0;
				int value;
				if (hasTop)
				{
					for (int i = 0; i < size; i++)
					{
						sum += plane[above + i];
					}
				}

				if (hasLeft)
				{
					for (int i = 0; i < size; i++)
					{
						sum += plane[offset - 1 + (i * stride)];
					}
				}

				if (hasTop && hasLeft)
				{
					value = (sum + size) >> (shift + 2);
				}
				else if (hasTop || hasLeft)
				{
					value = (sum + (size >> 1)) >> (shift + 1);
				}
				else
				{
					value = 128;
				}

				for (int r = 0; r < size; r++)
				{
					destination.AsSpan(destinationOffset + (r * destinationStride), size).Fill((byte)value);
				}

				break;
			}

			case VPred:
				for (int r = 0; r < size; r++)
				{
					Buffer.BlockCopy(plane, above, destination, destinationOffset + (r * destinationStride), size);
				}

				break;
			case HPred:
				for (int r = 0; r < size; r++)
				{
					destination.AsSpan(destinationOffset + (r * destinationStride), size).Fill(plane[offset - 1 + (r * stride)]);
				}

				break;
			default:
			{
				int corner = plane[above - 1];
				for (int r = 0; r < size; r++)
				{
					int left = plane[offset - 1 + (r * stride)] - corner;
					int d = destinationOffset + (r * destinationStride);
					for (int c = 0; c < size; c++)
					{
						destination[d + c] = Vp8Transforms.Clamp255(left + plane[above + c]);
					}
				}

				break;
			}
		}
	}

	/// <summary>Predicts one 4×4 luma subblock (RFC 6386 section 12.3).</summary>
	/// <param name="mode">The subblock mode.</param>
	/// <param name="plane">The plane holding the edges.</param>
	/// <param name="offset">The offset of the subblock's top-left pixel.</param>
	/// <param name="stride">The plane stride.</param>
	/// <param name="aboveRight">The four pixels above and right of the subblock (A[4..7]).</param>
	/// <param name="destination">Receives the prediction.</param>
	/// <param name="destinationOffset">The offset of the prediction's top-left pixel.</param>
	/// <param name="destinationStride">The destination stride.</param>
	public static void PredictSubblock(int mode, byte[] plane, int offset, int stride, ReadOnlySpan<byte> aboveRight, byte[] destination, int destinationOffset, int destinationStride)
	{
		Span<int> e = stackalloc int[13];
		Edges(plane, offset, stride, aboveRight, e);
		Span<byte> b = stackalloc byte[16];
		Subblock(mode, e, b);
		for (int r = 0; r < 4; r++)
		{
			b.Slice(r * 4, 4).CopyTo(destination.AsSpan(destinationOffset + (r * destinationStride), 4));
		}
	}

	/// <summary>Predicts one 4×4 luma subblock with every mode: mode <c>m</c> goes to bytes 16m..16m+15 (rows of 4).</summary>
	/// <param name="plane">The plane holding the edges.</param>
	/// <param name="offset">The offset of the subblock's top-left pixel.</param>
	/// <param name="stride">The plane stride.</param>
	/// <param name="aboveRight">The four pixels above and right of the subblock.</param>
	/// <param name="destination">Receives 160 bytes.</param>
	public static void PredictAllSubblocks(byte[] plane, int offset, int stride, ReadOnlySpan<byte> aboveRight, Span<byte> destination)
	{
		Span<int> e = stackalloc int[13];
		Edges(plane, offset, stride, aboveRight, e);
		for (int mode = 0; mode < BModeCount; mode++)
		{
			Subblock(mode, e, destination.Slice(mode * 16, 16));
		}
	}

	private static void Edges(byte[] plane, int offset, int stride, ReadOnlySpan<byte> aboveRight, Span<int> e)
	{
		// E[0..12]: L[3], L[2], L[1], L[0], P, A[0..7]; so A[i] = E[5 + i], L[i] = E[3 - i], P = E[4].
		int above = offset - stride;
		e[4] = plane[above - 1];
		for (int i = 0; i < 4; i++)
		{
			e[5 + i] = plane[above + i];
			e[3 - i] = plane[offset - 1 + (i * stride)];
			e[9 + i] = aboveRight[i];
		}
	}

	private static void Subblock(int mode, ReadOnlySpan<int> e, Span<byte> b)
	{
		switch (mode)
		{
			case BDc:
			{
				int v = 4;
				for (int i = 0; i < 4; i++)
				{
					v += e[5 + i] + e[3 - i];
				}

				b.Fill((byte)(v >> 3));
				break;
			}

			case BTm:
				for (int r = 0; r < 4; r++)
				{
					for (int c = 0; c < 4; c++)
					{
						b[(r * 4) + c] = Vp8Transforms.Clamp255(e[3 - r] + e[5 + c] - e[4]);
					}
				}

				break;
			case BVe:
				for (int c = 0; c < 4; c++)
				{
					byte v = Avg3(e[4 + c], e[5 + c], e[6 + c]);
					b[c] = b[4 + c] = b[8 + c] = b[12 + c] = v;
				}

				break;
			case BHe:
			{
				// Rows: avg3(P, L0, L1), avg3(L0, L1, L2), avg3(L1, L2, L3), avg3(L2, L3, L3).
				byte r0 = Avg3(e[4], e[3], e[2]);
				byte r1 = Avg3(e[3], e[2], e[1]);
				byte r2 = Avg3(e[2], e[1], e[0]);
				byte r3 = Avg3(e[1], e[0], e[0]);
				b.Slice(0, 4).Fill(r0);
				b.Slice(4, 4).Fill(r1);
				b.Slice(8, 4).Fill(r2);
				b.Slice(12, 4).Fill(r3);
				break;
			}

			case BLd:
			{
				// A[i] = e[5 + i].
				b[0] = Avg3(e[5], e[6], e[7]);
				b[1] = b[4] = Avg3(e[6], e[7], e[8]);
				b[2] = b[5] = b[8] = Avg3(e[7], e[8], e[9]);
				b[3] = b[6] = b[9] = b[12] = Avg3(e[8], e[9], e[10]);
				b[7] = b[10] = b[13] = Avg3(e[9], e[10], e[11]);
				b[11] = b[14] = Avg3(e[10], e[11], e[12]);
				b[15] = Avg3(e[11], e[12], e[12]);
				break;
			}

			case BRd:
				b[12] = Avg3(e[0], e[1], e[2]);
				b[13] = b[8] = Avg3(e[1], e[2], e[3]);
				b[14] = b[9] = b[4] = Avg3(e[2], e[3], e[4]);
				b[15] = b[10] = b[5] = b[0] = Avg3(e[3], e[4], e[5]);
				b[11] = b[6] = b[1] = Avg3(e[4], e[5], e[6]);
				b[7] = b[2] = Avg3(e[5], e[6], e[7]);
				b[3] = Avg3(e[6], e[7], e[8]);
				break;
			case BVr:
				b[12] = Avg3(e[1], e[2], e[3]);
				b[8] = Avg3(e[2], e[3], e[4]);
				b[13] = b[4] = Avg3(e[3], e[4], e[5]);
				b[9] = b[0] = Avg2(e[4], e[5]);
				b[14] = b[5] = Avg3(e[4], e[5], e[6]);
				b[10] = b[1] = Avg2(e[5], e[6]);
				b[15] = b[6] = Avg3(e[5], e[6], e[7]);
				b[11] = b[2] = Avg2(e[6], e[7]);
				b[7] = Avg3(e[6], e[7], e[8]);
				b[3] = Avg2(e[7], e[8]);
				break;
			case BVl:
				// A = e + 5.
				b[0] = Avg2(e[5], e[6]);
				b[4] = Avg3(e[5], e[6], e[7]);
				b[8] = b[1] = Avg2(e[6], e[7]);
				b[5] = b[12] = Avg3(e[6], e[7], e[8]);
				b[9] = b[2] = Avg2(e[7], e[8]);
				b[13] = b[6] = Avg3(e[7], e[8], e[9]);
				b[10] = b[3] = Avg2(e[8], e[9]);
				b[14] = b[7] = Avg3(e[8], e[9], e[10]);
				b[11] = Avg3(e[9], e[10], e[11]);
				b[15] = Avg3(e[10], e[11], e[12]);
				break;
			case BHd:
				b[12] = Avg2(e[0], e[1]);
				b[13] = Avg3(e[0], e[1], e[2]);
				b[8] = b[14] = Avg2(e[1], e[2]);
				b[9] = b[15] = Avg3(e[1], e[2], e[3]);
				b[10] = b[4] = Avg2(e[2], e[3]);
				b[11] = b[5] = Avg3(e[2], e[3], e[4]);
				b[6] = b[0] = Avg2(e[3], e[4]);
				b[7] = b[1] = Avg3(e[3], e[4], e[5]);
				b[2] = Avg3(e[4], e[5], e[6]);
				b[3] = Avg3(e[5], e[6], e[7]);
				break;
			default:
			{
				// B_HU_PRED, with L[i] = e[3 - i].
				int l0 = e[3];
				int l1 = e[2];
				int l2 = e[1];
				int l3 = e[0];
				b[0] = Avg2(l0, l1);
				b[1] = Avg3(l0, l1, l2);
				b[2] = b[4] = Avg2(l1, l2);
				b[3] = b[5] = Avg3(l1, l2, l3);
				b[6] = b[8] = Avg2(l2, l3);
				b[7] = b[9] = Avg3(l2, l3, l3);
				b[10] = b[11] = b[12] = b[13] = b[14] = b[15] = (byte)l3;
				break;
			}
		}
	}

	private static byte Avg3(int x, int y, int z) => (byte)((x + y + y + z + 2) >> 2);

	private static byte Avg2(int x, int y) => (byte)((x + y + 1) >> 1);
}
