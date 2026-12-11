// Copyright (c) Ice Tea Group LLC.

using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

namespace SystemDrawingManaged.Benchmarks;

internal static class Program
{
	// BenchmarkSwitcher gives the usual BenchmarkDotNet command line: --filter, --list flat, --job dry, --exporters json, ...
	private static void Main(string[] args)
	{
		// The benchmark processes are generated projects that restore the library with every target framework it has.
		// The benchmarks only need net10.0, and an SDK older than the library's newest target cannot restore the rest, so
		// every job passes the target framework to MSBuild. A job named on the command line replaces the default job
		// (and with it the argument), so --job is read here and its job built with the argument.
		string jobName = "default";
		var rest = new List<string>(args.Length);
		for (int i = 0; i < args.Length; i++)
		{
			if (args[i] is "--job" or "-j" && i + 1 < args.Length)
			{
				jobName = args[++i].ToLowerInvariant();
			}
			else
			{
				rest.Add(args[i]);
			}
		}

		Job baseJob = jobName switch
		{
			"dry" => Job.Dry,
			"short" => Job.ShortRun,
			"medium" => Job.MediumRun,
			"long" => Job.LongRun,
			"verylong" => Job.VeryLongRun,
			_ => Job.Default,
		};
		Job job = baseJob.WithArguments(new Argument[] { new MsBuildArgument("/p:TargetFrameworks=net10.0") }).AsDefault();
		IConfig config = DefaultConfig.Instance.AddJob(job);
		BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(rest.ToArray(), config);
	}
}
