// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Text.Json.Serialization;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// The outcome of one W3C test.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum W3CStatus
{
	/// <summary>
	/// Rendered, and the text-free score is within <see cref="W3CTestRunner.PassThreshold"/>.
	/// </summary>
	Pass,

	/// <summary>
	/// Rendered, but the text-free score is above <see cref="W3CTestRunner.PassThreshold"/>.
	/// </summary>
	Fail,

	/// <summary>
	/// Loading or rendering threw.
	/// </summary>
	Crash,

	/// <summary>
	/// Loading and rendering did not finish within <see cref="W3CTestRunner.Timeout"/>.
	/// </summary>
	Timeout,

	/// <summary>
	/// The harness could not run the comparison (for example, the reference image is missing).
	/// </summary>
	Error,
}

/// <summary>
/// The result of one W3C test.
/// </summary>
internal sealed class W3CTestResult
{
	/// <summary>
	/// Gets or sets the test name.
	/// </summary>
	public string Name { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the category (name prefix).
	/// </summary>
	public string Category { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the status.
	/// </summary>
	public W3CStatus Status { get; set; }

	/// <summary>
	/// Gets or sets the score over the whole image (percentage of differing pixels), when rendered.
	/// </summary>
	public double? Score { get; set; }

	/// <summary>
	/// Gets or sets the score without the bottom text band, when rendered.
	/// </summary>
	public double? TextFreeScore { get; set; }

	/// <summary>
	/// Gets or sets the largest pixel distance, when rendered.
	/// </summary>
	public int? MaxDistance { get; set; }

	/// <summary>
	/// Gets or sets the maximum score allowed by the baseline, or <c>null</c> when the test is not in the baseline.
	/// </summary>
	public double? BaselineMax { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the test is in the baseline and did worse than allowed.
	/// </summary>
	public bool Regressed { get; set; }

	/// <summary>
	/// Gets or sets the time spent loading, rendering and comparing, in milliseconds.
	/// </summary>
	public long DurationMs { get; set; }

	/// <summary>
	/// Gets or sets the renderer warnings and harness notes.
	/// </summary>
	public List<string> Warnings { get; set; } = new();

	/// <summary>
	/// Gets or sets the error message (crash, timeout, harness error).
	/// </summary>
	public string? Error { get; set; }

	/// <summary>
	/// Gets or sets the reference image path, relative to the report folder.
	/// </summary>
	public string? ReferenceImage { get; set; }

	/// <summary>
	/// Gets or sets the rendered image path, relative to the report folder.
	/// </summary>
	public string? ActualImage { get; set; }

	/// <summary>
	/// Gets or sets the heat map path, relative to the report folder.
	/// </summary>
	public string? DiffImage { get; set; }
}

/// <summary>
/// Runs W3C tests one at a time: render with a timeout, isolate crashes, compare, write the images.
/// </summary>
internal sealed class W3CTestRunner
{
	/// <summary>
	/// The width of the W3C reference images.
	/// </summary>
	public const int ImageWidth = 480;

	/// <summary>
	/// The height of the W3C reference images.
	/// </summary>
	public const int ImageHeight = 360;

	/// <summary>
	/// The default text-free score under which a rendered test is reported as passing.
	/// </summary>
	public const double DefaultPassThreshold = 1.0;

	private const int RenderStackSize = 64 * 1024 * 1024;

	/// <summary>
	/// Initializes a new instance of the <see cref="W3CTestRunner"/> class.
	/// </summary>
	/// <param name="suite">The suite.</param>
	public W3CTestRunner(W3CSuite suite)
	{
		this.Suite = suite;
	}

	/// <summary>
	/// Gets the suite.
	/// </summary>
	public W3CSuite Suite { get; }

	/// <summary>
	/// Gets the time allowed to load and render one test.
	/// </summary>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

	/// <summary>
	/// Gets the text-free score under which a rendered test passes.
	/// </summary>
	public double PassThreshold { get; init; } = DefaultPassThreshold;

	/// <summary>
	/// Gets the metric.
	/// </summary>
	public ImageComparer Comparer { get; init; } = ImageComparer.Default;

	/// <summary>
	/// Gets the report folder; images go to its <c>images/</c> subfolder. <c>null</c> writes nothing.
	/// </summary>
	public string? OutputDirectory { get; init; }

	/// <summary>
	/// Gets the baseline used to flag regressions, or <c>null</c>.
	/// </summary>
	public W3CBaseline? Baseline { get; init; }

	/// <summary>
	/// Gets a replacement for the renderer (SVG path, output → image), used by the harness's own tests.
	/// <c>null</c> renders through <see cref="SvgFileRenderer"/>.
	/// </summary>
	public Func<string, SvgRenderOutput, RgbaImage>? RenderOverride { get; init; }

	/// <summary>
	/// Returns the timeout configured by <c>SVG_W3C_TIMEOUT</c> (seconds), or 10 seconds.
	/// </summary>
	/// <returns>The timeout.</returns>
	public static TimeSpan GetConfiguredTimeout()
	{
		string? value = Environment.GetEnvironmentVariable("SVG_W3C_TIMEOUT");
		return double.TryParse(value, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out double seconds) && seconds > 0
			? TimeSpan.FromSeconds(seconds)
			: TimeSpan.FromSeconds(10);
	}

	/// <summary>
	/// Runs one test. Never throws for renderer failures.
	/// </summary>
	/// <param name="test">The test.</param>
	/// <returns>The result.</returns>
	public W3CTestResult Run(W3CTestCase test)
	{
		var stopwatch = Stopwatch.StartNew();
		var result = new W3CTestResult { Name = test.Name, Category = test.Category };
		string? imagesDirectory = null;
		if (this.OutputDirectory != null)
		{
			imagesDirectory = Path.Combine(this.OutputDirectory, "images");
			Directory.CreateDirectory(imagesDirectory);
		}

		bool hasReference = File.Exists(test.ReferencePath);
		if (hasReference && imagesDirectory != null)
		{
			File.Copy(test.ReferencePath, Path.Combine(imagesDirectory, test.Name + ".ref.png"), overwrite: true);
			result.ReferenceImage = "images/" + test.Name + ".ref.png";
		}

		var output = new SvgRenderOutput();
		Func<string, SvgRenderOutput, RgbaImage> render = this.RenderOverride ?? new SvgFileRenderer
		{
			Width = ImageWidth,
			Height = ImageHeight,
			Background = Color.White,
			AllowedRoot = this.Suite.Root,
		}.Render;

		RgbaImage? actual = null;
		Exception? failure = null;
		var thread = new Thread(
			() =>
			{
				try
				{
					actual = render(test.SvgPath, output);
				}
				catch (Exception ex)
				{
					failure = ex;
				}
			},
			RenderStackSize)
		{
			IsBackground = true,
			Name = "W3C " + test.Name,
		};

		thread.Start();
		if (!thread.Join(this.Timeout))
		{
			// The thread cannot be stopped safely; it is abandoned (background) and its result ignored.
			result.Status = W3CStatus.Timeout;
			result.Error = $"Did not finish within {this.Timeout.TotalSeconds:0.#} s.";
			result.Warnings.AddRange(output.Notes);
		}
		else if (failure != null)
		{
			result.Status = W3CStatus.Crash;
			result.Error = DescribeException(failure);
			result.Warnings = output.GetMessages();
		}
		else if (!hasReference)
		{
			result.Status = W3CStatus.Error;
			result.Error = "The reference image is missing: " + test.ReferencePath;
			result.Warnings = output.GetMessages();
		}
		else
		{
			result.Warnings = output.GetMessages();
			try
			{
				RgbaImage expected = RgbaImage.Load(test.ReferencePath);
				ImageComparison comparison = this.Comparer.Compare(expected, actual!, createHeatMap: imagesDirectory != null);
				result.Score = Math.Round(comparison.Score, 3);
				result.TextFreeScore = Math.Round(comparison.TextFreeScore, 3);
				result.MaxDistance = comparison.MaxDistance;
				result.Status = comparison.TextFreeScore <= this.PassThreshold ? W3CStatus.Pass : W3CStatus.Fail;
				if (imagesDirectory != null)
				{
					actual!.SavePng(Path.Combine(imagesDirectory, test.Name + ".ours.png"));
					comparison.HeatMap!.SavePng(Path.Combine(imagesDirectory, test.Name + ".diff.png"));
					result.ActualImage = "images/" + test.Name + ".ours.png";
					result.DiffImage = "images/" + test.Name + ".diff.png";
				}
			}
			catch (Exception ex)
			{
				result.Status = W3CStatus.Error;
				result.Error = "Comparison failed: " + DescribeException(ex);
			}
		}

		if (this.Baseline != null && this.Baseline.TryGetMax(test.Name, out double max))
		{
			result.BaselineMax = max;
			result.Regressed = W3CBaseline.IsRegression(result, max);
		}

		result.DurationMs = stopwatch.ElapsedMilliseconds;
		return result;
	}

	/// <summary>
	/// Formats an exception as its type, message and first stack frames.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The text.</returns>
	public static string DescribeException(Exception exception)
	{
		string text = exception.GetType().Name + ": " + exception.Message;
		string? stack = exception.StackTrace;
		if (!string.IsNullOrEmpty(stack))
		{
			string[] lines = stack!.Split('\n');
			text += "\n" + string.Join("\n", lines.Take(4).Select(l => l.TrimEnd()));
		}

		return text;
	}
}
