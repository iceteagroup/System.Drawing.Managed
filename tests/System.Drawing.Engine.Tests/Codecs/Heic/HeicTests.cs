// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Heif;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Heic;

/// <summary>
/// HEIC images, decoded by the operating system's decoder (libheif on Linux, WIC on Windows, ImageIO on Apple systems,
/// AImageDecoder on Android), against libheif's heif-convert. Where the system has no HEIC decoder, the decoder must say
/// so with <see cref="NotSupportedException"/>, and the test checks only that (unless <see cref="SystemCodecs.RequireVariable"/>
/// is <c>true</c>: CI installs the decoder, and a missing one fails).
/// </summary>
public class HeicTests
{
	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Codecs", "Heic");

	private readonly ITestOutputHelper output;

	public HeicTests(ITestOutputHelper output) => this.output = output;

	[Theory]
	[InlineData("small.heic", false)]
	[InlineData("alpha.heic", true)]
	public void TheSystemDecoderDecodesHeic(string name, bool alpha)
	{
		byte[] data = File.ReadAllBytes(Path.Combine(Folder, name));
		HeifFile file = HeifFile.Read(data);
		Assert.False(AvifDecoder.IsAvif(file));
		DecodedImage image;
		try
		{
			image = HeicDecoder.Decode(data, file, CodecLimits.Default);
		}
		catch (NotSupportedException e)
		{
			SystemCodecs.Unavailable("HEIC", e.Message, this.output);
			return;
		}

		PixelBuffer pixels = image.Frames[0].Pixels;
		Assert.Equal(RawFormats.Heif, image.RawFormat);
		Assert.Equal(alpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb, pixels.Layout);
		PixelBuffer reference = PixelOperations.ConvertTo(PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Folder, Path.ChangeExtension(name, ".png")))).Frames[0].Pixels, PixelLayout.Format32bppArgb);
		PixelBuffer actual = PixelOperations.ConvertTo(pixels, PixelLayout.Format32bppArgb);
		Assert.Equal((reference.Width, reference.Height), (actual.Width, actual.Height));
		int max = 0;
		for (int y = 0; y < actual.Height; y++)
		{
			ReadOnlySpan<byte> a = actual.Row(y), b = reference.Row(y);
			for (int i = 0; i < actual.Width * 4; i++)
			{
				max = Math.Max(max, Math.Abs(a[i] - b[i]));
			}
		}

		// libheif gives libheif's colors; other systems convert YUV their own way (and may manage colors).
		this.output.WriteLine($"Largest difference: {max}");
		Assert.InRange(max, 0, OperatingSystem.IsLinux() ? 0 : 8);
	}
}
