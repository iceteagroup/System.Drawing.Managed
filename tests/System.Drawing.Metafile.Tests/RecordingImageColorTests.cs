// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace SdmMetafileTests;

/// <summary>The colour adjustments of <see cref="ImageAttributes"/> in a recorded DrawImage: EMF+ has no field for them.</summary>
public sealed class RecordingImageColorTests
{
	[Theory]
	[InlineData("matrix", EmfType.EmfOnly)]
	[InlineData("matrix", EmfType.EmfPlusOnly)]
	[InlineData("matrix", EmfType.EmfPlusDual)]
	[InlineData("remap", EmfType.EmfPlusOnly)]
	[InlineData("key", EmfType.EmfPlusOnly)]
	[InlineData("gamma", EmfType.EmfPlusOnly)]
	[InlineData("threshold", EmfType.EmfPlusOnly)]
	[InlineData("wrap", EmfType.EmfPlusOnly)]
	[InlineData("metafile", EmfType.EmfPlusOnly)]
	public void ColorAdjustmentsAreRecorded(string name, EmfType type)
	{
		using Bitmap source = new(8, 8, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.Clear(Color.FromArgb(200, 90, 30));
			g.FillRectangle(Brushes.Red, 0, 0, 4, 8);
		}

		using Image image = name == "metafile" ? Play(Record(EmfType.EmfPlusOnly, g => g.DrawImage(source, 0, 0, 40, 40))) : new Bitmap(source);
		using ImageAttributes attributes = new();
		switch (name)
		{
			case "remap":
				attributes.SetRemapTable(new[] { new ColorMap { OldColor = Color.Red, NewColor = Color.Lime } });
				break;
			case "key":
				attributes.SetColorKey(Color.FromArgb(250, 0, 0), Color.FromArgb(255, 5, 5));
				break;
			case "gamma":
				attributes.SetGamma(2.2F);
				break;
			case "threshold":
				attributes.SetThreshold(0.5F);
				break;
			default:
				attributes.SetColorMatrix(new ColorMatrix { Matrix00 = 0.5F, Matrix02 = 0.5F, Matrix33 = 0.6F });
				break;
		}

		if (name == "wrap")
		{
			attributes.SetWrapMode(WrapMode.TileFlipX);
		}

		void Draw(Graphics g)
		{
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			int extent = name == "wrap" ? image.Width * 2 : image.Width;
			g.DrawImage(image, new Rectangle(0, 0, 40, 40), 0, 0, extent, extent, GraphicsUnit.Pixel, attributes);
		}

		using Bitmap expected = Page(Draw);
		using Metafile metafile = Play(Record(type, Draw));
		using Bitmap actual = Page(g => g.DrawImage(metafile, 0, 0, 40, 40));
		foreach (Point p in new[] { new Point(5, 20), new Point(15, 20), new Point(25, 20), new Point(35, 20) })
		{
			Color a = expected.GetPixel(p.X, p.Y), b = actual.GetPixel(p.X, p.Y);
			Assert.True(Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2, $"{p}: {a} on the screen, {b} from the metafile");
		}
	}

	[Fact]
	public void AttributesWithoutColorsRecordTheImageAsItIs()
	{
		using Bitmap source = new(8, 8, PixelFormat.Format24bppRgb);
		using ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.Tile);
		byte[] plain = Record(EmfType.EmfPlusOnly, g => g.DrawImage(source, new Rectangle(0, 0, 40, 40), 0, 0, 8, 8, GraphicsUnit.Pixel, attributes));
		attributes.SetColorMatrix(new ColorMatrix());
		Assert.Equal(plain, Record(EmfType.EmfPlusOnly, g => g.DrawImage(source, new Rectangle(0, 0, 40, 40), 0, 0, 8, 8, GraphicsUnit.Pixel, attributes)));
	}

	private static Bitmap Page(Action<Graphics> draw)
	{
		Bitmap page = new(40, 40);
		using Graphics g = Graphics.FromImage(page);
		g.Clear(Color.White);
		draw(g);
		return page;
	}

	private static byte[] Record(EmfType type, Action<Graphics> draw)
	{
		using MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 40, 40), MetafileFrameUnit.Pixel, type))
		using (Graphics g = Graphics.FromImage(recording))
		{
			draw(g);
		}

		return stream.ToArray();
	}

	private static Metafile Play(byte[] data) => new(new MemoryStream(data));
}
