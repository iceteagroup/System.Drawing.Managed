// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>The widest vector code the kernels may use (see <see cref="SimdMath.Limit"/>).</summary>
internal enum SimdLevel
{
	/// <summary>Scalar code only (the reference of every kernel).</summary>
	Scalar,

	/// <summary>
	/// The 128-bit kernels built only from vector operations that every runtime compiles to vector instructions (see
	/// <c>SimdMath.UseVector128Basic</c>), the other kernels scalar: the default on Mono.
	/// </summary>
	Basic,

	/// <summary>The 128-bit kernels written with the cross-platform <see cref="Vector128"/> API: the code ARM64 runs.</summary>
	Vector128,

	/// <summary>Everything the hardware accelerates: 256/512-bit vectors and the x86-specific kernels (the default on CoreCLR).</summary>
	Native,
}

/// <summary>
/// Vector helpers shared by the kernels, and the switch that selects their code paths.
/// </summary>
/// <remarks>
/// <para>
/// Every kernel has a scalar reference, a 128-bit path on the cross-platform
/// <see cref="T:System.Runtime.Intrinsics.Vector128"/> API (with an ARM64 AdvSimd or x86 instruction where the portable
/// API has no equivalent), which is what ARM64 runs, and on x64 the wider or x86-specific path. All of them produce the
/// same bits. The kernels pick their path with <c>UseNative</c>, <c>UseVector256</c>, <c>UseVector128</c> and
/// <c>UseVector128Basic</c>; tests lower <see cref="Limit"/> to run the narrower paths on an x64 machine and compare
/// their output.
/// </para>
/// <para>
/// .NET Framework has no hardware intrinsics (<c>System.Runtime.Intrinsics</c>): every <c>Vector128</c>,
/// <c>Vector256</c> and x86 kernel is compiled out (<c>#if NET</c>), so those kernels run their scalar code whatever
/// the level. There the level only gates the loops on <see cref="System.Numerics.Vector{T}"/>
/// (<see cref="UseVector"/>, <see cref="UseVectorBasic"/>), which the .NET Framework JIT accelerates too. .NET
/// Framework is neither CoreCLR nor Mono: <see cref="IsMono"/> is <see langword="false"/> there (it is
/// <see langword="true"/> only when a net48 build runs on the classic Mono runtime) and the level is the default one.
/// </para>
/// <para>
/// Mono (.NET for Android and iOS) reports <c>Vector128</c> as accelerated, but compiles only part of the API to
/// vector instructions. Its JIT expands integer multiplications, every shift, widening and narrowing and byte
/// shuffles into element-by-element fallbacks (10 to 70 times slower than on CoreCLR); its LLVM AOT compiler handles
/// more, but still not the arithmetic right shift or the named shift methods (<c>ShiftRightLogical</c> etc.) the
/// pixel kernels are built on. Those kernels are then several times slower than their scalar code, so on Mono
/// <see cref="Limit"/> defaults to <see cref="SimdLevel.Basic"/>: only the kernels made of floating-point arithmetic,
/// conversions, comparisons, integer additions and bitwise operations take their vector path.
/// </para>
/// </remarks>
internal static class SimdMath
{
	/// <summary>Whether the code runs on Mono (.NET for Android and iOS, WebAssembly) rather than CoreCLR.</summary>
	internal static readonly bool IsMono = Type.GetType("Mono.RuntimeStructs") != null;

	private static SimdLevel limit = DefaultLimit;

	/// <summary>
	/// Gets the level the kernels run at unless a test changes <see cref="Limit"/>: native on CoreCLR (and .NET
	/// Framework, where only the <see cref="System.Numerics.Vector{T}"/> loops exist), basic on Mono.
	/// </summary>
	internal static SimdLevel DefaultLimit => IsMono ? SimdLevel.Basic : SimdLevel.Native;

	/// <summary>
	/// Gets or sets the widest path the kernels may take. Only tests change it (process-wide, so they do not run in parallel with
	/// each other; the paths give the same results, so other code running meanwhile is unaffected).
	/// </summary>
	internal static SimdLevel Limit
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => limit;
		set => limit = value;
	}

	/// <summary>
	/// Gets a value indicating whether the kernels on <see cref="System.Numerics.Vector{T}"/> (any width the hardware
	/// accelerates) run.
	/// </summary>
	public static bool UseVector
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => System.Numerics.Vector.IsHardwareAccelerated && limit >= SimdLevel.Vector128;
	}

	/// <summary>
	/// Gets a value indicating whether the kernels on <see cref="System.Numerics.Vector{T}"/> made of the basic operations
	/// (see <c>UseVector128Basic</c>) run.
	/// </summary>
	public static bool UseVectorBasic
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => System.Numerics.Vector.IsHardwareAccelerated && limit >= SimdLevel.Basic;
	}

#if NET
	/// <summary>
	/// Gets a value indicating whether the 128-bit kernels made only of operations that Mono, too, compiles to vector
	/// instructions run: loads and stores, floating-point arithmetic (division, minimum and maximum included),
	/// conversions between float and int, comparisons, integer addition and subtraction, bitwise operations, and
	/// building or reading vectors element by element.
	/// </summary>
	public static bool UseVector128Basic
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Vector128.IsHardwareAccelerated && limit >= SimdLevel.Basic;
	}

	/// <summary>Gets a value indicating whether the x86-specific kernels (SSSE3, AVX2, ...) and wide vectors may run.</summary>
	public static bool UseNative
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => limit == SimdLevel.Native;
	}

	/// <summary>Gets a value indicating whether the AVX2 kernels run.</summary>
	public static bool UseAvx2
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Avx2.IsSupported && limit == SimdLevel.Native;
	}

	/// <summary>Gets a value indicating whether the kernels on <see cref="Vector256{T}"/> run.</summary>
	public static bool UseVector256
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Vector256.IsHardwareAccelerated && limit == SimdLevel.Native;
	}

	/// <summary>Gets a value indicating whether the kernels on <see cref="Vector128{T}"/> run (ARM64 AdvSimd, x86 SSE).</summary>
	public static bool UseVector128
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Vector128.IsHardwareAccelerated && limit >= SimdLevel.Vector128;
	}

	/// <summary>Gets a value indicating whether <see cref="Shuffle"/> is a single instruction (SSSE3 or ARM64).</summary>
	public static bool HasShuffle
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Ssse3.IsSupported || AdvSimd.Arm64.IsSupported;
	}

	/// <summary>Converts non-negative 32-bit integers (below 2^31) to single precision.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector256<float> ToSingle(Vector256<uint> v) =>
		Avx.IsSupported ? Avx.ConvertToVector256Single(v.AsInt32()) : Vector256.ConvertToSingle(v.AsInt32());

	/// <summary>Converts non-negative floats (below 2^31) to integers, truncating.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector256<uint> ToUInt32Truncate(Vector256<float> v) =>
		(Avx.IsSupported ? Avx.ConvertToVector256Int32WithTruncation(v) : Vector256.ConvertToInt32(v)).AsUInt32();

	/// <summary>Converts non-negative 32-bit integers (below 2^31) to single precision.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector512<float> ToSingle(Vector512<uint> v) =>
		Avx512F.IsSupported ? Avx512F.ConvertToVector512Single(v.AsInt32()) : Vector512.ConvertToSingle(v.AsInt32());

	/// <summary>Converts non-negative floats (below 2^31) to integers, truncating.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector512<uint> ToUInt32Truncate(Vector512<float> v) =>
		(Avx512F.IsSupported ? Avx512F.ConvertToVector512Int32WithTruncation(v) : Vector512.ConvertToInt32(v)).AsUInt32();

	/// <summary>Converts non-negative 32-bit integers (below 2^31) to single precision.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<float> ToSingle(Vector128<uint> v) =>
		Sse2.IsSupported ? Sse2.ConvertToVector128Single(v.AsInt32()) : Vector128.ConvertToSingle(v.AsInt32());

	/// <summary>Converts non-negative floats (below 2^31) to integers, truncating.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<uint> ToUInt32Truncate(Vector128<float> v) =>
		(Sse2.IsSupported ? Sse2.ConvertToVector128Int32WithTruncation(v) : Vector128.ConvertToInt32(v)).AsUInt32();

	/// <summary>
	/// Rounds to the nearest integer, ties to even (the rounding of x86 CVTPS2DQ and of <see cref="MathF.Round(float)"/>),
	/// for values whose magnitude is below 2^22.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<int> RoundToInt32(Vector128<float> v)
	{
		if (AdvSimd.IsSupported)
		{
			return AdvSimd.ConvertToInt32RoundToEven(v);
		}

		if (Sse2.IsSupported)
		{
			return Sse2.ConvertToVector128Int32(v);
		}

		// Adding 1.5 × 2^23 leaves no fraction bits: the addition itself rounds to even.
		Vector128<float> magic = Vector128.Create(12582912f);
		return Vector128.ConvertToInt32((v + magic) - magic);
	}

	/// <summary>Returns (v0 + v1) + (v2 + v3), the order of <see cref="Vector128.Sum{T}(Vector128{T})"/> on x86.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Sum(Vector128<float> v)
	{
		if (AdvSimd.Arm64.IsSupported)
		{
			Vector128<float> pairs = AdvSimd.Arm64.AddPairwise(v, v);
			return AdvSimd.Arm64.AddPairwiseScalar(pairs.GetLower()).ToScalar();
		}

		if (Sse3.IsSupported)
		{
			Vector128<float> pairs = Sse3.HorizontalAdd(v, v);
			return Sse3.HorizontalAdd(pairs, pairs).ToScalar();
		}

		return (v.GetElement(0) + v.GetElement(1)) + (v.GetElement(2) + v.GetElement(3));
	}

	/// <summary>Returns the sums of adjacent pairs: a0 + a1, a2 + a3, b0 + b1, b2 + b3.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<float> AddPairwise(Vector128<float> a, Vector128<float> b)
	{
		if (AdvSimd.Arm64.IsSupported)
		{
			return AdvSimd.Arm64.AddPairwise(a, b);
		}

		if (Sse3.IsSupported)
		{
			return Sse3.HorizontalAdd(a, b);
		}

		return Vector128.Create(
			a.GetElement(0) + a.GetElement(1),
			a.GetElement(2) + a.GetElement(3),
			b.GetElement(0) + b.GetElement(1),
			b.GetElement(2) + b.GetElement(3));
	}

	/// <summary>
	/// A byte shuffle with the hardware instruction (SSSE3 PSHUFB, ARM64 TBL): result byte i is byte indices[i] of
	/// <paramref name="value"/>, or 0 when the index has its high bit set (or is 16 or more).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<byte> Shuffle(Vector128<byte> value, Vector128<byte> indices)
	{
		if (Ssse3.IsSupported)
		{
			return Ssse3.Shuffle(value, indices);
		}

		if (AdvSimd.Arm64.IsSupported)
		{
			return AdvSimd.Arm64.VectorTableLookup(value, indices);
		}

		return Vector128.Shuffle(value, indices);
	}

	/// <summary>
	/// Shifts the bytes towards the higher indices (the x86 PSLLDQ, i.e. a left shift of the 128-bit little-endian
	/// value) by <paramref name="count"/> bytes, filling with zeros. <paramref name="count"/> must be a constant.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Vector128<byte> ShiftBytesUp(Vector128<byte> value, [ConstantExpected(Min = 1, Max = 15)] byte count)
	{
		if (Sse2.IsSupported)
		{
			return Sse2.ShiftLeftLogical128BitLane(value, count);
		}

		if (AdvSimd.IsSupported)
		{
			// EXT takes bytes 16 - count .. 15 of zero followed by bytes 0 .. 15 - count of the value. The index is a
			// constant once this method is inlined.
#pragma warning disable CA1857
			return AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, (byte)(16 - count));
#pragma warning restore CA1857
		}

		// Indices below the count wrap around to 240 and more, which select zero.
		return Vector128.Shuffle(value, Vector128.Create((byte)0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15) - Vector128.Create(count));
	}

	/// <summary>Transposes a 4 × 4 matrix of floats held as four row vectors.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void Transpose(ref Vector128<float> r0, ref Vector128<float> r1, ref Vector128<float> r2, ref Vector128<float> r3)
	{
		if (AdvSimd.Arm64.IsSupported)
		{
			Vector128<float> t0 = AdvSimd.Arm64.ZipLow(r0, r1);
			Vector128<float> t1 = AdvSimd.Arm64.ZipHigh(r0, r1);
			Vector128<float> t2 = AdvSimd.Arm64.ZipLow(r2, r3);
			Vector128<float> t3 = AdvSimd.Arm64.ZipHigh(r2, r3);
			r0 = AdvSimd.Arm64.ZipLow(t0.AsUInt64(), t2.AsUInt64()).AsSingle();
			r1 = AdvSimd.Arm64.ZipHigh(t0.AsUInt64(), t2.AsUInt64()).AsSingle();
			r2 = AdvSimd.Arm64.ZipLow(t1.AsUInt64(), t3.AsUInt64()).AsSingle();
			r3 = AdvSimd.Arm64.ZipHigh(t1.AsUInt64(), t3.AsUInt64()).AsSingle();
			return;
		}

		if (Sse.IsSupported)
		{
			Vector128<float> t0 = Sse.UnpackLow(r0, r1);
			Vector128<float> t1 = Sse.UnpackHigh(r0, r1);
			Vector128<float> t2 = Sse.UnpackLow(r2, r3);
			Vector128<float> t3 = Sse.UnpackHigh(r2, r3);
			r0 = Sse.MoveLowToHigh(t0, t2);
			r1 = Sse.MoveHighToLow(t2, t0);
			r2 = Sse.MoveLowToHigh(t1, t3);
			r3 = Sse.MoveHighToLow(t3, t1);
			return;
		}

		Vector128<float> a = r0, b = r1, c = r2, d = r3;
		r0 = Vector128.Create(a.GetElement(0), b.GetElement(0), c.GetElement(0), d.GetElement(0));
		r1 = Vector128.Create(a.GetElement(1), b.GetElement(1), c.GetElement(1), d.GetElement(1));
		r2 = Vector128.Create(a.GetElement(2), b.GetElement(2), c.GetElement(2), d.GetElement(2));
		r3 = Vector128.Create(a.GetElement(3), b.GetElement(3), c.GetElement(3), d.GetElement(3));
	}
#endif

	/// <summary>
	/// Returns a mask with bit i set when element i of the 64 16-bit values at <paramref name="values"/> is not zero.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static unsafe ulong NonZeroMask64(short* values)
	{
#if NET
		if (UseVector256)
		{
			ulong z0 = Vector256.Equals(Vector256.Load(values), Vector256<short>.Zero).ExtractMostSignificantBits();
			ulong z1 = Vector256.Equals(Vector256.Load(values + 16), Vector256<short>.Zero).ExtractMostSignificantBits();
			ulong z2 = Vector256.Equals(Vector256.Load(values + 32), Vector256<short>.Zero).ExtractMostSignificantBits();
			ulong z3 = Vector256.Equals(Vector256.Load(values + 48), Vector256<short>.Zero).ExtractMostSignificantBits();
			return ~(z0 | (z1 << 16) | (z2 << 32) | (z3 << 48));
		}

		if (UseVector128)
		{
			// Narrow the 0 / -1 lanes of two comparisons to bytes: 16 mask bits per extraction.
			ulong mask = 0;
			for (int k = 0; k < 4; k++)
			{
				Vector128<ushort> a = Vector128.Equals(Vector128.Load(values + (16 * k)), Vector128<short>.Zero).AsUInt16();
				Vector128<ushort> b = Vector128.Equals(Vector128.Load(values + (16 * k) + 8), Vector128<short>.Zero).AsUInt16();
				mask |= (ulong)Vector128.Narrow(a, b).ExtractMostSignificantBits() << (16 * k);
			}

			return ~mask;
		}
#endif

		ulong result = 0;
		for (int i = 0; i < 64; i++)
		{
			if (values[i] != 0)
			{
				result |= 1UL << i;
			}
		}

		return result;
	}
}
