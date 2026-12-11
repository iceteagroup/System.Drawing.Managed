// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime;
using System.Text;
using System.Text.Json;

namespace System.Drawing.Concurrency;

/// <summary>
/// Stress runner: for each thread count, every thread runs a mix of server workloads on its own objects (plus the shared
/// objects GDI+ allows to share) for a fixed time; each result is compared with a single-threaded reference hash, so a
/// race shows up as a mismatch. Reports errors, mismatches, throughput and scaling, memory after full collections
/// (start, middle and end of each phase), allocations per operation, GC counts and pauses, and lock contention. A
/// final phase checks that new bitmaps never contain pixels of disposed ones (pooled memory is cleared).
/// </summary>
/// <remarks>
/// Usage: <c>dotnet run -c Release -- [--threads 1,4,16,64] [--duration 20] [--warmup 2] [--leak 10]
/// [--samples 1] [--idle 20] [--workloads draw,svg,...] [--svg samples/svg] [--json result.json] [--dump-metafiles dir] [--metafiles dir]</c>.
/// </remarks>
public static class Program
{
	private static readonly object ErrorLock = new();

	/// <summary>Runs the stress phases.</summary>
	/// <param name="args">The command line.</param>
	/// <returns>0 when there were no errors, mismatches or leaks; 1 otherwise.</returns>
	public static int Main(string[] args)
	{
		Options options = Options.Parse(args);
		Console.WriteLine($"SDM concurrency stress: {RuntimeInfo()}");

		IReadOnlyList<byte[]> metafiles = Metafiles.Load(options.MetafileDirectory);
		if (options.DumpMetafiles != null)
		{
			Metafiles.Dump(metafiles, options.DumpMetafiles);
			Console.WriteLine($"Wrote {metafiles.Count} metafiles to {options.DumpMetafiles}");
			return 0;
		}

		using WorkloadInputs inputs = new(options.SvgDirectory, metafiles);
		List<Workload> workloads = WorkloadInputs.All.Where(w => options.Workloads == null || options.Workloads.Contains(w.Name)).ToList();

		// The single-threaded reference of every (workload, variant), with its time per operation.
		Dictionary<(string, int), ulong> reference = new();
		Console.WriteLine();
		Console.WriteLine("Reference (single thread, first run):");
		foreach (Workload w in workloads)
		{
			Stopwatch sw = Stopwatch.StartNew();
			for (int v = 0; v < w.Variants; v++)
			{
				reference[(w.Name, v)] = w.Run(inputs, v);
			}

			// A second run must give the same hashes (determinism; also catches state leaking between runs).
			for (int v = 0; v < w.Variants; v++)
			{
				ulong again = w.Run(inputs, v);
				if (again != reference[(w.Name, v)])
				{
					Console.WriteLine($"  NOT DETERMINISTIC: {w.Name}/{v}");
				}
			}

			Console.WriteLine($"  {w.Name,-12} {w.Variants} variants, {sw.Elapsed.TotalMilliseconds / (2 * w.Variants),8:0.00} ms/op");
		}

		Report report = new() { Runtime = RuntimeInfo(), DurationSeconds = options.Duration };
		report.Memory.Add(MemorySample.Take("start"));
		foreach (int threads in options.Threads)
		{
			PhaseResult phase = RunPhase(inputs, workloads, reference, threads, options);
			report.Phases.Add(phase);
			report.Memory.AddRange(phase.Memory);
			PrintPhase(phase, report.Phases[0]);
		}

		if (options.LeakSeconds > 0)
		{
			report.Leak = LeakCheck.Run(Math.Max(4, options.Threads.Max()), options.LeakSeconds);
			Console.WriteLine();
			Console.WriteLine($"Leak check: {report.Leak.Threads} threads, {report.Leak.Created} new bitmaps checked, {report.Leak.Dirtied} dirty bitmaps disposed, " +
				$"violations {report.Leak.Violations}, write-only lock buffers not zero {report.Leak.WriteOnlyNonZero}, errors {report.Leak.Errors}");
		}

		report.Memory.Add(MemorySample.Take("end"));
		if (options.IdleSeconds > 0)
		{
			// Idle: nothing runs while SDM is not used; the next use of the pools (simulated at the end) sweeps them and
			// gives the pooled memory back without any collection (none is induced here).
			report.Idle = IdleCheck.Run(options.IdleSeconds);
			report.Memory.Add(MemorySample.Take($"idle {options.IdleSeconds:0}s"));
		}
		PrintMemory(report.Memory);

		if (options.JsonPath != null)
		{
			File.WriteAllText(options.JsonPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
			Console.WriteLine($"JSON: {options.JsonPath}");
		}

		bool animatorIdle = true;
#if !SDM_BASE
		// Every animated image was stopped: ImageAnimator holds no image and has no timer.
		animatorIdle = AnimatorCore.Shared.Count == 0 && !AnimatorCore.Shared.TimerRunning;
		Console.WriteLine($"ImageAnimator after the run: {AnimatorCore.Shared.Count} images, timer {(AnimatorCore.Shared.TimerRunning ? "RUNNING" : "stopped")}");
#endif

		bool ok = report.Phases.All(p => p.Errors == 0 && p.Mismatches == 0) && (report.Leak == null || (report.Leak.Violations == 0 && report.Leak.Errors == 0))
			&& (report.Idle == null || report.Idle.Released) && animatorIdle;
		Console.WriteLine(ok ? "RESULT: OK (no errors, no mismatches, no leaks)" : "RESULT: FAILED");
		return ok ? 0 : 1;
	}

	private static PhaseResult RunPhase(WorkloadInputs inputs, List<Workload> workloads, Dictionary<(string, int), ulong> reference, int threads, Options options)
	{
		PhaseResult result = new() { Threads = threads };
		long[] ops = new long[threads];
		long[] mismatches = new long[threads];
		long[] errors = new long[threads];
		Dictionary<string, long>[] perWorkload = new Dictionary<string, long>[threads];
		Dictionary<string, long>[] perWorkloadTicks = new Dictionary<string, long>[threads];
		VolatileFlag stop = new();
		VolatileFlag measuring = new();
		Barrier start = new(threads + 1);

		Thread[] workers = new Thread[threads];
		for (int t = 0; t < threads; t++)
		{
			int index = t;
			perWorkload[t] = workloads.ToDictionary(w => w.Name, _ => 0L);
			perWorkloadTicks[t] = workloads.ToDictionary(w => w.Name, _ => 0L);
			workers[t] = new Thread(() =>
			{
				start.SignalAndWait();
				long n = 0;
				int k = index;
				while (!stop.Value)
				{
					Workload w = workloads[k % workloads.Count];
					int variant = (k / workloads.Count) % w.Variants;
					k++;
					long started = Stopwatch.GetTimestamp();
					try
					{
						ulong hash = w.Run(inputs, variant);
						if (hash != reference[(w.Name, variant)])
						{
							if (measuring.Value)
							{
								mismatches[index]++;
							}

							Record(result, $"mismatch {w.Name}/{variant} on {threads} threads");
						}
					}
					catch (Exception ex)
					{
						if (measuring.Value)
						{
							errors[index]++;
						}

						Record(result, $"{w.Name}/{variant}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
					}

					if (measuring.Value)
					{
						n++;
						perWorkload[index][w.Name]++;
						perWorkloadTicks[index][w.Name] += Stopwatch.GetTimestamp() - started;
					}
				}

				ops[index] = n;
			})
			{ IsBackground = true, Name = $"stress-{t}" };
			workers[t].Start();
		}

		start.SignalAndWait();
		Thread.Sleep(TimeSpan.FromSeconds(options.Warmup));

		// Measure: counters from here, memory after full collections at the start, middle and end.
		result.Memory.Add(MemorySample.Take($"{threads}t start"));
		Counters before = Counters.Take();
		measuring.Value = true;
		Stopwatch sw = Stopwatch.StartNew();
		Counters sampling = default;
		int samples = Math.Max(1, options.Samples);
		for (int i = 1; i <= samples; i++)
		{
			Thread.Sleep(TimeSpan.FromSeconds(options.Duration / (samples + 1)));

			// The forced collections of a sample are not part of the workload's GC numbers.
			Counters beforeSample = Counters.Take();
			result.Memory.Add(MemorySample.Take(samples == 1 ? $"{threads}t middle" : $"{threads}t {sw.Elapsed.TotalSeconds:0}s"));
			sampling = sampling.Add(Counters.Take().Minus(beforeSample));
		}

		Thread.Sleep(TimeSpan.FromSeconds(options.Duration / (samples + 1)));
		measuring.Value = false;
		double seconds = sw.Elapsed.TotalSeconds;
		Counters after = Counters.Take().Minus(sampling);
		stop.Value = true;
		foreach (Thread worker in workers)
		{
			worker.Join();
		}

		result.Memory.Add(MemorySample.Take($"{threads}t end"));
		result.Seconds = seconds;
		result.Operations = ops.Sum();
		result.Mismatches = mismatches.Sum();
		result.Errors = errors.Sum();
		result.OpsPerSecond = result.Operations / seconds;
		result.AllocatedBytesPerOp = result.Operations == 0 ? 0 : (after.Allocated - before.Allocated) / (double)result.Operations;
		result.Gen0 = after.Gen0 - before.Gen0;
		result.Gen1 = after.Gen1 - before.Gen1;
		result.Gen2 = after.Gen2 - before.Gen2;
		result.GcPauseMs = (after.Pause - before.Pause).TotalMilliseconds;
		result.GcPausePercent = result.GcPauseMs / (seconds * 1000) * 100;
		result.LockContentions = after.Contention - before.Contention;
		foreach (Workload w in workloads)
		{
			long count = perWorkload.Sum(d => d[w.Name]);
			result.PerWorkload[w.Name] = count;
			result.PerWorkloadMs[w.Name] = count == 0 ? 0 : perWorkloadTicks.Sum(d => d[w.Name]) * 1000.0 / Stopwatch.Frequency / count;
		}

		return result;
	}

	private static void Record(PhaseResult result, string message)
	{
		lock (ErrorLock)
		{
			if (result.FirstErrors.Count < 10)
			{
				result.FirstErrors.Add(message);
			}
		}
	}

	private static void PrintPhase(PhaseResult phase, PhaseResult first)
	{
		Console.WriteLine();
		double scaling = first.OpsPerSecond > 0 ? phase.OpsPerSecond / first.OpsPerSecond : 0;
		Console.WriteLine($"{phase.Threads,3} threads: {phase.Operations,7} ops in {phase.Seconds:0.0} s = {phase.OpsPerSecond,8:0.0} ops/s (x{scaling:0.00} of 1st phase); " +
			$"errors {phase.Errors}, mismatches {phase.Mismatches}");
		Console.WriteLine($"     alloc {phase.AllocatedBytesPerOp / 1024:0.0} KB/op; GC gen0/1/2 {phase.Gen0}/{phase.Gen1}/{phase.Gen2}, pause {phase.GcPauseMs:0} ms ({phase.GcPausePercent:0.0}%); lock contentions {phase.LockContentions}");
		Console.WriteLine("     per workload (ops, ms/op): " + string.Join(", ", phase.PerWorkload.Select(p => $"{p.Key} {p.Value} ({phase.PerWorkloadMs[p.Key]:0.00})")));
		foreach (string error in phase.FirstErrors)
		{
			Console.WriteLine("     ! " + error.Replace("\n", "\n       ", StringComparison.Ordinal));
		}
	}

	private static void PrintMemory(List<MemorySample> samples)
	{
		Console.WriteLine();
		Console.WriteLine("Memory after full GC (heap MB / working set MB / pooled MB):");
		foreach (MemorySample s in samples)
		{
			Console.WriteLine($"  {s.Label,-14} {s.HeapBytes / 1048576.0,8:0.0} {s.WorkingSetBytes / 1048576.0,8:0.0} {s.PooledBytes / 1048576.0,8:0.0}");
		}
	}

	private static string RuntimeInfo()
		=> $"{Environment.Version}, {Environment.ProcessorCount} cores, {(GCSettings.IsServerGC ? "server" : "workstation")} GC, " +
			$"heap limit {(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576)} MB";

	/// <summary>A flag read and written across threads.</summary>
	private sealed class VolatileFlag
	{
		private volatile bool value;

		public bool Value
		{
			get => this.value;
			set => this.value = value;
		}
	}

	private readonly record struct Counters(long Allocated, int Gen0, int Gen1, int Gen2, TimeSpan Pause, long Contention)
	{
		public Counters Add(Counters o) => new(this.Allocated + o.Allocated, this.Gen0 + o.Gen0, this.Gen1 + o.Gen1, this.Gen2 + o.Gen2, this.Pause + o.Pause, this.Contention + o.Contention);

		public Counters Minus(Counters o) => new(this.Allocated - o.Allocated, this.Gen0 - o.Gen0, this.Gen1 - o.Gen1, this.Gen2 - o.Gen2, this.Pause - o.Pause, this.Contention - o.Contention);

		public static Counters Take()
			=> new(GC.GetTotalAllocatedBytes(precise: true), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration(), Monitor.LockContentionCount);
	}
}

/// <summary>The command line options.</summary>
internal sealed class Options
{
	public int[] Threads { get; private set; } = [1, 4, 16, 64];

	public double Duration { get; private set; } = 20;

	public double Warmup { get; private set; } = 2;

	public double LeakSeconds { get; private set; } = 10;

	public int Samples { get; private set; } = 1;

	public double IdleSeconds { get; private set; } = 20;

	public HashSet<string>? Workloads { get; private set; }

	public string? SvgDirectory { get; private set; } = FindSamples();

	public string? JsonPath { get; private set; }

	public string? DumpMetafiles { get; private set; }

	public string? MetafileDirectory { get; private set; }

	public static Options Parse(string[] args)
	{
		Options o = new();
		for (int i = 0; i < args.Length; i++)
		{
			string value = i + 1 < args.Length ? args[i + 1] : string.Empty;
			switch (args[i])
			{
				case "--threads": o.Threads = value.Split(',').Select(int.Parse).ToArray(); i++; break;
				case "--duration": o.Duration = double.Parse(value, CultureInfo.InvariantCulture); i++; break;
				case "--warmup": o.Warmup = double.Parse(value, CultureInfo.InvariantCulture); i++; break;
				case "--samples": o.Samples = int.Parse(value, CultureInfo.InvariantCulture); i++; break;
				case "--idle": o.IdleSeconds = double.Parse(value, CultureInfo.InvariantCulture); i++; break;
				case "--leak": o.LeakSeconds = double.Parse(value, CultureInfo.InvariantCulture); i++; break;
				case "--workloads": o.Workloads = value.Split(',').ToHashSet(); i++; break;
				case "--svg": o.SvgDirectory = value; i++; break;
				case "--json": o.JsonPath = value; i++; break;
				case "--dump-metafiles": o.DumpMetafiles = value; i++; break;
				case "--metafiles": o.MetafileDirectory = value; i++; break;
				default: throw new ArgumentException("Unknown option " + args[i]);
			}
		}

		return o;
	}

	private static string? FindSamples()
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

/// <summary>The results of one thread count.</summary>
internal sealed class PhaseResult
{
	public int Threads { get; set; }

	public double Seconds { get; set; }

	public long Operations { get; set; }

	public long Errors { get; set; }

	public long Mismatches { get; set; }

	public double OpsPerSecond { get; set; }

	public double AllocatedBytesPerOp { get; set; }

	public int Gen0 { get; set; }

	public int Gen1 { get; set; }

	public int Gen2 { get; set; }

	public double GcPauseMs { get; set; }

	public double GcPausePercent { get; set; }

	public long LockContentions { get; set; }

	public Dictionary<string, long> PerWorkload { get; } = new();

	public Dictionary<string, double> PerWorkloadMs { get; } = new();

	public List<string> FirstErrors { get; } = new();

	public List<MemorySample> Memory { get; } = new();
}

/// <summary>The whole run.</summary>
internal sealed class Report
{
	public string Runtime { get; set; } = string.Empty;

	public double DurationSeconds { get; set; }

	public List<PhaseResult> Phases { get; } = new();

	public List<MemorySample> Memory { get; } = new();

	public LeakResult? Leak { get; set; }

	public IdleResult? Idle { get; set; }
}

/// <summary>The bytes the pools and caches of SDM hold while the process is idle, read without inducing a collection.</summary>
internal sealed class IdleResult
{
	/// <summary>Pooled bytes (large arrays, SVG filter floats) still allowed at the end of the idle period.</summary>
	public const long NearZeroBytes = 1 << 20;

	public List<IdleSample> Samples { get; } = new();

	public int Gen2Collections { get; set; }

	public bool Released { get; set; }
}

/// <summary>One idle sample: seconds since the work stopped, pooled bytes, SVG pool bytes, glyph cache bytes.</summary>
internal sealed record IdleSample(double Seconds, long PooledBytes, long SvgPoolBytes, long GlyphCacheBytes);

/// <summary>Watches the pools while the process is idle.</summary>
internal static class IdleCheck
{
	public static IdleResult Run(double seconds)
	{
		IdleResult result = new();
		int gen2 = GC.CollectionCount(2);
		Stopwatch sw = Stopwatch.StartNew();
		Console.WriteLine();
		Console.WriteLine($"Idle release ({seconds:0} s, no induced collection): seconds, pooled MB, SVG pool MB, glyph caches MB");
		while (true)
		{
			IdleSample sample = Take(sw.Elapsed.TotalSeconds);
			result.Samples.Add(sample);
			Console.WriteLine($"  {sample.Seconds,5:0.0} {sample.PooledBytes / 1048576.0,8:0.00} {sample.SvgPoolBytes / 1048576.0,8:0.00} {sample.GlyphCacheBytes / 1048576.0,8:0.00}");
			if (sw.Elapsed.TotalSeconds >= seconds)
			{
				break;
			}

			Thread.Sleep(TimeSpan.FromSeconds(Math.Min(2.5, Math.Max(0.1, seconds - sw.Elapsed.TotalSeconds))));
		}

		// The next use of the pools: its sweep drops what stayed unused.
		typeof(Bitmap).Assembly.GetType("System.Drawing.Engine.Memory.IdleTrimmer")?
			.GetMethod("Touch", Reflection.BindingFlags.Public | Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Static)?.Invoke(null, null);
		IdleSample used = Take(sw.Elapsed.TotalSeconds);
		result.Samples.Add(used);
		Console.WriteLine($"  after the next use: {used.PooledBytes / 1048576.0:0.00} MB pooled, {used.SvgPoolBytes / 1048576.0:0.00} MB SVG pool, {used.GlyphCacheBytes / 1048576.0:0.00} MB glyph caches");
		result.Gen2Collections = GC.CollectionCount(2) - gen2;
		IdleSample last = result.Samples[^1];
		result.Released = seconds < 16 || last.PooledBytes + last.SvgPoolBytes <= IdleResult.NearZeroBytes;
		Console.WriteLine($"  Gen2 collections while idle: {result.Gen2Collections}; pooled memory released: {(result.Released ? "yes" : "NO")}" +
			(seconds < 16 ? " (not checked: idle period under 16 s)" : string.Empty));
		return result;
	}

	private static IdleSample Take(double seconds)
	{
		Reflection.Assembly sdm = typeof(Bitmap).Assembly;
		long pooled = Read(sdm, "System.Drawing.Engine.Memory.LargeArrayPool", "PooledBytes", null);
		long svg = Read(sdm, "System.Drawing.Svg.Filters.BufferPool", "PooledFloats", null) * sizeof(float);
		long glyphs = ReadShared(sdm, "System.Drawing.Engine.Text.Layout.GlyphMaskCache") + ReadShared(sdm, "System.Drawing.Engine.Text.OpenType.GlyphOutlineCache");
		return new IdleSample(seconds, pooled, svg, glyphs);
	}

	private static long ReadShared(Reflection.Assembly sdm, string type)
	{
		object? shared = sdm.GetType(type)?.GetProperty("Shared", Reflection.BindingFlags.Public | Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Static)?.GetValue(null);
		return shared == null ? 0 : Read(sdm, type, "SizeBytes", shared);
	}

	private static long Read(Reflection.Assembly sdm, string type, string property, object? instance)
	{
		Reflection.BindingFlags flags = Reflection.BindingFlags.Public | Reflection.BindingFlags.NonPublic | (instance == null ? Reflection.BindingFlags.Static : Reflection.BindingFlags.Instance);
		return sdm.GetType(type)?.GetProperty(property, flags)?.GetValue(instance) switch
		{
			long l => l,
			int i => i,
			bool b => b ? 1 : 0,
			_ => 0,
		};
	}
}

/// <summary>Memory after a full, compacting collection.</summary>
internal sealed record MemorySample(string Label, long HeapBytes, long WorkingSetBytes, long PooledBytes)
{
	public static MemorySample Take(string label)
	{
		GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
		GC.WaitForPendingFinalizers();
		GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
		using Process process = Process.GetCurrentProcess();
		process.Refresh();
		return new MemorySample(label, GC.GetTotalMemory(false), process.WorkingSet64, ReadPooledBytes());
	}

	/// <summary>The bytes held by the bounded pools of SDM (0 for builds that do not have them).</summary>
	private static long ReadPooledBytes()
	{
		Type? pool = typeof(Bitmap).Assembly.GetType("System.Drawing.Engine.Memory.LargeArrayPool");
		object? value = pool?.GetProperty("PooledBytes", Reflection.BindingFlags.Public | Reflection.BindingFlags.Static)?.GetValue(null);
		return value is long bytes ? bytes : 0;
	}
}

/// <summary>Builds the test metafiles (WMF, EMF, EMF+) or reads them from a directory.</summary>
internal static class Metafiles
{
	public static IReadOnlyList<byte[]> Load(string? directory)
	{
		if (directory != null)
		{
			return Directory.GetFiles(directory).Where(f => f.EndsWith(".wmf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".emf", StringComparison.OrdinalIgnoreCase))
				.OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllBytes).ToList();
		}

		List<byte[]> result = new();
#if !SDM_BASE
		foreach ((string name, WmfPlayer.Tests.WmfWriter writer, Rectangle? placeable, int inch) in WmfPlayer.Tests.Scenes.All())
		{
			if (name is "shapes" or "text" or "bitmaps")
			{
				result.Add(writer.Build(placeable, inch).Data);
			}
		}
#endif
		result.Add(EmfPlayer.Tests.Scenes.EmfScene());
		result.Add(EmfPlayer.Tests.Scenes.EmfPlusScene());

		// Keep only what loads as a Metafile.
		return result.Where(CanLoad).ToList();
	}

	public static void Dump(IReadOnlyList<byte[]> metafiles, string directory)
	{
		Directory.CreateDirectory(directory);
		for (int i = 0; i < metafiles.Count; i++)
		{
			bool wmf = BitConverter.ToUInt32(metafiles[i], 0) != 1;
			File.WriteAllBytes(Path.Combine(directory, $"{i:00}.{(wmf ? "wmf" : "emf")}"), metafiles[i]);
		}
	}

	private static bool CanLoad(byte[] data)
	{
		try
		{
			using Metafile metafile = new(new MemoryStream(data, writable: false));
			return metafile.Width > 0;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"  (metafile skipped: {ex.Message})");
			return false;
		}
	}
}

/// <summary>The results of the data-leak check.</summary>
internal sealed class LeakResult
{
	public int Threads { get; set; }

	public long Created { get; set; }

	public long Dirtied { get; set; }

	public long Violations { get; set; }

	public long WriteOnlyNonZero { get; set; }

	public long Errors { get; set; }

	public List<string> FirstViolations { get; } = new();
}

/// <summary>
/// Half of the threads fill bitmaps with a secret pattern and dispose them; the other half create bitmaps of the same
/// sizes and check that every byte is zero (GDI+ clears new bitmaps; pooled pixel memory must be cleared too).
/// </summary>
internal static class LeakCheck
{
	private static readonly (int Width, int Height, PixelFormat Format)[] Sizes =
	[
		(512, 512, PixelFormat.Format32bppArgb),
		(1024, 768, PixelFormat.Format32bppArgb),
		(700, 500, PixelFormat.Format24bppRgb),
		(640, 480, PixelFormat.Format32bppPArgb),
		(2000, 600, PixelFormat.Format8bppIndexed),
		(300, 200, PixelFormat.Format32bppArgb),
	];

	public static LeakResult Run(int threads, double seconds)
	{
		LeakResult result = new() { Threads = threads };
		long created = 0, dirtied = 0, violations = 0, writeOnly = 0, errors = 0;
		DateTime end = DateTime.UtcNow.AddSeconds(seconds);
		Thread[] workers = new Thread[threads];
		for (int t = 0; t < threads; t++)
		{
			bool writer = t % 2 == 0;
			int seed = t;
			workers[t] = new Thread(() =>
			{
				Random random = new(seed);
				while (DateTime.UtcNow < end)
				{
					(int w, int h, PixelFormat f) = Sizes[random.Next(Sizes.Length)];
					try
					{
						if (writer)
						{
							Dirty(w, h, f);
							Interlocked.Increment(ref dirtied);
						}
						else
						{
							(bool clean, bool writeOnlyClean) = Check(w, h, f);
							Interlocked.Increment(ref created);
							if (!clean)
							{
								Interlocked.Increment(ref violations);
								lock (result)
								{
									if (result.FirstViolations.Count < 5)
									{
										result.FirstViolations.Add($"{w}x{h} {f}");
									}
								}
							}

							if (!writeOnlyClean)
							{
								Interlocked.Increment(ref writeOnly);
							}
						}
					}
					catch (Exception)
					{
						Interlocked.Increment(ref errors);
					}
				}
			})
			{ IsBackground = true };
			workers[t].Start();
		}

		foreach (Thread worker in workers)
		{
			worker.Join();
		}

		result.Created = created;
		result.Dirtied = dirtied;
		result.Violations = violations;
		result.WriteOnlyNonZero = writeOnly;
		result.Errors = errors;
		return result;
	}

	private static unsafe void Dirty(int width, int height, PixelFormat format)
	{
		using Bitmap bitmap = new(width, height, format);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, format);
		try
		{
			for (int y = 0; y < height; y++)
			{
				new Span<byte>((byte*)data.Scan0 + ((nint)y * data.Stride), data.Stride).Fill(0xA5);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		if (format != PixelFormat.Format8bppIndexed)
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.FillRectangle(Brushes.Magenta, 0, 0, width / 2, height / 2);
		}
	}

	private static unsafe (bool Clean, bool WriteOnlyClean) Check(int width, int height, PixelFormat format)
	{
		using Bitmap bitmap = new(width, height, format);
		bool clean = true;
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, format);
		try
		{
			int rowBytes = ((width * Image.GetPixelFormatSize(format)) + 7) / 8;
			for (int y = 0; y < height && clean; y++)
			{
				clean = new ReadOnlySpan<byte>((byte*)data.Scan0 + ((nint)y * data.Stride), rowBytes).IndexOfAnyExcept((byte)0) < 0;
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		// A write-only lock in another format is a converted copy: GDI+ leaves it uninitialized, SDM clears it. It must
		// never show another bitmap's pixels.
		bool writeOnlyClean = true;
		PixelFormat other = format == PixelFormat.Format24bppRgb ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb;
		BitmapData copy = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, other);
		try
		{
			int rowBytes = ((width * Image.GetPixelFormatSize(other)) + 7) / 8;
			for (int y = 0; y < height && writeOnlyClean; y++)
			{
				writeOnlyClean = new ReadOnlySpan<byte>((byte*)copy.Scan0 + ((nint)y * copy.Stride), rowBytes).IndexOfAnyExcept((byte)0) < 0;
			}
		}
		finally
		{
			bitmap.UnlockBits(copy);
		}

		return (clean, writeOnlyClean);
	}
}
