// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Icc;
using System.Drawing.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.WinForms.Tests;

/// <summary>The tests that turn on the color management switch for every load run one at a time.</summary>
[CollectionDefinition(nameof(ColorManagementCollection), DisableParallelization = true)]
public sealed class ColorManagementCollection
{
}

/// <summary>
/// Color management of loaded images (<c>useEmbeddedColorManagement</c>, and the
/// <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch): embedded ICC profiles, AVIF CICP colors and PNG
/// gamma, converted to sRGB, against LittleCMS (the images and references are built by tools/IccCorpus/make_profiles.py).
/// </summary>
[Collection(nameof(ColorManagementCollection))]
public sealed class ColorManagementTests : IDisposable
{
	private const string SwitchName = "System.Drawing.Managed.UseEmbeddedColorManagement";
	private const int IccProfileTag = 0x8773;

	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "ColorManagement");

	private readonly ITestOutputHelper output;

	public ColorManagementTests(ITestOutputHelper output)
	{
		this.output = output;
		AppContext.SetSwitch(SwitchName, false);
	}

	public void Dispose() => AppContext.SetSwitch(SwitchName, false);

	[Theory]
	[InlineData("p3.png", "p3", 1)]
	[InlineData("p3.tif", "p3", 1)]
	[InlineData("p3.webp", "p3", 1)]
	[InlineData("p3-alpha.png", "p3-alpha", 1)]
	[InlineData("lut.png", "lut", 1)]
	[InlineData("gray.png", "gray", 1)]
	[InlineData("palette.png", "palette", 1)]
	[InlineData("gamma.png", "gamma", 1)]
	[InlineData("p3.avif", "p3", 1)]
	public void EmbeddedColorsAreConvertedToSrgb(string file, string reference, int tolerance)
	{
		using Image image = Image.FromFile(Path.Combine(Folder, file), useEmbeddedColorManagement: true);
		using Bitmap expected = new(Path.Combine(Folder, reference + ".expected.png"));
		this.Compare(file, (Bitmap)image, expected, tolerance);
		Assert.DoesNotContain(IccProfileTag, image.PropertyIdList);
	}

	[Theory]
	[InlineData("p3.png")]
	[InlineData("p3.avif")]
	[InlineData("gamma.png")]
	[InlineData("p3-small.jpg")]
	public void WithoutColorManagementTheColorsAreUnchanged(string file)
	{
		string path = Path.Combine(Folder, file);
		using Image plain = Image.FromFile(path);
		using Image managed = Image.FromFile(path, useEmbeddedColorManagement: true);
		Assert.True(Differ((Bitmap)plain, (Bitmap)managed), "color management changed nothing");
		if (!file.EndsWith(".avif", StringComparison.Ordinal) && !file.StartsWith("gamma", StringComparison.Ordinal))
		{
			Assert.Contains(IccProfileTag, plain.PropertyIdList);
		}
	}

	[Theory]
	[InlineData("p3-small.jpg")]
	[InlineData("p3.jpg")]
	public void JpegFilesConvertAsTheyDecode(string file)
	{
		// The small file is decoded from an exact array, the large one from a pooled array; both on first use.
		string path = Path.Combine(Folder, file);
		using Bitmap plain = new(path);
		IccTransform transform = IccTransform.FromIcc(plain.GetPropertyItem(IccProfileTag)!.Value!)!;
		using Bitmap expected = (Bitmap)plain.Clone();
		Convert(expected, transform);

		using Bitmap viaFile = new(path, useIcm: true);
		this.Compare(file + " Bitmap(string, true)", viaFile, expected, 0);
		using FileStream stream = File.OpenRead(path);
		using Bitmap viaStream = new(stream, useEmbeddedColorManagement: true);
		this.Compare(file + " Bitmap(Stream, true)", viaStream, expected, 0);

		// A clone made before the first decode shares the file, and converts too.
		using Image lazy = Image.FromFile(path, useEmbeddedColorManagement: true);
		using Image clone = (Image)lazy.Clone();
		this.Compare(file + " clone", (Bitmap)clone, expected, 0);
		this.Compare(file + " Image.FromFile(true)", (Bitmap)lazy, expected, 0);
	}

	[Fact]
	public void HeicCicpColorsAreConverted()
	{
		// HEIC is decoded by the system (libheif, WIC, AImageDecoder; ImageIO converts the colors itself).
		string path = Path.Combine(Folder, "p3.heic");
		Bitmap plain;
		try
		{
			plain = new Bitmap(path);
		}
		catch (ArgumentException e) when (e.InnerException is NotSupportedException)
		{
			System.Drawing.Engine.Tests.SystemCodecs.Unavailable("HEIC", e.InnerException.Message, this.output);
			return;
		}

		using (plain)
		{
			using Bitmap expected = (Bitmap)plain.Clone();
			if (!OperatingSystem.IsMacOS())
			{
				Convert(expected, IccTransform.FromCicp(12, 13)!);
			}

			using Bitmap managed = new(path, useIcm: true);
			this.Compare("p3.heic", managed, expected, 0);
		}
	}

	[Fact]
	public void TheSwitchConvertsEveryLoad()
	{
		string path = Path.Combine(Folder, "p3.png");
		using Bitmap expected = new(Path.Combine(Folder, "p3.expected.png"));
		AppContext.SetSwitch(SwitchName, true);
		using (Image image = Image.FromFile(path))
		{
			this.Compare("Image.FromFile", (Bitmap)image, expected, 1);
		}

		using (Bitmap bitmap = new(path))
		{
			this.Compare("new Bitmap(string)", bitmap, expected, 1);
		}

		using (FileStream stream = File.OpenRead(path))
		using (Image image = Image.FromStream(stream))
		{
			this.Compare("Image.FromStream", (Bitmap)image, expected, 1);
		}
	}

	[Fact]
	public void AConvertedImageSavedAndLoadedAgainIsNotConvertedTwice()
	{
		using Image image = Image.FromFile(Path.Combine(Folder, "p3.png"), useEmbeddedColorManagement: true);
		using MemoryStream saved = new();
		image.Save(saved, ImageFormat.Png);
		saved.Position = 0;
		using Image again = Image.FromStream(saved, useEmbeddedColorManagement: true);
		this.Compare("saved and loaded again", (Bitmap)again, (Bitmap)image, 0);
	}

	[Fact]
	public void AProfileThatCannotBeReadIsIgnored()
	{
		// The PNG with its iCCP profile cut short: the image loads, unconverted.
		byte[] png = File.ReadAllBytes(Path.Combine(Folder, "p3.png"));
		using Image good = Image.FromStream(new MemoryStream(png));
		byte[] profile = good.GetPropertyItem(IccProfileTag)!.Value!;
		using Bitmap broken = (Bitmap)good.Clone();
		PropertyItem item = good.GetPropertyItem(IccProfileTag)!;
		item.Value = profile.AsSpan(0, 200).ToArray();
		item.Len = 200;
		broken.SetPropertyItem(item);
		using MemoryStream saved = new();
		broken.Save(saved, ImageFormat.Png);
		saved.Position = 0;
		using Image loaded = Image.FromStream(saved, useEmbeddedColorManagement: true);
		this.Compare("broken profile", (Bitmap)loaded, (Bitmap)good, 0);
	}

	private static void Convert(Bitmap bitmap, IccTransform transform)
	{
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				(byte r, byte g, byte b) = transform.Transform(c.R, c.G, c.B);
				bitmap.SetPixel(x, y, Color.FromArgb(c.A, r, g, b));
			}
		}
	}

	private static bool Differ(Bitmap a, Bitmap b)
	{
		for (int y = 0; y < a.Height; y++)
		{
			for (int x = 0; x < a.Width; x++)
			{
				if (a.GetPixel(x, y) != b.GetPixel(x, y))
				{
					return true;
				}
			}
		}

		return false;
	}

	private void Compare(string name, Bitmap actual, Bitmap expected, int tolerance)
	{
		Assert.Equal(expected.Size, actual.Size);
		int max = 0;
		string worst = string.Empty;
		for (int y = 0; y < actual.Height; y++)
		{
			for (int x = 0; x < actual.Width; x++)
			{
				Color a = actual.GetPixel(x, y), e = expected.GetPixel(x, y);
				int d = Math.Max(Math.Max(Math.Abs(a.R - e.R), Math.Abs(a.G - e.G)), Math.Max(Math.Abs(a.B - e.B), Math.Abs(a.A - e.A)));
				if (d > max)
				{
					max = d;
					worst = $"at ({x}, {y}): {a} expected {e}";
				}
			}
		}

		this.output.WriteLine($"{name}: max {max} {worst}");
		Assert.True(max <= tolerance, $"{name}: max difference {max} {worst}");
	}
}
