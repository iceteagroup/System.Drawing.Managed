// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Metafile.Tests;

/// <summary>
/// The GDI records of <see cref="EmfType.EmfOnly"/> and <see cref="EmfType.EmfPlusDual"/> recordings: the plain EMF
/// that GDI's PlayEnhMetaFile plays, here played by SDM's EMF player against the EMF+ recording of the same drawing.
/// </summary>
public class EmfGdiRecordingTests(ITestOutputHelper output)
{
	private const int Width = 350;
	private const int Height = 500;

	/// <summary>Records a drawing into a metafile of a type and returns its bytes.</summary>
	internal static byte[] Record(EmfType type, Action<Graphics> draw, int width = Width, int height = Height)
	{
		MemoryStream stream = new();
		using (Imaging.Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, width, height), MetafileFrameUnit.Pixel, type))
		using (Graphics g = Graphics.FromImage(metafile))
		{
			draw(g);
		}

		return stream.ToArray();
	}

	/// <summary>Plays metafile bytes on a white bitmap.</summary>
	internal static Bitmap Play(byte[] bytes, int width = Width, int height = Height)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		using Imaging.Metafile metafile = new(new MemoryStream(bytes));
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.DrawImage(metafile, 0, 0, width, height);
		return bitmap;
	}

	/// <summary>Returns the EMF record types of a file.</summary>
	internal static List<uint> RecordTypes(byte[] bytes)
	{
		List<uint> types = [];
		int position = 0;
		while (position + 8 <= bytes.Length)
		{
			uint type = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position));
			uint size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position + 4));
			types.Add(type);
			if (size < 8)
			{
				break;
			}

			position += (int)size;
		}

		return types;
	}

	/// <summary>Counts the pixels whose channels differ by more than a tolerance.</summary>
	internal static int CountDifferent(Bitmap a, Bitmap b, int tolerance)
	{
		int count = 0;
		for (int y = 0; y < a.Height; y++)
		{
			for (int x = 0; x < a.Width; x++)
			{
				Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
				if (Math.Abs(p.R - q.R) > tolerance || Math.Abs(p.G - q.G) > tolerance || Math.Abs(p.B - q.B) > tolerance)
				{
					count++;
				}
			}
		}

		return count;
	}

	[Fact]
	public void EmfOnly_OpaqueDrawing_IsPlainGdi_AndPlaysLikeTheEmfPlusRecording()
	{
		void Draw(Graphics g) => PageRasterTests.DrawPage(g, antialias: false, images: true);
		byte[] gdi = Record(EmfType.EmfOnly, Draw);
		byte[] plus = Record(EmfType.EmfPlusOnly, Draw);
		List<uint> types = RecordTypes(gdi);
		Assert.Equal(1u, types[0]);
		Assert.Equal(14u, types[^1]);
		Assert.DoesNotContain(70u, types); // no EMR_COMMENT: no EMF+
		Assert.DoesNotContain(114u, types); // no EMR_ALPHABLEND: everything is opaque
		Assert.Contains(81u, types); // EMR_STRETCHDIBITS: the upright image
		Assert.Contains(94u, types); // EMR_CREATEDIBPATTERNBRUSHPT: the hatch

		using Bitmap a = Play(gdi), b = Play(plus);
		if (Environment.GetEnvironmentVariable("SDM_DUMP") is { } dump)
		{
			a.Save(Path.Combine(dump, "gdi.png"));
			b.Save(Path.Combine(dump, "plus.png"));
			File.WriteAllBytes(Path.Combine(dump, "gdi.emf"), gdi);
		}

		int different = CountDifferent(a, b, 48);
		output.WriteLine($"{gdi.Length} bytes of GDI records, {plus.Length} bytes of EMF+; {different} of {Width * Height} pixels differ");
		Assert.True(different < Width * Height / 20, $"{different} pixels differ");
	}

	[Fact]
	public void EmfOnly_TranslucentDrawing_IsAnAlphaBlendedRaster()
	{
		static void Draw(Graphics g)
		{
			g.FillRectangle(Brushes.Navy, 10, 10, 100, 100);
			using SolidBrush translucent = new(Color.FromArgb(128, Color.Red));
			g.FillEllipse(translucent, 50, 50, 120, 80);
		}

		byte[] gdi = Record(EmfType.EmfOnly, Draw);
		Assert.Contains(114u, RecordTypes(gdi));
		using Bitmap a = Play(gdi), b = Play(Record(EmfType.EmfPlusOnly, Draw));
		Assert.True(CountDifferent(a, b, 8) < 400);
	}

	/// <summary>Records the GDI records of a printed page (white paper), as the Windows printing backend does.</summary>
	internal static byte[] RecordPage(Action<Graphics> draw)
	{
		using Imaging.Metafile page = Imaging.Metafile.CreateRecording(
			new RectangleF(0, 0, Width, Height),
			MetafileFrameUnit.Pixel,
			EmfType.EmfOnly,
			Imaging.Metafiles.Recording.MetafileReferenceDevice.Display,
			whitePage: true);
		using (Graphics g = Graphics.FromImage(page))
		{
			draw(g);
		}

		return page.Bytes.ToArray();
	}

	/// <summary>A logo with an alpha channel: a transparent square with a translucent, antialiased teal disc.</summary>
	internal static Bitmap Logo()
	{
		Bitmap logo = new(60, 40, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(logo);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using SolidBrush teal = new(Color.FromArgb(200, Color.Teal));
		g.FillEllipse(teal, 5, 3, 50, 34);
		g.FillRectangle(Brushes.Orange, 25, 15, 10, 10);
		return logo;
	}

	[Fact]
	public void PrintedPage_LogoWithAlpha_OnBlankPaper_StaysVector_AndMatchesTheRaster()
	{
		using Bitmap logo = Logo();
		void Draw(Graphics g)
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Navy, 10, 10, 100, 30);
			g.DrawImage(logo, 150, 20, logo.Width, logo.Height);
			g.DrawImage(logo, new Rectangle(150, 100, 120, 80));
			g.RotateTransform(15);
			g.DrawImage(logo, 120, 250, logo.Width, logo.Height);
		}

		byte[] gdi = RecordPage(Draw);
		List<uint> types = RecordTypes(gdi);
		Assert.DoesNotContain(114u, types); // no EMR_ALPHABLEND: the page stays vectors
		Assert.Contains(81u, types);

		// The logo drawn 1:1 is its pixels over white, as the EMF+ page rendered on white paper (to the rounding of the
		// raster's premultiplied 8-bit blend, at most two levels on the faint edge pixels).
		using Bitmap a = Play(gdi), b = Play(Record(EmfType.EmfPlusOnly, Draw));
		for (int y = 20; y < 20 + logo.Height; y++)
		{
			for (int x = 150; x < 150 + logo.Width; x++)
			{
				Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
				Assert.True(Math.Abs(p.R - q.R) <= 2 && Math.Abs(p.G - q.G) <= 2 && Math.Abs(p.B - q.B) <= 2, $"({x},{y}) {p} {q}");
			}
		}

		int different = CountDifferent(a, b, 48);
		output.WriteLine($"{different} of {Width * Height} pixels differ from the raster");
		Assert.True(different < 300, $"{different} pixels differ");
	}

	[Fact]
	public void PrintedPage_LogoWithAlpha_OverAFill_FallsBackToRaster()
	{
		using Bitmap logo = Logo();
		byte[] gdi = RecordPage(g =>
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Yellow, 140, 10, 100, 60);
			g.DrawImage(logo, 150, 20, logo.Width, logo.Height);
		});
		Assert.Contains(114u, RecordTypes(gdi));

		// The same logo with image attributes, or a translucent fill, also falls back.
		using ImageAttributes attributes = new();
		attributes.SetGamma(1.2F);
		Assert.Contains(114u, RecordTypes(RecordPage(g => g.DrawImage(logo, new Rectangle(150, 20, 60, 40), 0, 0, 60, 40, GraphicsUnit.Pixel, attributes))));
		using SolidBrush translucent = new(Color.FromArgb(100, Color.Red));
		Assert.Contains(114u, RecordTypes(RecordPage(g => g.FillRectangle(translucent, 10, 10, 50, 50))));
	}

	[Fact]
	public void EmfPlusDual_HasBothRecords_AndPlaysTheEmfPlusRecords()
	{
		void Draw(Graphics g) => PageRasterTests.DrawPage(g, antialias: true, images: false);
		byte[] dual = Record(EmfType.EmfPlusDual, Draw);
		List<uint> types = RecordTypes(dual);
		Assert.Contains(70u, types);
		Assert.Contains(62u, types); // EMR_FILLPATH, after the comments
		Assert.True(types.IndexOf(62u) > types.LastIndexOf(70u));
		using Imaging.Metafile loaded = new(new MemoryStream(dual));
		Assert.Equal(MetafileType.EmfPlusDual, loaded.GetMetafileHeader().Type);

		// SDM plays the EMF+ records of a dual file, so it draws like the EMF+ only recording.
		using Bitmap a = Play(dual), b = Play(Record(EmfType.EmfPlusOnly, Draw));
		Assert.Equal(0, CountDifferent(a, b, 0));
	}
}
