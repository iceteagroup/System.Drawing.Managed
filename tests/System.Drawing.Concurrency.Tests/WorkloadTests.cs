// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// Every server workload, run on several threads at once with separate objects (plus the shared readers), gives exactly
/// the single-threaded result.
/// </summary>
public class WorkloadTests
{
	public static TheoryData<string> Names()
	{
		TheoryData<string> data = new();
		foreach (Workload w in WorkloadInputs.All)
		{
			data.Add(w.Name);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void ConcurrentRunsMatchTheSingleThreadedReference(string name)
	{
		Workload workload = WorkloadInputs.All.Single(w => w.Name == name);
		WorkloadInputs inputs = TestInputs.Inputs;
		ulong[] reference = new ulong[workload.Variants];
		for (int v = 0; v < workload.Variants; v++)
		{
			reference[v] = workload.Run(inputs, v);
		}

		// Heavy workloads run fewer rounds; every thread runs every variant, starting at a different one.
		int rounds = name is "svg" or "resize" ? 1 : 3;
		TestInputs.OnThreads(8, t =>
		{
			for (int i = 0; i < rounds * workload.Variants; i++)
			{
				int v = (i + t) % workload.Variants;
				Assert.Equal(reference[v], workload.Run(inputs, v));
			}
		});
	}

	[Fact]
	public void MixedWorkloadsMatchTheReference()
	{
		WorkloadInputs inputs = TestInputs.Inputs;
		List<Workload> light = WorkloadInputs.All.Where(w => w.Name is not "svg" and not "resize").ToList();
		Dictionary<(string, int), ulong> reference = new();
		foreach (Workload w in light)
		{
			for (int v = 0; v < w.Variants; v++)
			{
				reference[(w.Name, v)] = w.Run(inputs, v);
			}
		}

		TestInputs.OnThreads(12, t =>
		{
			for (int i = 0; i < 24; i++)
			{
				Workload w = light[(i + t) % light.Count];
				int v = (i / light.Count + t) % w.Variants;
				Assert.Equal(reference[(w.Name, v)], w.Run(inputs, v));
			}
		});
	}
}
