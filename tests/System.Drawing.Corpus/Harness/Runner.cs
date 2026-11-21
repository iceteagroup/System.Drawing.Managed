// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

namespace DrawingCorpus;

/// <summary>
/// The documented font set. Cases use only these names (see docs/rewrite/HARNESS.md, "Fonts").
/// </summary>
internal static class Fonts
{
	/// <summary>
	/// The sans-serif family (Windows: Arial; Linux: Arial when installed, else Liberation Sans, metric compatible,
	/// installed or embedded in SDM).
	/// </summary>
	public const string Sans = "Arial";

	/// <summary>
	/// The serif family (Windows: Times New Roman; Linux: Liberation Serif, metric compatible).
	/// </summary>
	public const string Serif = "Times New Roman";

	/// <summary>
	/// The monospaced family (Windows: Courier New; Linux: Liberation Mono, metric compatible).
	/// </summary>
	public const string Mono = "Courier New";

	/// <summary>
	/// Gets all names of the set.
	/// </summary>
	public static string[] All { get; } = { Sans, Serif, Mono };

	/// <summary>
	/// Returns the family a name resolves to through <c>new Font(name, ...)</c>, which falls back to a
	/// metric-compatible family on Linux (<c>new FontFamily(name)</c> throws for a missing family, like GDI+).
	/// </summary>
	/// <param name="name">One of the names of the set.</param>
	/// <returns>The family; the caller disposes it.</returns>
	public static FontFamily Family(string name)
	{
		using var font = new Font(name, 10);
		return new FontFamily(font.FontFamily.Name);
	}
}

/// <summary>
/// Area defaults for the image-match threshold.
/// </summary>
internal static class Tolerances
{
	/// <summary>
	/// Returns the default image-match threshold (percentage of differing pixels) of an area.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <returns>The threshold.</returns>
	public static double ImageThreshold(string area) => area switch
	{
		"text" or "fonts" => 3.0,
		"drawimage" or "codecs" => 1.0,
		_ => 0.5,
	};
}

/// <summary>
/// Runs cases and writes <c>&lt;out&gt;/&lt;engine&gt;/&lt;id&gt;.png</c> plus <c>results.json</c>.
/// </summary>
internal sealed class Runner
{
	/// <summary>
	/// Gets or sets the engine label.
	/// </summary>
	public string Engine { get; init; } = "sdm";

	/// <summary>
	/// Gets or sets the output root.
	/// </summary>
	public string OutputRoot { get; init; } = "out";

	/// <summary>
	/// Gets or sets the per-case timeout.
	/// </summary>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

	/// <summary>
	/// Gets or sets a value indicating whether progress is printed for every case.
	/// </summary>
	public bool Verbose { get; init; }

	/// <summary>
	/// Gets the build flavour of this runner.
	/// </summary>
	public static string Flavour =>
#if CORPUS_GDIPLUS
		"gdiplus";
#else
		"sdm";
#endif

	/// <summary>
	/// Runs the cases.
	/// </summary>
	/// <param name="cases">The cases.</param>
	/// <returns>The result set (also saved).</returns>
	/// <param name="clean">Whether to delete the engine folder first (a full run; filtered runs keep it).</param>
	public ResultSet Run(IReadOnlyList<CaseDef> cases, bool clean)
	{
		string folder = Path.Combine(this.OutputRoot, this.Engine);
		if (clean && Directory.Exists(folder))
		{
			Directory.Delete(folder, recursive: true);
		}

		Directory.CreateDirectory(folder);
		string progress = Path.Combine(folder, "running.txt");
		var set = new ResultSet
		{
			Engine = this.Engine,
			Flavour = Flavour,
			DrawingAssembly = DescribeDrawingAssembly(),
			OS = RuntimeInformation.OSDescription,
			Runtime = RuntimeInformation.FrameworkDescription,
			CorpusVersion = CaseRegistry.Version,
		};
		foreach (string name in Fonts.All)
		{
			try
			{
				using var font = new Font(name, 10);
				set.Fonts[name] = font.FontFamily.Name;
			}
			catch (Exception ex)
			{
				set.Fonts[name] = "!" + ex.GetType().Name;
			}
		}

		SettleProcessState();
		var total = Stopwatch.StartNew();
		int done = 0;
		foreach (CaseDef def in cases)
		{
			// Written before each case, so a hard crash of the process (stack overflow, access violation) names the culprit.
			File.WriteAllText(progress, def.Id);
			CaseResult result = this.RunOne(def, folder);
			set.Cases.Add(result);
			done++;
			if (this.Verbose || result.Status != "ok")
			{
				Console.WriteLine($"[{done}/{cases.Count}] {def.Id}: {result.Status}{(result.Exception != null ? " " + result.Exception : string.Empty)} ({result.Ms:0} ms)");
			}
		}

		File.Delete(progress);
		set.DurationSeconds = Math.Round(total.Elapsed.TotalSeconds, 2);
		set.GeneratedUtc = DateTime.UtcNow;
		set.Cases.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
		set.Save(folder);
		return set;
	}

	/// <summary>
	/// Puts the process into the state that some cases leave behind, before any case runs, so that every case sees the
	/// same process-wide GDI+ state whatever ran before it (a full run, a filtered run, or a run with new cases).
	/// </summary>
	/// <remarks>
	/// <para>The <c>metafiles/record-*</c> cases record against the screen's device context
	/// (<see cref="Cases.MetafileRecordingScripts.ReferenceDevice"/>). In the GDI+ runs, every case that draws or
	/// measures text with <c>TextRenderingHint.SystemDefault</c> after them (all of <c>misc/scenario-*</c>,
	/// <c>regions/clip-drawstring-*</c> and <c>text/*</c> run later, ids being sorted) renders with ClearType, while the
	/// first golden run, which had no recording case, rendered the same text without smoothing; the values of
	/// <c>text/measure-character-ranges</c> and <c>-wrapped-centred</c> changed with it (the region widths follow the
	/// hinted glyph advances). The recording cases release everything they take, so the state is most likely GDI+'s own: the
	/// system font smoothing setting it reads when the process first uses the screen. Doing that once here, before the
	/// first case, makes the goldens reproducible.</para>
	/// <para>System.Drawing.Managed has no such state: the warm-up only runs in the GDI+ flavour.</para>
	/// </remarks>
	private static void SettleProcessState()
	{
#if CORPUS_GDIPLUS
		try
		{
			using MemoryStream warmUp = Cases.MetafileRecordingScripts.Record(g =>
			{
				using var font = new Font(Fonts.Sans, 12);
				g.DrawString("warm-up", font, Brushes.Black, 0, 0);
			});
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("warning: the GDI+ warm-up recording failed: " + ex.Message);
		}
#endif
	}

	/// <summary>
	/// Prints per-area counts and statuses.
	/// </summary>
	/// <param name="set">The result set.</param>
	public static void PrintSummary(ResultSet set)
	{
		Console.WriteLine($"Engine '{set.Engine}' ({set.Flavour}) on {set.OS}, {set.Runtime}");
		Console.WriteLine($"System.Drawing: {set.DrawingAssembly}");
		Console.WriteLine("Fonts: " + string.Join(", ", set.Fonts.Select(f => f.Key + " -> " + f.Value)));
		Console.WriteLine($"{"area",-14} {"cases",6} {"ok",6} {"crash",6} {"timeout",8} {"ms",9}");
		foreach (IGrouping<string, CaseResult> area in set.Cases.GroupBy(c => c.Area).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			Console.WriteLine($"{area.Key,-14} {area.Count(),6} {area.Count(c => c.Status == "ok"),6} {area.Count(c => c.Status == "crash"),6} {area.Count(c => c.Status == "timeout"),8} {area.Sum(c => c.Ms),9:0}");
		}

		Console.WriteLine($"{"total",-14} {set.Cases.Count,6} {set.Cases.Count(c => c.Status == "ok"),6} {set.Cases.Count(c => c.Status == "crash"),6} {set.Cases.Count(c => c.Status == "timeout"),8} {set.DurationSeconds * 1000,9:0}");
	}

	private CaseResult RunOne(CaseDef def, string folder)
	{
		var result = new CaseResult
		{
			Id = def.Id,
			Area = def.Area,
			Threshold = def.ImageThreshold ?? Tolerances.ImageThreshold(def.Area),
		};
		var context = new Corpus(def);
		var watch = Stopwatch.StartNew();
		Exception? error = null;
		RgbaImage? image = null;
		var task = Task.Factory.StartNew(
			() =>
			{
				CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
				CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
				try
				{
					def.Run(context);
				}
				catch (Exception ex)
				{
					error = ex;
				}

				try
				{
					image = context.TakeImage();
				}
				catch (Exception ex)
				{
					error ??= ex;
				}
			},
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default);

		if (!task.Wait(this.Timeout))
		{
			// The script thread is abandoned (it cannot be aborted); its canvas is not disposed.
			result.Status = "timeout";
			result.Ms = Math.Round(watch.Elapsed.TotalMilliseconds, 1);
			try
			{
				result.Values = new Dictionary<string, object>(context.Values, StringComparer.Ordinal);
			}
			catch (InvalidOperationException)
			{
				// The abandoned script is still recording.
			}

			return result;
		}

		result.Ms = Math.Round(watch.Elapsed.TotalMilliseconds, 1);
		context.Dispose();
		if (error != null)
		{
			Exception inner = error is System.Reflection.TargetInvocationException { InnerException: { } ie } ? ie : error;
			result.Status = "crash";
			result.Exception = inner.GetType().FullName;
			string frames = string.Join(" | ", (inner.StackTrace ?? string.Empty).Split('\n').Take(4).Select(s => s.Trim()));
			result.Message = inner.Message + (frames.Length > 0 ? " @ " + frames : string.Empty);
		}

		result.Values = context.Values;
		result.Tolerances = context.Tolerances.Count > 0 ? context.Tolerances : null;
		result.Info = context.Infos.Count > 0 ? context.Infos : null;
		if (image != null)
		{
			result.Image = def.Id + ".png";
			image.SavePng(Path.Combine(folder, result.Image));
		}

		return result;
	}

	private static string DescribeDrawingAssembly()
	{
		System.Reflection.Assembly asm = typeof(Bitmap).Assembly;
		string? info = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
			.OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
		return $"{asm.GetName().Name} {asm.GetName().Version} ({info ?? "?"}) {Path.GetFileName(asm.Location)}";
	}
}
