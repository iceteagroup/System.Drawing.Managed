// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Globalization;

namespace System.Drawing.Gpu;

/// <summary>
/// How fast this computer's CPU and GPU do each operation: measured when the GPU starts, and corrected by the time of
/// every large operation afterwards. An operation runs on the GPU only where it wins, copies included.
/// </summary>
internal sealed class GpuSpeed
{
	/// <summary>The GPU has to be this much faster: the prediction is not exact, and the CPU gives exact pixels.</summary>
	private const double Advantage = 1.25;

	/// <summary>The size of the measured operations: large enough for several threads on the CPU.</summary>
	private const int MeasuredSize = 768;

	private const int Operations = 5;
	private const int Buckets = 40;

	// The time of a job that copies nothing, and per byte, both ways.
	private readonly double fixedTime;
	private readonly double byteTime;

	// The times per unit of GpuWork.
	private readonly double[] shaderTime = new double[Operations];
	private readonly double[] cpuTime = new double[Operations];

	// Measured time / predicted time, per operation and power of two of the bytes. Large operations are not always
	// proportional (caches, GPU memory). Threads may lose an update to each other: the next operation makes up for it.
	private readonly float[] cpuFactor = new float[Operations * Buckets];
	private readonly float[] gpuFactor = new float[Operations * Buckets];

	// The measured operations, and how many the faster one had done when the other one was last tried.
	private readonly int[] cpuRuns = new int[Operations * Buckets];
	private readonly int[] gpuRuns = new int[Operations * Buckets];
	private readonly int[] triedAt = new int[Operations * Buckets];

	/// <summary>Initializes a new instance of the <see cref="GpuSpeed"/> class from known times (milliseconds).</summary>
	public GpuSpeed(double fixedTime, double byteTime, double[] shaderTime, double[] cpuTime)
	{
		this.fixedTime = fixedTime;
		this.byteTime = byteTime;
		shaderTime.CopyTo(this.shaderTime, 0);
		cpuTime.CopyTo(this.cpuTime, 0);
		for (int i = 0; i < this.cpuFactor.Length; i++)
		{
			this.cpuFactor[i] = 1;
			this.gpuFactor[i] = 1;
		}
	}

	/// <summary>Measures this computer: every operation on both, a few times (about a second in all).</summary>
	/// <param name="device">The GPU.</param>
	/// <param name="run">
	/// Runs an action with every operation on the GPU (true) or on the CPU, and returns the work and the milliseconds of
	/// the last one.
	/// </param>
	/// <exception cref="GpuException">The device failed.</exception>
	public static GpuSpeed Measure(GpuDevice device, Func<bool, Action, (GpuWork Work, double Time)> run)
	{
		const int Small = 1 << 16, Large = MeasuredSize * MeasuredSize * 4;
		double small = device.TimeCopy(Small), large = device.TimeCopy(Large);
		double byteTime = Math.Max(0, (large - small) / (2.0 * (Large - Small)));
		double fixedTime = Math.Max(0, small - (byteTime * 2 * Small));
		double[] shader = new double[Operations], cpu = new double[Operations];

		using Bitmap source = new(MeasuredSize, MeasuredSize, PixelFormat.Format32bppPArgb);
		using Bitmap target = new(MeasuredSize, MeasuredSize, PixelFormat.Format32bppPArgb);
		using GraphicsPath shape = new();
		using Graphics g = Graphics.FromImage(target);
		using (Graphics s = Graphics.FromImage(source))
		using (LinearGradientBrush brush = new(new Point(0, 0), new Point(MeasuredSize, MeasuredSize), Color.Red, Color.Blue))
		{
			s.FillRectangle(brush, 0, 0, MeasuredSize, MeasuredSize);
		}

		Rectangle all = new(0, 0, MeasuredSize, MeasuredSize);
		shape.AddRectangle(all);
		Action[] operations =
		{
			() => ImageEffects.GaussianBlur(target, all, 12),
			() => ImageEffects.DropShadow(g, shape, Color.Black, 12, PointF.Empty),
			() => Draw(InterpolationMode.HighQualityBicubic, 0, 1.01F),
			() => Draw(InterpolationMode.HighQualityBicubic, 8, 1),
			() => Draw(InterpolationMode.Bilinear, 8, 1),
		};
		for (int i = 0; i < Operations; i++)
		{
			(GpuWork work, double time) = Best(run, onGpu: false, operations[i]);
			cpu[i] = time / work.CpuUnits;
			(work, time) = Best(run, onGpu: true, operations[i]);
			shader[i] = Math.Max(0, time - fixedTime - (byteTime * work.Bytes)) / work.ShaderUnits;
		}

		return new GpuSpeed(fixedTime, byteTime, shader, cpu);

		void Draw(InterpolationMode mode, float angle, float scale)
		{
			g.ResetTransform();
			g.InterpolationMode = mode;
			g.RotateTransform(angle);
			g.ScaleTransform(scale, scale);
			g.DrawImage(source, all);
		}
	}

	/// <summary>Reads what <see cref="ToString"/> wrote, or returns null when it is damaged.</summary>
	public static GpuSpeed? Parse(string text)
	{
		string[] parts = text.Split(' ');
		double[] values = new double[2 + (2 * Operations)];
		if (parts.Length != values.Length)
		{
			return null;
		}

		for (int i = 0; i < values.Length; i++)
		{
			// The CPU does nothing in no time.
			if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])
				|| !(values[i] >= 0 && values[i] < 1e6) || (i >= 2 + Operations && values[i] == 0))
			{
				return null;
			}
		}

		return new GpuSpeed(values[0], values[1], values.AsSpan(2, Operations).ToArray(), values.AsSpan(2 + Operations).ToArray());
	}

	/// <summary>Returns the measured times, without what was learned since: that belongs to the process.</summary>
	public override string ToString()
	{
		string[] parts = new string[2 + (2 * Operations)];
		parts[0] = Text(this.fixedTime);
		parts[1] = Text(this.byteTime);
		for (int i = 0; i < Operations; i++)
		{
			parts[2 + i] = Text(this.shaderTime[i]);
			parts[2 + Operations + i] = Text(this.cpuTime[i]);
		}

		return string.Join(" ", parts);

		static string Text(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
	}

	/// <summary>Returns whether the GPU is expected to win, and the uncorrected time expected of the winner.</summary>
	public bool GpuWins(in GpuWork work, out double expected)
	{
		int slot = Slot(work);
		double gpu = this.Gpu(work), cpu = this.Cpu(work);
		bool wins = gpu * this.gpuFactor[slot] * Advantage < cpu * this.cpuFactor[slot];
		expected = wins ? gpu : cpu;
		return wins;
	}

	/// <summary>
	/// Returns whether the next operation runs on the GPU: where it wins, except that the slower one gets a try after 2,
	/// 4, 8, 16, ... operations of the faster one, unless it is expected to take twice the time. Without it a wrong
	/// prediction for one that never runs would stay.
	/// </summary>
	/// <param name="work">The operation.</param>
	/// <param name="expected">The uncorrected time expected of the chosen one.</param>
	public bool Choose(in GpuWork work, out double expected)
	{
		bool wins = this.GpuWins(work, out expected);
		int slot = Slot(work);
		int runs = (wins ? this.gpuRuns : this.cpuRuns)[slot];
		if (runs < 2 || (runs & (runs - 1)) != 0 || this.triedAt[slot] == runs)
		{
			return wins;
		}

		double gpu = this.Gpu(work), cpu = this.Cpu(work);
		double gpuNow = gpu * this.gpuFactor[slot], cpuNow = cpu * this.cpuFactor[slot];
		if (Math.Max(gpuNow, cpuNow) > 2 * Math.Min(gpuNow, cpuNow))
		{
			return wins;
		}

		this.triedAt[slot] = runs;
		expected = wins ? cpu : gpu;
		return !wins;
	}

	/// <summary>
	/// Moves the prediction towards the measured time: half of the way at first, later a quarter, so one slow run changes
	/// little.
	/// </summary>
	public void Learn(int slot, bool onGpu, double expected, double measured)
	{
		if (!(expected > 0))
		{
			return;
		}

		float ratio = (float)Math.Min(Math.Max(measured / expected, 0.05), 20);
		ref float factor = ref (onGpu ? this.gpuFactor : this.cpuFactor)[slot];
		ref int runs = ref (onGpu ? this.gpuRuns : this.cpuRuns)[slot];
		runs = Math.Min(runs + 1, 1 << 30);
		factor += (ratio - factor) / Math.Min(runs + 1, 4);
	}

	/// <summary>Returns where the times of similar operations are filed.</summary>
	public static int Slot(in GpuWork work)
		=> ((int)work.Operation * Buckets) + (int)Math.Min(Buckets - 1, Math.Log(Math.Max(1, work.Bytes), 2));

	/// <summary>Says from which size on each operation runs on the GPU.</summary>
	public string Summary()
	{
		(GpuOperation Operation, string Name)[] names =
		{
			(GpuOperation.Blur, "blurs"),
			(GpuOperation.Shadow, "shadows"),
			(GpuOperation.Resize, "bicubic scaling"),
			(GpuOperation.Rotate, "bicubic rotation"),
			(GpuOperation.RotateBilinear, "bilinear rotation"),
		};
		List<string> wins = new();
		foreach ((GpuOperation operation, string name) in names)
		{
			for (int side = 256; side <= 4096; side += side / 4)
			{
				Size size = new(side, side);
				double pixels = (double)side * side;
				GpuWork work = operation switch
				{
					GpuOperation.Blur or GpuOperation.Shadow => GpuWork.Blur(size, operation == GpuOperation.Shadow),
					GpuOperation.Resize => GpuWork.Image(operation, size, size, pixels, 9, 5, 5),
					GpuOperation.Rotate => GpuWork.Image(operation, size, size, pixels, ImageSampler.RotatedBicubicCost, 4, 4),
					_ => GpuWork.Image(operation, size, size, pixels, 9, 2, 2),
				};
				if (this.GpuWins(work, out _))
				{
					wins.Add(string.Format(CultureInfo.InvariantCulture, "{0} from {1:0.0#} megapixels", name, pixels / 1e6));
					break;
				}
			}
		}

		return wins.Count == 0 ? "The CPU is faster for every operation here" : "Faster here than the CPU: " + string.Join(", ", wins.ToArray());
	}

	/// <summary>The fastest of a few runs, after one that loads code and buffers.</summary>
	private static (GpuWork Work, double Time) Best(Func<bool, Action, (GpuWork Work, double Time)> run, bool onGpu, Action operation)
	{
		run(onGpu, operation);
		(GpuWork Work, double Time) best = run(onGpu, operation);
		double total = best.Time;
		for (int i = 0; i < 4 && total < 60; i++)
		{
			(GpuWork Work, double Time) next = run(onGpu, operation);
			total += next.Time;
			if (next.Time < best.Time)
			{
				best = next;
			}
		}

		return best;
	}

	private double Gpu(in GpuWork work) => this.fixedTime + (this.byteTime * work.Bytes) + (this.shaderTime[(int)work.Operation] * work.ShaderUnits);

	private double Cpu(in GpuWork work) => this.cpuTime[(int)work.Operation] * work.CpuUnits;
}
