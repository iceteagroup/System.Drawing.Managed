// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using Xunit.Abstractions;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

public class SceneTests
{
	private readonly ITestOutputHelper output;

	public SceneTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void Scenes_PlayCompletelyAndRenderToPng()
	{
		foreach ((string name, WmfWriter writer, Rectangle? placeable, int inch) in Scenes.All())
		{
			(byte[] data, WmfHeader header) = writer.Build(placeable, inch);
			Rectangle frame = placeable ?? Imaging.Metafiles.WmfPlayer.InferBounds(data, header.RecordsOffset);
			foreach (int width in new[] { 400, 800 })
			{
				int height = (int)Math.Round(width * (double)frame.Height / frame.Width);
				using Bitmap bitmap = Render(data, header, width, height, out WmfPlaybackReport report, g => g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias);
				Assert.Null(report.StopReason);
				Assert.True(InkBounds(bitmap).Width > width / 2, name);
				bitmap.Save(Path.Combine(OutputDirectory, $"{name}-{width}.png"), ImageFormat.Png);
				if (width == 400)
				{
					this.output.WriteLine($"{name}: {report}");
					foreach (string warning in report.Warnings)
					{
						this.output.WriteLine("  warning: " + warning);
					}
				}
			}
		}
	}

	[Fact]
	public void Shapes_RotatedWorldTransform()
	{
		(byte[] data, WmfHeader header) = Scenes.Shapes().Build(new Rectangle(0, 0, 5760, 4320));
		using Bitmap bitmap = Render(data, header, 600, 600, out WmfPlaybackReport report, g =>
		{
			g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
			g.TranslateTransform(300, 300);
			g.RotateTransform(-20);
			g.TranslateTransform(-250, -180);
		}, new RectangleF(0, 0, 500, 375));
		Assert.Null(report.StopReason);
		bitmap.Save(Path.Combine(OutputDirectory, "shapes-rotated.png"), ImageFormat.Png);
	}

	[Fact]
	public void Scenes_Timings800x600()
	{
		foreach ((string name, WmfWriter writer, Rectangle? placeable, int inch) in Scenes.All())
		{
			(byte[] data, WmfHeader header) = writer.Build(placeable, inch);
			using Bitmap bitmap = new(800, 600);
			using Graphics g = Graphics.FromImage(bitmap);
			g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
			Imaging.Metafiles.WmfPlayer.Play(data, header, g, new RectangleF(0, 0, 800, 600));
			Stopwatch sw = Stopwatch.StartNew();
			const int Runs = 5;
			for (int i = 0; i < Runs; i++)
			{
				Imaging.Metafiles.WmfPlayer.Play(data, header, g, new RectangleF(0, 0, 800, 600));
			}

			this.output.WriteLine($"{name} @800x600: {sw.Elapsed.TotalMilliseconds / Runs:F1} ms/play ({data.Length} bytes)");
		}
	}
}
