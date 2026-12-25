using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// The times of large operations on the CPU, and as the package decides on this computer.
GpuAcceleration.Mode = GpuMode.Auto;
Stopwatch start = Stopwatch.StartNew();
GpuAcceleration.WarmUp();
Console.WriteLine($"{(IntPtr.Size == 8 ? "64" : "32")} bit, started in {start.ElapsedMilliseconds} ms: {GpuAcceleration.Status}");
if (args.Length > 0)
{
	foreach (Size size in new[] { new Size(1024, 1024), new Size(1920, 1080), new Size(3840, 2160) })
	{
		using Bitmap photo = Picture(size), target = Picture(size);
		Measure("blur 12", size, () => ImageEffects.GaussianBlur(target, new Rectangle(Point.Empty, size), 12));
		Measure("shadow 12", size, () => Draw(target, InterpolationMode.Default, g =>
		{
			using GraphicsPath path = new();
			path.AddEllipse(40, 40, size.Width - 80, size.Height - 80);
			ImageEffects.DropShadow(g, path, Color.Black, 12, new PointF(4, 4));
		}));
		Measure("enlarge x2", size, () => Draw(target, InterpolationMode.HighQualityBicubic, g => g.DrawImage(photo, new Rectangle(Point.Empty, size), 0, 0, size.Width / 2, size.Height / 2, GraphicsUnit.Pixel)));
		Measure("rotate", size, () => Draw(target, InterpolationMode.HighQualityBicubic, g => Rotated(g, photo)));
		Measure("rotate bilinear", size, () => Draw(target, InterpolationMode.Bilinear, g => Rotated(g, photo)));
	}

	Console.WriteLine(GpuAcceleration.Status);
}

using Bitmap result = Picture(new Size(1600, 1200));
GpuAcceleration.GaussianBlur(result, new Rectangle(0, 0, 1600, 1200), 12, BlurEdgeMode.Transparent, GpuMode.Auto);
return result.GetPixel(800, 600).A == 255 ? 0 : 1;

static void Measure(string name, Size size, Action operation)
{
	double[] times = new double[2];
	foreach (GpuMode mode in new[] { GpuMode.Off, GpuMode.Auto })
	{
		GpuAcceleration.Mode = mode;
		double[] runs = new double[12];
		for (int i = 0; i < runs.Length; i++)
		{
			Stopwatch watch = Stopwatch.StartNew();
			operation();
			runs[i] = watch.Elapsed.TotalMilliseconds;
		}

		// The last ones, after the package has learned from the first.
		Array.Sort(runs, 5, 7);
		times[mode == GpuMode.Off ? 0 : 1] = runs[8];
	}

	Console.WriteLine($"{name,-16} {size.Width}x{size.Height,-5} CPU {times[0],7:0.0} ms   Auto {times[1],7:0.0} ms   {times[0] / times[1],5:0.00}x");
}

static Bitmap Picture(Size size)
{
	Bitmap bitmap = new(size.Width, size.Height, PixelFormat.Format32bppPArgb);
	using Graphics g = Graphics.FromImage(bitmap);
	g.Clear(Color.SteelBlue);
	g.FillEllipse(Brushes.Gold, size.Width / 8, size.Height / 8, size.Width / 2, size.Height / 2);
	return bitmap;
}

static void Draw(Bitmap target, InterpolationMode mode, Action<Graphics> draw)
{
	using Graphics g = Graphics.FromImage(target);
	g.InterpolationMode = mode;
	draw(g);
}

static void Rotated(Graphics g, Bitmap photo)
{
	g.TranslateTransform(photo.Width / 2F, photo.Height / 2F);
	g.RotateTransform(7);
	g.DrawImage(photo, new Rectangle(-photo.Width / 2, -photo.Height / 2, photo.Width, photo.Height));
}
