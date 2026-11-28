// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Svg.Tests.Paint;

/// <summary>
/// SVG gradients and patterns rendered into a metafile recording: EMF+ records hold GDI+ brushes, not the renderer's
/// engine shaders, so the renderer gives the recording a linear or path gradient brush (vectors) or a texture of the
/// paint. Played back, the metafile must look like the SVG rendered on a bitmap (it used to paint nothing).
/// </summary>
public class SvgMetafileGradientTests
{
	private const int W = 200;
	private const int H = 120;

	public static TheoryData<string, string, string> Cases => new()
	{
		{ "linear-pad", """<defs><linearGradient id="g" x1="0.3" x2="0.7"><stop offset="0" stop-color="#f00"/><stop offset="0.5" stop-color="#ff0"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "linear" },
		{ "linear-reflect", """<defs><linearGradient id="g" x2="0.25" spreadMethod="reflect"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "linear" },
		{ "linear-repeat", """<defs><linearGradient id="g" x2="0.25" spreadMethod="repeat"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "linear" },
		{ "linear-transform", """<defs><linearGradient id="g" gradientTransform="rotate(30) skewX(10)"><stop offset="0" stop-color="#0a0"/><stop offset="1" stop-color="#a0f"/></linearGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "linear" },
		{ "linear-userspace", """<defs><linearGradient id="g" gradientUnits="userSpaceOnUse" x1="20" y1="10" x2="180" y2="110"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#000"/></linearGradient></defs><circle cx="100" cy="60" r="55" fill="url(#g)"/>""", "linear" },
		{ "linear-transparent-stop", """<defs><linearGradient id="g"><stop offset="0" stop-color="#f00" stop-opacity="0"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="#ccc"/><rect width="200" height="120" fill="url(#g)" fill-opacity="0.7"/>""", "linear" },
		{ "linear-hard-stop", """<defs><linearGradient id="g"><stop offset="0.5" stop-color="#f00"/><stop offset="0.5" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "linear" },
		{ "linear-element-transform", """<defs><linearGradient id="g"><stop offset="0" stop-color="#0ff"/><stop offset="1" stop-color="#f0f"/></linearGradient></defs><g transform="translate(100 60) rotate(25) scale(1.5 0.8)"><rect x="-50" y="-30" width="100" height="60" fill="url(#g)"/></g>""", "linear" },
		{ "radial-covering", """<defs><radialGradient id="g" r="0.75"><stop offset="0" stop-color="#ff0"/><stop offset="1" stop-color="#f0f"/></radialGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "path" },
		{ "radial-glow", """<defs><radialGradient id="g" cx="0.3" cy="0.4" r="0.3"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient></defs><rect width="200" height="120" fill="#123"/><rect width="200" height="120" fill="url(#g)"/>""", "path" },
		{ "radial-focal", """<defs><radialGradient id="g" r="0.8" fx="0.3" fy="0.3"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#036"/></radialGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "path" },
		{ "radial-visible-pad", """<defs><radialGradient id="g" r="0.3"><stop offset="0" stop-color="#ff0"/><stop offset="1" stop-color="#f00"/></radialGradient></defs><rect width="200" height="120" fill="url(#g)"/>""", "texture" },
		{ "pattern", """<defs><pattern id="p" width="20" height="20" patternUnits="userSpaceOnUse"><rect width="10" height="10" fill="#f00"/><circle cx="15" cy="15" r="4" fill="#00f"/></pattern></defs><rect width="200" height="120" fill="url(#p)"/>""", "texture" },
		{ "stroke", """<defs><linearGradient id="g"><stop offset="0" stop-color="#f80"/><stop offset="1" stop-color="#08f"/></linearGradient></defs><rect width="200" height="120" fill="#fff"/><path d="M20 100 Q100 -40 180 100" fill="none" stroke="url(#g)" stroke-width="14"/>""", "" },
		{ "text", """<defs><linearGradient id="g"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="200" height="120" fill="#fff"/><text x="10" y="80" font-size="60" font-weight="bold" fill="url(#g)">Grad</text>""", "linear" },
	};

	[Theory]
	[MemberData(nameof(Cases))]
	public void PlaysBackLikeTheBitmapRender(string name, string body, string brush)
	{
		SvgDocument doc = SvgDocument.Parse($"""<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}">{body}</svg>""");
		using Bitmap direct = doc.ToBitmap(W, H);
		foreach (EmfType type in new[] { EmfType.EmfPlusOnly, EmfType.EmfPlusDual })
		{
			byte[] emf = Record(doc, type);
			using Metafile metafile = new(new MemoryStream(emf));
			using Bitmap played = new(W, H);
			using (Graphics g = Graphics.FromImage(played))
			{
				g.DrawImage(metafile, 0, 0, W, H);
			}

			// The shapes' edges differ by antialiasing as for solid fills (at most ~2% of the pixels); the paint must match.
			(double mean, double differing) = Compare(direct, played);
			Assert.True(mean < 2.0 && differing < 0.025, $"{name} ({type}): mean difference {mean:F2}, {differing:P1} of the pixels differ by more than 16");
		}

		if (brush.Length > 0)
		{
			byte[] emfPlus = Record(doc, EmfType.EmfPlusOnly);
			Assert.Contains(brush, BrushTypes(emfPlus));
		}
	}

	[Fact]
	public void LinearGradientsStayVectors()
	{
		SvgDocument doc = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" width="2000" height="1200"><defs><linearGradient id="g"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient></defs><rect width="2000" height="1200" fill="url(#g)"/></svg>""");
		byte[] emf = Record(doc, EmfType.EmfPlusOnly);
		Assert.True(emf.Length < 2048, $"{emf.Length} bytes: the gradient should be a brush record, not a raster");
	}

	private static byte[] Record(SvgDocument doc, EmfType type)
	{
		using MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new RectangleF(0, 0, W, H), MetafileFrameUnit.Pixel, type))
		using (Graphics g = Graphics.FromImage(recording))
		{
			doc.Render(g, new RectangleF(0, 0, doc.Size.Width, doc.Size.Height));
		}

		return stream.ToArray();
	}

	private static List<string> BrushTypes(byte[] emf)
	{
		List<string> types = new();
		using Metafile metafile = new(new MemoryStream(emf));
		using Bitmap target = new(1, 1);
		using Graphics g = Graphics.FromImage(target);
		g.EnumerateMetafile(metafile, PointF.Empty, (type, flags, size, data, callback) =>
		{
			// EmfPlusObject of type Brush (1): Version, then the BrushType.
			if (type == EmfPlusRecordType.Object && ((flags >> 8) & 0x7F) == 1 && size >= 8)
			{
				byte[] head = new byte[8];
				Marshal.Copy(data, head, 0, 8);
				types.Add(BitConverter.ToInt32(head, 4) switch
				{
					0 => "solid",
					1 => "hatch",
					2 => "texture",
					3 => "path",
					4 => "linear",
					_ => "other",
				});
			}

			return true;
		});
		return types;
	}

	private static (double Mean, double Differing) Compare(Bitmap a, Bitmap b)
	{
		long sum = 0;
		int differing = 0;
		for (int y = 0; y < H; y++)
		{
			for (int x = 0; x < W; x++)
			{
				Color p = OverWhite(a.GetPixel(x, y)), q = OverWhite(b.GetPixel(x, y));
				int d = Math.Max(Math.Max(Math.Abs(p.R - q.R), Math.Abs(p.G - q.G)), Math.Abs(p.B - q.B));
				sum += d;
				differing += d > 16 ? 1 : 0;
			}
		}

		return ((double)sum / (W * H), (double)differing / (W * H));
	}

	private static Color OverWhite(Color c) => Color.FromArgb(
		255,
		((c.R * c.A) + (255 * (255 - c.A))) / 255,
		((c.G * c.A) + (255 * (255 - c.A))) / 255,
		((c.B * c.A) + (255 * (255 - c.A))) / 255);
}
