// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Decode and encode of a generated 1920x1080 image in each format with a public encoder.</summary>
[MemoryDiagnoser]
public class CodecBenchmarks
{
	private static readonly Dictionary<string, ImageFormat> Formats = new()
	{
		["Png"] = ImageFormat.Png,
		["Jpeg"] = ImageFormat.Jpeg,
		["Bmp"] = ImageFormat.Bmp,
		["Gif"] = ImageFormat.Gif,
		["Tiff"] = ImageFormat.Tiff,
		["Webp"] = ImageFormat.Webp,
	};

	private Bitmap image = null!;
	private byte[] encoded = null!;

	[Params("Png", "Jpeg", "Bmp", "Gif", "Tiff", "Webp")]
	public string Format { get; set; } = "Png";

	[GlobalSetup]
	public void Setup()
	{
		this.image = Scene.CreateImage(1920, 1080);
		this.encoded = Scene.Encode(this.image, Formats[this.Format]);
	}

	[GlobalCleanup]
	public void Cleanup() => this.image.Dispose();

	[Benchmark]
	public int Decode()
	{
		using var stream = new MemoryStream(this.encoded, writable: false);
		using Image decoded = Image.FromStream(stream);

		// JPEG pixels are decoded on first use, so copy them out.
		using var bitmap = new Bitmap(decoded);
		return bitmap.Width;
	}

	[Benchmark]
	public long Encode()
	{
		using var stream = new MemoryStream(this.encoded.Length);
		this.image.Save(stream, Formats[this.Format]);
		return stream.Length;
	}
}
