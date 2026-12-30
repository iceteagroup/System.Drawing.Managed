// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// One direction of <see cref="GaussianBlur"/> for a strip of <see cref="Lanes"/> values: a single sweep down the lines
/// that runs the three boxes of a <see cref="BlurPlan"/> one after the other on every line.
/// </summary>
/// <remarks>
/// <para>
/// Each box keeps its window sums and a ring of the lines inside its window. A new line is added to the sums, the
/// line that leaves the window is subtracted, and the sums are the next line of the following box. The rings hold as
/// many lines as the boxes are wide, not the whole image, so they stay in the processor's first-level cache for common
/// deviations.
/// </para>
/// <para>
/// The loops are compiled with full optimization at once: many programs blur a single image, which would otherwise run
/// in unoptimized code.
/// </para>
/// <para>
/// The arithmetic is integer additions, and the division as a float multiplication: the same operations on every path,
/// Mono's basic level included. When the sums of the three boxes fit an int only the last box divides (by the product
/// of the sizes); for larger deviations each box divides by its size.
/// </para>
/// </remarks>
internal static unsafe class BlurSweep
{
	private const int Lanes = GaussianBlur.Lanes;

	// Lines of scratch space beside the rings: input, output, and the sums and the last line of the three boxes; one
	// more for the alignment.
	private const int ExtraLines = 9;

	// How many rows ahead the vertical passes ask for the pixels.
	private const int PrefetchRows = 16;

	/// <summary>Gives the lines of a strip, in 8.8 fixed point.</summary>
	internal interface ILineReader
	{
		/// <summary>Reads line <paramref name="i"/>; the lines are read once each, in order.</summary>
		/// <param name="i">The line.</param>
		/// <param name="line">Gets its <see cref="Lanes"/> values.</param>
		void Read(int i, int* line);
	}

	/// <summary>Takes the blurred lines of a strip.</summary>
	internal interface ILineWriter
	{
		/// <summary>Writes line <paramref name="i"/>; the lines are written once each, in order.</summary>
		/// <param name="i">The line.</param>
		/// <param name="line">Its <see cref="Lanes"/> values.</param>
		void Write(int i, int* line);
	}

	/// <summary>The vector operations of the sweep, for one vector width.</summary>
	/// <typeparam name="TVector">The vector of integers.</typeparam>
	private interface IVectors<TVector>
		where TVector : struct
	{
		/// <summary>Gets the number of integers in a vector.</summary>
		int Count { get; }

		/// <summary>Loads a vector.</summary>
		/// <param name="p">The first integer.</param>
		/// <returns>The vector.</returns>
		TVector Load(int* p);

		/// <summary>Stores a vector.</summary>
		/// <param name="p">The first integer.</param>
		/// <param name="v">The vector.</param>
		void Store(int* p, TVector v);

		/// <summary>Moves a window sum by one line.</summary>
		/// <param name="sum">The sum.</param>
		/// <param name="add">The line that enters.</param>
		/// <param name="drop">The line that leaves.</param>
		/// <returns>sum + add - drop.</returns>
		TVector Slide(TVector sum, TVector add, TVector drop);

		/// <summary>Prepares the factor of <see cref="Divide"/>.</summary>
		/// <param name="factor">The factor.</param>
		/// <returns>The bits of the factor in every lane.</returns>
		TVector Factor(float factor);

		/// <summary>Multiplies by a factor and rounds.</summary>
		/// <param name="sum">The values.</param>
		/// <param name="factor">The factor (see <see cref="Factor"/>).</param>
		/// <returns><c>(int)(sum × factor + 0.5f)</c>.</returns>
		TVector Divide(TVector sum, TVector factor);
	}

	/// <summary>Returns the integers of scratch space <see cref="Run"/> needs.</summary>
	/// <param name="plan">The passes.</param>
	/// <param name="count">The number of lines.</param>
	/// <returns>The array length.</returns>
	public static int ScratchLength(BlurPlan plan, int count)
	{
		if (plan.Kernel != null)
		{
			return checked(2 * count * Lanes);
		}

		int lines = ExtraLines;
		foreach ((int left, int right) in plan.Boxes)
		{
			lines += left + right + 1;
		}

		return lines * Lanes;
	}

	/// <summary>
	/// Blurs <paramref name="count"/> lines: each box divides by its size, the last also multiplies by
	/// <paramref name="scale"/> (1/256 rounds 8.8 to bytes).
	/// </summary>
	/// <typeparam name="TReader">The reader.</typeparam>
	/// <typeparam name="TWriter">The writer.</typeparam>
	/// <param name="reader">Gives the lines.</param>
	/// <param name="writer">Takes the blurred lines.</param>
	/// <param name="count">The number of lines.</param>
	/// <param name="plan">The passes.</param>
	/// <param name="duplicate">Whether the first and last lines repeat outside (else: transparent).</param>
	/// <param name="scale">The factor of the result.</param>
	/// <param name="scratch">Scratch space of <see cref="ScratchLength"/> integers.</param>
	public static void Run<TReader, TWriter>(TReader reader, TWriter writer, int count, BlurPlan plan, bool duplicate, float scale, int* scratch)
		where TReader : struct, ILineReader
		where TWriter : struct, ILineWriter
	{
		if (plan.Kernel is { } kernel)
		{
			int length = count * Lanes;
			int* result = scratch + length;
			for (int i = 0; i < count; i++)
			{
				reader.Read(i, scratch + (i * Lanes));
			}

			GaussianBlur.KernelColumns(new ReadOnlySpan<int>(scratch, length), Lanes, new Span<int>(result, length), Lanes, count, Lanes, kernel, scale / BlurPlan.KernelOne, duplicate ? BlurEdge.Duplicate : BlurEdge.Transparent);
			for (int i = 0; i < count; i++)
			{
				writer.Write(i, result + (i * Lanes));
			}

			return;
		}

		if (plan.Boxes.Length == 0)
		{
			var line = new Span<int>(scratch, Lanes);
			for (int i = 0; i < count; i++)
			{
				reader.Read(i, scratch);
				if (scale != 1f)
				{
					GaussianBlur.Divide(line, line, scale);
				}

				writer.Write(i, scratch);
			}

			return;
		}

#if NET
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Sweep<Vector512<int>, Vectors512, TReader, TWriter>(reader, writer, count, plan.Boxes, duplicate, scale, scratch);
			return;
		}
#endif

		if (SimdMath.UseVectorBasic)
		{
			Sweep<System.Numerics.Vector<int>, VectorsAny, TReader, TWriter>(reader, writer, count, plan.Boxes, duplicate, scale, scratch);
			return;
		}

		Sweep<int, Scalars, TReader, TWriter>(reader, writer, count, plan.Boxes, duplicate, scale, scratch);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Sweep<TVector, TOps, TReader, TWriter>(TReader reader, TWriter writer, int count, (int Left, int Right)[] boxes, bool duplicate, float scale, int* scratch)
		where TVector : struct
		where TOps : struct, IVectors<TVector>
		where TReader : struct, ILineReader
		where TWriter : struct, ILineWriter
	{
		TOps ops = default;

		// Whole cache lines: a vector never straddles two.
		scratch = (int*)(((nint)scratch + 63) & ~(nint)63);
		int* input = scratch;
		int* output = scratch + Lanes;
		int* rings = scratch + (8 * Lanes);

		// When the sums of all the boxes fit an int (8.8 values: box sizes up to 32, deviations up to about 17), only the
		// last box divides, by the product of the sizes; otherwise each box divides by its own size.
		int d0 = boxes[0].Left + boxes[0].Right + 1;
		int d1 = boxes[1].Left + boxes[1].Right + 1;
		int d2 = boxes[2].Left + boxes[2].Right + 1;
		long product = (long)d0 * d1 * d2;
		bool once = product * 65280 <= int.MaxValue;
		Box b0 = new(rings, scratch + (2 * Lanes), d0, boxes[0].Right, once ? 0f : 1f / d0);
		Box b1 = new(rings + (d0 * Lanes), scratch + (4 * Lanes), d1, boxes[1].Right, once ? 0f : 1f / d1);
		Box b2 = new(rings + ((d0 + d1) * Lanes), scratch + (6 * Lanes), d2, boxes[2].Right, once ? scale / product : 1f / d2 * scale);

		// Line i enters the first box; the boxes give their sums (their right side) lines later.
		int delay = b0.Right + b1.Right + b2.Right;
		int steady = Math.Min(Math.Max(delay, b0.Right + b1.Right + 1), count - 1);
		int t = 0;
		for (; t < steady; t++)
		{
			Step(t);
		}

		// In the middle every box has a line to add and one to drop: the three of them at once.
		TVector f0 = ops.Factor(b0.Factor);
		TVector f1 = ops.Factor(b1.Factor);
		TVector f2 = ops.Factor(b2.Factor);
		for (; t < count - 1; t++)
		{
			reader.Read(t, input);
			int* r0 = b0.Next();
			int* r1 = b1.Next();
			int* r2 = b2.Next();
			for (int c = 0; c < Lanes; c += ops.Count)
			{
				TVector x = ops.Load(input + c);
				TVector sum = ops.Slide(ops.Load(b0.Sums + c), x, ops.Load(r0 + c));
				ops.Store(r0 + c, x);
				ops.Store(b0.Sums + c, sum);
				x = once ? sum : ops.Divide(sum, f0);
				sum = ops.Slide(ops.Load(b1.Sums + c), x, ops.Load(r1 + c));
				ops.Store(r1 + c, x);
				ops.Store(b1.Sums + c, sum);
				x = once ? sum : ops.Divide(sum, f1);
				sum = ops.Slide(ops.Load(b2.Sums + c), x, ops.Load(r2 + c));
				ops.Store(r2 + c, x);
				ops.Store(b2.Sums + c, sum);
				ops.Store(output + c, ops.Divide(sum, f2));
			}

			writer.Write(t - delay, output);
		}

		for (; t < count + delay; t++)
		{
			Step(t);
		}

		// Line i enters the first box, near the ends: each box starts with its first line, and ends with its last one.
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		void Step(int i)
		{
			if (i < count)
			{
				reader.Read(i, input);
			}

			if (Push(ref b0, ref i) && Push(ref b1, ref i) && Push(ref b2, ref i))
			{
				writer.Write(i, input);
			}
		}

		// Gives a box line i (in the input buffer, which gets its result); i becomes the line of the result. Returns
		// false when that is not one of the lines.
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		bool Push(ref Box box, ref int i)
		{
			if (i == 0)
			{
				box.Start(input, duplicate);
			}

			if (i == count - 1 && duplicate)
			{
				Unsafe.CopyBlockUnaligned(box.Last, input, Lanes * sizeof(int));
			}

			int* line = i < count ? input : box.Last;
			i -= box.Right;
			if (i >= count)
			{
				// The next box is past its last line, too.
				return true;
			}

			int* ring = box.Next();
			TVector factor = ops.Factor(box.Factor);
			for (int c = 0; c < Lanes; c += ops.Count)
			{
				TVector x = ops.Load(line + c);
				TVector sum = ops.Slide(ops.Load(box.Sums + c), x, ops.Load(ring + c));
				ops.Store(ring + c, x);
				ops.Store(box.Sums + c, sum);
				ops.Store(input + c, box.Factor != 0 ? ops.Divide(sum, factor) : sum);
			}

			return i >= 0;
		}
	}

	/// <summary>Reads bytes in 8.8 fixed point.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Widen(byte* source, int* line)
	{
#if NET
		if (Avx512F.IsSupported && SimdMath.UseNative)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Avx512F.ShiftLeftLogical(Avx512F.ConvertToVector512Int32(Vector128.Load(source + i)), 8).Store(line + i);
			}

			return;
		}

		if (SimdMath.UseAvx2)
		{
			for (int i = 0; i < Lanes; i += 8)
			{
				Avx2.ShiftLeftLogical(Avx2.ConvertToVector256Int32(source + i), 8).Store(line + i);
			}

			return;
		}

		if (SimdMath.UseVector128)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				(Vector128<ushort> lo, Vector128<ushort> hi) = Vector128.Widen(Vector128.Load(source + i));
				(Vector128<uint> a0, Vector128<uint> a1) = Vector128.Widen(lo);
				(Vector128<uint> a2, Vector128<uint> a3) = Vector128.Widen(hi);
				Vector128.ShiftLeft(a0, 8).AsInt32().Store(line + i);
				Vector128.ShiftLeft(a1, 8).AsInt32().Store(line + i + 4);
				Vector128.ShiftLeft(a2, 8).AsInt32().Store(line + i + 8);
				Vector128.ShiftLeft(a3, 8).AsInt32().Store(line + i + 12);
			}

			return;
		}
#endif

		for (int i = 0; i < Lanes; i++)
		{
			line[i] = source[i] << 8;
		}
	}

	/// <summary>Reads 16-bit values.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Widen(ushort* source, int* line)
	{
#if NET
		if (Avx512F.IsSupported && SimdMath.UseNative)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Avx512F.ConvertToVector512Int32(Vector256.Load(source + i)).Store(line + i);
			}

			return;
		}

		if (SimdMath.UseAvx2)
		{
			for (int i = 0; i < Lanes; i += 8)
			{
				Avx2.ConvertToVector256Int32(source + i).Store(line + i);
			}

			return;
		}

		if (SimdMath.UseVector128)
		{
			for (int i = 0; i < Lanes; i += 8)
			{
				(Vector128<uint> lo, Vector128<uint> hi) = Vector128.Widen(Vector128.Load(source + i));
				lo.AsInt32().Store(line + i);
				hi.AsInt32().Store(line + i + 4);
			}

			return;
		}
#endif

		for (int i = 0; i < Lanes; i++)
		{
			line[i] = source[i];
		}
	}

	/// <summary>Writes values of 0..65535 in 16 bits.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Narrow(int* line, ushort* target)
	{
#if NET
		if (Avx512F.IsSupported && SimdMath.UseNative)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Avx512F.ConvertToVector256UInt16(Vector512.Load(line + i)).Store(target + i);
			}

			return;
		}

		if (SimdMath.UseAvx2)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Vector256<ushort> packed = Avx2.PackUnsignedSaturate(Vector256.Load(line + i), Vector256.Load(line + i + 8));
				Avx2.Permute4x64(packed.AsUInt64(), 0b11_01_10_00).AsUInt16().Store(target + i);
			}

			return;
		}

		if (SimdMath.UseVector128)
		{
			for (int i = 0; i < Lanes; i += 8)
			{
				Vector128.Narrow(Vector128.Load(line + i).AsUInt32(), Vector128.Load(line + i + 4).AsUInt32()).Store(target + i);
			}

			return;
		}
#endif

		for (int i = 0; i < Lanes; i++)
		{
			target[i] = (ushort)line[i];
		}
	}

	/// <summary>Writes values of 0..255 as bytes.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Narrow(int* line, byte* target)
	{
#if NET
		if (Avx512F.IsSupported && SimdMath.UseNative)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Avx512F.ConvertToVector128Byte(Vector512.Load(line + i)).Store(target + i);
			}

			return;
		}

		if (SimdMath.UseVector128)
		{
			for (int i = 0; i < Lanes; i += 16)
			{
				Vector128<ushort> lo = Vector128.Narrow(Vector128.Load(line + i).AsUInt32(), Vector128.Load(line + i + 4).AsUInt32());
				Vector128<ushort> hi = Vector128.Narrow(Vector128.Load(line + i + 8).AsUInt32(), Vector128.Load(line + i + 12).AsUInt32());
				Vector128.Narrow(lo, hi).Store(target + i);
			}

			return;
		}
#endif

		for (int i = 0; i < Lanes; i++)
		{
			target[i] = (byte)line[i];
		}
	}

	/// <summary>One box: its window sums, the lines inside the window, and the last line (it repeats at the end).</summary>
	private struct Box
	{
		public readonly int* Sums;
		public readonly int* Last;
		public readonly int Right;
		public readonly float Factor;
		private readonly int* ring;
		private readonly int size;
		private int position;

		/// <summary>Initializes a new instance of the <see cref="Box"/> struct.</summary>
		/// <param name="ring">The memory of <paramref name="size"/> lines.</param>
		/// <param name="state">The memory of two lines.</param>
		/// <param name="size">The number of lines the box sums.</param>
		/// <param name="right">How many of them come after the line of the result.</param>
		/// <param name="factor">The factor of the sums (0: none).</param>
		public Box(int* ring, int* state, int size, int right, float factor)
		{
			this.ring = ring;
			this.Sums = state;
			this.Last = state + Lanes;
			this.size = size;
			this.Right = right;
			this.Factor = factor;
			this.position = 0;
		}

		/// <summary>Fills the window with the lines before the first one.</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public void Start(int* first, bool duplicate)
		{
			if (!duplicate)
			{
				new Span<int>(this.ring, this.size * Lanes).Clear();
				new Span<int>(this.Sums, Lanes).Clear();
				new Span<int>(this.Last, Lanes).Clear();
				return;
			}

			for (int i = 0; i < this.size; i++)
			{
				Unsafe.CopyBlockUnaligned(this.ring + (i * Lanes), first, Lanes * sizeof(int));
			}

			for (int c = 0; c < Lanes; c++)
			{
				this.Sums[c] = first[c] * this.size;
			}
		}

		/// <summary>Returns the oldest line of the window, which the new line replaces.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int* Next()
		{
			int p = this.position;
			this.position = p + 1 == this.size ? 0 : p + 1;
			return this.ring + (p * Lanes);
		}
	}

	/// <summary>Reads the rows of a strip of 32 bpp pixels: all their channels, or alpha.</summary>
	internal readonly struct PixelRows : ILineReader
	{
		private readonly byte* first;
		private readonly nint stride;
		private readonly int length;
		private readonly int step;

		/// <summary>Initializes a new instance of the <see cref="PixelRows"/> struct.</summary>
		/// <param name="pixels">The first pixel row.</param>
		/// <param name="stride">The bytes from one row to the next.</param>
		/// <param name="from">The first value of the strip in a row.</param>
		/// <param name="length">The values of the strip (the other lanes are zero).</param>
		/// <param name="channels">4 for all channels, 1 for alpha.</param>
		/// <param name="pixelBytes">4 for pixels, 1 for rows that hold only the alpha.</param>
		public PixelRows(byte* pixels, int stride, int from, int length, int channels, int pixelBytes = 4)
		{
			this.step = channels == pixelBytes ? 1 : 4;
			this.first = channels == pixelBytes ? pixels + from : pixels + ((long)from * 4) + 3;
			this.stride = stride;
			this.length = length;
		}

		/// <inheritdoc/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Read(int i, int* line)
		{
			byte* source = this.first + (i * this.stride);
#if NET
			if (Sse.IsSupported)
			{
				// The rows of a large image are pages apart, which no processor prefetches by itself.
				byte* ahead = source + (PrefetchRows * this.stride);
				Sse.Prefetch0(ahead);
				Sse.Prefetch0(ahead + ((this.length - 1) * this.step));
			}
#endif

			if (this.step == 1 && this.length == Lanes)
			{
				Widen(source, line);
				return;
			}

			this.ReadValues(source, line);
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private void ReadValues(byte* source, int* line)
		{
			int c = 0;
			for (; c < this.length; c++)
			{
				line[c] = source[c * this.step] << 8;
			}

			for (; c < Lanes; c++)
			{
				line[c] = 0;
			}
		}
	}

	/// <summary>Writes the rows of a strip of the 16-bit plane.</summary>
	internal readonly struct PlaneRows : ILineWriter
	{
		private readonly ushort* strip;

		/// <summary>Initializes a new instance of the <see cref="PlaneRows"/> struct.</summary>
		/// <param name="strip">The first row of the strip.</param>
		public PlaneRows(ushort* strip) => this.strip = strip;

		/// <inheritdoc/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Write(int i, int* line) => Narrow(line, this.strip + ((nint)i * Lanes));
	}

	/// <summary>Reads the pixel columns of a block of rows of the 16-bit plane, transposed one strip at a time.</summary>
	internal readonly struct PlaneColumns : ILineReader
	{
		private readonly ushort* block;
		private readonly long stripLength;
		private readonly int width;
		private readonly int rows;
		private readonly int channels;
		private readonly ushort* tile;

		/// <summary>Initializes a new instance of the <see cref="PlaneColumns"/> struct.</summary>
		/// <param name="block">The first row of the block in the first strip.</param>
		/// <param name="stripLength">The values from one strip to the next.</param>
		/// <param name="width">The pixels of a row.</param>
		/// <param name="rows">The rows of the block (the lanes of missing rows are zero).</param>
		/// <param name="channels">The values of a pixel (4 or 1).</param>
		/// <param name="tile">Scratch space for the pixel columns of a strip.</param>
		public PlaneColumns(ushort* block, long stripLength, int width, int rows, int channels, ushort* tile)
		{
			this.block = block;
			this.stripLength = stripLength;
			this.width = width;
			this.rows = rows;
			this.channels = channels;
			this.tile = tile;
			if (rows * channels < Lanes)
			{
				new Span<ushort>(tile, Lanes * Lanes / channels).Clear();
			}
		}

		/// <inheritdoc/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Read(int i, int* line)
		{
			int columns = Lanes / this.channels;
			int column = i & (columns - 1);
			if (column == 0)
			{
				this.Transpose(this.block + (i / columns * this.stripLength), Math.Min(columns, this.width - i));
			}

			Widen(this.tile + (column * Lanes), line);
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private void Transpose(ushort* source, int columns)
		{
			for (int r = 0; r < this.rows; r++, source += Lanes)
			{
				if (this.channels == 4)
				{
					ulong* target = (ulong*)this.tile + r;
					for (int x = 0; x < columns; x++)
					{
						target[x * (Lanes / 4)] = ((ulong*)source)[x];
					}
				}
				else
				{
					ushort* target = this.tile + r;
					for (int x = 0; x < columns; x++)
					{
						target[x * Lanes] = source[x];
					}
				}
			}
		}
	}

	/// <summary>Writes the pixel columns of a block of rows as bytes, transposed a few columns at a time.</summary>
	internal readonly struct PixelColumns : ILineWriter
	{
		private readonly byte* target;
		private readonly nint stride;
		private readonly int width;
		private readonly int rows;
		private readonly int channels;
		private readonly byte* tile;

		/// <summary>Initializes a new instance of the <see cref="PixelColumns"/> struct.</summary>
		/// <param name="target">The first row of the block.</param>
		/// <param name="stride">The bytes from one row to the next.</param>
		/// <param name="width">The pixels of a row.</param>
		/// <param name="rows">The rows of the block.</param>
		/// <param name="channels">The bytes of a pixel (4 or 1).</param>
		/// <param name="tile">Scratch space for the pixel columns.</param>
		public PixelColumns(byte* target, int stride, int width, int rows, int channels, byte* tile)
		{
			this.target = target;
			this.stride = stride;
			this.width = width;
			this.rows = rows;
			this.channels = channels;
			this.tile = tile;
		}

		/// <inheritdoc/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Write(int i, int* line)
		{
			int columns = Lanes / this.channels;
			int column = i & (columns - 1);
			Narrow(line, this.tile + (column * Lanes));
			if (column == columns - 1 || i == this.width - 1)
			{
				this.Transpose(this.target + ((nint)(i - column) * this.channels), column + 1);
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private void Transpose(byte* row, int columns)
		{
			for (int r = 0; r < this.rows; r++, row += this.stride)
			{
				if (this.channels == 4)
				{
					uint* source = (uint*)this.tile + r;
					for (int x = 0; x < columns; x++)
					{
						((uint*)row)[x] = source[x * (Lanes / 4)];
					}
				}
				else
				{
					byte* source = this.tile + r;
					for (int x = 0; x < columns; x++)
					{
						row[x] = source[x * Lanes];
					}
				}
			}
		}
	}

#if NET
	private readonly struct Vectors512 : IVectors<Vector512<int>>
	{
		public int Count
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get => Vector512<int>.Count;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Vector512<int> Load(int* p) => Vector512.Load(p);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Store(int* p, Vector512<int> v) => v.Store(p);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Vector512<int> Slide(Vector512<int> sum, Vector512<int> add, Vector512<int> drop) => sum + add - drop;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Vector512<int> Factor(float factor) => Vector512.Create(factor).AsInt32();

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Vector512<int> Divide(Vector512<int> sum, Vector512<int> factor)
			=> Vector512.ConvertToInt32((Vector512.ConvertToSingle(sum) * factor.AsSingle()) + Vector512.Create(0.5f));
	}
#endif

	private readonly struct VectorsAny : IVectors<System.Numerics.Vector<int>>
	{
		public int Count
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get => System.Numerics.Vector<int>.Count;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public System.Numerics.Vector<int> Load(int* p) => Unsafe.ReadUnaligned<System.Numerics.Vector<int>>(p);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Store(int* p, System.Numerics.Vector<int> v) => Unsafe.WriteUnaligned(p, v);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public System.Numerics.Vector<int> Slide(System.Numerics.Vector<int> sum, System.Numerics.Vector<int> add, System.Numerics.Vector<int> drop) => sum + add - drop;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public System.Numerics.Vector<int> Factor(float factor)
			=> System.Numerics.Vector.AsVectorInt32(new System.Numerics.Vector<float>(factor));

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public System.Numerics.Vector<int> Divide(System.Numerics.Vector<int> sum, System.Numerics.Vector<int> factor)
			=> System.Numerics.Vector.ConvertToInt32((System.Numerics.Vector.ConvertToSingle(sum) * System.Numerics.Vector.AsVectorSingle(factor)) + new System.Numerics.Vector<float>(0.5f));
	}

	private readonly struct Scalars : IVectors<int>
	{
		public int Count
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get => 1;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int Load(int* p) => *p;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Store(int* p, int v) => *p = v;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int Slide(int sum, int add, int drop) => sum + add - drop;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int Factor(float factor) => Unsafe.As<float, int>(ref factor);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int Divide(int sum, int factor) => (int)((sum * Unsafe.As<int, float>(ref factor)) + 0.5f);
	}
}
