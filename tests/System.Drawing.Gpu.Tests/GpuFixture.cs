// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

// One device and one set of process settings.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace System.Drawing.Gpu.Tests;

/// <summary>Starts every test with the GPU ready, small operations included, and nothing set.</summary>
public abstract class GpuTest : IDisposable
{
	/// <summary>Gets the folder of the saved speeds: empty, not the one of the computer.</summary>
	protected string CacheFolder { get; } = Path.Combine(Path.GetTempPath(), "sdm-gpu-tests-" + Guid.NewGuid().ToString("N"));

	protected GpuTest()
	{
		GpuEngine.Instance.ResetForTests();
		GpuSpeedCache.FolderForTests = this.CacheFolder;
		GpuEngine.ForceForTests = true;
		GpuEngine.AllowSoftwareForTests = true;
	}

	public void Dispose()
	{
		GpuEngine.ForceForTests = false;
		GpuEngine.AllowSoftwareForTests = false;
		GpuEngine.Instance.ResetForTests();
		GpuSpeedCache.FolderForTests = null;
		if (Directory.Exists(this.CacheFolder))
		{
			Directory.Delete(this.CacheFolder, recursive: true);
		}
	}

	protected static void Start() => Assert.True(GpuAcceleration.WarmUp(), "These tests need a GPU or a software driver (Linux: mesa-vulkan-drivers). " + GpuAcceleration.Status);

	/// <summary>A picture with hard edges, gradients, noise and transparency.</summary>
	protected static Bitmap Picture(int width, int height, PixelFormat format = PixelFormat.Format32bppPArgb)
	{
		Bitmap bitmap = new(width, height, format);
		Random random = new(width * 31 + height);
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				int kind = ((x / 16) + (y / 16)) % 4;
				bitmap.SetPixel(x, y, kind switch
				{
					0 => Color.FromArgb(255, x * 255 / width, y * 255 / height, 128),
					1 => Color.FromArgb(random.Next(256), random.Next(256), random.Next(256), random.Next(256)),
					2 => Color.Transparent,
					_ => Color.White,
				});
			}
		}

		return bitmap;
	}

	/// <summary>
	/// Draws with the CPU and with the GPU, checks that the GPU did it, and that no channel differs by more than one
	/// level: the premultiplied pixels, and the pixels over black and over white.
	/// </summary>
	protected static void Compare(int expectedOperations, Func<Bitmap> draw)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap cpu = draw();
		GpuAcceleration.Mode = GpuMode.Auto;
		long before = GpuEngine.Instance.Completed;
		using Bitmap gpu = draw();
		Assert.Equal(expectedOperations, GpuEngine.Instance.Completed - before);
		uint[] a = Pixels(cpu), b = Pixels(gpu);
		for (int i = 0; i < a.Length; i++)
		{
			for (int shift = 0; shift < 32; shift += 8)
			{
				int ca = (int)((a[i] >> shift) & 255), cb = (int)((b[i] >> shift) & 255);
				if (Math.Abs(ca - cb) > 1)
				{
					Assert.Fail($"({i % cpu.Width}, {i / cpu.Width}): CPU {a[i]:x8}, GPU {b[i]:x8}");
				}
			}

			// Colours never exceed alpha.
			uint alpha = b[i] >> 24;
			Assert.True((b[i] & 255) <= alpha && ((b[i] >> 8) & 255) <= alpha && ((b[i] >> 16) & 255) <= alpha, $"{b[i]:x8} is not premultiplied");
		}
	}

	protected static uint[] Pixels(Bitmap bitmap)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		int[] row = new int[bitmap.Width];
		uint[] all = new uint[bitmap.Width * bitmap.Height];
		for (int y = 0; y < bitmap.Height; y++)
		{
			Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
			for (int x = 0; x < row.Length; x++)
			{
				all[(y * bitmap.Width) + x] = unchecked((uint)row[x]);
			}
		}

		bitmap.UnlockBits(data);
		return all;
	}

	/// <summary>Draws with the processor and with the GPU, and compares the pixels; so many <paramref name="others"/> may differ more.</summary>
	private protected static void AssertSame(int tolerance, Func<Bitmap> draw, int others = 0)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap cpu = draw();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap gpu = draw();
		Assert.NotNull(gpu.Raster.Remote);
		uint[] a = Pixels(cpu), b = Pixels(gpu);
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);
		int worst = 0, where = 0, over = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int difference = Worst(a[i], b[i]);
			over += difference > tolerance ? 1 : 0;
			(worst, where) = difference > worst ? (difference, i) : (worst, where);
		}

		Assert.True(over <= others, $"{over} pixels differ, the most ({where % cpu.Width}, {where / cpu.Width}): CPU {a[where]:x8}, GPU {b[where]:x8}");
	}

	private protected static int Worst(uint a, uint b)
	{
		int worst = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			worst = Math.Max(worst, Math.Abs((int)((a >> shift) & 255) - (int)((b >> shift) & 255)));
		}

		return worst;
	}
}
