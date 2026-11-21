// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Filters;

/// <summary>
/// A premultiplied RGBA image with float channels in 0..1, used for compositing layers, masks and filters.
/// Channel order R, G, B, A per pixel, rows top to bottom, no padding.
/// </summary>
internal sealed class SvgPixelBuffer
{
	private float[]? data;
	private Action<float[]>? fill;
	private bool pooled;

	public SvgPixelBuffer(int width, int height)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		this.Width = width;
		this.Height = height;
		this.data = new float[width * height * 4];
	}

	private SvgPixelBuffer(int width, int height, float[]? data, Action<float[]>? fill)
	{
		this.Width = width;
		this.Height = height;
		this.data = data;
		this.fill = fill;
		this.pooled = true;
	}

	public int Width { get; }

	public int Height { get; }

	/// <summary>Gets the pixels: premultiplied R, G, B, A floats (0..1), exactly <see cref="Width"/> × <see cref="Height"/> × 4.</summary>
	public float[] Data => this.data ?? this.Materialize();

	/// <summary>
	/// Gets or sets a value indicating whether the colours are linearRGB instead of sRGB (a filter result handed over
	/// without the final conversion, see <see cref="SvgFilterContext.AllowLinearOutput"/>).
	/// </summary>
	public bool IsLinear { get; set; }

	/// <summary>
	/// Returns a buffer whose pixels are produced by <paramref name="fill"/> (which writes every value) the first time
	/// <see cref="Data"/> is read, in pooled storage; nothing is computed when nobody reads them.
	/// </summary>
	public static SvgPixelBuffer Lazy(int width, int height, Action<float[]> fill)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		_ = checked(width * height * 4);
		return new SvgPixelBuffer(width, height, null, fill);
	}

	/// <summary>
	/// Returns a transparent buffer whose storage may come from a pool of released buffers of the same size (filters
	/// allocate several full-size buffers per run; reusing them avoids large-object-heap churn and the collections it
	/// causes). Give it back with <see cref="Release"/> once nothing uses it; a buffer that is never released is simply
	/// collected.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="clear">Whether a reused buffer is cleared; false only when the caller writes every pixel.</param>
	public static SvgPixelBuffer Rent(int width, int height, bool clear = true)
	{
		if (width < 0 || height < 0)
		{
			throw new ArgumentOutOfRangeException(width < 0 ? nameof(width) : nameof(height));
		}

		int length = checked(width * height * 4);
		float[]? data = BufferPool.Take(length);
		if (data == null)
		{
			data = new float[length];
		}
		else if (clear)
		{
			Array.Clear(data, 0, length);
		}

		return new SvgPixelBuffer(width, height, data, null);
	}

	/// <summary>Returns the storage of a <see cref="Rent"/>ed buffer to the pool (once); the buffer must not be used afterwards.</summary>
	public void Release()
	{
		if (this.pooled)
		{
			this.pooled = false;
			if (this.data != null)
			{
				BufferPool.Give(this.data);
			}
		}
	}

	private float[] Materialize()
	{
		int length = this.Width * this.Height * 4;
		float[] array = BufferPool.Take(length) ?? new float[length];
		this.fill!(array);
		this.fill = null;
		this.data = array;
		return array;
	}
}

/// <summary>
/// A small pool of float arrays by exact length, bounded in total size and thread-safe. Arrays not reused between two
/// Gen2 collections are dropped; on .NET (not .NET Framework) the engine's idle timer also empties the pool once nothing
/// was given back for 10 s, so an idle process gives the memory back without a collection.
/// </summary>
internal static class BufferPool
{
	/// <summary>The most floats kept in the pool (64 MB).</summary>
	private const long MaxPooledFloats = 16L << 20;

	private static readonly Dictionary<int, Stack<float[]>> Free = new();
	private static long pooledFloats;
	private static int generation;
	private static int lastTrimGeneration;
	private static int trimRegistered;
#if NET
	private static long lastGive;

	/// <summary>Gets or sets how long the pool may stay without a returned array before the idle timer empties it (tests).</summary>
	internal static int IdleMilliseconds { get; set; } = 10_000;
#endif

	/// <summary>Gets the number of floats currently pooled (tests).</summary>
	internal static long PooledFloats
	{
		get
		{
			lock (Free)
			{
				return pooledFloats;
			}
		}
	}

	/// <summary>Takes an array of exactly <paramref name="length"/> floats (contents undefined), or null.</summary>
	public static float[]? Take(int length)
	{
		if (length < 4096)
		{
			return null;
		}

		lock (Free)
		{
			if (Free.TryGetValue(length, out Stack<float[]>? stack) && stack.Count > 0)
			{
				pooledFloats -= length;
				float[] array = stack.Pop();
				if (stack.Count == 0)
				{
					Free.Remove(length);
				}

				return array;
			}
		}

		return null;
	}

	/// <summary>Gives an array back; it is dropped when the pool is full.</summary>
	public static void Give(float[] array)
	{
		if (array.Length < 4096 || array.Length > MaxPooledFloats)
		{
			return;
		}

		if (Interlocked.Exchange(ref trimRegistered, 1) == 0)
		{
			SvgGen2Callback.Register(TrimUnused);
#if NET
			System.Drawing.Engine.Memory.IdleTrimmer.Register(SweepIdle);
#endif
		}

		lock (Free)
		{
			if (pooledFloats + array.Length > MaxPooledFloats)
			{
				// Make room: drop arrays of other sizes first (an earlier document's).
				List<int>? emptied = null;
				foreach (KeyValuePair<int, Stack<float[]>> entry in Free)
				{
					while (entry.Value.Count > 0 && pooledFloats + array.Length > MaxPooledFloats)
					{
						entry.Value.Pop();
						pooledFloats -= entry.Key;
					}

					if (entry.Value.Count == 0)
					{
						(emptied ??= new List<int>()).Add(entry.Key);
					}
				}

				if (emptied != null)
				{
					foreach (int key in emptied)
					{
						Free.Remove(key);
					}
				}

				if (pooledFloats + array.Length > MaxPooledFloats)
				{
					return;
				}
			}

			if (!Free.TryGetValue(array.Length, out Stack<float[]>? stack))
			{
				stack = new Stack<float[]>();
				Free[array.Length] = stack;
			}

			stack.Push(array);
			pooledFloats += array.Length;
			lastTrimGeneration = generation;
#if NET
			lastGive = System.Drawing.Engine.Memory.IdleTrimmer.Now;
#endif
		}
#if NET

		System.Drawing.Engine.Memory.IdleTrimmer.Arm();
#endif
	}

	/// <summary>Drops every pooled array.</summary>
	internal static void Clear()
	{
		lock (Free)
		{
			Free.Clear();
			pooledFloats = 0;
		}
	}

#if NET
	/// <summary>The idle sweep: empties the pool when nothing was given back for <see cref="IdleMilliseconds"/>.</summary>
	/// <param name="now">The current time of the engine's idle clock.</param>
	/// <returns>Whether arrays are still pooled.</returns>
	internal static bool SweepIdle(long now)
	{
		lock (Free)
		{
			if (pooledFloats > 0 && now - lastGive >= IdleMilliseconds)
			{
				Free.Clear();
				pooledFloats = 0;
			}

			return pooledFloats > 0;
		}
	}

#endif
	/// <summary>Runs after each Gen2 collection: drops everything when nothing was given back since the previous one.</summary>
	private static bool TrimUnused()
	{
		lock (Free)
		{
			generation++;
			if (lastTrimGeneration < generation - 1)
			{
				Free.Clear();
				pooledFloats = 0;
			}
		}

		return true;
	}
}

/// <summary>
/// Runs a callback after Gen2 garbage collections for as long as it returns <see langword="true"/> (an unreachable
/// object whose finalizer re-registers itself).
/// </summary>
internal sealed class SvgGen2Callback
{
	private readonly Func<bool> callback;
	private int lastGen2;

	private SvgGen2Callback(Func<bool> callback)
	{
		this.callback = callback;
		this.lastGen2 = GC.CollectionCount(2);
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="SvgGen2Callback"/> class.
	/// </summary>
	/// <remarks>Runs the callback and registers the object for finalization again.</remarks>
	~SvgGen2Callback()
	{
		bool keep = true;
		int gen2 = GC.CollectionCount(2);
		if (gen2 != this.lastGen2)
		{
			this.lastGen2 = gen2;
			try
			{
				keep = this.callback();
			}
			catch
			{
				// A trim must never take the finalizer thread down.
			}
		}

		if (keep && !Environment.HasShutdownStarted)
		{
			GC.ReRegisterForFinalize(this);
		}
	}

	/// <summary>Registers <paramref name="callback"/>; it runs on the finalizer thread.</summary>
	public static void Register(Func<bool> callback) => _ = new SvgGen2Callback(callback);
}
