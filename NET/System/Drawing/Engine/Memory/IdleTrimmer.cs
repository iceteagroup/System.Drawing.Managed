// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Memory;

/// <summary>
/// Gives the memory of the process-wide pools and caches back when the process is idle, without waiting for a garbage
/// collection: a single timer sweeps every registered pool each <see cref="PeriodMilliseconds"/>, and each pool drops
/// what was not used for its own idle time. The timer runs only while some pool holds something: it is started by the
/// first <see cref="Arm"/> after the pools were empty and stopped by the first sweep that finds them all empty.
/// </summary>
/// <remarks>
/// <para>
/// Why a timer: the Gen2 callbacks (<see cref="Gen2GcCallback"/>) run only after a Gen2 collection, and a quiet server
/// may not see one for hours, keeping a burst's buffers (up to the budget of <see cref="LargeArrayPool"/>, 64-256 MB) all
/// that time. A <see cref="Timer"/> uses the runtime's shared timer queue (no thread of its own), its callback runs on
/// the thread pool, and it does not capture the execution context of the request that started it.
/// </para>
/// <para>
/// Thread-safe. <see cref="Arm"/> is cheap when the timer runs (two volatile reads); a pool calls it after it stored
/// something. A sweep that finds the pools empty stops the timer and then checks whether a pool was armed meanwhile
/// (Dekker-style: <see cref="Arm"/> publishes its flag before it reads the timer, the sweep removes the timer before it
/// reads the flag), so a buffer stored during the last sweep is never left without a timer.
/// </para>
/// </remarks>
internal static class IdleTrimmer
{
	/// <summary>The default of <see cref="PeriodMilliseconds"/>: 5 seconds.</summary>
	public const int DefaultPeriodMilliseconds = 5_000;

	/// <summary>The name of the <see cref="AppContext"/> switch that turns <see cref="CollectAfterIdleRelease"/> on.</summary>
	public const string CollectAfterIdleReleaseSwitch = "System.Drawing.Managed.CollectAfterIdleRelease";

	/// <summary>The name of the <see cref="AppContext"/> data value that sets <see cref="CollectThresholdBytes"/>.</summary>
	public const string CollectThresholdSwitch = "System.Drawing.Managed.CollectAfterIdleReleaseBytes";

	/// <summary>The default of <see cref="CollectThresholdBytes"/>: 32 MB.</summary>
	public const long DefaultCollectThresholdBytes = 32L << 20;

	private static readonly object Sync = new();
	private static Func<long, bool>[] sweeps = Array.Empty<Func<long, bool>>();
	private static Timer? timer;
	private static int armed;
	private static int sweeping;
	private static long coarseNow = RuntimeCompat.TickCount64;
	private static long sweepCount;
	private static long collectCount;

	/// <summary>
	/// Gets or sets the clock in milliseconds (monotonic) used for the idle times of the pools. Tests replace it to
	/// drive the policy deterministically.
	/// </summary>
	internal static Func<long> Clock { get; set; } = static () => RuntimeCompat.TickCount64;

	/// <summary>Gets or sets a value indicating whether <see cref="Arm"/> starts the timer (tests turn it off and call <see cref="Sweep"/>).</summary>
	internal static bool TimerEnabled { get; set; } = true;

	/// <summary>Gets or sets the time between two sweeps (applies from the next start of the timer; tests shorten it).</summary>
	internal static int PeriodMilliseconds { get; set; } = DefaultPeriodMilliseconds;

	/// <summary>Gets the current time of <see cref="Clock"/>.</summary>
	public static long Now => Clock();

	/// <summary>
	/// Gets the time of <see cref="Clock"/> at the last sweep or timer start: a nearly free time stamp for caches that
	/// stamp every lookup (glyph caches), precise to one <see cref="PeriodMilliseconds"/> while the timer runs.
	/// </summary>
	public static long CoarseNow => Volatile.Read(ref coarseNow);

	/// <summary>Gets a value indicating whether the timer is running (tests).</summary>
	internal static bool IsTimerRunning => Volatile.Read(ref timer) is not null;

	/// <summary>Gets the number of sweeps run so far (tests, stress runner).</summary>
	internal static long SweepCount => Interlocked.Read(ref sweepCount);

	/// <summary>
	/// Gets or sets a value indicating whether a sweep that dropped at least <see cref="CollectThresholdBytes"/> of
	/// pooled arrays (counted since the last such collection) runs one aggressive, blocking, compacting full collection
	/// on the timer's thread-pool thread (<c>GCCollectionMode.Aggressive</c>, which also decommits the freed memory), so
	/// that an idle process gives the memory back to the operating system instead of keeping it until the GC next
	/// runs. On by default: an idle server should not keep the memory of its last burst. Applications that never want
	/// a collection they did not start turn it off with the <see cref="AppContext"/> switch
	/// <c>System.Drawing.Managed.CollectAfterIdleRelease</c> = false. See docs/rewrite/CONCURRENCY.md, "Large rasters".
	/// </summary>
	internal static bool CollectAfterIdleRelease { get; set; } = !AppContext.TryGetSwitch(CollectAfterIdleReleaseSwitch, out bool on) || on;

	/// <summary>Gets or sets the bytes an idle sweep must drop before <see cref="CollectAfterIdleRelease"/> collects.</summary>
	internal static long CollectThresholdBytes { get; set; } = ReadThreshold();

	/// <summary>Gets the number of collections run by <see cref="CollectAfterIdleRelease"/> (tests).</summary>
	internal static long CollectCount => Interlocked.Read(ref collectCount);

	/// <summary>Registers the sweep of one pool or cache (once per pool, for the life of the process).</summary>
	/// <param name="sweep">
	/// Called with the current time; drops what was idle long enough and returns whether the pool still holds anything.
	/// It runs on a thread-pool thread, never concurrently with another sweep.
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

	/// <summary>Tells the trimmer that a pool stored something: starts the timer when it is not running.</summary>
	/// <remarks>Call it after the item is visible to the pool's sweep (after releasing the pool's lock).</remarks>
	public static void Arm()
	{
		if (Volatile.Read(ref armed) == 0)
		{
			Interlocked.Exchange(ref armed, 1);
		}

		if (Volatile.Read(ref timer) is null)
		{
			Start();
		}
	}

	/// <summary>
	/// Runs every registered sweep now (the timer callback; tests call it directly with an injected
	/// <see cref="Clock"/>).
	/// </summary>
	/// <returns>Whether a pool still holds something.</returns>
	internal static bool Sweep()
	{
		Interlocked.Exchange(ref armed, 0);
		long now = Now;
		Volatile.Write(ref coarseNow, now);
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
				// A sweep must never take a thread-pool thread down; try again at the next tick.
				held = true;
			}
		}

		return held;
	}

	/// <summary>Stops the timer (tests); a later <see cref="Arm"/> starts it again.</summary>
	internal static void Stop()
	{
		lock (Sync)
		{
			Interlocked.Exchange(ref timer, null)?.Dispose();
		}
	}

	private static void Start()
	{
		if (!TimerEnabled)
		{
			return;
		}

		lock (Sync)
		{
			if (timer is not null)
			{
				return;
			}

			Volatile.Write(ref coarseNow, Now);
			int period = Math.Max(1, PeriodMilliseconds);

			// The timer must not keep the execution context (async locals, the request) of the caller that started it.
			bool suppress = !ExecutionContext.IsFlowSuppressed();
			AsyncFlowControl flow = suppress ? ExecutionContext.SuppressFlow() : default;
			try
			{
				Volatile.Write(ref timer, new Timer(static _ => Tick(), null, period, period));
			}
			finally
			{
				if (suppress)
				{
					flow.Undo();
				}
			}
		}
	}

	/// <summary>
	/// Runs the opt-in aggressive collection when the idle sweeps dropped enough since the last one: once per idle
	/// period, because the count starts again from zero and only grows when pooled arrays are dropped again.
	/// </summary>
	internal static void CollectIfReleased()
	{
		long released = LargeArrayPool.TakeIdleReleased();
		if (!CollectAfterIdleRelease || released < CollectThresholdBytes)
		{
			return;
		}

		Interlocked.Increment(ref collectCount);
#if NET
		GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#else
		GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
#endif
	}

	private static long ReadThreshold()
	{
		object? data = AppContext.GetData(CollectThresholdSwitch);
		long value = data switch
		{
			long l => l,
			int i => i,
			string s when long.TryParse(s, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, out long parsed) => parsed,
			_ => DefaultCollectThresholdBytes,
		};

		return Math.Max(0, value);
	}

	private static void Tick()
	{
		if (Interlocked.Exchange(ref sweeping, 1) != 0)
		{
			return;
		}

		try
		{
			bool held = Sweep();
			CollectIfReleased();
			if (held)
			{
				return;
			}

			// Nothing pooled: stop, then restart if a pool stored something during the sweep.
			lock (Sync)
			{
				Interlocked.Exchange(ref timer, null)?.Dispose();
			}

			if (Volatile.Read(ref armed) != 0)
			{
				Start();
			}
		}
		finally
		{
			Volatile.Write(ref sweeping, 0);
		}
	}
}
