// Copyright (c) Ice Tea Group LLC.

using System.Threading.Tasks;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// Runs row (or column) loops of the filter operations, in parallel when the work is big enough and the process is
/// otherwise idle.
/// </summary>
/// <remarks>
/// <para>
/// Only one parallel loop runs at a time in the process: when another render is already using the thread pool (a web
/// server rendering for several requests), loops run on the calling thread. Parallel loops of concurrent requests
/// would only compete for the same cores, flood the thread pool queue and delay the server's own work items. Every
/// loop body writes only its own rows or columns, so the result is the same either way.
/// </para>
/// <para>
/// The <see cref="AppContext"/> switch <c>System.Drawing.Managed.DisableParallelRendering</c> turns parallel loops off.
/// </para>
/// </remarks>
internal static class ParallelRows
{
	/// <summary>The amount of work (items × cost per item) below which loops run on the calling thread.</summary>
	public const long ParallelThreshold = 1L << 16;

	/// <summary>The name of the <see cref="AppContext"/> switch that turns parallel loops off.</summary>
	public const string DisableSwitch = "System.Drawing.Managed.DisableParallelRendering";

	private static readonly bool Disabled = AppContext.TryGetSwitch(DisableSwitch, out bool disabled) && disabled;

	private static readonly ParallelOptions Options = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };

	private static int active;

	/// <summary>
	/// Returns whether a loop of this much work would run in parallel now, for callers that prepare one: it can still
	/// run on the calling thread when another loop starts first.
	/// </summary>
	/// <param name="items">The number of items.</param>
	/// <param name="itemCost">The approximate cost of one item.</param>
	/// <returns><see langword="true"/> when the loop is big enough and the process is idle enough.</returns>
	public static bool WouldRunParallel(int items, long itemCost) => IsWorthwhile(items, itemCost) && Volatile.Read(ref active) == 0;

	/// <summary>Runs <paramref name="body"/> for every index in [<paramref name="from"/>, <paramref name="to"/>).</summary>
	/// <param name="from">The first index.</param>
	/// <param name="to">The end index (exclusive).</param>
	/// <param name="itemCost">The approximate cost of one item (for example the row length in pixels).</param>
	/// <param name="body">The loop body.</param>
	public static void For(int from, int to, long itemCost, Action<int> body)
	{
		if (to <= from)
		{
			return;
		}

		if (!TryEnterParallel(from, to, itemCost))
		{
			for (int i = from; i < to; i++)
			{
				body(i);
			}

			return;
		}

		try
		{
			Parallel.For(from, to, Options, body);
		}
		finally
		{
			Interlocked.Decrement(ref active);
		}
	}

	/// <summary>
	/// Runs <paramref name="body"/> for every index in [<paramref name="from"/>, <paramref name="to"/>) with
	/// per-thread scratch state created by <paramref name="init"/> (so no allocation happens per item).
	/// </summary>
	/// <typeparam name="T">The scratch state type.</typeparam>
	/// <param name="from">The first index.</param>
	/// <param name="to">The end index (exclusive).</param>
	/// <param name="itemCost">The approximate cost of one item.</param>
	/// <param name="init">Creates the scratch state of one worker.</param>
	/// <param name="body">The loop body.</param>
	public static void For<T>(int from, int to, long itemCost, Func<T> init, Action<int, T> body)
		=> For(from, to, itemCost, Options.MaxDegreeOfParallelism, init, body);

	/// <summary>
	/// <see cref="For{T}(int, int, long, Func{T}, Action{int, T})"/> on at most <paramref name="maxDegree"/> threads.
	/// </summary>
	/// <typeparam name="T">The scratch state type.</typeparam>
	/// <param name="from">The first index.</param>
	/// <param name="to">The end index (exclusive).</param>
	/// <param name="itemCost">The approximate cost of one item.</param>
	/// <param name="maxDegree">The largest number of threads (at least 1).</param>
	/// <param name="init">Creates the scratch state of one worker.</param>
	/// <param name="body">The loop body.</param>
	public static void For<T>(int from, int to, long itemCost, int maxDegree, Func<T> init, Action<int, T> body)
	{
		if (to <= from)
		{
			return;
		}

		if (!TryEnterParallel(from, to, itemCost))
		{
			T state = init();
			for (int i = from; i < to; i++)
			{
				body(i, state);
			}

			return;
		}

		try
		{
			Parallel.For(
				from,
				to,
				maxDegree == Options.MaxDegreeOfParallelism ? Options : new ParallelOptions { MaxDegreeOfParallelism = maxDegree },
				init,
				(i, _, state) =>
				{
					body(i, state);
					return state;
				},
				_ => { });
		}
		finally
		{
			Interlocked.Decrement(ref active);
		}
	}

	private static bool IsWorthwhile(int items, long itemCost)
	{
		if (Disabled || Environment.ProcessorCount <= 1 || items <= 1 || (items * Math.Max(1, itemCost)) < ParallelThreshold)
		{
			return false;
		}

#if NETCOREAPP
		// Work waiting in the thread pool: the process is busy, the calling thread does the loop alone.
		if (ThreadPool.PendingWorkItemCount > 0)
		{
			return false;
		}
#endif

		return true;
	}

	/// <summary>
	/// Returns whether a loop runs in parallel; when true the caller must decrement <see cref="active"/> afterwards.
	/// </summary>
	private static bool TryEnterParallel(int from, int to, long itemCost)
	{
		if (!IsWorthwhile(to - from, itemCost))
		{
			return false;
		}

		if (Interlocked.Increment(ref active) > 1)
		{
			Interlocked.Decrement(ref active);
			return false;
		}

		return true;
	}
}
