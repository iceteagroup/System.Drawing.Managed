// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Text;
using Xunit;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;

namespace System.Drawing.Svg.Tests.Api;

/// <summary><see cref="SvgRenderOptions.TintColor"/>: what is tinted, and how.</summary>
public class SvgTintTests
{
	private static readonly Color Tint = Color.FromArgb(255, 0x33, 0x66, 0xCC);

	[Fact]
	public void CurrentColorIconTakesTheTint()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" color="red">
			  <circle cx="12" cy="12" r="9" fill="currentColor"/>
			  <path d="M4 20 L20 4" stroke="currentColor" stroke-width="2"/>
			</svg>
			""";
		AssertTinted(svg, 24, 24);
	}

	[Fact]
	public void HardCodedBlackIconTakesTheTint()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 48 48">
			  <path d="M6 6 H42 V30 H18 L6 42 Z" fill="#000"/>
			  <circle cx="34" cy="38" r="7" fill="black"/>
			</svg>
			""";
		AssertTinted(svg, 24, 24);
	}

	[Fact]
	public void FillsWithOpacitiesKeepTheirAlpha()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40">
			  <rect x="2" y="2" width="20" height="20" fill="red" fill-opacity="0.5"/>
			  <rect x="12" y="12" width="20" height="20" fill="rgba(0,128,0,0.4)"/>
			  <g opacity="0.6">
			    <circle cx="28" cy="10" r="8" fill="blue"/>
			    <circle cx="32" cy="14" r="8" fill="yellow"/>
			  </g>
			  <rect x="2" y="30" width="30" height="8" fill="purple" opacity="0.3"/>
			</svg>
			""";
		AssertTinted(svg, 40, 40);
	}

	[Fact]
	public void GradientStopsTakeTheTintWithTheirAlpha()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="60" height="30">
			  <defs>
			    <linearGradient id="g" x1="0" x2="1">
			      <stop offset="0" stop-color="red"/>
			      <stop offset="0.5" stop-color="lime" stop-opacity="0.6"/>
			      <stop offset="1" stop-color="blue" stop-opacity="0.2"/>
			    </linearGradient>
			    <radialGradient id="r"><stop offset="0" stop-color="white"/><stop offset="1" stop-color="black" stop-opacity="0"/></radialGradient>
			  </defs>
			  <rect width="60" height="15" fill="url(#g)"/>
			  <rect y="15" width="30" height="15" fill="url(#r)"/>
			  <rect x="30" y="15" width="30" height="15" fill="none" stroke="url(#g)" stroke-width="4"/>
			</svg>
			""";
		AssertTinted(svg, 60, 30);
	}

	[Fact]
	public void TextAndStrokesTakeTheTint()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="60" height="30">
			  <text x="2" y="20" font-family="Arial" font-size="16" fill="green" stroke="orange" stroke-width="0.5">Ab</text>
			  <path d="M30 5 L58 25" stroke="red" stroke-width="3" stroke-opacity="0.7" fill="none"/>
			  <line x1="30" y1="25" x2="58" y2="5" stroke="#123456" stroke-dasharray="3 2"/>
			</svg>
			""";
		AssertTinted(svg, 60, 30);
	}

	[Fact]
	public void MarkersPatternsAndFloodTakeTheTint()
	{
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="60" height="40">
			  <defs>
			    <marker id="m" markerWidth="4" markerHeight="4" refX="2" refY="2"><circle cx="2" cy="2" r="2" fill="magenta"/></marker>
			    <pattern id="p" width="6" height="6" patternUnits="userSpaceOnUse"><rect width="3" height="3" fill="red"/><rect x="3" y="3" width="3" height="3" fill="blue" fill-opacity="0.5"/></pattern>
			    <filter id="f" x="0" y="0" width="1" height="1"><feFlood flood-color="lime" flood-opacity="0.5"/></filter>
			  </defs>
			  <polyline points="4,4 20,10 30,4" stroke="black" fill="none" marker-mid="url(#m)" marker-end="url(#m)"/>
			  <rect x="2" y="14" width="24" height="24" fill="url(#p)"/>
			  <rect x="32" y="14" width="24" height="24" filter="url(#f)"/>
			</svg>
			""";
		AssertTinted(svg, 60, 40);
	}

	[Fact]
	public void EmbeddedRasterImageBecomesASilhouette()
	{
		using Bitmap source = new(2, 2, PixelFormat.Format32bppArgb);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 0, Color.FromArgb(128, 0, 255, 0));
		source.SetPixel(0, 1, Color.Transparent);
		source.SetPixel(1, 1, Color.White);
		using MemoryStream png = new();
		source.Save(png, ImageFormat.Png);
		string uri = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
		string svg = $"""<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><image width="20" height="20" href="{uri}" image-rendering="optimizeSpeed"/></svg>""";

		using Bitmap plain = Render(svg, 20, 20, Color.Empty);
		using Bitmap tinted = Render(svg, 20, 20, Tint);
		Assert.Equal(255, plain.GetPixel(4, 4).A);
		AssertSameColor(Color.FromArgb(255, Tint), tinted.GetPixel(4, 4));
		AssertSameColor(Color.FromArgb(128, Tint), tinted.GetPixel(15, 4), 2);
		Assert.Equal(0, tinted.GetPixel(4, 15).A);
		AssertSameColor(Color.FromArgb(255, Tint), tinted.GetPixel(15, 15));
		AssertTintedPixels(plain, tinted);
	}

	[Fact]
	public void MaskContentIsNotTinted()
	{
		// A white mask over a rectangle: with the tint applied to the mask content (black), nothing would show.
		const string svg = """
			<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">
			  <mask id="m"><rect width="20" height="10" fill="white"/><rect y="10" width="20" height="10" fill="#808080"/></mask>
			  <rect width="20" height="20" fill="red" mask="url(#m)"/>
			</svg>
			""";
		using Bitmap plain = Render(svg, 20, 20, Color.Empty);
		using Bitmap tinted = Render(svg, 20, 20, Color.Black);
		Assert.Equal(255, tinted.GetPixel(5, 5).A);
		Assert.Equal(plain.GetPixel(5, 15).A, tinted.GetPixel(5, 15).A);
		AssertTintedPixels(plain, tinted, Color.Black);
	}

	[Fact]
	public void EmptyTintRendersTheOriginalColours()
	{
		SvgDocument document = SvgDocument.Load(new MemoryStream(SceneBytes));
		using Bitmap defaults = document.ToBitmap(40, 30);
		using Bitmap empty = document.ToBitmap(40, 30, new SvgRenderOptions { TintColor = Color.Empty });
		Assert.Equal(Pixels(defaults), Pixels(empty));
		Assert.Equal(Color.Empty, new SvgRenderOptions().TintColor);
	}

	[Fact]
	public void TheAlphaOfTheTintIsIgnored()
	{
		SvgDocument document = SvgDocument.Load(new MemoryStream(SceneBytes));
		using Bitmap opaque = document.ToBitmap(40, 30, new SvgRenderOptions { TintColor = Tint });
		using Bitmap translucent = document.ToBitmap(40, 30, new SvgRenderOptions { TintColor = Color.FromArgb(10, Tint) });
		Assert.Equal(Pixels(opaque), Pixels(translucent));
	}

	internal static Bitmap Render(string svg, int width, int height, Color tint)
	{
		SvgDocument document = SvgDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(svg)));
		return document.ToBitmap(width, height, new SvgRenderOptions { TintColor = tint });
	}

	/// <summary>Asserts that every pixel of the tinted render has the tint's colour and the plain render's alpha.</summary>
	internal static void AssertTintedPixels(Bitmap plain, Bitmap tinted, Color? tint = null)
	{
		Color t = tint ?? Tint;
		int painted = 0;
		for (int y = 0; y < plain.Height; y++)
		{
			for (int x = 0; x < plain.Width; x++)
			{
				Color p = plain.GetPixel(x, y);
				Color c = tinted.GetPixel(x, y);
				Assert.True(Math.Abs(p.A - c.A) <= 1, $"alpha at ({x}, {y}): {p.A} untinted, {c.A} tinted");
				if (c.A == 0)
				{
					continue;
				}

				painted++;

				// 8-bit premultiplied storage (and gradient tables): a low alpha loses colour precision.
				int tolerance = 2 + (510 / c.A);
				Assert.True(
					Math.Abs(c.R - t.R) <= tolerance && Math.Abs(c.G - t.G) <= tolerance && Math.Abs(c.B - t.B) <= tolerance,
					$"colour at ({x}, {y}): {c}, expected the RGB of {t}");
			}
		}

		Assert.True(painted > 0);
	}

	private static void AssertTinted(string svg, int width, int height)
	{
		using Bitmap plain = Render(svg, width, height, Color.Empty);
		using Bitmap tinted = Render(svg, width, height, Tint);

		// The test documents use colours other than the tint, so the untinted render differs.
		Assert.NotEqual(Pixels(plain), Pixels(tinted));
		AssertTintedPixels(plain, tinted);
	}

	private static void AssertSameColor(Color expected, Color actual, int tolerance = 1)
		=> Assert.True(
			Math.Abs(expected.A - actual.A) <= tolerance && Math.Abs(expected.R - actual.R) <= tolerance
				&& Math.Abs(expected.G - actual.G) <= tolerance && Math.Abs(expected.B - actual.B) <= tolerance,
			$"expected {expected}, got {actual}");
}
