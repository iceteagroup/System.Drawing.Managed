// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Concurrency.Tests;

/// <summary>The workload inputs shared by the tests of this assembly (built once).</summary>
public static class TestInputs
{
	private static readonly Lazy<WorkloadInputs> Lazy = new(Create);

	/// <summary>Gets the inputs.</summary>
	public static WorkloadInputs Inputs => Lazy.Value;

	/// <summary>Gets the SVG samples directory of the repository, if found.</summary>
	public static string? SvgDirectory
	{
		get
		{
			for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
			{
				string candidate = Path.Combine(d.FullName, "samples", "svg");
				if (Directory.Exists(candidate))
				{
					return candidate;
				}
			}

			return null;
		}
	}

	/// <summary>Runs <paramref name="body"/> on <paramref name="threads"/> threads at once and rethrows the first failure.</summary>
	public static void OnThreads(int threads, Action<int> body)
	{
		Exception? failure = null;
		using Barrier barrier = new(threads);
		Thread[] workers = new Thread[threads];
		for (int t = 0; t < threads; t++)
		{
			int index = t;
			workers[t] = new Thread(() =>
			{
				try
				{
					barrier.SignalAndWait();
					body(index);
				}
				catch (Exception ex)
				{
					Interlocked.CompareExchange(ref failure, ex, null);
				}
			});
			workers[t].Start();
		}

		foreach (Thread worker in workers)
		{
			worker.Join();
		}

		if (failure != null)
		{
			throw new AggregateException("A worker thread failed.", failure);
		}
	}

	private static WorkloadInputs Create()
	{
		List<byte[]> metafiles = new();
		foreach ((string name, WmfPlayer.Tests.WmfWriter writer, Rectangle? placeable, int inch) in WmfPlayer.Tests.Scenes.All())
		{
			if (name is "shapes" or "text")
			{
				metafiles.Add(writer.Build(placeable, inch).Data);
			}
		}

		metafiles.Add(EmfPlayer.Tests.Scenes.EmfScene());
		metafiles.Add(EmfPlayer.Tests.Scenes.EmfPlusScene());
		return new WorkloadInputs(SvgDirectory, metafiles);
	}
}
