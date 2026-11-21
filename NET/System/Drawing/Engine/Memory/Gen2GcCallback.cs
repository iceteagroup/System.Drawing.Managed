// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Memory;

/// <summary>
/// Runs a callback after every Gen2 garbage collection, for as long as the callback returns <see langword="true"/>:
/// the pools of the engine use it to drop memory that is not being reused. The usual technique: an unreachable object
/// whose finalizer (which runs after the collection that found it unreachable) re-registers itself.
/// </summary>
internal sealed class Gen2GcCallback
{
	private readonly Func<bool> callback;

	private Gen2GcCallback(Func<bool> callback) => this.callback = callback;

	/// <summary>
	/// Finalizes an instance of the <see cref="Gen2GcCallback"/> class.
	/// </summary>
	/// <remarks>Runs the callback and registers the object for finalization again.</remarks>
	~Gen2GcCallback()
	{
		bool keep;
		try
		{
			keep = this.callback();
		}
		catch
		{
			// A trim must never take the finalizer thread down.
			keep = true;
		}

		if (keep && !Environment.HasShutdownStarted)
		{
			GC.ReRegisterForFinalize(this);
		}
	}

	/// <summary>Registers <paramref name="callback"/> (runs on the finalizer thread; keep it short and lock-light).</summary>
	/// <param name="callback">Returns whether to keep running after the next Gen2 collection.</param>
	public static void Register(Func<bool> callback)
	{
		Arguments.ThrowIfNull(callback);

		// Not referenced: the object is found unreachable by the next collection and finalized after it. Objects
		// that survive their finalization are promoted, so the finalizer then runs after each Gen2 collection.
		_ = new Gen2GcCallback(callback);
	}

	/// <summary>Returns whether the GC reports a high memory load (90% of the high-load threshold or more).</summary>
	public static bool IsMemoryPressureHigh()
	{
		GCMemoryInfo info = RuntimeCompat.GetGCMemoryInfo();
		return info.HighMemoryLoadThresholdBytes > 0 && info.MemoryLoadBytes >= info.HighMemoryLoadThresholdBytes * 9 / 10;
	}
}
