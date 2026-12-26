// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jxl;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jxl;

/// <summary>JPEG XL files against the pixels libjxl decodes from them (tools/JxlCorpus), and the transforms of blocks.</summary>
public class JxlTests
{
	private const int OrientationTag = 0x0112;
	private const int MakeTag = 0x010F;

	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Codecs", "Jxl");

	/// <summary>Gets the kinds of blocks with a cosine transform of the whole block.</summary>
	public static TheoryData<int> CosineBlocks
	{
		get
		{
			TheoryData<int> data = new();
			for (int i = 0; i < JxlBlockKind.All.Length; i++)
			{
				if (JxlBlockKind.All[i].Transform == JxlTransformType.Dct)
				{
					data.Add(i);
				}
			}

			return data;
		}
	}

	[Theory]
	[InlineData("lossless", 0)]
	[InlineData("lossless-fast", 0)]
	[InlineData("lossless-slow", 0)]
	[InlineData("lossless-alpha", 0)]
	[InlineData("lossless-gray16", 0)]
	[InlineData("lossless-palette", 0)]
	[InlineData("lossless-progressive", 0)]
	[InlineData("lossy", 1)]
	[InlineData("lossy-fast", 1)]
	[InlineData("lossy-slow", 1)]
	[InlineData("lossy-large-blocks", 1)]
	[InlineData("lossy-progressive", 1)]
	[InlineData("lossy-center-first", 1)]
	[InlineData("lossy-low-frequency-frame", 1)]
	[InlineData("lossy-filtered", 1)]
	[InlineData("lossy-unfiltered", 1)]
	[InlineData("lossy-noise", 1)]
	[InlineData("lossy-upsampled-2", 1)]
	[InlineData("lossy-upsampled-8", 1)]
	[InlineData("lossy-alpha", 1)]
	[InlineData("lossy-gray", 1)]
	[InlineData("lossy-modular", 1)]
	[InlineData("jpeg-444", 1)]
	[InlineData("jpeg-420", 1)]
	[InlineData("jpeg-rotated", 1)]
	[InlineData("animation", 0)]
	public void PixelsMatchLibjxl(string name, int tolerance)
	{
		DecodedImage image = JxlDecoder.Decode(Read(name + ".jxl"));
		Assert.Equal(RawFormats.JpegXl, image.RawFormat);
		PixelBuffer expected = PngDecoder.Decode(Read(name + ".png")).Frames[0].Pixels;
		int differences = 0;
		for (int i = 0; i < image.Frames.Count; i++)
		{
			PixelBuffer actual = image.Frames[i].Pixels;
			Assert.Equal(name.Contains("alpha") ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb, actual.Layout);
			Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height * image.Frames.Count));
			for (int y = 0; y < actual.Height; y++)
			{
				for (int x = 0; x < actual.Width; x++)
				{
					uint e = PixelTestHelper.Argb(expected, x, (i * actual.Height) + y);
					uint a = PixelTestHelper.Argb(actual, x, y);
					differences += e != a ? 1 : 0;
					for (int shift = 0; shift < 32; shift += 8)
					{
						Assert.True(Math.Abs((int)((e >> shift) & 255) - (int)((a >> shift) & 255)) <= tolerance, $"{x}, {y}: {e:X8} {a:X8}");
					}
				}
			}
		}

		// Samples halfway between two levels may be rounded another way.
		Assert.True(differences <= expected.Width * expected.Height / 1000, $"{differences} pixels differ");
	}

	[Fact]
	public void AnAnimationHasDelaysAndALoopCount()
	{
		DecodedImage image = JxlDecoder.Decode(Read("animation.jxl"));
		Assert.Equal(new[] { 50, 100, 150, 200 }, image.Frames.Select(f => f.DelayMilliseconds));
		byte[] delays = image.Properties.Single(p => p.Id == PropertyTags.FrameDelay).Value;
		Assert.Equal(new[] { 5, 10, 15, 20 }, Enumerable.Range(0, 4).Select(i => BitConverter.ToInt32(delays, i * 4)));
		Assert.Equal(image.LoopCount, BitConverter.ToUInt16(image.Properties.Single(p => p.Id == PropertyTags.LoopCount).Value, 0));
	}

	[Fact]
	public void TheOrientationIsAppliedAndNotReported()
	{
		DecodedImage image = JxlDecoder.Decode(Read("jpeg-rotated.jxl"));
		Assert.Equal((110, 150), (image.Frames[0].Pixels.Width, image.Frames[0].Pixels.Height));
		Assert.DoesNotContain(image.Properties, p => p.Id == OrientationTag);
		Assert.Contains(image.Properties, p => p.Id == MakeTag);
	}

	[Fact]
	public void InvalidFilesThrow()
	{
		byte[] file = Read("lossy.jxl");
		Assert.True(JxlContainer.IsJxl(file));
		Assert.Throws<InvalidDataException>(() => JxlDecoder.Decode(file.AsSpan(0, 12).ToArray()));
		Assert.Throws<InvalidDataException>(() => JxlDecoder.Decode(file.AsSpan(0, file.Length / 2).ToArray()));
		Assert.Throws<InvalidDataException>(() => JxlDecoder.Decode(file, new CodecLimits { MaxPixels = 100 }));
		Assert.Throws<InvalidDataException>(() => JxlDecoder.Decode(new byte[40]));
	}

	[Theory]
	[MemberData(nameof(CosineBlocks))]
	public unsafe void InverseTransformsMatchTheirDefinition(int index)
	{
		JxlBlockKind block = JxlBlockKind.All[index];
		int rows = block.Rows * 8;
		int columns = block.Columns * 8;
		int pitch = Math.Max(rows, columns);
		float[] coefficients = new float[(rows * columns) + JxlInverseTransform.Slack];
		float[] samples = new float[rows * columns];
		(int V, int U, float Value)[] waves = { (0, 0, 0.5f), (1, 2, 0.25f), (rows - 1, 3, -0.125f), (5, columns - 1, 0.75f), (rows / 2, columns / 2, 0.3f) };
		foreach ((int v, int u, float value) in waves)
		{
			coefficients[rows < columns ? (v * pitch) + u : (u * pitch) + v] = value;
		}

		fixed (float* source = coefficients, target = samples)
		{
			new JxlInverseTransform().Apply(block, source, target, columns);
		}

		for (int y = 0; y < rows; y++)
		{
			for (int x = 0; x < columns; x++)
			{
				double expected = waves.Sum(w => w.Value * Wave(w.V, y, rows) * Wave(w.U, x, columns));
				Assert.Equal(expected, samples[(y * columns) + x], 1e-4);
			}
		}

		static double Wave(int frequency, int position, int size) => frequency == 0 ? 1 : Math.Sqrt(2) * Math.Cos((position + 0.5) * frequency * Math.PI / size);
	}

	[Theory]
	[MemberData(nameof(CosineBlocks))]
	public unsafe void LowFrequenciesAreTheAveragesOfBlocks(int index)
	{
		JxlBlockKind block = JxlBlockKind.All[index];
		float[] averages = Enumerable.Range(0, block.Rows * block.Columns).Select(i => (i * 7 % 11) - 5f).ToArray();
		float[] coefficients = new float[(averages.Length * 64) + JxlInverseTransform.Slack];
		float[] samples = new float[averages.Length * 64];
		int stride = block.Columns * 8;
		fixed (float* source = averages, middle = coefficients, target = samples)
		{
			JxlInverseTransform.SetLowFrequencies(block, source, block.Columns, middle);
			new JxlInverseTransform().Apply(block, middle, target, stride);
		}

		for (int i = 0; i < averages.Length; i++)
		{
			int start = (i / block.Columns * 8 * stride) + (i % block.Columns * 8);
			Assert.Equal(averages[i], Enumerable.Range(0, 64).Average(j => samples[start + (j / 8 * stride) + (j % 8)]), 1e-3f);
		}
	}

	private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Folder, name));
}
