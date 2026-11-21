// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;

namespace System.Drawing.Svg.Tests.Images;

/// <summary>Concurrency and hostile input through <see cref="Image.FromStream(Stream)"/>.</summary>
public class SvgImageRobustnessTests
{
	/// <summary>Valid documents the mutations start from.</summary>
	private static readonly string[] Seeds =
	[
		Scene,
		"<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY c \"#08f\">]><svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 20 20\"><defs><path id=\"p\" d=\"M0 0h5v5z\"/><clipPath id=\"k\"><circle cx=\"10\" cy=\"10\" r=\"8\"/></clipPath></defs><g clip-path=\"url(#k)\"><use xlink:href=\"#p\" fill=\"&c;\"/><use xlink:href=\"#p\" x=\"6\" transform=\"rotate(20)\"/></g><style>circle{fill:red}</style></svg>",
		"<s:svg xmlns:s=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"><s:filter id=\"f\"><s:feGaussianBlur stdDeviation=\"1\"/></s:filter><s:rect width=\"10\" height=\"10\" filter=\"url(#f)\" fill=\"blue\"/><s:text x=\"1\" y=\"14\" font-size=\"6\">x</s:text></s:svg>",
	];

	private readonly ITestOutputHelper output;

	public SvgImageRobustnessTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void SixteenThreadsLoadAndDrawTheirOwnImages()
	{
		byte[][] inputs = [SceneBytes, Gzip(SceneBytes), Encoding.UTF8.GetBytes(Seeds[1]), Encoding.UTF8.GetBytes(Seeds[2])];
		int[][] expected = inputs.Select(Work).ToArray();

		const int Threads = 16;
		const int Rounds = 6;
		int mismatches = 0;
		Exception? failure = null;
		using Barrier start = new(Threads);
		Thread[] threads = new Thread[Threads];
		for (int t = 0; t < Threads; t++)
		{
			int id = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					start.SignalAndWait();
					for (int round = 0; round < Rounds; round++)
					{
						int which = (id + round) % inputs.Length;
						if (!Work(inputs[which]).AsSpan().SequenceEqual(expected[which]))
						{
							Interlocked.Increment(ref mismatches);
						}
					}
				}
				catch (Exception e)
				{
					failure ??= e;
				}
			});
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Null(failure);
		Assert.Equal(0, mismatches);

		// load, draw scaled and rotated, rasterize, save: everything per thread.
		static int[] Work(byte[] data)
		{
			using Image image = Load(data);
			using Bitmap target = Canvas(96, 72, Color.White);
			using (Graphics g = Graphics.FromImage(target))
			{
				g.DrawImage(image, new Rectangle(4, 4, 80, 60));
				g.RotateTransform(10);
				g.DrawImage(image, new RectangleF(20, 10, 40, 30), new RectangleF(5, 5, 20, 15), GraphicsUnit.Pixel);
			}

			using Bitmap raster = new(image);
			using MemoryStream png = new();
			raster.Save(png, Imaging.ImageFormat.Png);
			return Pixels(target).Concat(Pixels(raster)).Append(png.ToArray().Length).ToArray();
		}
	}

	[Fact]
	public async Task MutatedInputOnlyThrowsTheDocumentedExceptionAndNeverHangs()
	{
		// fixed seed: the same mutations on every run.
		Random random = new(20261114);
		byte[][] seeds = Seeds.Select(Encoding.UTF8.GetBytes).ToArray();
		const int Mutations = 3000;
		int loaded = 0;
		int rejected = 0;
		TimeSpan slowest = TimeSpan.Zero;
		for (int i = 0; i < Mutations; i++)
		{
			byte[] seed = seeds[random.Next(seeds.Length)];
			bool compressed = random.Next(4) == 0;
			byte[] data = Mutate(compressed ? Gzip(seed) : seed, random);
			Stopwatch watch = Stopwatch.StartNew();
			Task<bool> task = Task.Run(() => LoadAndDraw(data));
			Task finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(60)));
			Assert.True(finished == task, $"mutation {i} did not finish: {Convert.ToBase64String(data)}");
			if (await task)
			{
				loaded++;
			}
			else
			{
				rejected++;
			}

			if (watch.Elapsed > slowest)
			{
				slowest = watch.Elapsed;
			}
		}

		this.output.WriteLine($"{Mutations} mutations: {loaded} loaded, {rejected} rejected, slowest {slowest.TotalMilliseconds:F0} ms");
		Assert.True(loaded > 100);
		Assert.True(rejected > 100);
	}

	/// <summary>Loads mutated data; only "Parameter is not valid." is allowed. Returns whether it loaded.</summary>
	private static bool LoadAndDraw(byte[] data)
	{
		Image image;
		try
		{
			image = Load(data);
		}
		catch (ArgumentException e)
		{
			Assert.Equal("Parameter is not valid.", e.Message);
			return false;
		}

		using (image)
		{
			using Bitmap target = Canvas(48, 48);
			using Graphics g = Graphics.FromImage(target);
			g.DrawImage(image, new Rectangle(0, 0, 48, 48));
			if (image.Width * (long)image.Height <= 1 << 20)
			{
				using Bitmap raster = new(image);
			}

			return true;
		}
	}

	private static byte[] Mutate(byte[] data, Random random)
	{
		List<byte> bytes = [.. data];
		int count = 1 + random.Next(4);
		for (int k = 0; k < count && bytes.Count > 0; k++)
		{
			int at = random.Next(bytes.Count);
			switch (random.Next(7))
			{
				case 0:
					bytes[at] ^= (byte)(1 << random.Next(8));
					break;
				case 1:
					bytes[at] = (byte)random.Next(256);
					break;
				case 2:
					bytes.RemoveAt(at);
					break;
				case 3:
					bytes.Insert(at, (byte)"<>\"'&;/=:#x0 \n%]["[random.Next(17)]);
					break;
				case 4:
					bytes.RemoveRange(at, bytes.Count - at);
					break;
				case 5:
					int length = Math.Min(bytes.Count - at, 1 + random.Next(64));
					bytes.InsertRange(random.Next(bytes.Count), bytes.GetRange(at, length));
					break;
				default:
					string[] tokens = ["99999999", "-1", "1e38", "NaN", "url(#k)", "&c;", "<g>", "</svg>", "inherit", "0"];
					bytes.InsertRange(at, Encoding.UTF8.GetBytes(tokens[random.Next(tokens.Length)]));
					break;
			}
		}

		return bytes.ToArray();
	}
}
