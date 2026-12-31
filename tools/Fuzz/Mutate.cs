// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace SystemDrawingManaged.Fuzz;

/// <summary>
/// Random but repeatable damage, without a fuzzer: every corpus file is changed by a seed and run through its target. A
/// seed always gives the same bytes. The files run in child processes, so a stack overflow or a hang ends only one input.
/// </summary>
internal static class Mutate
{
	private const string Marker = "@@fuzz ";
	private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

	internal sealed record Failure(string Signature, string File, int Seed, string Message, string Stack);

	/// <summary>Runs the seeds over the corpus and lists the distinct failures; exit code 1 when there are any.</summary>
	public static int Run(string target, string[] extensions, string corpus, string seeds, string? report, string? save, bool gentle)
	{
		string[] files = Files(corpus, extensions);
		if (files.Length == 0)
		{
			Console.Error.WriteLine($"No {target} files in {corpus}.");
			return 2;
		}

		(int first, int last) = Seeds(seeds);
		int count = files.Length * (last - first + 1), done = 0;
		var found = new ConcurrentBag<Failure>();
		var accepted = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		var times = new ConcurrentBag<(double Seconds, string File, int Seed)>();
		var watch = Stopwatch.StartNew();
		const int batch = 40;
		Parallel.ForEach(Enumerable.Range(0, (count + batch - 1) / batch), new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, b =>
		{
			// The child stops at an input that kills it: the next one goes on after it.
			for (int next = b * batch, end = Math.Min(count, next + batch); next < end;)
			{
				int from = next;
				next = Child(target, corpus, seeds, next, end, gentle, found, accepted, times);
				Interlocked.Add(ref done, next - from);
			}
		});

		var groups = found.GroupBy(f => f.Signature).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
		foreach (var group in groups)
		{
			Failure f = group.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Seed).First();
			Console.WriteLine($"{group.Count(),4}  {group.Key}");
			Console.WriteLine($"      {f.Message.ReplaceLineEndings(" ")}");
			Console.WriteLine($"      {Path.GetRelativePath(corpus, f.File)} seed {f.Seed}");
			if (save != null)
			{
				Directory.CreateDirectory(save);
				string name = string.Concat(f.Signature.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
				File.WriteAllBytes(Path.Combine(save, $"{name}{Path.GetExtension(f.File)}"), Change(f.File, f.Seed, gentle));
			}
		}

		// A decoder that rejects nearly every input is hardly tested: the share that ran to the end shows it.
		foreach (var kind in files.GroupBy(f => Path.GetExtension(f).ToLowerInvariant()).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			int inputs = kind.Count() * (last - first + 1);
			Console.WriteLine($"{kind.Key,8}  {(double)accepted.GetValueOrDefault(kind.Key) / inputs,4:P0} of {inputs} accepted");
		}

		foreach (var (seconds, file, seed) in times.OrderByDescending(t => t.Seconds).Take(3))
		{
			Console.WriteLine($"{seconds,6:F1} s  {Path.GetRelativePath(corpus, file)} seed {seed}");
		}

		target += gentle ? " gentle" : "";
		int ran = accepted.Values.Sum();
		Console.WriteLine($"{target}: {done} inputs from {files.Length} files, {ran} accepted, {found.Count} failed, {groups.Length} distinct failures, {watch.Elapsed.TotalSeconds:F0} s");
		if (report != null)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
			File.WriteAllText(report, JsonSerializer.Serialize(new
			{
				target,
				inputs = done,
				accepted = ran,
				seeds,
				failed = found.Count,
				distinct = groups.Length,
				failures = groups.Select(g => new { signature = g.Key, inputs = g.Count(), example = g.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Seed).First() }),
			}, new JsonSerializerOptions { WriteIndented = true }));
		}

		return groups.Length == 0 ? 0 : 1;
	}

	/// <summary>The child: inputs <paramref name="from"/> to <paramref name="to"/> (not included), one line each before it runs.</summary>
	public static int RunRange(Action<byte[]> run, string[] extensions, string corpus, string seeds, int from, int to, bool gentle)
	{
		string[] files = Files(corpus, extensions);
		(int first, _) = Seeds(seeds);
		long started = Stopwatch.GetTimestamp();
		new Thread(() =>
		{
			while (Stopwatch.GetElapsedTime(Interlocked.Read(ref started)) < s_limit)
			{
				Thread.Sleep(500);
			}

			Environment.Exit(99);
		}) { IsBackground = true }.Start();
		for (int i = from; i < to; i++)
		{
			string file = files[i % files.Length];
			int seed = first + (i / files.Length);
			Console.WriteLine($"{Marker}{i}");
			Interlocked.Exchange(ref started, Stopwatch.GetTimestamp());
			try
			{
				int before = Targets.Accepted;
				run(Change(file, seed, gentle));
				if (Targets.Accepted != before)
				{
					Console.WriteLine(Marker + "+");
				}
			}
			catch (Exception e)
			{
				string frame = (e.StackTrace ?? "").Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(l => l.StartsWith("at System.Drawing.", StringComparison.Ordinal)) ?? "?";
				Console.WriteLine(Marker + JsonSerializer.Serialize(new Failure($"{e.GetType().Name} | {Cut(frame)}", file, seed, e.Message, e.ToString())));
			}

			// Only the slow ones, and not the first of a process, which pays for the start of the runtime.
			double seconds = Stopwatch.GetElapsedTime(Interlocked.Read(ref started)).TotalSeconds;
			if (seconds > 1 && i > from)
			{
				Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Marker}t{seconds:F1}"));
			}
		}

		return 0;
	}

	private static int Child(string target, string corpus, string seeds, int from, int to, bool gentle,
		ConcurrentBag<Failure> found, ConcurrentDictionary<string, int> accepted, ConcurrentBag<(double Seconds, string File, int Seed)> times)
	{
		var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (string a in new[] { typeof(Mutate).Assembly.Location, target, "--mutate", corpus, "--seeds", seeds, "--range", $"{from}-{to}", gentle ? "--gentle" : "" })
		{
			if (a.Length == 0)
			{
				continue;
			}

			info.ArgumentList.Add(a);
		}

		// A huge allocation fails with the documented OutOfMemoryException instead of taking the machine down (1.5 GiB).
		info.Environment["DOTNET_GCHeapHardLimit"] = "0x60000000";
		info.Environment["DOTNET_DbgEnableMiniDump"] = "0";
		using Process process = Process.Start(info)!;
		Task<string> error = process.StandardError.ReadToEndAsync();
		string[] files = Files(corpus, Targets.All[target].Extensions);
		int firstSeed = Seeds(seeds).First, current = from;
		while (process.StandardOutput.ReadLine() is { } line)
		{
			if (!line.StartsWith(Marker, StringComparison.Ordinal))
			{
				continue;
			}

			string text = line[Marker.Length..];
			if (text.StartsWith('{'))
			{
				found.Add(JsonSerializer.Deserialize<Failure>(text)!);
			}
			else if (text == "+")
			{
				accepted.AddOrUpdate(Path.GetExtension(files[current % files.Length]), 1, (_, n) => n + 1);
			}
			else if (text.StartsWith('t'))
			{
				times.Add((double.Parse(text[1..], CultureInfo.InvariantCulture), files[current % files.Length], firstSeed + (current / files.Length)));
			}
			else
			{
				current = int.Parse(text, CultureInfo.InvariantCulture);
			}
		}

		process.WaitForExit();
		if (process.ExitCode == 0)
		{
			return to;
		}

		string file = files[current % files.Length];
		int seed = firstSeed + (current / files.Length);
		string stack = error.Result;
		string at = stack.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(l => l.StartsWith("at System.Drawing.", StringComparison.Ordinal)) ?? "?";
		found.Add(process.ExitCode == 99
			? new Failure($"Hang | {Path.GetExtension(file)}", file, seed, $"Longer than {s_limit.TotalSeconds:0} s", "")
			: new Failure($"Crash {process.ExitCode} | {Cut(at)}", file, seed, "The process died", stack.Length > 6000 ? stack[..6000] : stack));
		return current + 1;
	}

	private static byte[] Change(string file, int seed, bool gentle)
	{
		byte[] data = File.ReadAllBytes(file);
		return gentle ? Gentle.Change(data, Path.GetExtension(file), seed) : Damage(data, seed);
	}

	/// <summary>One to eight changes of the kinds that decoders meet: flipped bits, extreme values, cut, repeated and moved parts.</summary>
	private static byte[] Damage(byte[] source, int seed)
	{
		var random = new Random(unchecked((seed * 486187739) + source.Length));
		var data = new List<byte>(source);
		for (int n = random.Next(1, 9); n > 0 && data.Count > 8; n--)
		{
			// Half of the changes go to the first bytes, where the headers are.
			int at = random.Next(2) == 0 ? random.Next(Math.Min(256, data.Count - 4)) : random.Next(data.Count - 4);
			switch (random.Next(7))
			{
				case 0:
					data[at] ^= (byte)(1 << random.Next(8));
					break;
				case 1:
					data[at] = (byte)random.Next(256);
					break;
				case 2:
					data[at] = random.Next(2) == 0 ? (byte)0 : (byte)255;
					break;
				case 3:
					byte[] value = BitConverter.GetBytes(new[] { 0, -1, int.MaxValue, int.MinValue, 0x10000, 1 }[random.Next(6)]);
					for (int i = 0; i < 4; i++)
					{
						data[at + i] = value[i];
					}

					break;
				case 4:
					data.RemoveRange(at, random.Next(1, Math.Min(64, data.Count - at)));
					break;
				case 5:
					data.InsertRange(at, data.GetRange(at, random.Next(1, Math.Min(64, data.Count - at))));
					break;
				default:
					if (random.Next(3) == 0)
					{
						data.RemoveRange(at + 4, data.Count - at - 4);
					}

					break;
			}
		}

		return data.ToArray();
	}

	private static string[] Files(string corpus, string[] extensions) => Directory.EnumerateFiles(corpus, "*", SearchOption.AllDirectories)
		.Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
		.OrderBy(f => f, StringComparer.Ordinal).ToArray();

	private static (int First, int Last) Seeds(string text)
	{
		int[] parts = text.Split('-').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
		return (parts[0], parts[^1]);
	}

	private static string Cut(string frame)
	{
		frame = frame.StartsWith("at ", StringComparison.Ordinal) ? frame[3..] : frame;
		int end = frame.IndexOf('(');
		return end > 0 ? frame[..end] : frame;
	}
}
