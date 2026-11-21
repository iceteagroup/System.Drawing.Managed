// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>SVG text finds its fonts like every other lookup by name: FontRegistry aliases and fonts registered at any time.</summary>
public class SvgFontRegistryTests
{
	[Fact]
	public void SvgTextUsesFontsRegisteredLaterAndAliases()
	{
		string suffix = Guid.NewGuid().ToString("N");
		string target = "SDM Svg Registry Target " + suffix;
		string alias = "SDM Svg Registry Alias " + suffix;

		// Registered after other SVG text may already have been drawn: the bold Liberation Sans face under a new name,
		// so that it draws differently from the default family.
		byte[] bold = File.ReadAllBytes(TestFontFiles.FindRepositoryFile(Path.Combine("Resources", "LiberationSans-Bold.ttf")));
		FontRegistry.AddMemoryFont(TestFontFiles.WithFamilyName(bold, target));

		int[] direct = Render(target);
		int[] missing = Render("SDM Svg Registry Missing " + suffix);
		Assert.NotEqual(missing, direct);

		FontRegistry.AddAlias(alias, target);
		try
		{
			Assert.Equal(direct, Render(alias));
		}
		finally
		{
			FontRegistry.RemoveAlias(alias);
		}
	}

	private static int[] Render(string family)
	{
		string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"220\" height=\"40\"><text x=\"4\" y=\"30\" font-family=\"{family}\" font-size=\"26\">Hamburg 12</text></svg>";
		using Image image = Image.FromStream(new MemoryStream(Encoding.UTF8.GetBytes(svg)));
		using Bitmap bitmap = new(220, 40);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.DrawImage(image, new Rectangle(0, 0, 220, 40));
		}

		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 220, 40), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] argb = new int[220 * 40];
			for (int y = 0; y < 40; y++)
			{
				Runtime.InteropServices.Marshal.Copy(data.Scan0 + (y * data.Stride), argb, y * 220, 220);
			}

			return argb;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}
}
