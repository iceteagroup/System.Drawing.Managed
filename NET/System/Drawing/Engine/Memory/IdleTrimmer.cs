// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Memory;

/// <summary>
/// Drops what the process-wide pools and caches have not used for a while, when they are used: each pool calls
/// <see cref="Touch"/> after it stored something, and at most once every <see cref="PeriodMilliseconds"/> that call
/// sweeps every registered pool on the calling thread; each pool drops what was not used for its own idle time.
/// </summary>
/// <remarks>
/// <para>
/// No timer, no thread and no garbage collection: nothing runs while SDM is not used. A process that stops drawing keeps
/// what its pools hold (each pool within its budget) until it draws again or the garbage collector runs a Gen2
/// collection, after which the pools trim themselves too (<see cref="Gen2GcCallback"/>).
/// </para>
/// <para>
/// Thread-safe. <see cref="Touch"/> costs a clock read and a compare until a sweep is due; then one caller sweeps and
/// the others go on. A pool calls it after releasing its own lock, so the sweep can take every pool's lock.
/// </para>
/// </remarks>
internal static class IdleTrimmer
{
	/// <summary>The default of <see cref="PeriodMilliseconds"/>: 5 seconds.</summary>
	public const int DefaultPeriodMilliseconds = 5_000;

	private static readonly object Sync = new();
	private static Func<long, bool>[] sweeps = Array.Empty<Func<long, bool>>();
	private static int sweeping;
	private static long lastSweep = RuntimeCompat.TickCount64;
	private static long sweepCount;

	/// <summary>
	/// Gets or sets a clock in milliseconds (monotonic) that replaces the system's for the idle times of the caches;
	/// null for the system's. Tests set it to drive the policy deterministically.
	/// </summary>
	internal static Func<long>? Clock { get; set; }

	/// <summary>Gets or sets a value indicating whether <see cref="Touch"/> sweeps (tests turn it off and call <see cref="Sweep"/>).</summary>
	internal static bool AutoSweep { get; set; } = true;

	/// <summary>Gets or sets the least time between two sweeps (tests shorten it).</summary>
	internal static int PeriodMilliseconds { get; set; } = DefaultPeriodMilliseconds;

	/// <summary>Gets the current time of <see cref="Clock"/>, or of the system's monotonic clock.</summary>
	public static long Now => Clock is { } clock ? clock() : RuntimeCompat.TickCount64;

	/// <summary>Gets <see cref="Now"/> (the glyph caches stamp every lookup with it: a field read and the system clock).</summary>
	public static long CoarseNow => Now;

	/// <summary>Gets the number of sweeps run so far (tests, stress runner).</summary>
	internal static long SweepCount => Interlocked.Read(ref sweepCount);

	/// <summary>Registers the sweep of one pool or cache (once per pool, for the life of the process).</summary>
	/// <param name="sweep">
	/// Called with the current time; drops what was idle long enough and returns whether the pool still holds anything.
	/// It runs on the thread of a <see cref="Touch"/>, never concurrently with another sweep.
	/// </param>
	public static void Register(Func<long, bool> sweep)
	{
		Arguments.ThrowIfNull(sweep);
		lock (Sync)
		{
			Func<long, bool>[] current = sweeps;
			Func<long, bool>[] next = new Func<long, bool>[current.Length + 1];
			current.CopyTo(next, 0);
			next[^1] = sweep;
			Volatile.Write(ref sweeps, next);
		}
	}

	/// <summary>
	/// Tells the trimmer that a pool stored something: sweeps every pool now when the last sweep is at least
	/// <see cref="PeriodMilliseconds"/> old.
	/// </summary>
	/// <remarks>Call it after the item is visible to the pool's sweep (after releasing the pool's lock).</remarks>
	public static void Touch()
	{
		if (!AutoSweep)
		{
			return;
		}

		long now = Now;
		if (!IsDue(now) || Interlocked.Exchange(ref sweeping, 1) != 0)
		{
			return;
		}

		try
		{
			if (IsDue(now))
			{
				Sweep();
			}
		}
		finally
		{
			Volatile.Write(ref sweeping, 0);
		}
	}

	// Due when the last sweep is a period old, or stamped later than now (a replaced clock, tests).
	private static bool IsDue(long now)
	{
		long since = now - Volatile.Read(ref lastSweep);
		return since >= PeriodMilliseconds || since < 0;
	}

	/// <summary>Runs every registered sweep now (<see cref="Touch"/>; tests call it directly with an injected <see cref="Clock"/>).</summary>
	/// <returns>Whether a pool still holds something.</returns>
	internal static bool Sweep()
	{
		long now = Now;
		Volatile.Write(ref lastSweep, now);
		Interlocked.Increment(ref sweepCount);
		bool held = false;
		foreach (Func<long, bool> sweep in Volatile.Read(ref sweeps))
		{
			try
			{
				held |= sweep(now);
			}
			catch
			{
				// A sweep must never take the caller down; try again at the next sweep.
				held = true;
			}
		}

		return held;
	}
}
