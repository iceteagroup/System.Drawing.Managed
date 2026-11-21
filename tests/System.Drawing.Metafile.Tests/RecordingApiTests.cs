// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Recording;
using DrawingCorpus.Cases;
using Xunit;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace SdmMetafileTests;

/// <summary>The recording API: constructors, EmfType, header, frame and bounds, when files are written, dispose order.</summary>
public class RecordingApiTests
{
	/// <summary>The bounds of the infinite region, in pixels.</summary>
	private static readonly RectangleF InfiniteBounds = new(-4194304, -4194304, 8388608, 8388608);

	private const int EmfPlusFillRects = 0x400A;

	[Fact]
	public void EmfTypes_PlusOnlyDualAndEmfOnly_HaveTheirRecords()
	{
		foreach ((EmfType type, MetafileType expected) in new[] { (EmfType.EmfPlusOnly, MetafileType.EmfPlusOnly), (EmfType.EmfPlusDual, MetafileType.EmfPlusDual), (EmfType.EmfOnly, MetafileType.Emf) })
		{
			MemoryStream stream = new();
			using (Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, 48, 24), MetafileFrameUnit.Pixel, type))
			using (Graphics g = Graphics.FromImage(metafile))
			{
				g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
			}

			stream.Position = 0;
			using Metafile loaded = new(stream);
			Assert.Equal(expected, loaded.GetMetafileHeader().Type);

			// Every type plays: SDM plays the EMF+ records of the EMF+ types and the GDI records of an EMF only file.
			using Bitmap bitmap = new(48, 24);
			using (Graphics target = Graphics.FromImage(bitmap))
			{
				target.DrawImage(loaded, 0, 0, 48, 24);
			}

			Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
			Assert.Equal(0, bitmap.GetPixel(20, 5).A);
		}

		Assert.Throws<ArgumentException>(() => new Metafile(IntPtr.Zero, (EmfType)99));
		Assert.Throws<ArgumentException>(() => new Metafile(IntPtr.Zero, new RectangleF(0, 0, 1, 1), (MetafileFrameUnit)42));
		Assert.Throws<ArgumentNullException>(() => new Metafile((Stream)null!, IntPtr.Zero));
		Assert.Throws<ArgumentNullException>(() => new Metafile((string)null!, IntPtr.Zero));
	}

	[Fact]
	public void AnyReferenceHdc_UsesThe96DpiReferenceDisplay()
	{
		foreach (IntPtr hdc in new[] { IntPtr.Zero, new IntPtr(0x1234) })
		{
			using Metafile metafile = new(hdc, new RectangleF(0, 0, 96, 48), MetafileFrameUnit.Pixel);
			using (Graphics g = Graphics.FromImage(metafile))
			{
				Assert.Equal(96F, g.DpiX);
				Assert.Equal(96F, g.DpiY);
				g.FillRectangle(Brushes.Blue, 0, 0, 96, 48);
			}

			MetafileHeader header = metafile.GetMetafileHeader();
			Assert.Equal(96F, header.DpiX);
			Assert.Equal(96F, header.DpiY);
			Assert.Equal(new Rectangle(0, 0, 96, 48), header.Bounds);
			Assert.True(header.IsDisplay());
			Assert.Equal(96, header.LogicalDpiX);
			Assert.Equal(28, header.EmfPlusHeaderSize);
		}
	}

	[Fact]
	public void VisibleClipBounds_IsInfiniteInWorldUnits()
	{
		// GDI+ 10.0.26100 (metafiles/record-frame-inch golden): -43690.66 and 87381.33 inches, ±4194304 pixels at 96 dpi.
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero, new RectangleF(0, 0, 1.25F, 1F), MetafileFrameUnit.Inch, EmfType.EmfPlusOnly);
		using Graphics g = Graphics.FromImage(metafile);
		g.PageUnit = GraphicsUnit.Inch;
		RectangleF bounds = g.VisibleClipBounds;
		Assert.Equal(-43690.66F, bounds.X, 0.02F);
		Assert.Equal(87381.33F, bounds.Width, 0.02F);
	}

	[Fact]
	public void Header_HasTheEmrHeaderFieldsAndTheEmfPlusHeader()
	{
		byte[] bytes;
		MemoryStream stream = new();
		using (Metafile metafile = new(stream, IntPtr.Zero, new RectangleF(0, 0, 240, 168), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly, "my picture"))
		using (Graphics g = Graphics.FromImage(metafile))
		{
			g.FillRectangle(Brushes.Red, 10, 20, 30, 40);
		}

		bytes = stream.ToArray();
		Assert.Equal(1u, U32(bytes, 0)); // EMR_HEADER
		uint size = U32(bytes, 4);
		Assert.Equal(0x464D4520u, U32(bytes, 40)); // " EMF"
		Assert.Equal(0x10000u, U32(bytes, 44));
		Assert.Equal((uint)bytes.Length, U32(bytes, 48)); // nBytes
		Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(56))); // nHandles
		Assert.Equal((MetafileRecorder.ReferenceWidth, MetafileRecorder.ReferenceHeight), ((int)U32(bytes, 72), (int)U32(bytes, 76)));
		Assert.Equal((MetafileRecorder.ReferenceWidthMm, MetafileRecorder.ReferenceHeightMm), ((int)U32(bytes, 80), (int)U32(bytes, 84)));
		Assert.Equal((508000, 381000), ((int)U32(bytes, 100), (int)U32(bytes, 104)));

		// The frame in 0.01 mm, inclusive: 240 x 168 pixels at 96 dpi, the right and bottom edges at the start of the last
		// pixel (239 and 167 pixels, rounded down), which GDI+ counts as 240 x 168 pixels (it reads an exclusive 6350 x 4445
		// as 241 x 169).
		Assert.Equal((0, 0, 6323, 4418), ((int)U32(bytes, 24), (int)U32(bytes, 28), (int)U32(bytes, 32), (int)U32(bytes, 36)));

		// The bounds of the drawing (inclusive device pixels).
		Assert.Equal((10, 20, 39, 59), ((int)U32(bytes, 8), (int)U32(bytes, 12), (int)U32(bytes, 16), (int)U32(bytes, 20)));

		// The description.
		uint chars = U32(bytes, 60), offset = U32(bytes, 64);
		Assert.Equal(108u, offset);
		Assert.Equal("my picture\0", System.Text.Encoding.Unicode.GetString(bytes, (int)offset, (int)chars * 2));

		// The first record after the header: an EMR_COMMENT whose data starts with "EMF+" and the EmfPlusHeader.
		Assert.Equal(70u, U32(bytes, (int)size));
		Assert.Equal(0x2B464D45u, U32(bytes, (int)size + 12));
		Assert.Equal(0x4001, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)size + 16)));
		Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)size + 18)) & 1); // not dual
		Assert.Equal(1u, U32(bytes, (int)size + 32) & 1); // video display

		// The records: count them and check the last one is EMR_EOF, preceded by EmfPlusEndOfFile.
		int records = 0, position = 0, lastComment = 0;
		while (position < bytes.Length)
		{
			if (U32(bytes, position) == 70)
			{
				lastComment = position;
			}

			records++;
			position += (int)U32(bytes, position + 4);
		}

		Assert.Equal(bytes.Length, position);
		Assert.Equal(U32(bytes, 52), (uint)records);
		Assert.Equal(14u, U32(bytes, bytes.Length - 20));
		Assert.Equal(0x4002, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)(lastComment + U32(bytes, lastComment + 4) - 12))));
	}

	[Theory]
	[InlineData(MetafileFrameUnit.Pixel, 0, 0, 240, 168)]
	[InlineData(MetafileFrameUnit.Inch, 0, 0, 2.5F, 1.75F)]
	[InlineData(MetafileFrameUnit.Point, 0, 0, 180, 126)]
	[InlineData(MetafileFrameUnit.Millimeter, 0, 0, 63.5F, 44.45F)]
	[InlineData(MetafileFrameUnit.Document, 0, 0, 750, 525)]
	[InlineData(MetafileFrameUnit.GdiCompatible, 0, 0, 6350, 4445)]
	public void FrameUnits_GiveTheSameFrame(MetafileFrameUnit unit, float x, float y, float width, float height)
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero, new RectangleF(x, y, width, height), unit);
		using (Graphics g = Graphics.FromImage(metafile))
		{
			// GDI+: a recording graphics has no drawing surface, its visible clip is the infinite region.
			Assert.Equal(InfiniteBounds, g.VisibleClipBounds);
		}

		Assert.Equal(new Rectangle(0, 0, 240, 168), metafile.GetMetafileHeader().Bounds);
		Assert.Equal(new Size(240, 168), metafile.Size);
	}

	[Fact]
	public void EmptyFrame_UsesTheBoundsOfTheDrawing()
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero, EmfType.EmfPlusOnly);
		using (Graphics g = Graphics.FromImage(metafile))
		{
			Assert.Equal(InfiniteBounds, g.VisibleClipBounds);
			g.FillRectangle(Brushes.Red, 48, 24, 96, 48);
			g.FillRectangle(Brushes.Red, 72, 48, 120, 72);
		}

		// From (48, 24) to (192, 120): a frame of whole multiples of 24 pixels, exact in 0.01 mm.
		MetafileHeader header = metafile.GetMetafileHeader();
		Assert.Equal(new Rectangle(48, 24, 144, 96), header.Bounds);
		using Bitmap bitmap = new(144, 96);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.DrawImage(metafile, 0, 0, 144, 96);
		}

		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
		Assert.Equal(0, bitmap.GetPixel(140, 2).A);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(142, 94).ToArgb());
	}

	[Fact]
	public void EmptyFrame_StrokesAddTheirWidth_TransformsApply()
	{
		using Metafile metafile = new(IntPtr.Zero, EmfType.EmfPlusOnly);
		using (Graphics g = Graphics.FromImage(metafile))
		{
			g.TranslateTransform(100, 100);
			g.ScaleTransform(2, 2);
			using Pen pen = new(Color.Black, 10);
			g.DrawLine(pen, 0, 0, 50, 0);
		}

		Rectangle bounds = metafile.GetMetafileHeader().Bounds;
		Assert.True(bounds.Left <= 100 - 10 && bounds.Right >= 200 + 10, bounds.ToString());
		Assert.True(bounds.Top <= 100 - 10 && bounds.Bottom >= 100 + 10, bounds.ToString());
	}

	[Fact]
	public void NothingDrawn_GivesAValidEmptyMetafile()
	{
		MemoryStream stream = new();
		using (Metafile metafile = new(stream, IntPtr.Zero))
		using (Graphics.FromImage(metafile))
		{
		}

		stream.Position = 0;
		using Metafile loaded = new(stream);
		Assert.Equal(MetafileType.EmfPlusDual, loaded.GetMetafileHeader().Type);
		using Bitmap bitmap = new(10, 10);
		using Graphics target = Graphics.FromImage(bitmap);
		target.DrawImage(loaded, 0, 0, 10, 10);
	}

	[Fact]
	public void File_IsCreatedByTheConstructor_AndWrittenWhenTheGraphicsIsDisposed()
	{
		string path = Path.Combine(Path.GetTempPath(), $"sdm-record-{Guid.NewGuid():N}.emf");
		try
		{
			using Metafile metafile = new(path, IntPtr.Zero, new RectangleF(0, 0, 240, 168), MetafileFrameUnit.Pixel, "file");
			Assert.True(File.Exists(path));
			Assert.Equal(0, new FileInfo(path).Length);
			using (Graphics g = Graphics.FromImage(metafile))
			{
				MetafileRecordingScripts.All[0].Draw(g);
				Assert.Equal(0, new FileInfo(path).Length);
			}

			byte[] file = File.ReadAllBytes(path);
			Assert.True(file.Length > 100);

			// The same as recording into a stream (but for the description).
			MemoryStream stream = new();
			using (Metafile other = new(stream, IntPtr.Zero, new RectangleF(0, 0, 240, 168), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual, "file"))
			using (Graphics g = Graphics.FromImage(other))
			{
				MetafileRecordingScripts.All[0].Draw(g);
			}

			Assert.Equal(stream.ToArray(), file);

			// The completed metafile behaves like a loaded one, and the file loads.
			Assert.Equal(RecordingTestUtil.Play(metafile), RecordingTestUtil.DrawDirect(MetafileRecordingScripts.All[0].Draw));
			using Metafile loaded = new(path);
			Assert.Equal(RecordingTestUtil.Play(loaded), RecordingTestUtil.Play(metafile));
			Assert.Equal(metafile.GetMetafileHeader().Bounds, Metafile.GetMetafileHeader(path).Bounds);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void Stream_IsWrittenAtItsPosition_AndLeftOpen()
	{
		MemoryStream stream = new();
		stream.Write(new byte[] { 1, 2, 3 });
		using (Metafile metafile = new(stream, IntPtr.Zero))
		{
			using Graphics g = Graphics.FromImage(metafile);
			g.FillEllipse(Brushes.Green, 0, 0, 20, 20);
			Assert.Equal(3, stream.Length);
		}

		Assert.True(stream.CanWrite);
		Assert.Equal(new byte[] { 1, 2, 3 }, stream.ToArray()[..3]);
		Assert.Equal(1u, U32(stream.ToArray(), 3));
	}

	[Fact]
	public void MetafileDisposedFirst_WritesTheMetafile_TheGraphicsCanStillBeDisposed()
	{
		MemoryStream stream = new();
		Metafile metafile = new(stream, IntPtr.Zero, new RectangleF(0, 0, 48, 48), MetafileFrameUnit.Pixel);
		Graphics g = Graphics.FromImage(metafile);
		g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
		metafile.Dispose();
		Assert.True(stream.Length > 0);
		long length = stream.Length;

		// Drawing after the metafile is complete is not recorded (GDI+ parity: unverified).
		g.FillRectangle(Brushes.Blue, 0, 0, 10, 10);
		g.Dispose();
		Assert.Equal(length, stream.Length);
		stream.Position = 0;
		using Metafile loaded = new(stream);
		Assert.Equal(new Rectangle(0, 0, 48, 48), loaded.GetMetafileHeader().Bounds);
	}

	[Fact]
	public void NoGraphics_DisposeWritesAnEmptyMetafile()
	{
		MemoryStream stream = new();
		new Metafile(stream, IntPtr.Zero, new RectangleF(0, 0, 24, 24), MetafileFrameUnit.Pixel).Dispose();
		stream.Position = 0;
		using Metafile loaded = new(stream);
		Assert.Equal(new Rectangle(0, 0, 24, 24), loaded.GetMetafileHeader().Bounds);
	}

	[Fact]
	public void WhileRecording_TheMetafileCannotBeDrawn_OneGraphicsOnly()
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero, new RectangleF(0, 0, 48, 24), MetafileFrameUnit.Pixel);
		using Graphics g = Graphics.FromImage(metafile);
		Assert.Throws<StatusOutOfMemoryException>(() => Graphics.FromImage(metafile));
		Assert.Equal(new Size(48, 24), metafile.Size);
		Assert.Equal(ImageFormat.Emf, metafile.RawFormat);
		Assert.Equal(MetafileType.EmfPlusOnly, metafile.GetMetafileHeader().Type);
		using Bitmap bitmap = new(10, 10);
		using Graphics target = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentException>(() => target.DrawImage(metafile, 0, 0));

		// A metafile cannot be recorded into itself: it is being recorded, so it cannot be drawn.
		Assert.Throws<ArgumentException>(() => g.DrawImage(metafile, 0, 0));
	}

	[Fact]
	public void AfterRecording_NoNewGraphics_LoadedMetafilesCannotBeRecorded()
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero);
		Graphics.FromImage(metafile).Dispose();
		Assert.Throws<StatusOutOfMemoryException>(() => Graphics.FromImage(metafile));
		using Metafile clone = (Metafile)metafile.Clone();
		Assert.Throws<StatusOutOfMemoryException>(() => Graphics.FromImage(clone));
	}

	[Fact]
	public void RecordedMetafile_BehavesLikeALoadedOne()
	{
		(string name, Action<Graphics> draw) = MetafileRecordingScripts.All.First(s => s.Name == "scene");
		MemoryStream stream = new();
		using Metafile metafile = new(stream, IntPtr.Zero, new RectangleF(0, 0, 240, 168), MetafileFrameUnit.Pixel);
		using (Graphics g = Graphics.FromImage(metafile))
		{
			draw(g);
		}

		Assert.Equal(new Size(240, 168), metafile.Size);
		Assert.Equal(96F, metafile.HorizontalResolution);
		Assert.Equal(ImageFormat.Emf, metafile.RawFormat);
		Assert.Equal((int)stream.Length, metafile.GetMetafileHeader().MetafileSize);

		// Save writes the PNG of the raster, as for a loaded metafile.
		using MemoryStream png = new();
		metafile.Save(png, ImageFormat.Png);
		png.Position = 0;
		using Bitmap saved = new(png);
		Assert.Equal(new Size(240, 168), saved.Size);
		Assert.Equal(RecordingTestUtil.DrawDirect(draw), RecordingTestUtil.Pixels(saved));

		// Clone, new Bitmap(metafile).
		using Metafile clone = (Metafile)metafile.Clone();
		Assert.Equal(RecordingTestUtil.Play(metafile), RecordingTestUtil.Play(clone));
		using Bitmap raster = new(metafile);
		Assert.Equal(new Size(240, 168), raster.Size);
		_ = name;
	}

	[Fact]
	public void EnumerateAndPlayRecord_ReportTheRecordsAndPlayThem()
	{
		Action<Graphics> draw = MetafileRecordingScripts.All.First(s => s.Name == "fill-rects").Draw;
		using Metafile metafile = new(new MemoryStream(RecordingTestUtil.Record(draw)));
		List<EmfPlusRecordType> types = new();
		using Bitmap bitmap = new(MetafileRecordingScripts.Width, MetafileRecordingScripts.Height);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.EnumerateMetafile(metafile, new Rectangle(0, 0, bitmap.Width, bitmap.Height), (type, flags, size, data, callbackData) =>
			{
				types.Add(type);
				byte[] bytes = new byte[size];
				if (size > 0)
				{
					System.Runtime.InteropServices.Marshal.Copy(data, bytes, 0, size);
				}

				metafile.PlayRecord(type, flags, size, bytes);
				return true;
			});
		}

		Assert.Equal(EmfPlusRecordType.EmfHeader, types[0]);
		Assert.Contains(EmfPlusRecordType.Header, types);
		Assert.Contains((EmfPlusRecordType)EmfPlusFillRects, types);
		Assert.Contains(EmfPlusRecordType.EndOfFile, types);
		Assert.Equal(EmfPlusRecordType.EmfEof, types[^1]);
		Assert.Equal(RecordingTestUtil.DrawDirect(draw), RecordingTestUtil.Pixels(bitmap));
	}

	[Fact]
	public void LargeObjects_AreContinued_AndPlayBack()
	{
		using Bitmap noise = new(200, 160, PixelFormat.Format32bppArgb);
		Random random = new(5);
		for (int y = 0; y < noise.Height; y++)
		{
			for (int x = 0; x < noise.Width; x++)
			{
				noise.SetPixel(x, y, Color.FromArgb(random.Next(256), random.Next(256), random.Next(256), random.Next(256)));
			}
		}

		void Draw(Graphics g)
		{
			g.DrawImage(noise, new Rectangle(4, 4, 200, 160));
			g.DrawImage(noise, new Rectangle(20, 4, 200, 160));
		}

		byte[] bytes = RecordingTestUtil.Record(Draw);
		using Metafile metafile = new(new MemoryStream(bytes));
		int continued = 0, objects = 0;
		using (Bitmap scratch = new(10, 10))
		using (Graphics g = Graphics.FromImage(scratch))
		{
			g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
			{
				if (type == EmfPlusRecordType.Object)
				{
					objects++;
					continued += (flags & 0x8000) != 0 ? 1 : 0;
				}

				return true;
			});
		}

		// The PNG of the noise is about 128 KB: four continued records and the last one, written once (the second
		// DrawImage reuses the object).
		Assert.True(continued >= 3, $"{continued} continued records");
		Assert.Equal(continued + 1, objects);
		Assert.Equal(RecordingTestUtil.DrawDirect(Draw), RecordingTestUtil.Play(metafile));
	}

	[Fact]
	public void ObjectTable_ReusesEqualObjects_AndEvictsTheLeastRecentlyUsed()
	{
		void Draw(Graphics g)
		{
			for (int i = 0; i < 100; i++)
			{
				using Pen pen = new(Color.FromArgb(255, i, 0, 0), 1 + (i % 70));
				g.DrawLine(pen, 0, i, 200, i);
			}

			for (int i = 0; i < 100; i++)
			{
				using Pen pen = new(Color.FromArgb(255, i, 0, 0), 1 + (i % 70));
				g.DrawLine(pen, 0, i, 200, i);
			}
		}

		using Metafile metafile = new(new MemoryStream(RecordingTestUtil.Record(Draw)));
		HashSet<int> ids = new();
		int objects = 0;
		using (Bitmap scratch = new(10, 10))
		using (Graphics g = Graphics.FromImage(scratch))
		{
			g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
			{
				if (type == EmfPlusRecordType.Object)
				{
					objects++;
					ids.Add(flags & 0xFF);
				}

				return true;
			});
		}

		// 100 different pens in 64 slots; the second loop finds none of the first 36 (evicted), and the rest again.
		Assert.Equal(64, ids.Count);
		Assert.Equal(200, objects);

		void Repeat(Graphics g)
		{
			for (int i = 0; i < 50; i++)
			{
				g.DrawLine(Pens.Black, 0, i, 100, i);
				using Pen same = new(Color.Black, 2);
				g.DrawLine(same, 0, i, 100, i);
			}
		}

		using Metafile repeated = new(new MemoryStream(RecordingTestUtil.Record(Repeat)));
		objects = 0;
		using (Bitmap scratch = new(10, 10))
		using (Graphics g = Graphics.FromImage(scratch))
		{
			g.EnumerateMetafile(repeated, new Point(0, 0), (type, flags, size, data, callbackData) =>
			{
				objects += type == EmfPlusRecordType.Object ? 1 : 0;
				return true;
			});
		}

		Assert.Equal(2, objects);
	}

	[Fact]
	public void StateQueries_WorkAgainstTheReferenceDevice()
	{
		using Bitmap reference = new(240, 168);
		reference.SetResolution(96, 96);
		using Graphics expected = Graphics.FromImage(reference);
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero, new RectangleF(0, 0, 240, 168), MetafileFrameUnit.Pixel);
		using Graphics g = Graphics.FromImage(metafile);
		foreach (Graphics x in new[] { g, expected })
		{
			x.TranslateTransform(10, 5);
			x.ScaleTransform(2, 1);
			x.SetClip(new Rectangle(0, 0, 50, 50));
			x.PageUnit = GraphicsUnit.Point;
		}

		Assert.Equal(expected.DpiX, g.DpiX);
		Assert.Equal(expected.Transform.Elements, g.Transform.Elements);
		Assert.Equal(expected.ClipBounds, g.ClipBounds);

		// A recording graphics has no drawing surface (GDI+): its visible clip is the clip, not snapped to the pixels of
		// a surface as the bitmap's.
		RectangleF visible = g.VisibleClipBounds, bitmapVisible = expected.VisibleClipBounds;
		Assert.Equal(bitmapVisible.X, visible.X, 0.5F);
		Assert.Equal(bitmapVisible.Y, visible.Y, 0.5F);
		Assert.Equal(bitmapVisible.Width, visible.Width, 0.6F);
		Assert.Equal(bitmapVisible.Height, visible.Height, 0.6F);
		Assert.Equal(expected.IsVisible(20, 20), g.IsVisible(20, 20));
		Assert.Equal(expected.IsVisible(200, 20), g.IsVisible(200, 20));
		Assert.Equal(expected.IsClipEmpty, g.IsClipEmpty);
		Assert.Equal(expected.IsVisibleClipEmpty, g.IsVisibleClipEmpty);
		using Font font = new("Arial", 12);
		Assert.Equal(expected.MeasureString("Hello world", font), g.MeasureString("Hello world", font));
		using StringFormat format = new();
		format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, 5) });
		Region[] a = expected.MeasureCharacterRanges("Hello world", font, new RectangleF(0, 0, 200, 50), format);
		Region[] b = g.MeasureCharacterRanges("Hello world", font, new RectangleF(0, 0, 200, 50), format);
		Assert.Equal(a[0].GetBounds(expected), b[0].GetBounds(g));
		PointF[] points = { new(1, 2), new(30, 40) };
		PointF[] other = (PointF[])points.Clone();
		expected.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, points);
		g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, other);
		Assert.Equal(points, other);
	}

	[Fact]
	public void DisposedRecordingGraphics_Throws()
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero);
		Graphics g = Graphics.FromImage(metafile);
		g.Dispose();
		Assert.Throws<ArgumentException>(() => g.FillRectangle(Brushes.Red, 0, 0, 1, 1));
		Assert.Throws<ArgumentException>(() => g.DrawLine(Pens.Red, 0, 0, 1, 1));
		Assert.Throws<ArgumentException>(() => g.Clear(Color.Red));
	}

	[Fact]
	public void RecordingGraphics_ValidatesArgumentsLikeTheRasterGraphics()
	{
		using Metafile metafile = new(new MemoryStream(), IntPtr.Zero);
		using Graphics g = Graphics.FromImage(metafile);
		Assert.Throws<ArgumentNullException>(() => g.FillRectangle(null!, 0, 0, 1, 1));
		Assert.Throws<ArgumentNullException>(() => g.DrawPath(Pens.Black, null!));
		Assert.Throws<ArgumentNullException>(() => g.DrawImage(null!, 0, 0));
		SolidBrush brush = new(Color.Red);
		brush.Dispose();
		Assert.Throws<ArgumentException>(() => g.FillEllipse(brush, 0, 0, 10, 10));
	}

	[Fact]
	public void EnumerateMetafileIntoARecordingGraphics_RecordsThePlayedRecords()
	{
		Action<Graphics> draw = MetafileRecordingScripts.All.First(s => s.Name == "scene").Draw;
		using Metafile source = new(new MemoryStream(RecordingTestUtil.Record(draw)));
		byte[] bytes = RecordingTestUtil.Record(g =>
			g.EnumerateMetafile(source, new Rectangle(0, 0, MetafileRecordingScripts.Width, MetafileRecordingScripts.Height), (type, flags, size, data, callbackData) =>
			{
				byte[] record = new byte[size];
				if (size > 0)
				{
					System.Runtime.InteropServices.Marshal.Copy(data, record, 0, size);
				}

				source.PlayRecord(type, flags, size, record);
				return true;
			}));
		using Metafile copy = new(new MemoryStream(bytes));
		(int count, _) = RecordingTestUtil.Compare(RecordingTestUtil.DrawDirect(draw), RecordingTestUtil.Play(copy));
		Assert.True(count < 200, $"{count} pixels differ");
	}

	[Fact]
	public void FillRectangles_OverlappingOrEmpty_AreRecordedAsFillRects()
	{
		// As GDI+: one rectangle after the other, so an overlap is composited twice (EmfPlusFillRects plays the same).
		void Draw(Graphics g)
		{
			using SolidBrush brush = new(Color.FromArgb(120, 0, 0, 255));
			g.FillRectangles(brush, new[] { new RectangleF(10, 10, 0, 50), new RectangleF(10, 10, 50, 50), new RectangleF(40, 40, 50, 50) });
			g.RotateTransform(10);
			g.FillRectangles(brush, new[] { new Rectangle(120, 10, 20, 20), new Rectangle(180, 10, 20, 20) });
		}

		using Metafile metafile = new(new MemoryStream(RecordingTestUtil.Record(Draw)));
		Assert.Equal(RecordingTestUtil.DrawDirect(Draw), RecordingTestUtil.Play(metafile));
		using Bitmap direct = new(100, 100);
		using (Graphics g = Graphics.FromImage(direct))
		{
			Draw(g);
		}

		Assert.Equal(120, direct.GetPixel(20, 20).A);
		Assert.True(direct.GetPixel(45, 45).A > 180, $"overlap alpha {direct.GetPixel(45, 45).A}");
	}

	[Fact]
	public void BeginContainer_DestinationInWorldUnits_SourceInItsUnit()
	{
		// As GDI+ (the container-mapping interop script): the destination is in the page unit (30 mm = 113.4 px), the
		// source in points converted to pixels (100 pt = 133.3 px), so 100 units drawn inside are 15 mm = 56.7 px.
		void Draw(Graphics g)
		{
			g.PageUnit = GraphicsUnit.Millimeter;
			GraphicsContainer c = g.BeginContainer(new Rectangle(30, 5, 20, 20), new Rectangle(0, 0, 100, 100), GraphicsUnit.Point);
			g.FillRectangle(Brushes.Blue, 0, 0, 100, 100);
			g.EndContainer(c);
		}

		using Bitmap direct = new(240, 168);
		using (Graphics g = Graphics.FromImage(direct))
		{
			Draw(g);
		}

		Assert.Equal(0, direct.GetPixel(112, 40).A);
		Assert.Equal(Color.Blue.ToArgb(), direct.GetPixel(115, 40).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), direct.GetPixel(168, 40).ToArgb());
		Assert.Equal(0, direct.GetPixel(172, 40).A);
		Assert.Equal(Color.Blue.ToArgb(), direct.GetPixel(140, 74).ToArgb());
		Assert.Equal(0, direct.GetPixel(140, 78).A);

		// The record holds the rectangles and the unit as given, and plays the same.
		using Metafile metafile = new(new MemoryStream(RecordingTestUtil.Record(Draw)));
		Assert.Equal(RecordingTestUtil.DrawDirect(Draw), RecordingTestUtil.Play(metafile));
	}

	[Fact]
	public void SetClip_OfItself_ThrowsObjectBusy()
	{
		// GDI+ fails SetClip(Graphics) with the Graphics itself (ObjectBusy: InvalidOperationException).
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<InvalidOperationException>(() => g.SetClip(g, CombineMode.Intersect));
		using Graphics other = Graphics.FromImage(bitmap);
		other.SetClip(new Rectangle(2, 2, 4, 4));
		g.SetClip(other, CombineMode.Replace);
		Assert.Equal(new RectangleF(2, 2, 4, 4), g.ClipBounds);
	}

	[Fact]
	public void FailingStream_TheGraphicsIsStillDisposed()
	{
		using Metafile metafile = new(new ReadOnlyStream(), IntPtr.Zero);
		Graphics g = Graphics.FromImage(metafile);
		g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
		Assert.Throws<NotSupportedException>(g.Dispose);
		Assert.Throws<ArgumentException>(() => g.FillRectangle(Brushes.Red, 0, 0, 10, 10));

		// The metafile is complete (in memory) although it could not be written.
		Assert.Equal(MetafileType.EmfPlusDual, metafile.GetMetafileHeader().Type);
	}

	private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));

	private sealed class ReadOnlyStream : MemoryStream
	{
		public override bool CanWrite => false;

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
