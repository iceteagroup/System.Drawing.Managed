// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Memory;

/// <summary>
/// The process-wide budget of the large-array pools (<see cref="LargeArrayPool{T}"/>): the pooled bytes of all element
/// types together never exceed <see cref="MaxPooledBytes"/>. A pooled array is dropped once it was not reused for
/// <see cref="MinIdleMilliseconds"/>: by the idle timer (<see cref="IdleTrimmer"/>, every 5 s while the pool holds
/// arrays, so an idle process gives the memory back within 10-15 s without any collection), or by a Gen2 collection
/// (<see cref="Gen2GcCallback"/>: unused for two Gen2 collections and the idle time). Everything is dropped when the GC
/// reports memory pressure.
/// </summary>
/// <remarks>
/// <para>
/// Why not <see cref="ArrayPool{T}.Shared"/> for large arrays: the shared pool keeps one array per size bucket per
/// thread plus several per core, and trims them only on Gen2 collections. With hundreds of threads (a web server) and
/// multi-megabyte image buffers this can hold gigabytes. Arrays below <see cref="MinPooledBytes"/> still go to the
/// shared pool, whose per-thread caching is what makes small rentals cheap.
/// </para>
/// <para>
/// The limit is the <see cref="AppContext"/> data value <c>System.Drawing.Managed.MaxPooledBytes</c> (a number of
/// bytes; 0 disables pooling of large arrays), read once. The default scales with the memory the GC may use
/// (<see cref="GCMemoryInfo.TotalAvailableMemoryBytes"/>: the physical memory, or the container or heap hard limit):
/// 1/32 of it, at least <see cref="DefaultMaxPooledBytes"/> (64 MB) and at most <see cref="MaxDefaultPooledBytes"/>
/// (256 MB), so that the raster of a large photo (4000 × 3000 at 32 bpp is 48 MB, 7200 × 4800 at 24 bpp 104 MB) and
/// the decoder's work buffers fit together; see docs/rewrite/CONCURRENCY.md, "Large rasters". The idle time is the
/// data value <c>System.Drawing.Managed.PoolIdleMilliseconds</c> (at least 1000), default 10 s.
/// </para>
/// </remarks>
internal static class LargeArrayPool
{
	/// <summary>The smallest array (in bytes) the large pools keep; smaller rentals use <see cref="ArrayPool{T}.Shared"/>.</summary>
	public const int MinPooledBytes = 1 << 20;

	/// <summary>
	/// The smallest exact-length array (in bytes) the pools keep (<see cref="LargeArrayPool{T}.RentExact"/>, bitmap
	/// memory): the size from which the GC allocates on the large object heap, where every allocation counts towards
	/// the next Gen2 collection.
	/// </summary>
	public const int MinExactBytes = 85_000;

	/// <summary>The name of the <see cref="AppContext"/> data value that sets <see cref="MaxPooledBytes"/>.</summary>
	public const string MaxPooledBytesSwitch = "System.Drawing.Managed.MaxPooledBytes";

	/// <summary>The smallest default of <see cref="MaxPooledBytes"/>: 64 MB (machines with 2 GB or less).</summary>
	public const long DefaultMaxPooledBytes = 64L << 20;

	/// <summary>The largest default of <see cref="MaxPooledBytes"/>: 256 MB (machines with 8 GB or more).</summary>
	public const long MaxDefaultPooledBytes = 256L << 20;

	/// <summary>The default of <see cref="MaxPooledBytes"/> is the memory available to the GC divided by this.</summary>
	public const int DefaultBudgetDivisor = 32;

	/// <summary>The default of <see cref="MinIdleMilliseconds"/>: 10 seconds.</summary>
	public const int DefaultMinIdleMilliseconds = 10_000;

	/// <summary>The name of the <see cref="AppContext"/> data value that sets <see cref="MinIdleMilliseconds"/>.</summary>
	public const string IdleMillisecondsSwitch = "System.Drawing.Managed.PoolIdleMilliseconds";

	private static readonly List<Action<bool>> Trimmers = new();
	private static long pooledBytes;
	private static long idleReleasedBytes;
	private static int trimRegistered;
	private static int lastGen2;

	/// <summary>Gets the most bytes all large pools together keep (0 when pooling is disabled).</summary>
	public static long MaxPooledBytes { get; } = ReadLimit();

	/// <summary>
	/// Gets or sets the time an array must have stayed unused before the idle timer or a Gen2 collection drops it
	/// (unless memory pressure is high). Gen2 collections can come several times per second (large-object allocations,
	/// induced collections), and a rule based on collections alone dropped arrays that were reused every few hundred
	/// milliseconds. Tests change it.
	/// </summary>
	internal static int MinIdleMilliseconds { get; set; } = ReadIdle();

	/// <summary>Gets the bytes currently kept by all large pools.</summary>
	public static long PooledBytes => Interlocked.Read(ref pooledBytes);

	/// <summary>Drops every pooled array (all element types), for tests and memory-pressure handlers.</summary>
	public static void TrimAll() => Trim(all: true);

	/// <summary>Reserves <paramref name="bytes"/> of the budget; false when the budget is exhausted.</summary>
	internal static bool TryReserve(long bytes)
	{
		long current = Interlocked.Read(ref pooledBytes);
		while (true)
		{
			if (current + bytes > MaxPooledBytes)
			{
				return false;
			}

			long seen = Interlocked.CompareExchange(ref pooledBytes, current + bytes, current);
			if (seen == current)
			{
				return true;
			}

			current = seen;
		}
	}

	/// <summary>Gives <paramref name="bytes"/> of the budget back.</summary>
	internal static void Unreserve(long bytes) => Interlocked.Add(ref pooledBytes, -bytes);

	/// <summary>Records <paramref name="bytes"/> dropped by an idle sweep (see <see cref="IdleTrimmer.CollectAfterIdleRelease"/>).</summary>
	internal static void AddIdleReleased(long bytes) => Interlocked.Add(ref idleReleasedBytes, bytes);

	/// <summary>Returns the bytes dropped by idle sweeps since the last call, and resets the count.</summary>
	internal static long TakeIdleReleased() => Interlocked.Exchange(ref idleReleasedBytes, 0);

	/// <summary>Registers the trim actions of one pool (called once per element type).</summary>
	/// <param name="trimmer">The Gen2 trim: drops everything (<see langword="true"/>) or what was not reused.</param>
	/// <param name="sweep">The idle sweep (<see cref="IdleTrimmer.Register"/>).</param>
	internal static void Register(Action<bool> trimmer, Func<long, bool> sweep)
	{
		lock (Trimmers)
		{
			Trimmers.Add(trimmer);
		}

		IdleTrimmer.Register(sweep);

		if (Interlocked.Exchange(ref trimRegistered, 1) == 0)
		{
			Gen2GcCallback.Register(static () =>
			{
				// Under memory pressure drop everything, otherwise what was not reused for two Gen2 collections.
				int gen2 = GC.CollectionCount(2);
				if (gen2 != lastGen2)
				{
					lastGen2 = gen2;
					Trim(all: Gen2GcCallback.IsMemoryPressureHigh());
				}

				return true;
			});
		}
	}

	private static void Trim(bool all)
	{
		Action<bool>[] trimmers;
		lock (Trimmers)
		{
			trimmers = Trimmers.ToArray();
		}

		foreach (Action<bool> trimmer in trimmers)
		{
			trimmer(all);
		}
	}

	private static long ReadLimit()
	{
		object? data = AppContext.GetData(MaxPooledBytesSwitch);
		long value = data switch
		{
			long l => l,
			int i => i,
			string s when long.TryParse(s, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, out long parsed) => parsed,
			_ => DefaultLimit(RuntimeCompat.GetGCMemoryInfo().TotalAvailableMemoryBytes),
		};

		return Math.Max(0, value);
	}

	/// <summary>
	/// Returns the default budget for a process whose GC may use <paramref name="availableBytes"/>: 1/32 of it, between
	/// <see cref="DefaultMaxPooledBytes"/> and <see cref="MaxDefaultPooledBytes"/>.
	/// </summary>
	/// <param name="availableBytes">The memory available to the GC (0 or less when unknown).</param>
	/// <returns>The budget in bytes.</returns>
	internal static long DefaultLimit(long availableBytes)
		=> availableBytes <= 0 ? DefaultMaxPooledBytes : MathCompat.Clamp(availableBytes / DefaultBudgetDivisor, DefaultMaxPooledBytes, MaxDefaultPooledBytes);

	private static int ReadIdle()
	{
		object? data = AppContext.GetData(IdleMillisecondsSwitch);
		long value = data switch
		{
			long l => l,
			int i => i,
			string s when long.TryParse(s, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, out long parsed) => parsed,
			_ => DefaultMinIdleMilliseconds,
		};

		return (int)MathCompat.Clamp(value, 1000, int.MaxValue);
	}
}

/// <summary>
/// A bounded pool of large arrays of <typeparamref name="T"/> (see <see cref="LargeArrayPool"/>). Rentals smaller than
/// <see cref="LargeArrayPool.MinPooledBytes"/> are served by <see cref="ArrayPool{T}.Shared"/>, so callers use this
/// type for all their scratch arrays and give each back with <see cref="Return"/> exactly once.
/// </summary>
/// <remarks>
/// Thread-safe. Rented arrays are not cleared (callers that hand memory to user code clear it). Returning an array
/// that is already in the pool is ignored, so a double return can never hand one array to two renters.
/// </remarks>
/// <typeparam name="T">The element type.</typeparam>
internal static class LargeArrayPool<T>
	where T : unmanaged
{
	/// <summary>The most arrays of this element type kept at a time.</summary>
	private const int MaxArrays = 256;

	/// <summary>A <see cref="RentAtLeast"/> request takes a pooled array up to 1/5 (20%) longer than it asked for.</summary>
	private const int MaxSlackDivisor = 5;

	private static readonly List<Entry> Free = new();
	private static int generation;

	static LargeArrayPool()
	{
		LargeArrayPool.Register(Trim, SweepIdle);
	}

	/// <summary>Gets the number of pooled arrays of this element type (tests).</summary>
	internal static int Count
	{
		get
		{
			lock (Free)
			{
				return Free.Count;
			}
		}
	}

	/// <summary>Gets the size of one element in bytes.</summary>
	private static int ElementSize => Unsafe.SizeOf<T>();

	/// <summary>
	/// Returns an array of at least <paramref name="minimumLength"/> elements (contents undefined). Large arrays are
	/// rounded up so that close sizes share pooled arrays.
	/// </summary>
	/// <param name="minimumLength">The minimum length.</param>
	/// <returns>The array; give it back with <see cref="Return"/>.</returns>
	public static T[] Rent(int minimumLength)
	{
		Arguments.ThrowIfNegative(minimumLength);

		// Decided by the length ArrayPool<T>.Shared would return (a power of two), which is what Return sees: a
		// rental just under the threshold must not come from the shared pool and go back to the large one.
		if (!IsLarge((int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)minimumLength), int.MaxValue)))
		{
			return ArrayPool<T>.Shared.Rent(minimumLength);
		}

		int rounded = RoundUp(minimumLength);
		return TakeFree(minimumLength, rounded, pinned: false) ?? ArrayCompat.AllocateUninitialized<T>(rounded);
	}

	/// <summary>
	/// Returns an array of exactly <paramref name="length"/> elements: a pooled one of that length when available, else
	/// a new (zeroed) one. Arrays of exact length are never taken from <see cref="ArrayPool{T}.Shared"/>; give large ones
	/// back with <see cref="ReturnExact"/>. Exact arrays are pooled from <see cref="LargeArrayPool.MinExactBytes"/>.
	/// </summary>
	/// <param name="length">The length.</param>
	/// <param name="clear">Whether a reused array is cleared (new arrays are always zero).</param>
	/// <returns>The array.</returns>
	public static T[] RentExact(int length, bool clear)
	{
		Arguments.ThrowIfNegative(length);
		if (IsLargeExact(length) && TakeFree(length, length, pinned: false) is T[] reused)
		{
			if (clear)
			{
				Array.Clear(reused, 0, reused.Length);
			}

			return reused;
		}

		return new T[length];
	}

	/// <summary>
	/// Returns an array of at least <paramref name="length"/> elements, for callers that keep the length they asked for
	/// and never size anything by the array's own length (bitmap memory, <c>PixelBuffer</c>). From
	/// <see cref="LargeArrayPool.MinExactBytes"/> it is a pooled array of up to <see cref="MaxSlackDivisor"/>-th more
	/// (the smallest that fits), else a new array rounded up to a size class (1/16 of the power of two above: at most
	/// 12.5% more), so that images of nearby sizes reuse each other's memory. Give it back with
	/// <see cref="ReturnExact"/>.
	/// </summary>
	/// <param name="length">The minimum length.</param>
	/// <param name="clear">Whether a reused array is cleared, all of it (new arrays are always zero).</param>
	/// <returns>The array.</returns>
	public static T[] RentAtLeast(int length, bool clear)
	{
		Arguments.ThrowIfNegative(length);
		if (!IsLargeExact(length))
		{
			return new T[length];
		}

		int maximum = (int)Math.Min(ArrayCompat.MaxLength, (long)length + (length / MaxSlackDivisor));
		if (TakeFree(length, maximum, pinned: false) is T[] reused)
		{
			if (clear)
			{
				Array.Clear(reused, 0, reused.Length);
			}

			return reused;
		}

		return new T[RoundUpClass(length)];
	}

	/// <summary>Gives back an array obtained from <see cref="Rent"/>.</summary>
	/// <param name="array">The array; it must not be used afterwards.</param>
	public static void Return(T[] array)
	{
		Arguments.ThrowIfNull(array);
		if (!IsLarge((int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)array.Length), int.MaxValue)))
		{
			ArrayPool<T>.Shared.Return(array);
			return;
		}

		Keep(array, pinned: false);
	}

	/// <summary>Gives back an array obtained from <see cref="RentExact"/> (small arrays are left to the GC).</summary>
	/// <param name="array">The array; it must not be used afterwards.</param>
	public static void ReturnExact(T[] array)
	{
		Arguments.ThrowIfNull(array);
		if (IsLargeExact(array.Length))
		{
			Keep(array, pinned: false);
		}
	}

	/// <summary>
	/// Returns a pinned array (never moved: its address can be kept while it is in use) of exactly
	/// <paramref name="length"/> elements, a pooled one when available. It stays pinned until <paramref name="pins"/>
	/// is disposed; give it back with <see cref="ReturnPinned"/>.
	/// </summary>
	/// <remarks>
	/// On .NET the arrays come from the pinned object heap and are pooled as they are. On .NET Framework the pooled
	/// arrays are ordinary ones, pinned by <paramref name="pins"/> for the time of one operation: a pooled array holds
	/// no handle, so the pool can drop it like any other.
	/// </remarks>
	/// <param name="length">The length.</param>
	/// <param name="clear">Whether the array is cleared (otherwise the contents are undefined).</param>
	/// <param name="pins">The pins of the operation that uses the array.</param>
	/// <returns>The array.</returns>
	public static T[] RentPinned(int length, bool clear, ArrayPins pins)
	{
		Arguments.ThrowIfNegative(length);
		Arguments.ThrowIfNull(pins);
		if (IsLargeExact(length) && TakeFree(length, length, pinned: true) is T[] reused)
		{
			if (clear)
			{
				Array.Clear(reused, 0, reused.Length);
			}

			return pins.Pin(reused);
		}

		return pins.Allocate<T>(length);
	}

	/// <summary>Gives back an array obtained from <see cref="RentPinned"/>.</summary>
	/// <param name="array">The array; it must not be used afterwards (its pin is released with the
	/// <see cref="ArrayPins"/> it was rented with).</param>
	public static void ReturnPinned(T[] array)
	{
		Arguments.ThrowIfNull(array);
		if (IsLargeExact(array.Length))
		{
			Keep(array, pinned: true);
		}
	}

	private static bool IsLargeExact(int length) => (long)length * ElementSize >= LargeArrayPool.MinExactBytes && LargeArrayPool.MaxPooledBytes > 0;

	private static bool IsLarge(int length) => (long)length * ElementSize >= LargeArrayPool.MinPooledBytes && LargeArrayPool.MaxPooledBytes > 0;

	/// <summary>
	/// Rounds a length up to its size class: a multiple of 1/16 of the power of two at or above it (at most 12.5%
	/// more, 6.25% on average).
	/// </summary>
	private static int RoundUpClass(int length)
	{
		int step = (int)Math.Max(1u, BitOperations.RoundUpToPowerOf2((uint)length) >> 4);
		long rounded = ((long)length + step - 1) / step * step;
		return rounded > ArrayCompat.MaxLength ? length : (int)rounded;
	}

	/// <summary>Rounds a length up to a multiple of one eighth of its power of two (at most 12.5% more).</summary>
	private static int RoundUp(int length)
	{
		int step = (int)Math.Max(1u, BitOperations.RoundUpToPowerOf2((uint)length) >> 3);
		long rounded = ((long)length + step - 1) / step * step;
		return rounded > ArrayCompat.MaxLength ? length : (int)rounded;
	}

	private static T[]? TakeFree(int minimum, int maximum, bool pinned)
	{
		lock (Free)
		{
			int best = -1;
			for (int i = 0; i < Free.Count; i++)
			{
				int length = Free[i].Array.Length;
				if (Free[i].Pinned == pinned && length >= minimum && length <= maximum && (best < 0 || length < Free[best].Array.Length))
				{
					best = i;
				}
			}

			if (best < 0)
			{
				return null;
			}

			T[] array = Free[best].Array;
			Free.RemoveAt(best);
			LargeArrayPool.Unreserve((long)array.Length * ElementSize);
			return array;
		}
	}

	private static void Keep(T[] array, bool pinned)
	{
		if (TryKeep(array, pinned))
		{
			// After the lock: the idle sweep must be able to see the array once the timer runs.
			IdleTrimmer.Arm();
		}
	}

	private static bool TryKeep(T[] array, bool pinned)
	{
		long bytes = (long)array.Length * ElementSize;
		lock (Free)
		{
			foreach (Entry entry in Free)
			{
				if (ReferenceEquals(entry.Array, array))
				{
					// Already pooled: a second return must not let two renters share the array.
					return false;
				}
			}

			if (bytes > LargeArrayPool.MaxPooledBytes)
			{
				return false;
			}

			// Make room: the oldest arrays of this type go first. When other types hold the budget, the array is left
			// to the GC. An array of more than a quarter of the budget (a decoded photo, a large canvas) only takes the
			// place of other such arrays: dropping many smaller arrays to keep one whose size is rarely rented again
			// churned the pool.
			long huge = LargeArrayPool.MaxPooledBytes / 4;
			if (bytes > huge)
			{
				while (Free.Count >= MaxArrays || !LargeArrayPool.TryReserve(bytes))
				{
					int index = Free.FindIndex(e => (long)e.Array.Length * ElementSize > huge);
					if (index < 0)
					{
						return false;
					}

					LargeArrayPool.Unreserve((long)Free[index].Array.Length * ElementSize);
					Free.RemoveAt(index);
				}

				Free.Add(new Entry(array, Volatile.Read(ref generation), IdleTrimmer.Now, pinned));
				return true;
			}

			while (Free.Count >= MaxArrays)
			{
				DropOldest();
			}

			while (!LargeArrayPool.TryReserve(bytes))
			{
				if (Free.Count == 0)
				{
					return false;
				}

				DropOldest();
			}

			Free.Add(new Entry(array, Volatile.Read(ref generation), IdleTrimmer.Now, pinned));
			return true;
		}
	}

	private static void DropOldest()
	{
		LargeArrayPool.Unreserve((long)Free[0].Array.Length * ElementSize);
		Free.RemoveAt(0);
	}

	/// <summary>
	/// Drops every array (<paramref name="all"/>) or those not reused since the previous trim and for at least
	/// <see cref="LargeArrayPool.MinIdleMilliseconds"/>.
	/// </summary>
	private static void Trim(bool all)
	{
		int current = Interlocked.Increment(ref generation);
		long now = IdleTrimmer.Now;
		lock (Free)
		{
			for (int i = Free.Count - 1; i >= 0; i--)
			{
				if (all || (Free[i].Generation < current - 1 && now - Free[i].Stamp >= LargeArrayPool.MinIdleMilliseconds))
				{
					LargeArrayPool.Unreserve((long)Free[i].Array.Length * ElementSize);
					Free.RemoveAt(i);
				}
			}
		}
	}

	/// <summary>
	/// The idle sweep (<see cref="IdleTrimmer"/>): drops the arrays not reused for at least
	/// <see cref="LargeArrayPool.MinIdleMilliseconds"/>, whatever the GC did.
	/// </summary>
	/// <param name="now">The current time of <see cref="IdleTrimmer.Clock"/>.</param>
	/// <returns>Whether arrays of this type are still pooled.</returns>
	private static bool SweepIdle(long now)
	{
		lock (Free)
		{
			for (int i = Free.Count - 1; i >= 0; i--)
			{
				if (now - Free[i].Stamp >= LargeArrayPool.MinIdleMilliseconds)
				{
					long bytes = (long)Free[i].Array.Length * ElementSize;
					LargeArrayPool.Unreserve(bytes);
					LargeArrayPool.AddIdleReleased(bytes);
					Free.RemoveAt(i);
				}
			}

			return Free.Count > 0;
		}
	}

	private readonly record struct Entry(T[] Array, int Generation, long Stamp, bool Pinned);
}
