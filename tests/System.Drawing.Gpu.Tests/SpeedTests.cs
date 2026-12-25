// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>An operation runs on the GPU only where the GPU is faster on this computer.</summary>
public class SpeedTests : GpuTest
{
	/// <summary>A GPU with 1 ms per job, 0.5 ns per byte and 1 ns per pixel; a CPU with <paramref name="cpu"/> ns per pixel.</summary>
	private static GpuSpeed Speed(double cpu) => new(1, 0.5e-6, [1e-6, 1e-6, 1e-6, 1e-6, 1e-6], [cpu * 1e-6, cpu * 1e-6, cpu * 1e-6, cpu * 1e-6, cpu * 1e-6]);

	[Theory]
	[InlineData(256, 12, false)]  // 0.8 ms against 1.3 ms
	[InlineData(1000, 12, true)]  // 12 ms against 6 ms
	[InlineData(1000, 6.5, false)] // 6.5 ms against 6 ms: not enough to switch
	[InlineData(4000, 4, false)]  // 64 ms against 81 ms
	public void TheFasterOneIsChosen(int side, double cpu, bool gpu)
		=> Assert.Equal(gpu, Speed(cpu).GpuWins(GpuWork.Blur(new Size(side, side), shadow: false), out _));

	/// <summary>
	/// 4K blurs take much longer on the GPU than their size suggests (seen with 2 GB of GPU memory): after a few of
	/// them the CPU does them, and the smaller ones stay on the GPU.
	/// </summary>
	[Fact]
	public void MeasuredTimesCorrectThePrediction()
	{
		GpuSpeed speed = Speed(12);
		GpuWork large = GpuWork.Blur(new Size(3840, 2160), shadow: false), medium = GpuWork.Blur(new Size(1920, 1080), shadow: false);
		int runs = 0;
		while (speed.GpuWins(large, out double expected))
		{
			speed.Learn(GpuSpeed.Slot(large), onGpu: true, expected, 188);
			Assert.InRange(++runs, 1, 5);
		}

		Assert.True(speed.GpuWins(medium, out _));

		// The CPU turns out slower still, or the machine gets busy: back to the GPU.
		for (int i = 0; i < 10; i++)
		{
			speed.Learn(GpuSpeed.Slot(large), onGpu: false, 100, 400);
		}

		Assert.True(speed.GpuWins(large, out _));
	}

	/// <summary>
	/// The GPU is expected to lose at a size it never does, but would win (seen with 1080p blurs): it gets tries, and
	/// then the work. One that is far slower gets none.
	/// </summary>
	[Fact]
	public void TheSlowerOneIsTriedNowAndThen()
	{
		GpuWork work = GpuWork.Blur(new Size(1000, 1000), shadow: false);
		GpuSpeed speed = Speed(6.5);
		Assert.False(speed.GpuWins(work, out _));
		int onGpu = Run(speed, 20, gpu: 3, cpu: 6.5);
		Assert.InRange(onGpu, 12, 18);
		Assert.True(speed.GpuWins(work, out _));

		// As slow as expected: a try after 2, 4, 8, ... operations.
		speed = Speed(5);
		Assert.InRange(Run(speed, 1000, gpu: 7, cpu: 5), 5, 9);
		Assert.Equal(0, Run(Speed(1), 1000, gpu: 6, cpu: 1));

		int Run(GpuSpeed s, int count, double gpu, double cpu)
		{
			int runs = 0;
			for (int i = 0; i < count; i++)
			{
				bool chosen = s.Choose(work, out double expected);
				s.Learn(GpuSpeed.Slot(work), chosen, expected, chosen ? gpu : cpu);
				runs += chosen ? 1 : 0;
			}

			return runs;
		}
	}

	/// <summary>One slow run (another program used the GPU) does not change the choice.</summary>
	[Fact]
	public void OneSlowRunIsForgotten()
	{
		GpuSpeed speed = Speed(20);
		GpuWork work = GpuWork.Blur(new Size(1920, 1080), shadow: false);
		Assert.True(speed.GpuWins(work, out double expected));
		speed.Learn(GpuSpeed.Slot(work), onGpu: true, expected, expected * 3);
		Assert.True(speed.GpuWins(work, out _));
	}

	/// <summary>The whole way: started by the first operation, measured, and then the choice the measurement asks for.</summary>
	[Fact]
	public void TheComputerIsMeasured()
	{
		GpuEngine.ForceForTests = false;
		Start();
		Assert.Matches("faster|Faster", GpuAcceleration.Status);
		Assert.Equal(0, GpuEngine.Instance.Completed);
		using Bitmap source = Picture(700, 500), target = new(700, 500);
		GpuAcceleration.Mode = GpuMode.Auto;

		GpuEngine.Instance.SetSpeedForTests(Speed(1e4));
		DrawAll(source, target);
		Assert.Equal(5, GpuEngine.Instance.Completed);

		GpuEngine.Instance.SetSpeedForTests(Speed(1e-6));
		DrawAll(source, target);
		Assert.Equal(5, GpuEngine.Instance.Completed);
		Assert.Contains("the CPU was expected to be faster", GpuAcceleration.Status);
	}

	/// <summary>Real operations teach the package: a CPU wrongly taken for very fast is found out.</summary>
	[Fact]
	public void OperationsAreMeasured()
	{
		GpuEngine.ForceForTests = false;
		Start();
		GpuAcceleration.Mode = GpuMode.Auto;
		using Bitmap b = Picture(600, 500);
		GpuSpeed speed = new(1e-3, 0, new double[5], [1e-9, 1e-9, 1e-9, 1e-9, 1e-9]);
		GpuEngine.Instance.SetSpeedForTests(speed);
		for (int i = 0; i < 20 && GpuEngine.Instance.Completed == 0; i++)
		{
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, 600, 500), 5);
		}

		Assert.Equal(1, GpuEngine.Instance.Completed);
	}

	private static void DrawAll(Bitmap source, Bitmap target)
	{
		using Graphics g = Graphics.FromImage(target);
		using GraphicsPath path = new();
		path.AddRectangle(new Rectangle(0, 0, 700, 500));
		ImageEffects.GaussianBlur(target, new Rectangle(0, 0, 700, 500), 8);
		ImageEffects.DropShadow(g, path, Color.Black, 8, PointF.Empty);
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.DrawImage(source, new Rectangle(0, 0, 690, 490));
		g.RotateTransform(4);
		g.DrawImage(source, new Rectangle(0, 0, 700, 500));
		g.InterpolationMode = InterpolationMode.Bilinear;
		g.DrawImage(source, new Rectangle(0, 0, 700, 500));
	}
}
