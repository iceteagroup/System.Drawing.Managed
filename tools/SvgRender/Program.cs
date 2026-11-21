// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Svg;
using System.Drawing.Svg.Tests.Infrastructure;
using System.Globalization;

namespace SvgRender;

/// <summary>
/// The <c>svgrender</c> command line tool: render one file, run the W3C suite, or compare two images.
/// </summary>
internal static class Program
{
	private const string Usage = """
		usage:
		  svgrender render <in.svg> <out.png> [--width N] [--height N] [--background COLOR] [--dpi N] [--allow-files ROOT]
		  svgrender w3c <suiteDir|-> <outDir> [--timeout SECONDS] [--parallel N] [--baseline FILE] [--filter PREFIX]
		  svgrender compare <a.png> <b.png> [diff.png] [--threshold N]
		  svgrender bench <in.svg> [--width N] [--height N] [--iterations N] [--warmup N (default 40, at least 2 s)]

		  render   Renders an SVG (or .svgz) file to PNG and prints the warnings. External files are
		           only read under --allow-files ROOT. COLOR is a name, #rgb, #rgba, #rrggbb or #rrggbbaa.
		  w3c      Runs the in-scope W3C SVG 1.1 tests and writes index.html, summary.json and images/
		           into outDir. Use '-' as suiteDir for SVG_W3C_DIR or the cached download.
		  compare  Prints the conformance score of b against a, optionally writing a diff heat map.
		  bench    Times loading (parse, CSS cascade) and rendering (onto a cleared Bitmap) in-process: the
		           first (cold) run, then the median and minimum of N warm runs. Prints one JSON line.
		""";

	/// <summary>
	/// Runs the tool.
	/// </summary>
	/// <param name="args">The command line.</param>
	/// <returns>The exit code: 0 success, 1 failure, 2 usage error.</returns>
	public static int Main(string[] args)
	{
		try
		{
			if (args.Length == 0)
			{
				return UsageError(null);
			}

			var options = Options.Parse(args.Skip(1));
			return args[0] switch
			{
				"render" => Render(options),
				"w3c" => W3C(options),
				"compare" => Compare(options),
				"bench" => Bench(options),
				"help" or "--help" or "-h" => Help(),
				_ => UsageError("unknown command: " + args[0]),
			};
		}
		catch (UsageException ex)
		{
			return UsageError(ex.Message);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("error: " + ex.GetType().Name + ": " + ex.Message);
			return 1;
		}
	}

	private static int Help()
	{
		Console.WriteLine(Usage);
		return 0;
	}

	private static int UsageError(string? message)
	{
		if (message != null)
		{
			Console.Error.WriteLine("error: " + message);
		}

		Console.Error.WriteLine(Usage);
		return 2;
	}

	private static int Render(Options options)
	{
		options.RequirePositional(2);
		var renderer = new SvgFileRenderer
		{
			Width = options.GetInt("width", 0),
			Height = options.GetInt("height", 0),
			Background = ParseColor(options.Get("background") ?? "transparent"),
			Dpi = (float)options.GetDouble("dpi", 96),
			AllowedRoot = options.Get("allow-files"),
		};

		var output = new SvgRenderOutput();
		int exitCode = 0;
		try
		{
			RgbaImage image = renderer.Render(options.Positional[0], output);
			image.SavePng(options.Positional[1]);
			Console.WriteLine($"{options.Positional[1]}: {image.Width}x{image.Height}");
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("error: " + W3CTestRunner.DescribeException(ex));
			exitCode = 1;
		}

		foreach (string message in output.GetMessages())
		{
			Console.Error.WriteLine("warning: " + message);
		}

		return exitCode;
	}

	private static int Bench(Options options)
	{
		options.RequirePositional(1);
		byte[] bytes = File.ReadAllBytes(options.Positional[0]);
		int iterations = Math.Max(1, options.GetInt("iterations", 10));
		// Enough warm-up runs for the tiered JIT to promote the hot paths (at least 40 runs and two seconds; with 10
		// the poster still measured 56 ms instead of 31 ms), so the timing compares steady-state optimized code with
		// the browser's ahead-of-time compiled renderer.
		int warmup = Math.Max(0, options.GetInt("warmup", 40));
		var loadOptions = new SvgLoadOptions { BaseUri = new Uri(Path.GetFullPath(options.Positional[0])) };

		SvgDocument probe = SvgDocument.Load(new MemoryStream(bytes, writable: false), loadOptions);
		int width = options.GetInt("width", 0) is > 0 and int w ? w : Math.Max(1, (int)Math.Ceiling(probe.Size.Width));
		int height = options.GetInt("height", 0) is > 0 and int h ? h : Math.Max(1, (int)Math.Ceiling(probe.Size.Height));

		(double Load, double Render) Run()
		{
			var watch = Stopwatch.StartNew();
			SvgDocument document = SvgDocument.Load(new MemoryStream(bytes, writable: false), loadOptions);
			double load = watch.Elapsed.TotalMilliseconds;
			watch.Restart();
			using (var bitmap = new Bitmap(width, height))
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(Color.White);
				document.Render(graphics, new RectangleF(0, 0, width, height));
			}

			return (load, watch.Elapsed.TotalMilliseconds);
		}

		// The probe load above already JIT-compiled the loader, so "cold" is the first full render in the process.
		(double coldLoad, double coldRender) = Run();
		var warm = Stopwatch.StartNew();
		for (int i = 0; i < warmup || (warmup > 0 && warm.ElapsedMilliseconds < 2000); i++)
		{
			Run();
		}

		var loads = new List<double>();
		var renders = new List<double>();
		for (int i = 0; i < iterations; i++)
		{
			(double load, double render) = Run();
			loads.Add(load);
			renders.Add(render);
		}

		static double Median(List<double> values)
		{
			values.Sort();
			int n = values.Count;
			return n % 2 == 1 ? values[n / 2] : (values[(n / 2) - 1] + values[n / 2]) / 2;
		}

		string F(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
		Console.WriteLine(
			$"{{\"width\":{width},\"height\":{height},\"iterations\":{iterations},"
			+ $"\"coldLoadMs\":{F(coldLoad)},\"coldRenderMs\":{F(coldRender)},"
			+ $"\"loadMs\":{F(Median(loads))},\"renderMs\":{F(Median(renders))},"
			+ $"\"minLoadMs\":{F(loads.Min())},\"minRenderMs\":{F(renders.Min())}}}");
		return 0;
	}

	private static int W3C(Options options)
	{
		options.RequirePositional(2);
		string suiteArgument = options.Positional[0];
		W3CSuite suite = suiteArgument == "-"
			? W3CSuite.Acquire(RepositoryPaths.W3CCacheDirectory, Console.Error)
			: new W3CSuite(suiteArgument);
		if (!Directory.Exists(suite.SvgDirectory))
		{
			throw new UsageException("no svg/ folder in " + suite.Root);
		}

		string outputDirectory = Path.GetFullPath(options.Positional[1]);
		string? baselinePath = options.Get("baseline");
		var runner = new W3CTestRunner(suite)
		{
			OutputDirectory = outputDirectory,
			Timeout = TimeSpan.FromSeconds(options.GetDouble("timeout", W3CTestRunner.GetConfiguredTimeout().TotalSeconds)),
			Baseline = baselinePath != null ? W3CBaseline.Load(baselinePath) : null,
		};

		string? filter = options.Get("filter");
		List<W3CTestCase> tests = suite.GetTests()
			.Where(t => filter == null || t.Name.StartsWith(filter, StringComparison.OrdinalIgnoreCase))
			.ToList();
		int parallel = Math.Max(1, options.GetInt("parallel", Environment.ProcessorCount));

		Console.WriteLine($"Running {tests.Count} W3C tests from {suite.Root} ({parallel} in parallel, timeout {runner.Timeout.TotalSeconds:0.#} s) ...");
		var stopwatch = Stopwatch.StartNew();
		var results = new ConcurrentBag<W3CTestResult>();
		Parallel.ForEach(tests, new ParallelOptions { MaxDegreeOfParallelism = parallel }, test => results.Add(runner.Run(test)));
		stopwatch.Stop();

		var summary = W3CRunSummary.Create(suite, results, stopwatch.Elapsed, runner);
		W3CReport.Write(summary, outputDirectory);

		foreach (W3CTestResult result in summary.Results)
		{
			if (result.Regressed)
			{
				Console.WriteLine($"REGRESSED {result.Name}: {result.Status.ToString().ToLowerInvariant()} score {result.Score?.ToString("0.###", CultureInfo.InvariantCulture) ?? "-"} > {result.BaselineMax?.ToString("0.###", CultureInfo.InvariantCulture)}");
			}
		}

		Console.WriteLine(string.Join(", ", summary.Totals.Select(t => $"{t.Key} {t.Value}")) + $" in {summary.DurationSeconds:0.0} s");
		Console.WriteLine("Report: " + Path.Combine(outputDirectory, "index.html"));
		return summary.Regressions > 0 ? 1 : 0;
	}

	private static int Compare(Options options)
	{
		options.RequirePositional(2);
		var comparer = new ImageComparer { Threshold = options.GetInt("threshold", ImageComparer.DefaultThreshold) };
		RgbaImage a = RgbaImage.Load(options.Positional[0]);
		RgbaImage b = RgbaImage.Load(options.Positional[1]);
		string? diffPath = options.Positional.Count > 2 ? options.Positional[2] : null;
		ImageComparison result = comparer.Compare(a, b, createHeatMap: diffPath != null);
		Console.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"score {result.Score:0.###}% (text-free {result.TextFreeScore:0.###}%), {result.DifferingPixels} differing pixels, {result.ToleratedPixels} tolerated, max distance {result.MaxDistance}, {result.Width}x{result.Height}"));
		if (a.Width != b.Width || a.Height != b.Height)
		{
			Console.WriteLine($"note: sizes differ ({a.Width}x{a.Height} vs {b.Width}x{b.Height})");
		}

		if (diffPath != null)
		{
			result.HeatMap!.SavePng(diffPath);
		}

		return 0;
	}

	private static Color ParseColor(string text)
	{
		string value = text.Trim();
		if (value.StartsWith("#", StringComparison.Ordinal))
		{
			string hex = value.Substring(1);
			if (hex.Length is 3 or 4)
			{
				hex = string.Concat(hex.Select(c => new string(c, 2)));
			}

			if ((hex.Length is 6 or 8) && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
			{
				if (hex.Length == 6)
				{
					rgba = (rgba << 8) | 0xFF;
				}

				return Color.FromArgb((int)(rgba & 0xFF), (int)(rgba >> 24), (int)((rgba >> 16) & 0xFF), (int)((rgba >> 8) & 0xFF));
			}
		}
		else
		{
			Color named = Color.FromName(value);
			if (named.IsKnownColor)
			{
				return named;
			}
		}

		throw new UsageException("invalid color: " + text);
	}

	/// <summary>
	/// A command line error.
	/// </summary>
	private sealed class UsageException : Exception
	{
		public UsageException(string message)
			: base(message)
		{
		}
	}

	/// <summary>
	/// Positional arguments and <c>--name value</c> options.
	/// </summary>
	private sealed class Options
	{
		private readonly Dictionary<string, string> named = new(StringComparer.OrdinalIgnoreCase);

		public List<string> Positional { get; } = new();

		public static Options Parse(IEnumerable<string> args)
		{
			var options = new Options();
			using IEnumerator<string> e = args.GetEnumerator();
			while (e.MoveNext())
			{
				string arg = e.Current;
				if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Length > 2)
				{
					string name = arg.Substring(2);
					int equals = name.IndexOf('=');
					if (equals > 0)
					{
						options.named[name.Substring(0, equals)] = name.Substring(equals + 1);
					}
					else if (e.MoveNext())
					{
						options.named[name] = e.Current;
					}
					else
					{
						throw new UsageException("missing value for " + arg);
					}
				}
				else
				{
					options.Positional.Add(arg);
				}
			}

			return options;
		}

		public void RequirePositional(int count)
		{
			if (this.Positional.Count < count)
			{
				throw new UsageException("missing arguments");
			}
		}

		public string? Get(string name) => this.named.TryGetValue(name, out string? value) ? value : null;

		public int GetInt(string name, int fallback)
		{
			string? value = this.Get(name);
			if (value == null)
			{
				return fallback;
			}

			return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) && result >= 0
				? result
				: throw new UsageException($"invalid --{name}: {value}");
		}

		public double GetDouble(string name, double fallback)
		{
			string? value = this.Get(name);
			if (value == null)
			{
				return fallback;
			}

			return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) && result > 0
				? result
				: throw new UsageException($"invalid --{name}: {value}");
		}
	}
}
