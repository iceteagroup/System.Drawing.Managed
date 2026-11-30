// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Icc;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Icc;

/// <summary>
/// ICC profiles and CICP colors to sRGB, against LittleCMS 2.19 (perceptual intent, to its sRGB profile). The corpus and
/// the references are built by tools/IccCorpus/make_profiles.py.
/// </summary>
public class IccTransformTests
{
	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Icc", "Corpus");

	private readonly ITestOutputHelper output;

	public IccTransformTests(ITestOutputHelper output) => this.output = output;

	/// <summary>
	/// RGB profiles: within 1 of LittleCMS, except where LittleCMS loses precision in the steep (square root) M curves
	/// of mab-xyz-v4.
	/// </summary>
	[Theory]
	[InlineData("adobe-v2-gamma", 1)]
	[InlineData("linear-v4-gamma1", 1)]
	[InlineData("p3-v4-para", 1)]
	[InlineData("bt2020-v4-para", 1)]
	[InlineData("prophoto-v4-para3", 1)]
	[InlineData("wide-v2-table", 1)]
	[InlineData("para-v4", 1)]
	[InlineData("black-v4", 1)]
	[InlineData("lut16-lab-v2", 1)]
	[InlineData("lut16-xyz-v2", 1)]
	[InlineData("lut8-lab-v2", 1)]
	[InlineData("mab-lab-v4", 1)]
	[InlineData("mab-xyz-v4", 6)]
	[InlineData("mab-black-v4", 1)]
	[InlineData("lut16-black-v2", 1)]
	public void RgbProfilesMatchLittleCms(string name, int tolerance)
	{
		IccTransform transform = IccTransform.FromIcc(File.ReadAllBytes(Path.Combine(Folder, name + ".icc")))!;
		Assert.NotNull(transform);
		Assert.False(transform.IsGray);
		this.Compare(name, Load("samples.png"), Load(name + ".png"), (r, g, b) => transform.Transform(r, g, b), tolerance);
	}

	[Theory]
	[InlineData("gray-v2-gamma")]
	[InlineData("gray-v4-para")]
	[InlineData("gray-lab-v2")]
	[InlineData("gray-mab-v4")]
	public void GrayProfilesMatchLittleCms(string name)
	{
		IccTransform transform = IccTransform.FromIcc(File.ReadAllBytes(Path.Combine(Folder, name + ".icc")))!;
		Assert.NotNull(transform);
		Assert.True(transform.IsGray);
		this.Compare(name, Load("gray.png"), Load(name + ".png"), (r, g, b) => transform.Transform(r, r, r));
	}

	[Theory]
	[InlineData(12, 13, "p3-v4-para")]
	[InlineData(9, 1, "bt2020-v4-para")]
	public void CicpMatchesTheSameProfile(int primaries, int transfer, string profile)
	{
		IccTransform transform = IccTransform.FromCicp(primaries, transfer)!;
		Assert.NotNull(transform);
		this.Compare($"cicp {primaries}/{transfer}", Load("samples.png"), Load(profile + ".png"), (r, g, b) => transform.Transform(r, g, b));
	}

	[Fact]
	public void CicpOfSrgbIsNoTransform()
	{
		Assert.Null(IccTransform.FromCicp(1, 13));
		Assert.Null(IccTransform.FromCicp(2, 2));
		Assert.Null(IccTransform.FromCicp(1, 2));
		Assert.Null(IccTransform.FromCicp(200, 13));
	}

	[Fact]
	public void HdrIsClippedAtTheReferenceWhite()
	{
		// PQ: 203 cd/m² (signal 0.5806) is the SDR white; brighter is clipped. HLG: 75% signal is the reference white.
		IccTransform pq = IccTransform.FromCicp(9, 16)!;
		Assert.Equal((255, 255, 255), ToInts(pq.Transform(255, 255, 255)));
		byte white = (byte)Math.Round(0.5806 * 255);
		(byte r, byte g, byte b) = pq.Transform(white, white, white);
		Assert.InRange((int)r, 252, 255);
		Assert.Equal(r, g);
		Assert.Equal(g, b);
		IccTransform hlg = IccTransform.FromCicp(9, 18)!;
		Assert.InRange((int)hlg.Transform(191, 191, 191).R, 253, 255);
		Assert.Equal((0, 0, 0), ToInts(hlg.Transform(0, 0, 0)));
	}

	[Fact]
	public void TransformsAreFast()
	{
		// 4M colors through a matrix profile and a table profile (a guard against allocations per color: well under a
		// second each when they are not).
		foreach (string name in new[] { "adobe-v2-gamma", "mab-lab-v4" })
		{
			IccTransform transform = IccTransform.FromIcc(File.ReadAllBytes(Path.Combine(Folder, name + ".icc")))!;
			byte[] row = new byte[4096 * 3];
			new Random(1).NextBytes(row);
			Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
			for (int i = 0; i < 1024; i++)
			{
				transform.TransformBgr(row, 4096, 3);
			}

			this.output.WriteLine($"{name}: {watch.Elapsed.TotalMilliseconds * 1e6 / (1024 * 4096):F1} ns per color");
		}
	}

	[Fact]
	public void DamagedProfilesThrowInvalidDataOrTransform()
	{
		// Every corpus profile, with random bytes changed, cut short, or with large sizes and offsets: the profile is
		// refused with one of the exceptions the loader catches, or gives a transform that converts any color.
		Random random = new(20261130);
		int refused = 0, accepted = 0;
		foreach (string path in Directory.GetFiles(Folder, "*.icc"))
		{
			byte[] original = File.ReadAllBytes(path);
			for (int round = 0; round < 400; round++)
			{
				byte[] profile = (byte[])original.Clone();
				switch (round % 4)
				{
					case 0:
						for (int i = 0; i < 1 + random.Next(8); i++)
						{
							profile[random.Next(profile.Length)] = (byte)random.Next(256);
						}

						break;
					case 1:
						profile = profile.AsSpan(0, random.Next(profile.Length)).ToArray();
						break;
					case 2:
						// A 32-bit field in the tag table or the elements set to a large value.
						int at = 128 + (random.Next((profile.Length - 132) / 4) * 4);
						profile[at] = (byte)(0x80 | random.Next(128));
						break;
					default:
						profile[128 + random.Next(Math.Min(400, profile.Length - 128))] ^= (byte)(1 << random.Next(8));
						profile[random.Next(profile.Length)] = 0xFF;
						break;
				}

				IccTransform? transform;
				try
				{
					transform = IccTransform.FromIcc(profile);
				}
				catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
				{
					refused++;
					continue;
				}

				accepted++;
				if (transform is not null)
				{
					for (int c = 0; c < 64; c++)
					{
						transform.Transform((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
					}
				}
			}
		}

		this.output.WriteLine($"refused {refused}, accepted {accepted}");
	}

	[Fact]
	public void CmykProfilesAreNotTransformed()
	{
		byte[] profile = File.ReadAllBytes(Path.Combine(Folder, "adobe-v2-gamma.icc"));
		"CMYK"u8.CopyTo(profile.AsSpan(16));
		Assert.Null(IccTransform.FromIcc(profile));
	}

	private static (int, int, int) ToInts((byte R, byte G, byte B) c) => (c.R, c.G, c.B);

	private static PixelBuffer Load(string name)
		=> PixelOperations.ConvertTo(PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Folder, name))).Frames[0].Pixels, PixelLayout.Format32bppArgb);

	private void Compare(string name, PixelBuffer input, PixelBuffer reference, Func<byte, byte, byte, (byte R, byte G, byte B)> transform, int tolerance = 1)
	{
		int max = 0, over1 = 0, count = 0;
		long sum = 0;
		string worst = string.Empty;
		for (int y = 0; y < input.Height; y++)
		{
			ReadOnlySpan<byte> a = input.Row(y), e = reference.Row(y);
			for (int x = 0; x < input.Width; x++)
			{
				int o = x * 4;
				(byte r, byte g, byte b) = transform(a[o + 2], a[o + 1], a[o]);
				int d = Math.Max(Math.Abs(r - e[o + 2]), Math.Max(Math.Abs(g - e[o + 1]), Math.Abs(b - e[o])));
				sum += d;
				count++;
				over1 += d > 1 ? 1 : 0;
				if (d > max)
				{
					max = d;
					worst = $"({a[o + 2]},{a[o + 1]},{a[o]}) -> ({r},{g},{b}), LittleCMS ({e[o + 2]},{e[o + 1]},{e[o]})";
				}
			}
		}

		this.output.WriteLine($"{name}: max {max}, mean {(double)sum / count:F3}, over 1: {over1} of {count}; worst {worst}");
		Assert.True(max <= tolerance, $"{name}: max difference {max}: {worst}");
		Assert.True(over1 * 100 <= count, $"{name}: {over1} of {count} colors differ by more than 1");
	}
}
