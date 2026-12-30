// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>Hinted (grid-fitted) text draws the same whatever glyphs the font drew before.</summary>
public class HintedTextOrderTests
{
	[SkippableTheory]
	[InlineData("Arial.ttf", TextRenderingHint.SingleBitPerPixelGridFit)]
	[InlineData("Arial.ttf", TextRenderingHint.AntiAliasGridFit)]
	[InlineData("Arial.ttf", TextRenderingHint.ClearTypeGridFit)]
	[InlineData("ArialBold.ttf", TextRenderingHint.SingleBitPerPixelGridFit)]
	public void AgDrawsTheSameFreshAndAfterOtherGlyphs(string file, TextRenderingHint hint)
	{
		string? path = RepositoryFont(file);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		// Fresh state: "ag" is the first text of a newly loaded face.
		using PrivateFontCollection fresh = new();
		fresh.AddFontFile(path);
		int[] expected = Draw(fresh.Families[0], hint, "ag");

		// Used state: another load of the file draws other text at the same and other sizes first.
		using PrivateFontCollection used = new();
		used.AddFontFile(path);
		_ = Draw(used.Families[0], hint, "WMHO@%&Qqyjf 0123456789", 11);
		_ = Draw(used.Families[0], hint, "WMHO@%&Qqyjf 0123456789");
		_ = Draw(used.Families[0], hint, "gaga", 27);
		Assert.Equal(expected, Draw(used.Families[0], hint, "ag"));
	}

	private static int[] Draw(FontFamily family, TextRenderingHint hint, string text, float size = 15)
	{
		using Font font = new(family, size, FontStyle.Regular, GraphicsUnit.Pixel);
		using Bitmap bitmap = new(400, 60, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = hint;
			g.DrawString(text, font, Brushes.Black, 3.3f, 4.6f);
		}

		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] pixels = new int[bitmap.Width * bitmap.Height];
			Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
			Assert.Contains(pixels, p => p != Color.White.ToArgb());
			return pixels;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Finds a font of the repository's Resources folder above the test binaries, or null.</summary>
	private static string? RepositoryFont(string name)
	{
		for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
		{
			string candidate = Path.Combine(dir, "Resources", name);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		return null;
	}
}
