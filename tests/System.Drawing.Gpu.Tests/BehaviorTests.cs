// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>The settings, and every way back to the CPU.</summary>
public class BehaviorTests : GpuTest
{
	[Theory]
	[InlineData(GpuMode.Default, GpuMode.Default, false)]
	[InlineData(GpuMode.Default, GpuMode.Auto, true)]
	[InlineData(GpuMode.Default, GpuMode.Off, false)]
	[InlineData(GpuMode.Auto, GpuMode.Default, true)]
	[InlineData(GpuMode.Auto, GpuMode.Auto, true)]
	[InlineData(GpuMode.Auto, GpuMode.Off, false)]
	[InlineData(GpuMode.Off, GpuMode.Default, false)]
	[InlineData(GpuMode.Off, GpuMode.Auto, false)]
	[InlineData(GpuMode.Off, GpuMode.Off, false)]
	public void ProcessAndGraphicsSettings(GpuMode process, GpuMode graphics, bool gpu)
	{
		Start();
		GpuAcceleration.Mode = process;
		Assert.Equal(process, GpuAcceleration.Mode);
		using Bitmap source = Picture(100, 100);
		using Bitmap target = new(200, 200);
		Draw(target, g =>
		{
			g.SetGpuMode(graphics);
			Rotated(source)(g);
		});
		Assert.Equal(gpu ? 1 : 0, GpuEngine.Instance.Completed);
		Draw(target, g =>
		{
			g.SetGpuMode(graphics);
			using GraphicsPath path = new();
			path.AddEllipse(50, 50, 80, 80);
			ImageEffects.DropShadow(g, path, Color.Black, 5, PointF.Empty);
		});
		Assert.Equal(gpu ? 2 : 0, GpuEngine.Instance.Completed);
		GpuAcceleration.GaussianBlur(target, new Rectangle(0, 0, 200, 200), 5, BlurEdgeMode.Transparent, graphics);
		Assert.Equal(gpu ? 3 : 0, GpuEngine.Instance.Completed);
	}

	[Fact]
	public void NothingIsConnectedUntilAuto()
	{
		Assert.Null(PixelAccelerator.Current);
		GpuAcceleration.Mode = GpuMode.Off;
		GpuAcceleration.Mode = GpuMode.Default;
		Assert.Null(PixelAccelerator.Current);
		using Bitmap b = new(10, 10);
		using Graphics g = Graphics.FromImage(b);
		g.SetGpuMode(GpuMode.Off);
		Assert.Null(PixelAccelerator.Current);
		Assert.StartsWith("Not started", GpuAcceleration.Status);
		g.SetGpuMode(GpuMode.Auto);
		Assert.NotNull(PixelAccelerator.Current);
	}

	[Fact]
	public void TheProcessSettingStartsTheGpu()
	{
		GpuAcceleration.Mode = GpuMode.Auto;
		WaitUntilReady();
	}

	[Fact]
	public void TheFirstGraphicsSettingStartsTheGpu()
	{
		using Bitmap b = new(10, 10);
		using Graphics g = Graphics.FromImage(b);
		g.SetGpuMode(GpuMode.Auto);
		g.SetGpuMode(GpuMode.Auto);
		WaitUntilReady();
	}

	/// <summary>Off for the process: a graphics starts nothing. Its next operation does after the process allows it.</summary>
	[Fact]
	public void OffStartsNothing()
	{
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap source = Picture(64, 64), b = new(240, 200);
		using Graphics g = Graphics.FromImage(b);
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.SetGpuMode(GpuMode.Auto);
		Rotated(source)(g);
		Assert.StartsWith("Off. Not started", GpuAcceleration.Status);
		GpuAcceleration.Mode = GpuMode.Default;
		Assert.StartsWith("Not started", GpuAcceleration.Status);
		g.ResetTransform();
		Rotated(source)(g);
		WaitUntilReady();
	}

	[Fact]
	public void InvalidArguments()
	{
		Assert.Throws<ArgumentOutOfRangeException>("value", () => GpuAcceleration.Mode = (GpuMode)4);
		using Bitmap b = new(10, 10);
		using Graphics g = Graphics.FromImage(b);
		Assert.Throws<ArgumentOutOfRangeException>("mode", () => g.SetGpuMode((GpuMode)(-1)));
		Assert.Throws<ArgumentNullException>("graphics", () => ((Graphics)null!).SetGpuMode(GpuMode.Auto));
		Assert.Throws<ArgumentNullException>("bitmap", () => GpuAcceleration.GaussianBlur(null!, Rectangle.Empty, 3, BlurEdgeMode.Transparent, GpuMode.Auto));
	}

	[SkippableFact]
	public void ASoftwareRendererIsNoGpu()
	{
		Start();
		if (!GpuAcceleration.Status.Contains("llvmpipe") && !GpuAcceleration.Status.Contains("Basic Render"))
		{
			throw new SkipException("This system has a GPU, not a software renderer.");
		}

		GpuEngine.Instance.ResetForTests();
		GpuEngine.AllowSoftwareForTests = false;
		Assert.False(GpuAcceleration.WarmUp());
		Assert.Contains("software renderer", GpuAcceleration.Status);
		GpuAcceleration.Mode = GpuMode.Auto;
		using Bitmap source = Picture(1500, 1000), b = new(1500, 1000);
		Draw(b, Rotated(source));
		Assert.Equal(0, GpuEngine.Instance.Completed);
	}

	[Fact]
	public void SmallOperationsStayOnTheCpu()
	{
		Start();
		GpuEngine.ForceForTests = false;
		GpuAcceleration.Mode = GpuMode.Auto;
		using Bitmap source = Picture(64, 64), b = new(240, 200);
		Draw(b, Rotated(source));
		Assert.Equal(0, GpuEngine.Instance.Completed);
		Assert.Contains("too small", GpuAcceleration.Status);
	}

	[Theory]
	[InlineData(1.5F)]
	[InlineData(200F)]
	public void BlurRadiiWithoutShader(float radius) => SameAsCpu("radius", b => ImageEffects.GaussianBlur(b, new Rectangle(0, 0, b.Width, b.Height), radius));

	[Fact]
	public void ImagesWithoutShader()
	{
		using Bitmap source = Picture(700, 700);
		using ImageAttributes mirrored = new();
		mirrored.SetWrapMode(WrapMode.TileFlipXY);
		SameAsCpu("wrap mode", b => Draw(b, g => g.DrawImage(source, new[] { new Point(10, 0), new Point(250, 30), new Point(0, 190) }, new Rectangle(0, 0, 700, 700), GraphicsUnit.Pixel, mirrored)));
		SameAsCpu("interpolation", b => Draw(b, Rotated(source), InterpolationMode.NearestNeighbor));
		SameAsCpu("reduction", b => Draw(b, g =>
		{
			g.RotateTransform(5);
			g.DrawImage(source, new Rectangle(20, 0, 80, 80));
		}));
	}

	/// <summary>Another thread holds the GPU: the CPU does the work at once.</summary>
	[Fact]
	public void ABusyGpuIsNotAwaited()
	{
		Start();
		Assert.True(GpuEngine.Instance.TryHoldForTests());
		try
		{
			using Bitmap source = Picture(200, 150);
			SameAsCpu("busy", b => Draw(b, Rotated(source)));
		}
		finally
		{
			GpuEngine.Instance.ReleaseForTests();
		}
	}

	/// <summary>
	/// The device is lost: the operation in progress gives the CPU's pixels exactly (done once, on untouched pixels), and
	/// no later one tries the GPU again.
	/// </summary>
	[Theory]
	[InlineData("blur")]
	[InlineData("shadow")]
	[InlineData("image")]
	public void ALostDevice(string operation)
	{
		using Bitmap source = Picture(200, 150);
		Action<Bitmap> draw = operation switch
		{
			"blur" => b => ImageEffects.GaussianBlur(b, new Rectangle(10, 10, 250, 180), 9),
			"shadow" => b => Draw(b, g =>
			{
				using GraphicsPath path = new();
				path.AddEllipse(40, 40, 150, 100);
				ImageEffects.DropShadow(g, path, Color.FromArgb(120, Color.Navy), 9, new PointF(4, 4));
			}),
			_ => b => Draw(b, Rotated(source)),
		};
		Start();
		using Bitmap warm = Picture(300, 200);
		GpuAcceleration.Mode = GpuMode.Auto;
		draw(warm);
		Assert.Equal(1, GpuEngine.Instance.Completed);
		GpuEngine.Instance.LoseDeviceForTests();
		SameAsCpu("Stopped", draw);
		SameAsCpu("Stopped", draw);
		Assert.Equal(1, GpuEngine.Instance.Completed);
		Assert.False(GpuAcceleration.WarmUp());
	}

	/// <summary>Threads draw and blur at once: every result is right, wherever it was computed.</summary>
	[Fact]
	public void ManyThreads()
	{
		using Bitmap source = Picture(400, 300);
		Start();
		uint[] Work(int kind)
		{
			using Bitmap b = new(350, 330 + kind, PixelFormat.Format32bppPArgb);
			Draw(b, g =>
			{
				g.RotateTransform(5 + (4 * kind));
				g.DrawImage(source, new Rectangle(40, 0, 300 - (90 * kind), 290 - (60 * kind)));
			});

			return Pixels(b);
		}

		uint[][] expected = { Work(0), Work(1), Work(2) };
		GpuAcceleration.Mode = GpuMode.Auto;
		Parallel.For(0, 120, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
		{
			uint[] actual = Work(i % 3), right = expected[i % 3];
			for (int p = 0; p < right.Length; p++)
			{
				for (int shift = 0; shift < 32; shift += 8)
				{
					Assert.InRange((int)((actual[p] >> shift) & 255) - (int)((right[p] >> shift) & 255), -1, 1);
				}
			}
		});
		Assert.InRange(GpuEngine.Instance.Completed, 1, 120);
		Assert.StartsWith("Ready", GpuAcceleration.Status);
	}

	private static void Draw(Bitmap bitmap, Action<Graphics> draw, InterpolationMode mode = InterpolationMode.HighQualityBicubic)
	{
		using Graphics g = Graphics.FromImage(bitmap);
		g.InterpolationMode = mode;
		draw(g);
	}

	private static Action<Graphics> Rotated(Bitmap image) => g =>
	{
		g.RotateTransform(5);
		g.DrawImage(image, new Rectangle(5, 0, 290, 230));
	};

	private static void SameAsCpu(string status, Action<Bitmap> draw)
	{
		using Bitmap cpu = Picture(300, 200), other = Picture(300, 200);
		GpuAcceleration.Mode = GpuMode.Off;
		draw(cpu);
		if (!GpuAcceleration.Status.Contains("Stopped"))
		{
			Start2();
		}

		GpuAcceleration.Mode = GpuMode.Auto;
		draw(other);
		Assert.Equal(Pixels(cpu), Pixels(other));
		Assert.Contains(status, GpuAcceleration.Status);

		static void Start2()
		{
			GpuAcceleration.Mode = GpuMode.Default;
			Start();
		}
	}

	/// <summary>Waits for the start in the background, without starting anything.</summary>
	private static void WaitUntilReady()
	{
		DateTime end = DateTime.UtcNow.AddSeconds(60);
		while (GpuAcceleration.Status.StartsWith("Starting", StringComparison.Ordinal) && DateTime.UtcNow < end)
		{
			Thread.Sleep(5);
		}

		Assert.StartsWith("Ready", GpuAcceleration.Status);
	}
}
