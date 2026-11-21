// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The glyph variations of a TrueType variable font (gvar): per glyph, tuples of point deltas that move the outline
/// points (and the four phantom points) of an instance. Points a tuple does not list get their deltas by interpolation
/// from the listed points of their contour ("Inferred deltas for un-referenced point numbers").
/// </summary>
internal sealed class GvarTable
{
	private const int SharedPointNumbers = 0x8000;
	private const int CountMask = 0x0FFF;
	private const int EmbeddedPeakTuple = 0x8000;
	private const int IntermediateRegion = 0x4000;
	private const int PrivatePointNumbers = 0x2000;
	private const int TupleIndexMask = 0x0FFF;

	private readonly byte[] data;
	private readonly int axisCount;
	private readonly float[] sharedTuples;
	private readonly int glyphCount;
	private readonly bool longOffsets;
	private readonly int dataArrayOffset;

	private GvarTable(byte[] data, int axisCount, float[] sharedTuples, int glyphCount, bool longOffsets, int dataArrayOffset)
	{
		this.data = data;
		this.axisCount = axisCount;
		this.sharedTuples = sharedTuples;
		this.glyphCount = glyphCount;
		this.longOffsets = longOffsets;
		this.dataArrayOffset = dataArrayOffset;
	}

	/// <summary>Parses the table.</summary>
	/// <param name="data">The table data.</param>
	/// <returns>The table.</returns>
	public static GvarTable Parse(byte[] data)
	{
		ReadOnlySpan<byte> d = data;
		int axisCount = BigEndian.U16(d, 4);
		int sharedCount = BigEndian.U16(d, 6);
		int sharedOffset = (int)BigEndian.U32(d, 8);
		int glyphCount = BigEndian.U16(d, 12);
		int flags = BigEndian.U16(d, 14);
		int dataArray = (int)BigEndian.U32(d, 16);
		var shared = new float[sharedCount * axisCount];
		for (int i = 0; i < shared.Length; i++)
		{
			shared[i] = BigEndian.F2Dot14(d, sharedOffset + (2 * i));
		}

		return new GvarTable(data, axisCount, shared, glyphCount, (flags & 1) != 0, dataArray);
	}

	/// <summary>
	/// Adds the deltas of <paramref name="glyph"/> at <paramref name="variation"/> to <paramref name="dx"/> and
	/// <paramref name="dy"/> (one entry per point, the four phantom points last).
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="variation">The instance.</param>
	/// <param name="x">The original x of the points (for the interpolation of unlisted points), or empty for none (composite glyphs).</param>
	/// <param name="y">The original y of the points.</param>
	/// <param name="contourEnds">The last point of each contour (simple glyphs), or empty.</param>
	/// <param name="dx">The x deltas to add to.</param>
	/// <param name="dy">The y deltas to add to.</param>
	/// <returns>Whether the glyph has variation data.</returns>
	public bool AddDeltas(int glyph, FontVariation variation, ReadOnlySpan<float> x, ReadOnlySpan<float> y, ReadOnlySpan<int> contourEnds, Span<float> dx, Span<float> dy)
	{
		if ((uint)glyph >= (uint)this.glyphCount)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.data;
		int start = this.GlyphOffset(glyph), end = this.GlyphOffset(glyph + 1);
		if (end <= start || start < 0 || end > d.Length)
		{
			return false;
		}

		ReadOnlySpan<byte> g = d.Slice(start, end - start);
		return AddTupleDeltas(g, BigEndian.U16(g, 0), 4, BigEndian.U16(g, 2), this.axisCount, this.sharedTuples, variation, x, y, contourEnds, dx, dy);
	}

	/// <summary>
	/// Adds the deltas of a tuple variation store (the variation data of a gvar glyph, or cvar) at
	/// <paramref name="variation"/> to <paramref name="dx"/> (and <paramref name="dy"/>). Points no tuple lists get
	/// inferred deltas when <paramref name="contourEnds"/> is given, else none (cvar).
	/// </summary>
	/// <param name="g">The data the offsets are relative to.</param>
	/// <param name="tupleCount">The tupleVariationCount field (flags and count).</param>
	/// <param name="header">The offset of the first tuple variation header.</param>
	/// <param name="serialized">The offset of the serialized data.</param>
	/// <param name="axisCount">The number of axes.</param>
	/// <param name="sharedTuples">The shared peak tuples (gvar), or empty.</param>
	/// <param name="variation">The instance.</param>
	/// <param name="x">The original x of the points (for the interpolation of unlisted points), or empty.</param>
	/// <param name="y">The original y of the points.</param>
	/// <param name="contourEnds">The last point of each contour, or empty for no inferred deltas.</param>
	/// <param name="dx">The (x) deltas to add to, one per point.</param>
	/// <param name="dy">The y deltas to add to, or empty when the deltas are one-dimensional (cvar).</param>
	/// <returns>Whether the data was read.</returns>
	internal static bool AddTupleDeltas(
		ReadOnlySpan<byte> g,
		int tupleCount,
		int header,
		int serialized,
		int axisCount,
		float[] sharedTuples,
		FontVariation variation,
		ReadOnlySpan<float> x,
		ReadOnlySpan<float> y,
		ReadOnlySpan<int> contourEnds,
		Span<float> dx,
		Span<float> dy)
	{
		int pointCount = dx.Length;
		bool twoDimensional = !dy.IsEmpty;
		int at = serialized;
		int[]? sharedPoints = null;
		if ((tupleCount & SharedPointNumbers) != 0)
		{
			sharedPoints = ReadPoints(g, ref at, pointCount);
		}

		Span<float> peak = stackalloc float[axisCount];
		Span<float> intermediateStart = stackalloc float[axisCount];
		Span<float> intermediateEnd = stackalloc float[axisCount];
		float[] tx = new float[pointCount], ty = new float[twoDimensional ? pointCount : 0];
		bool[] touched = new bool[pointCount];
		for (int t = 0; t < (tupleCount & CountMask); t++)
		{
			int size = BigEndian.U16(g, header);
			int index = BigEndian.U16(g, header + 2);
			header += 4;
			if ((index & EmbeddedPeakTuple) != 0)
			{
				for (int a = 0; a < axisCount; a++, header += 2)
				{
					peak[a] = BigEndian.F2Dot14(g, header);
				}
			}
			else
			{
				int shared = (index & TupleIndexMask) * axisCount;
				if (shared + axisCount > sharedTuples.Length)
				{
					return false;
				}

				sharedTuples.AsSpan(shared, axisCount).CopyTo(peak);
			}

			bool intermediate = (index & IntermediateRegion) != 0;
			if (intermediate)
			{
				for (int a = 0; a < axisCount; a++, header += 2)
				{
					intermediateStart[a] = BigEndian.F2Dot14(g, header);
				}

				for (int a = 0; a < axisCount; a++, header += 2)
				{
					intermediateEnd[a] = BigEndian.F2Dot14(g, header);
				}
			}

			int dataStart = at;
			at += size;
			float scalar = variation.Scalar(peak, intermediate ? intermediateStart : default, intermediate ? intermediateEnd : default);
			if (scalar == 0F)
			{
				continue;
			}

			int p = dataStart;
			int[]? points = (index & PrivatePointNumbers) != 0 ? ReadPoints(g, ref p, pointCount) : sharedPoints;
			int count = points?.Length ?? pointCount;
			int[] deltaX = ReadDeltas(g, ref p, count);
			int[] deltaY = twoDimensional ? ReadDeltas(g, ref p, count) : [];
			if (points is null)
			{
				for (int i = 0; i < pointCount; i++)
				{
					dx[i] += deltaX[i] * scalar;
					if (twoDimensional)
					{
						dy[i] += deltaY[i] * scalar;
					}
				}

				continue;
			}

			Array.Clear(tx, 0, tx.Length);
			Array.Clear(ty, 0, ty.Length);
			Array.Clear(touched, 0, touched.Length);
			for (int i = 0; i < count; i++)
			{
				int n = points[i];
				if ((uint)n < (uint)pointCount)
				{
					tx[n] += deltaX[i];
					if (twoDimensional)
					{
						ty[n] += deltaY[i];
					}

					touched[n] = true;
				}
			}

			if (!contourEnds.IsEmpty && x.Length > 0 && twoDimensional)
			{
				InferDeltas(x, tx, touched, contourEnds);
				InferDeltas(y, ty, touched, contourEnds);
			}

			for (int i = 0; i < pointCount; i++)
			{
				dx[i] += tx[i] * scalar;
				if (twoDimensional)
				{
					dy[i] += ty[i] * scalar;
				}
			}
		}

		return true;
	}

	/// <summary>
	/// Gives the points no tuple lists the deltas of the listed points around them in their contour: the delta of the
	/// nearer one outside the range of their coordinates, else interpolated linearly.
	/// </summary>
	private static void InferDeltas(ReadOnlySpan<float> coord, float[] delta, bool[] touched, ReadOnlySpan<int> contourEnds)
	{
		int first = 0;
		foreach (int last in contourEnds)
		{
			if (last < first || last >= coord.Length)
			{
				break;
			}

			int firstTouched = -1;
			for (int i = first; i <= last; i++)
			{
				if (touched[i])
				{
					firstTouched = i;
					break;
				}
			}

			if (firstTouched >= 0)
			{
				// Walk the touched points of the contour cyclically and fill the untouched runs between them.
				int previous = firstTouched;
				int i = firstTouched;
				do
				{
					int next = i == last ? first : i + 1;
					while (!touched[next])
					{
						next = next == last ? first : next + 1;
					}

					FillRun(coord, delta, previous, next, first, last);
					previous = next;
					i = next;
				}
				while (i != firstTouched);
			}

			first = last + 1;
		}
	}

	private static void FillRun(ReadOnlySpan<float> coord, float[] delta, int a, int b, int first, int last)
	{
		float c1 = coord[a], c2 = coord[b], d1 = delta[a], d2 = delta[b];
		if (c1 > c2)
		{
			(c1, c2) = (c2, c1);
			(d1, d2) = (d2, d1);
		}

		for (int i = a == last ? first : a + 1; i != b; i = i == last ? first : i + 1)
		{
			// Reference points at the same coordinate: their delta if they agree, else none.
			float c = coord[i];
			delta[i] = c1 == c2 ? (d1 == d2 ? d1 : 0F) : c <= c1 ? d1 : c >= c2 ? d2 : d1 + ((c - c1) * (d2 - d1) / (c2 - c1));
		}
	}

	private static int[]? ReadPoints(ReadOnlySpan<byte> g, ref int at, int pointCount)
	{
		int count = BigEndian.U8(g, at++);
		if (count == 0)
		{
			return null;
		}

		if ((count & 0x80) != 0)
		{
			count = ((count & 0x7F) << 8) | BigEndian.U8(g, at++);
		}

		count = Math.Min(count, Math.Max(pointCount, 1) * 2);
		var points = new int[count];
		int value = 0;
		for (int i = 0; i < count;)
		{
			int control = BigEndian.U8(g, at++);
			int run = (control & 0x7F) + 1;
			bool words = (control & 0x80) != 0;
			for (int k = 0; k < run && i < count; k++, i++)
			{
				value += words ? BigEndian.U16(g, at) : BigEndian.U8(g, at);
				at += words ? 2 : 1;
				points[i] = value;
			}
		}

		return points;
	}

	private static int[] ReadDeltas(ReadOnlySpan<byte> g, ref int at, int count)
	{
		var deltas = new int[count];
		for (int i = 0; i < count;)
		{
			int control = BigEndian.U8(g, at++);
			int run = (control & 0x3F) + 1;
			int kind = control & 0xC0;
			for (int k = 0; k < run && i < count; k++, i++)
			{
				switch (kind)
				{
					case 0x80:
						deltas[i] = 0;
						break;
					case 0x40:
						deltas[i] = BigEndian.I16(g, at);
						at += 2;
						break;
					case 0xC0:
						deltas[i] = BigEndian.I32(g, at);
						at += 4;
						break;
					default:
						deltas[i] = (sbyte)BigEndian.U8(g, at);
						at++;
						break;
				}
			}
		}

		return deltas;
	}

	private int GlyphOffset(int glyph)
		=> this.dataArrayOffset + (this.longOffsets ? (int)BigEndian.U32(this.data, 20 + (4 * glyph)) : 2 * BigEndian.U16(this.data, 20 + (2 * glyph)));
}
