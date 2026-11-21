// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace SdmMetafileTests;

/// <summary>Tests of <see cref="Metafile"/> as an <see cref="Image"/> (WMF phase 0).</summary>
public class MetafileTests
{

	[Fact]
	public void FromStream_Placeable_ReturnsAMetafileWithGdiPlusProperties()
	{
		using Image image = Image.FromStream(new MemoryStream(TestFiles.Placeable(inch: 576)));

		Metafile metafile = Assert.IsType<Metafile>(image);
		Assert.Equal(2880, metafile.Width);
		Assert.Equal(1440, metafile.Height);
		Assert.Equal(new Size(2880, 1440), metafile.Size);
		Assert.Equal(576F, metafile.HorizontalResolution);
		Assert.Equal(576F, metafile.VerticalResolution);
		Assert.Equal(ImageFormat.Wmf, metafile.RawFormat);
		Assert.Equal(PixelFormat.Format32bppRgb, metafile.PixelFormat);
		Assert.Equal(new SizeF(2880 * 2540F / 576, 1440 * 2540F / 576), metafile.PhysicalDimension);
		Assert.Equal((int)(ImageFlags.Scalable | ImageFlags.HasAlpha | ImageFlags.ReadOnly), metafile.Flags);
		Assert.Equal(new[] { FrameDimension.Page.Guid }, metafile.FrameDimensionsList);
		Assert.Equal(1, metafile.GetFrameCount(FrameDimension.Page));
		Assert.Equal(0, metafile.SelectActiveFrame(FrameDimension.Page, 0));
	}

	[Fact]
	public void Properties_DoNotRasterize()
	{
		using FakePlayer player = new();
		using Image image = Image.FromStream(new MemoryStream(TestFiles.Placeable()));
		_ = (image.Width, image.Height, image.Size, image.HorizontalResolution, image.VerticalResolution, image.RawFormat, image.PixelFormat, image.Flags, image.FrameDimensionsList, image.PhysicalDimension);
		_ = ((Metafile)image).GetMetafileHeader();
		Assert.Equal(0, player.Calls);
	}

	[Fact]
	public void FromStream_NonSeekableStream_ReturnsAMetafile()
	{
		using Image image = Image.FromStream(new NonSeekableStream(TestFiles.Placeable()));
		Assert.IsType<Metafile>(image);
	}

	[Fact]
	public void FromStream_Plain_ReturnsAMetafile()
	{
		using Image image = Image.FromStream(new MemoryStream(TestFiles.PlainWithWindow(0, 0, 2880, 720)));

		Metafile metafile = Assert.IsType<Metafile>(image);
		Assert.Equal(new Size(2880, 720), metafile.Size);
		Assert.Equal(1440F, metafile.HorizontalResolution);
		MetafileHeader header = metafile.GetMetafileHeader();
		Assert.Equal(MetafileType.Wmf, header.Type);
		Assert.True(header.IsWmf());
		Assert.False(header.IsWmfPlaceable());
	}

	[Fact]
	public void FromFile_AndConstructors_ReturnMetafiles()
	{
		byte[] data = TestFiles.Placeable();
		string path = TestFiles.TempFile(data);
		try
		{
			using Image fromFile = Image.FromFile(path);
			Assert.IsType<Metafile>(fromFile);
			using Metafile fromPath = new(path);
			Assert.Equal(2880, fromPath.Width);
			using Metafile fromStream = new(new MemoryStream(data));
			Assert.Equal(1440, fromStream.Height);
			Assert.Equal(MetafileType.WmfPlaceable, Metafile.GetMetafileHeader(path).Type);
			Assert.Equal(MetafileType.WmfPlaceable, Metafile.GetMetafileHeader(new MemoryStream(data)).Type);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void GetMetafileHeader_Placeable()
	{
		byte[] data = TestFiles.Placeable(10, 20, 2890, 1460, 1000);
		using Metafile metafile = new(new MemoryStream(data));
		MetafileHeader header = metafile.GetMetafileHeader();

		Assert.Equal(MetafileType.WmfPlaceable, header.Type);
		Assert.Equal(new Rectangle(10, 20, 2880, 1440), header.Bounds);
		Assert.Equal(1000F, header.DpiX);
		Assert.Equal(1000F, header.DpiY);
		Assert.Equal(data.Length - 22, header.MetafileSize);
		Assert.Equal(0x0300, header.Version);
		Assert.Equal(0, header.EmfPlusHeaderSize);
		Assert.Equal(0, header.LogicalDpiX);
		Assert.Equal(0, header.LogicalDpiY);
		Assert.True(header.IsWmf());
		Assert.True(header.IsWmfPlaceable());
		Assert.False(header.IsEmf());
		Assert.False(header.IsEmfOrEmfPlus());
		Assert.False(header.IsEmfPlus());
		Assert.False(header.IsEmfPlusDual());
		Assert.False(header.IsEmfPlusOnly());
		Assert.False(header.IsDisplay());

		MetaHeader meta = header.WmfHeader;
		Assert.Equal(1, meta.Type);
		Assert.Equal(9, meta.HeaderSize);
		Assert.Equal(0x0300, meta.Version);
		Assert.Equal((data.Length - 22) / 2, meta.Size);
		Assert.Equal(1, meta.NoObjects);
		Assert.Equal(0, meta.NoParameters);
		Assert.True(meta.MaxRecord >= 3);
	}

	[Fact]
	public void Handles_AreNotSupported()
	{
		IntPtr hdc = new(1);
		Assert.Throws<PlatformNotSupportedException>(() => new Metafile(hdc, new WmfPlaceableFileHeader()));
		Assert.Throws<PlatformNotSupportedException>(() => new Metafile(hdc, false));
		Assert.Throws<PlatformNotSupportedException>(() => Metafile.GetMetafileHeader(hdc));
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable()));
		Assert.Throws<PlatformNotSupportedException>(() => metafile.GetHenhmetafile());
	}

	[Fact]
	public void Enums_HaveTheGdiPlusValues()
	{
		Assert.Equal(2, (int)MetafileType.WmfPlaceable);
		Assert.Equal(5, (int)EmfType.EmfPlusDual);
		Assert.Equal(7, (int)MetafileFrameUnit.GdiCompatible);
		Assert.Equal(unchecked((int)0x9AC6CDD7), new WmfPlaceableFileHeader().Key);
	}

	[Fact]
	public void CorruptMetafile_ThrowsTheGdiPlusExceptions()
	{
		byte[] data = TestFiles.Placeable();
		data[14] = data[15] = 0; // Inch = 0
		string path = TestFiles.TempFile(data);
		try
		{
			ArgumentException e = Assert.ThrowsAny<ArgumentException>(() => Image.FromStream(new MemoryStream(data)));
			Assert.Equal("Parameter is not valid.", e.Message);
			Assert.ThrowsAny<ArgumentException>(() => new Bitmap(new MemoryStream(data)));
			Assert.ThrowsAny<ArgumentException>(() => new Bitmap(path));
			Assert.Throws<StatusOutOfMemoryException>(() => Image.FromFile(path));
			Assert.ThrowsAny<ArgumentException>(() => new Metafile(new MemoryStream(TestFiles.Png())));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void Emf_LoadsAsMetafile()
	{
		// An EMR_HEADER ([MS-EMF] 2.3.4.2): frame 0..2514 x 0..1244 (0.01 mm), a 1000 x 1000 pixel device of
		// 254 x 254 mm (100 dpi), then EMR_EOF. The frame is inclusive ([MS-EMF] 2.2.9), as GDI writes it: its right
		// and bottom edges at the start of the last pixel (99 and 49 pixels), so the image is 100 x 50 pixels.
		byte[] emf = Emf(2514, 1244);
		using Image image = Image.FromStream(new MemoryStream(emf));
		Metafile metafile = Assert.IsType<Metafile>(image);
		Assert.Equal(ImageFormat.Emf, image.RawFormat);
		Assert.Equal(new Size(100, 50), image.Size);
		Assert.Equal(100, image.HorizontalResolution, 1);
		// The physical size is the inclusive frame, so the frame plus one pixel, as GDI+ reports it (a print preview page:
		// 21590 hundredths of a millimeter at 599.72 dpi reads as 21594.23): 2514 + 25.4.
		Assert.Equal(2539.4, image.PhysicalDimension.Width, 1);
		MetafileHeader header = metafile.GetMetafileHeader();
		Assert.Equal(MetafileType.Emf, header.Type);
		Assert.True(header.IsEmf());
		Assert.False(header.IsEmfPlus());
		Assert.Equal(emf.Length, header.MetafileSize);
		Assert.Equal(0x10000, header.Version);
		Assert.Throws<ArgumentException>(() => header.WmfHeader);
		using Bitmap raster = new(new MemoryStream(emf));
		Assert.Equal(new Size(100, 50), raster.Size);
	}

	[Fact]
	public void Emf_MalformedHeaderIsInvalidImageData()
	{
		byte[] emf = Emf(2540, 2540);
		BitConverter.GetBytes(100000).CopyTo(emf, 4); // Size beyond the data
		ArgumentException e = Assert.ThrowsAny<ArgumentException>(() => Image.FromStream(new MemoryStream(emf)));
		Assert.Equal("Parameter is not valid.", e.Message);
		Assert.ThrowsAny<ArgumentException>(() => new Bitmap(new MemoryStream(emf)));
	}

	private static byte[] Emf(int frameRight, int frameBottom)
	{
		byte[] emf = new byte[108 + 20];
		int[] header = { 1, 108, 0, 0, 99, 49, 0, 0, frameRight, frameBottom, 0x464D4520, 0x10000, emf.Length, 2, 1, 0, 0, 0, 1000, 1000, 254, 254, 0, 0, 0, 254000, 254000 };
		for (int i = 0; i < header.Length; i++)
		{
			BitConverter.GetBytes(header[i]).CopyTo(emf, i * 4);
		}

		int[] eof = { 14, 20, 0, 16, 20 };
		for (int i = 0; i < eof.Length; i++)
		{
			BitConverter.GetBytes(eof[i]).CopyTo(emf, 108 + (i * 4));
		}

		return emf;
	}

	[Fact]
	public void Raster_ImagesAreUnchanged()
	{
		using Image image = Image.FromStream(new MemoryStream(TestFiles.Png()));
		Assert.IsType<Bitmap>(image);
		Assert.Equal(ImageFormat.Png, image.RawFormat);
		Assert.Equal(new SizeF(4, 4), image.PhysicalDimension);
		using Image nonSeekable = Image.FromStream(new NonSeekableStream(TestFiles.Png()));
		Assert.Equal(new Size(4, 4), nonSeekable.Size);
	}

	[Fact]
	public void FromImage_OnALoadedMetafile_Throws()
	{
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable()));
		Assert.Throws<StatusOutOfMemoryException>(() => Graphics.FromImage(metafile));
	}

	[Fact]
	public void RotateFlip_IsNotImplemented()
	{
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable()));
		Assert.Throws<NotImplementedException>(() => metafile.RotateFlip(RotateFlipType.Rotate90FlipNone));
	}

	[Fact]
	public void Clone_ReturnsAMetafile()
	{
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable()));
		using Image clone = (Image)metafile.Clone();

		Metafile copy = Assert.IsType<Metafile>(clone);
		Assert.NotSame(metafile, copy);
		Assert.Equal(metafile.Size, copy.Size);
		Assert.Equal(metafile.GetMetafileHeader().Bounds, copy.GetMetafileHeader().Bounds);
	}

	[Fact]
	public void Save_WritesAPngAtTheNativeSize_AndCachesTheRaster()
	{
		using FakePlayer player = new(Color.Red);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 40, 20, 96)));

		using MemoryStream png = new();
		metafile.Save(png);
		// GDI+ has no WMF encoder: Save(Stream, ImageFormat) throws ArgumentNullException ("encoder"), as for MemoryBmp.
		Assert.Throws<ArgumentNullException>(() => metafile.Save(new MemoryStream(), ImageFormat.Wmf));
		metafile.Save(new MemoryStream(), ImageFormat.Jpeg);
		Assert.Equal(1, player.Calls);

		Assert.Equal(0x89, png.ToArray()[0]);
		png.Position = 0;
		using Bitmap saved = new(png);
		Assert.Equal(ImageFormat.Png, saved.RawFormat);
		Assert.Equal(new Size(40, 20), saved.Size);
		Assert.Equal(Color.Red.ToArgb(), saved.GetPixel(20, 10).ToArgb());
	}

	[Fact]
	public void DrawImage_InAScaledContainer_AppliesTheContainerOnce()
	{
		using FakePlayer player = new(Color.Red);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 40, 20, 96)));

		// a container that halves everything: the same pixels as a world transformation that halves everything.
		int[] Draw(bool container)
		{
			using Bitmap bitmap = new(80, 40, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				GraphicsContainer? state = container
					? g.BeginContainer(new RectangleF(0, 0, 40, 20), new RectangleF(0, 0, 80, 40), GraphicsUnit.Pixel)
					: null;
				if (!container)
				{
					g.ScaleTransform(0.5F, 0.5F);
				}

				g.DrawImage(metafile, new Rectangle(0, 0, 80, 40));
				if (state != null)
				{
					g.EndContainer(state);
				}
			}

			int[] pixels = new int[80 * 40];
			for (int y = 0; y < 40; y++)
			{
				for (int x = 0; x < 80; x++)
				{
					pixels[(y * 80) + x] = bitmap.GetPixel(x, y).ToArgb();
				}
			}

			return pixels;
		}

		int[] world = Draw(false);
		Assert.Equal(40 * 20, world.Count(p => p == Color.Red.ToArgb()));
		Assert.Equal(world, Draw(true));
	}

	[Fact]
	public void Bitmap_FromMetafile_PlaysAtTheRequestedSize()
	{
		using FakePlayer player = new(Color.Blue);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 40, 20, 96)));

		using Bitmap same = new(metafile);
		Assert.Equal(new Size(40, 20), same.Size);
		Assert.Equal(Color.Blue.ToArgb(), same.GetPixel(39, 19).ToArgb());

		using Bitmap scaled = new(metafile, new Size(100, 30));
		Assert.Equal(new Size(100, 30), scaled.Size);
		Assert.Equal(new RectangleF(0, 0, 100, 30), player.LastDestination);
		Assert.Equal(Color.Blue.ToArgb(), scaled.GetPixel(99, 29).ToArgb());

		using Image thumbnail = metafile.GetThumbnailImage(16, 8, null, IntPtr.Zero);
		Assert.Equal(new Size(16, 8), thumbnail.Size);
		Assert.IsType<Bitmap>(thumbnail);
	}

	[Fact]
	public void Bitmap_FromMetafileData_IsARasterAtTheMetafileSize()
	{
		using FakePlayer player = new(Color.Lime);
		byte[] data = TestFiles.Placeable(0, 0, 30, 10, 96);
		using Bitmap bitmap = new(new MemoryStream(data));
		Assert.Equal(new Size(30, 10), bitmap.Size);
		Assert.Equal(Color.Lime.ToArgb(), bitmap.GetPixel(15, 5).ToArgb());

		string path = TestFiles.TempFile(data);
		try
		{
			using Bitmap fromFile = new(path);
			Assert.Equal(new Size(30, 10), fromFile.Size);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void TextureBrush_UsesTheRaster()
	{
		using FakePlayer player = new(Color.Red);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 4, 4, 96)));
		using TextureBrush brush = new(metafile);
		using Bitmap target = new(10, 10);
		using Graphics g = Graphics.FromImage(target);
		g.FillRectangle(brush, 0, 0, 10, 10);
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(7, 7).ToArgb());
	}

	[Fact]
	public void Dispose_ReleasesTheRaster()
	{
		using FakePlayer player = new();
		Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 8, 8, 96)));
		metafile.Save(new MemoryStream());
		metafile.Dispose();
		metafile.Dispose();
		Assert.Equal(1, player.Calls);
	}

	[Fact]
	public void DrawImage_Rectangle_MapsTheFrameAndClips()
	{
		using FakePlayer player = new(Color.Red, inflate: 1000);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 100, 50, 96)));
		using Bitmap target = new(100, 100);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);

		g.DrawImage(metafile, new Rectangle(10, 20, 50, 25));

		// the frame (0, 0, Width, Height) maps onto the destination.
		Assert.Equal(new RectangleF(0, 0, 100, 50), player.LastDestination);
		Assert.Equal(new System.Numerics.Matrix3x2(0.5F, 0, 0, 0.5F, 10, 20), player.LastTransform);

		// the drawing is clipped to the destination, and the state is restored.
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(11, 21).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(58, 43).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(9, 30).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(30, 46).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(61, 30).ToArgb());
		Assert.True(g.Transform.IsIdentity);
		Assert.True(g.Clip.IsInfinite(g));
	}

	[Fact]
	public void DrawImage_UnderAPageTransform_PlaysInDevicePixels()
	{
		using FakePlayer player = new(Color.Red, inflate: 1000);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 100, 50, 96)));
		using Bitmap target = new(200, 200);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);
		g.PageUnit = GraphicsUnit.Pixel;
		g.PageScale = 2;

		g.DrawImage(metafile, new Rectangle(10, 20, 50, 25));

		// the page scale is folded into the world transformation the player sees (device pixels).
		Assert.Equal(new System.Numerics.Matrix3x2(1, 0, 0, 1, 20, 40), player.LastTransform);
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(21, 41).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(118, 88).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(19, 50).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(60, 91).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(121, 60).ToArgb());

		// the page settings are restored.
		Assert.Equal(GraphicsUnit.Pixel, g.PageUnit);
		Assert.Equal(2F, g.PageScale);
		Assert.True(g.Transform.IsIdentity);
	}

	[Fact]
	public void DrawImage_Point_UsesThePhysicalSize()
	{
		using FakePlayer player = new();
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 1440, 720, 1440)));
		using Bitmap target = new(200, 200);
		target.SetResolution(96, 96);
		using Graphics g = Graphics.FromImage(target);

		g.DrawImage(metafile, 5, 7);

		// one inch by half an inch at 96 dpi.
		System.Numerics.Matrix3x2 m = player.LastTransform;
		Assert.Equal(96F / 1440, m.M11, 5);
		Assert.Equal(96F / 1440, m.M22, 5);
		Assert.Equal(5F, m.M31, 3);
		Assert.Equal(7F, m.M32, 3);
	}

	[Fact]
	public void DrawImage_SourceRectangle_DrawsOnlyThatPart()
	{
		using FakePlayer player = new(Color.Red);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 100, 100, 96)));
		using Bitmap target = new(100, 100);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);

		// the right half of the frame, stretched over (0, 0, 80, 40).
		g.DrawImage(metafile, new Rectangle(0, 0, 80, 40), new Rectangle(50, 0, 50, 100), GraphicsUnit.Pixel);

		System.Numerics.Matrix3x2 m = player.LastTransform;
		Assert.Equal(80F / 50, m.M11, 4);
		Assert.Equal(40F / 100, m.M22, 4);
		Assert.Equal(-80F, m.M31, 3);
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(2, 2).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(78, 38).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(82, 20).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(40, 42).ToArgb());
	}

	[Fact]
	public void DrawImage_UnderAWorldTransform_AndParallelogram()
	{
		using FakePlayer player = new(Color.Red, inflate: 1000);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 20, 10, 96)));
		using Bitmap target = new(100, 100);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);
		g.TranslateTransform(50, 10);
		g.RotateTransform(90);

		// world (u, v) -> device (50 - v, 10 + u).
		g.DrawImage(metafile, new RectangleF(0, 0, 40, 20));
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(40, 30).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(25, 30).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(40, 55).ToArgb());

		g.ResetTransform();
		g.Clear(Color.White);
		g.DrawImage(metafile, new[] { new PointF(10, 10), new PointF(50, 10), new PointF(30, 30) });
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(40, 20).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(15, 25).ToArgb());
	}

	[Fact]
	public void DrawImage_WithImageAttributes_DrawsTheRaster()
	{
		using FakePlayer player = new(Color.Red);
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 20, 20, 96)));
		using Bitmap target = new(40, 40);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);
		using ImageAttributes attributes = new();
		attributes.SetColorMatrix(new ColorMatrix(new[]
		{
			new float[] { 0, 0, 1, 0, 0 },
			new float[] { 0, 0, 0, 0, 0 },
			new float[] { 0, 0, 0, 0, 0 },
			new float[] { 0, 0, 0, 1, 0 },
			new float[] { 0, 0, 0, 0, 1 },
		}));

		// the red raster becomes blue: the color matrix moves red into blue.
		g.DrawImage(metafile, new Rectangle(0, 0, 40, 40), 0, 0, 20, 20, GraphicsUnit.Pixel, attributes);
		Assert.Equal(1, player.Calls);
		Assert.Equal(new RectangleF(0, 0, 20, 20), player.LastDestination);
		Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(20, 20).ToArgb());
	}

	[Fact]
	public void RealPlayer_DrawsTheRectangle()
	{
		using Metafile metafile = new(new MemoryStream(TestFiles.Placeable(0, 0, 100, 50, 96)));
		using Bitmap bitmap = new(metafile);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(50, 25).ToArgb());

		using Bitmap target = new(200, 100);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);
		g.DrawImage(metafile, new Rectangle(0, 0, 200, 100));
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(100, 50).ToArgb());
	}

	/// <summary>A read-only stream that cannot seek.</summary>
	private sealed class NonSeekableStream(byte[] data) : Stream
	{
		private readonly MemoryStream inner = new(data);

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => this.inner.Read(buffer, offset, count);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
