// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.Formats.Tar;
using System.IO.Compression;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// Conformance against the PngSuite by Willem van Schaik (freely usable, see its README). The archive is downloaded
/// on first use into <c>tests/.cache/pngsuite</c> (git-ignored); without network access the tests return early and
/// say so in their output.
/// </summary>
public class PngSuiteTests
{
	private const string Archive = "PngSuite-2017jul19.tgz";
	private static readonly Lazy<string?> Folder = new(Download);
	private readonly ITestOutputHelper output;

	public PngSuiteTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void EveryValidFileDecodesAndEveryCorruptFileThrows()
	{
		if (!this.TryGetFiles(out string[] files))
		{
			return;
		}

		int valid = 0, corrupt = 0;
		foreach (string file in files)
		{
			string name = Path.GetFileName(file);
			byte[] data = File.ReadAllBytes(file);
			if (name.StartsWith('x'))
			{
				Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(data));
				corrupt++;
			}
			else
			{
				DecodedImage image = PngDecoder.Decode(data);
				Assert.Single(image.Frames);
				valid++;
			}
		}

		this.output.WriteLine($"{valid} valid, {corrupt} corrupt files");
		Assert.True(valid > 150 && corrupt >= 14);
	}

	[Fact]
	public void InterlacedAndVariantFilesMatchTheirReference()
	{
		if (!this.TryGetFiles(out string[] files))
		{
			return;
		}

		Dictionary<string, string> byName = files.ToDictionary(f => Path.GetFileNameWithoutExtension(f));
		int pairs = 0;
		foreach (string name in byName.Keys)
		{
			string? reference = null;
			if (name.StartsWith("basi"))
			{
				reference = "basn" + name[4..];
			}
			else if (name.Length == 8 && name[0] == 's' && name[3] == 'i')
			{
				reference = name[..3] + "n" + name[4..];
			}
			else if (name.StartsWith("oi"))
			{
				reference = "basn" + name[4..];
			}
			else if (name.StartsWith('z') && name != "z00n2c08")
			{
				reference = "z00n2c08";
			}

			if (reference == null || !byName.ContainsKey(reference))
			{
				continue;
			}

			PixelBuffer a = PngDecoder.Decode(File.ReadAllBytes(byName[name])).Frames[0].Pixels;
			PixelBuffer b = PngDecoder.Decode(File.ReadAllBytes(byName[reference])).Frames[0].Pixels;
			Assert.True(PixelTestHelper.SamePixels(a, b), $"{name} != {reference}");
			Assert.Equal(a.Palette, b.Palette);
			pairs++;
		}

		this.output.WriteLine($"{pairs} pairs compared");
		Assert.True(pairs > 30);
	}

	[Theory]
	[InlineData("basn0g01", (int)PixelLayout.Format1bppIndexed)]
	[InlineData("basn0g02", (int)PixelLayout.Format8bppIndexed)]
	[InlineData("basn0g04", (int)PixelLayout.Format4bppIndexed)]
	[InlineData("basn0g08", (int)PixelLayout.Format8bppIndexed)]
	[InlineData("basn0g16", (int)PixelLayout.Format48bppRgb)]
	[InlineData("basn2c08", (int)PixelLayout.Format24bppRgb)]
	[InlineData("basn2c16", (int)PixelLayout.Format48bppRgb)]
	[InlineData("basn3p01", (int)PixelLayout.Format1bppIndexed)]
	[InlineData("basn3p02", (int)PixelLayout.Format8bppIndexed)]
	[InlineData("basn3p04", (int)PixelLayout.Format4bppIndexed)]
	[InlineData("basn3p08", (int)PixelLayout.Format8bppIndexed)]
	[InlineData("basn4a08", (int)PixelLayout.Format32bppArgb)]
	[InlineData("basn4a16", (int)PixelLayout.Format64bppArgb)]
	[InlineData("basn6a08", (int)PixelLayout.Format32bppArgb)]
	[InlineData("basn6a16", (int)PixelLayout.Format64bppArgb)]
	[InlineData("tbbn0g04", (int)PixelLayout.Format32bppArgb)]
	[InlineData("tbbn2c16", (int)PixelLayout.Format64bppArgb)]
	[InlineData("tbbn3p08", (int)PixelLayout.Format8bppIndexed)]
	[InlineData("tbrn2c08", (int)PixelLayout.Format32bppArgb)]
	[InlineData("tp0n3p08", (int)PixelLayout.Format8bppIndexed)]
	public void LayoutsMatchTheGdiPlusChoice(string name, int layout)
	{
		if (!this.TryGetFiles(out string[] files))
		{
			return;
		}

		PixelBuffer p = PngDecoder.Decode(File.ReadAllBytes(files.Single(f => Path.GetFileNameWithoutExtension(f) == name))).Frames[0].Pixels;
		Assert.Equal((PixelLayout)layout, p.Layout);
		Assert.Equal(32, p.Width);
	}

	[Fact]
	public void TransparentPaletteAndColourKeyFilesHaveTransparentPixels()
	{
		if (!this.TryGetFiles(out string[] files))
		{
			return;
		}

		foreach (string name in new[] { "tbbn0g04", "tbbn3p08", "tbrn2c08", "tbwn3p08", "tm3n3p02" })
		{
			PixelBuffer p = PngDecoder.Decode(File.ReadAllBytes(files.Single(f => Path.GetFileNameWithoutExtension(f) == name))).Frames[0].Pixels;
			bool transparent = false;
			for (int y = 0; y < p.Height && !transparent; y++)
			{
				for (int x = 0; x < p.Width && !transparent; x++)
				{
					transparent = PixelTestHelper.Argb(p, x, y) >> 24 == 0;
				}
			}

			Assert.True(transparent, name);
		}
	}

	private static string? Download()
	{
		string root = AppContext.BaseDirectory;
		while (root != null && !Directory.Exists(Path.Combine(root, "tests", "System.Drawing.Engine.Tests")))
		{
			root = Path.GetDirectoryName(root)!;
		}

		if (root == null)
		{
			return null;
		}

		string folder = Path.Combine(root, "tests", ".cache", "pngsuite");
		if (Directory.Exists(folder) && Directory.GetFiles(folder, "*.png").Length > 100)
		{
			return folder;
		}

		foreach (string url in new[] { "https://www.schaik.com/pngsuite/" + Archive, "http://www.schaik.com/pngsuite/" + Archive })
		{
			try
			{
				using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(30) };
				byte[] archive = client.GetByteArrayAsync(url).GetAwaiter().GetResult();
				Directory.CreateDirectory(folder);
				using GZipStream gzip = new(new MemoryStream(archive), CompressionMode.Decompress);
				using TarReader tar = new(gzip);
				while (tar.GetNextEntry() is TarEntry entry)
				{
					string name = Path.GetFileName(entry.Name);
					if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && name.EndsWith(".png", StringComparison.Ordinal) && entry.DataStream != null)
					{
						using FileStream file = File.Create(Path.Combine(folder, name));
						entry.DataStream.CopyTo(file);
					}
				}

				return folder;
			}
			catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
			{
			}
		}

		return null;
	}

	private bool TryGetFiles(out string[] files)
	{
		string? folder = Folder.Value;
		if (folder == null)
		{
			this.output.WriteLine("PngSuite not available (offline): test skipped.");
			files = Array.Empty<string>();
			return false;
		}

		files = Directory.GetFiles(folder, "*.png");
		Array.Sort(files, StringComparer.Ordinal);
		return true;
	}
}
