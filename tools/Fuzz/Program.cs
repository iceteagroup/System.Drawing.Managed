// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using SharpFuzz;

namespace SystemDrawingManaged.Fuzz;

internal static class Program
{
	private const string Usage = """
		Usage: Fuzz <target> [mode]
		  targets: image | svg | font | metafile | pdf

		Fuzzer modes (SharpFuzz; the library must be instrumented with the sharpfuzz tool, see README.md):
		  (none)              AFL / AFL++: the input comes from stdin (or from @@ through stdin redirection)
		  --libfuzzer         libFuzzer through libfuzzer-dotnet (or SDM_FUZZ_LIBFUZZER=1, which libfuzzer-dotnet's single
		                      --target_arg leaves no room for)
		  --stdin             run once on stdin without a fuzzer (a crash report from the shell)

		Replay (no fuzzer; every file runs through the target, crashes are listed and the exit code is 1):
		  --replay <dir|file> a directory (recursive) or one file
		    --ext png,jpg     only these extensions (default: every file)
		    --verbose         print every file before it runs (attributes a fatal crash such as a stack overflow)
		    --rethrow         stop at the first crash and let it escape, to catch it in a debugger
		    --slow <seconds>  report files that take longer (default 5)

		Mutate (no fuzzer; repeatable random damage to every file of a corpus, in child processes; exit code 1 on a failure):
		  --mutate <dir>      the corpus (seed-corpus.sh)
		    --seeds 1-5       one input per file and seed; a seed always gives the same bytes
		    --gentle          one small change behind the header, and checksums repaired: most inputs reach the decoder's core
		    --out <json>      write the distinct failures
		    --save <dir>      write one damaged file per distinct failure, for --replay

		Seeds:
		  --write-seeds <dir> write the target's own seed files (metafile and pdf; seed-corpus.sh calls it)
		""";

	private static int Main(string[] args)
	{
		if (args.Length == 0 || !Targets.All.TryGetValue(args[0], out var target))
		{
			Console.Error.WriteLine(Usage);
			return 2;
		}

		string? replay = null, extensions = null, mutate = null, seeds = "1-5", report = null, save = null, range = null, writeSeeds = null;
		bool libFuzzer = Environment.GetEnvironmentVariable("SDM_FUZZ_LIBFUZZER") == "1", stdin = false, verbose = false, rethrow = false, gentle = false;
		double slow = 5;
		for (int i = 1; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--replay" when i + 1 < args.Length:
					replay = args[++i];
					break;
				case "--ext" when i + 1 < args.Length:
					extensions = args[++i];
					break;
				case "--slow" when i + 1 < args.Length:
					slow = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
					break;
				case "--mutate" when i + 1 < args.Length:
					mutate = args[++i];
					break;
				case "--seeds" when i + 1 < args.Length:
					seeds = args[++i];
					break;
				case "--out" when i + 1 < args.Length:
					report = args[++i];
					break;
				case "--save" when i + 1 < args.Length:
					save = args[++i];
					break;
				case "--range" when i + 1 < args.Length:
					range = args[++i];
					break;
				case "--write-seeds" when i + 1 < args.Length:
					writeSeeds = args[++i];
					break;
				case "--gentle":
					gentle = true;
					break;
				case "--libfuzzer":
					libFuzzer = true;
					break;
				case "--stdin":
					stdin = true;
					break;
				case "--verbose":
					verbose = true;
					break;
				case "--rethrow":
					rethrow = true;
					break;
				default:
					Console.Error.WriteLine($"Unknown or incomplete option {args[i]}.\n{Usage}");
					return 2;
			}
		}

		if (writeSeeds != null)
		{
			return SeedFiles.Write(args[0], writeSeeds);
		}

		if (mutate != null)
		{
			if (range == null)
			{
				return Mutate.Run(args[0], target.Extensions, mutate, seeds, report, save, gentle);
			}

			int[] part = range.Split('-').Select(int.Parse).ToArray();
			return Mutate.RunRange(target.Run, target.Extensions, mutate, seeds, part[0], part[1], gentle);
		}

		if (replay != null)
		{
			return Replay(target.Run, replay, extensions, verbose, rethrow, slow);
		}

		if (stdin)
		{
			using Stream input = Console.OpenStandardInput();
			target.Run(ReadAll(input));
			return 0;
		}

		if (libFuzzer)
		{
			Fuzzer.LibFuzzer.Run(span => target.Run(span.ToArray()));
		}
		else
		{
			Fuzzer.Run(stream => target.Run(ReadAll(stream)));
		}

		return 0;
	}

	private static int Replay(Action<byte[]> run, string path, string? extensions, bool verbose, bool rethrow, double slowSeconds)
	{
		IEnumerable<string> files;
		if (File.Exists(path))
		{
			files = new[] { path };
		}
		else if (Directory.Exists(path))
		{
			HashSet<string>? filter = extensions?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Select(e => e.StartsWith('.') ? e : "." + e)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);
			files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
				.Where(f => filter == null || filter.Contains(Path.GetExtension(f)))
				.OrderBy(f => f, StringComparer.Ordinal);
		}
		else
		{
			Console.Error.WriteLine($"{path} does not exist.");
			return 2;
		}

		int total = 0, crashes = 0;
		var failed = new List<string>();
		foreach (string file in files)
		{
			total++;
			if (verbose)
			{
				Console.Error.WriteLine($"run {file}");
			}

			byte[] data = File.ReadAllBytes(file);
			var watch = Stopwatch.StartNew();
			try
			{
				run(data);
			}
			catch (Exception e) when (!rethrow)
			{
				crashes++;
				failed.Add(file);
				Console.WriteLine($"CRASH {file} ({data.Length} bytes)");
				Console.WriteLine(e.ToString());
				Console.WriteLine();
			}

			if (watch.Elapsed.TotalSeconds > slowSeconds)
			{
				Console.WriteLine($"SLOW {file} ({data.Length} bytes): {watch.Elapsed.TotalSeconds:F1} s");
			}
		}

		Console.WriteLine($"{total} file(s): {Targets.Accepted} accepted, {Targets.Rejected} rejected as invalid, {crashes} crash(es).");
		foreach (string file in failed)
		{
			Console.WriteLine($"  {file}");
		}

		return crashes == 0 ? 0 : 1;
	}

	private static byte[] ReadAll(Stream stream)
	{
		using var buffer = new MemoryStream();
		stream.CopyTo(buffer);
		return buffer.ToArray();
	}
}
