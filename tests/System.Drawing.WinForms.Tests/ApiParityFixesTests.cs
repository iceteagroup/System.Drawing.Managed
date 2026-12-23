// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using Xunit;
using Encoder = System.Drawing.Imaging.Encoder;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// System.Drawing.Common (GDI+) parity of stock pens and brushes, the LockBits state, GraphicsPath, Matrix and Region
/// argument checks, and the Bitmap constructor over caller memory.
/// </summary>
public class ApiParityFixesTests
{
	// -- Stock pens and brushes -------------------------------------------------------------------------------------

	[Fact]
	public void StockPenCloneIsMutable()
	{
		ArgumentException error = Assert.Throws<ArgumentException>(() => Pens.Black.Width = 3F);
		Assert.Equal("Changes cannot be made to Pen because permissions are not valid.", error.Message);
		using Pen clone = (Pen)Pens.Black.Clone();
		clone.Width = 3F;
		clone.Color = Color.Red;
		Assert.Equal(3F, clone.Width);
		Assert.Equal(Color.Red.ToArgb(), clone.Color.ToArgb());

		// The clone of a clone, and a pen made from a stock brush, are mutable too.
		using Pen again = (Pen)clone.Clone();
		again.Width = 5F;
		using Pen fromBrush = new(Brushes.Blue, 2F);
		fromBrush.Width = 4F;
		using Pen cloneOfFromBrush = (Pen)fromBrush.Clone();
		cloneOfFromBrush.Width = 6F;
	}

	[Fact]
	public void TheBrushOfAStockPenIsACopy()
	{
		// A stock pen is one object for the whole process. Its brush, as from GDI+, is the caller's own: changing or
		// disposing it must not reach the pen the next caller gets.
		Assert.Same(Pens.Red, Pens.Red);
		Assert.Same(SystemPens.ControlText, SystemPens.ControlText);
		SolidBrush brush = (SolidBrush)Pens.Red.Brush;
		Assert.Equal(Color.Red.ToArgb(), brush.Color.ToArgb());
		brush.Color = Color.Blue;
		Assert.Equal(Color.Red.ToArgb(), ((SolidBrush)Pens.Red.Brush).Color.ToArgb());
		brush.Dispose();
		((SolidBrush)SystemPens.ControlText.Brush).Dispose();

		using Bitmap bitmap = new(8, 8);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.DrawLine(Pens.Red, 0, 4, 8, 4);
			g.DrawLine(SystemPens.ControlText, 0, 6, 8, 6);
		}

		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(4, 4).ToArgb());
		Assert.Equal(Color.FromArgb(SystemColors.ControlText.ToArgb()).ToArgb(), bitmap.GetPixel(4, 6).ToArgb());

		// The brush of a pen of one's own is still the pen's.
		using Pen own = new(Color.Green);
		Assert.Same(own.Brush, own.Brush);
	}

	[Fact]
	public void StockBrushCloneIsMutable()
	{
		Brush stock = Brushes.Black;
		ArgumentException error = Assert.Throws<ArgumentException>(() => ((SolidBrush)stock).Color = Color.Red);
		Assert.Equal("Changes cannot be made to Brush because permissions are not valid.", error.Message);
		using SolidBrush clone = (SolidBrush)stock.Clone();
		clone.Color = Color.Red;
		Assert.Equal(Color.Red.ToArgb(), clone.Color.ToArgb());
		using SolidBrush again = (SolidBrush)clone.Clone();
		again.Color = Color.Green;
	}

	[Fact]
	public void DisposingAStockPenOrBrushThrows()
	{
		Pen pen = Pens.Black;
		Assert.Equal("Changes cannot be made to Pen because permissions are not valid.", Assert.Throws<ArgumentException>(pen.Dispose).Message);
		Assert.Equal("Changes cannot be made to Brush because permissions are not valid.", Assert.Throws<ArgumentException>(Brushes.Red.Dispose).Message);

		// A stock pen or brush stays usable, and a mutable one disposes without error (twice, too).
		using Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);
		g.DrawLine(pen, 0, 0, 7, 7);
		SolidBrush mutable = new(Color.Red);
		mutable.Dispose();
		mutable.Dispose();
		Pen mutablePen = new(Color.Red);
		mutablePen.Dispose();
		mutablePen.Dispose();
	}

	// -- LockBits state ---------------------------------------------------------------------------------------------

	private static Bitmap NewLockedBitmap(out BitmapData data)
	{
		Bitmap bitmap = new(4, 4, PixelFormat.Format32bppRgb);
		data = bitmap.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		return bitmap;
	}

	[Fact]
	public void LockBitsOfALockedBitmapChecksTheArgumentsFirst()
	{
		using Bitmap bitmap = NewLockedBitmap(out BitmapData data);

		// An invalid rectangle, mode or format is reported before the lock (the order GDI+ checks them in).
		Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(0, 0, 100, 100), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb));
		Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Undefined));
		Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(0, 0, 1, 1), (ImageLockMode)0, PixelFormat.Format32bppRgb));
		Assert.Throws<InvalidOperationException>(() => bitmap.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb));
		bitmap.UnlockBits(data);
	}

	[Fact]
	public void OperationsOnALockedBitmapThrow()
	{
		using Bitmap bitmap = NewLockedBitmap(out BitmapData data);
		using Bitmap other = new(4, 4);
		using MemoryStream stream = new();

		Assert.Throws<InvalidOperationException>(() => bitmap.MakeTransparent(Color.Black));
		Assert.Throws<InvalidOperationException>(() => bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone));
		Assert.Throws<InvalidOperationException>(() => Graphics.FromImage(bitmap));
		Assert.Throws<InvalidOperationException>(() => bitmap.Clone());
		Assert.Throws<InvalidOperationException>(() => bitmap.Clone(new Rectangle(0, 0, 2, 2), PixelFormat.Format32bppArgb));
		Assert.Throws<InvalidOperationException>(() => bitmap.Save(stream, ImageFormat.Png));
		Assert.Throws<InvalidOperationException>(() => bitmap.GetPixel(0, 0));
		Assert.Throws<InvalidOperationException>(() => bitmap.SetPixel(0, 0, Color.Red));
		Assert.Throws<InvalidOperationException>(() => bitmap.MakeGrayscale());
		Assert.Throws<InvalidOperationException>(() => bitmap.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb));
		Assert.Throws<InvalidOperationException>(() => new Bitmap(bitmap));
		using (Graphics g = Graphics.FromImage(other))
		{
			Assert.Throws<InvalidOperationException>(() => g.DrawImage(bitmap, 0, 0));
		}

		Assert.Equal(4, bitmap.Width);
		Assert.Equal(PixelFormat.Format32bppRgb, bitmap.PixelFormat);
		bitmap.SetResolution(72F, 72F);
		Assert.Equal(72F, bitmap.HorizontalResolution);
		bitmap.UnlockBits(data);
	}

	[Fact]
	public void ConvertedReadWriteLockKeepsTheEditsAndTheLockPathStillWorks()
	{
		using Bitmap bitmap = NewLockedBitmap(out BitmapData data);
		Assert.Throws<InvalidOperationException>(() => bitmap.MakeTransparent(Color.Black));
		Marshal.WriteInt32(data.Scan0, unchecked((int)0xFF112233));
		bitmap.UnlockBits(data);

		// The edit made through the converted copy reached the bitmap, and the bitmap is usable again.
		Assert.Equal(0xFF112233U, (uint)bitmap.GetPixel(0, 0).ToArgb());
		bitmap.MakeTransparent(Color.FromArgb(0x11, 0x22, 0x33));
		Assert.Equal(PixelFormat.Format32bppArgb, bitmap.PixelFormat);
		Assert.Equal(0, bitmap.GetPixel(0, 0).A);
		bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);
		using Graphics g = Graphics.FromImage(bitmap);
		using Bitmap clone = (Bitmap)bitmap.Clone();
		BitmapData again = bitmap.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		bitmap.UnlockBits(again);
		Assert.Throws<ExternalException>(() => bitmap.UnlockBits(again));
	}

	[Fact]
	public void DrawImageFromAnUnlockedBitmapWorksAfterUnlock()
	{
		using Bitmap source = new(4, 4);
		BitmapData data = source.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		source.UnlockBits(data);
		using Bitmap target = new(4, 4);
		using Graphics g = Graphics.FromImage(target);
		g.DrawImage(source, 0, 0);
	}

	[Fact]
	public void LockBitsOnAnOpenGraphicsStillWorks()
	{
		// GDI+ goldens (bitmap/lockbits-while-graphics-open): a graphics created before the lock keeps working.
		using Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);
		g.FillRectangle(Brushes.Red, 0, 0, 8, 8);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 8, 8), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		Assert.Equal(unchecked((int)0xFFFF0000), Marshal.ReadInt32(data.Scan0));
		bitmap.UnlockBits(data);
		g.FillRectangle(Brushes.Blue, 0, 0, 8, 8);
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void FailedLockLeavesTheBitmapUnlocked()
	{
		using Bitmap bitmap = new(4, 4);
		IntPtr buffer = Marshal.AllocHGlobal(64);
		try
		{
			// A user buffer whose stride is too small fails after the lock was started.
			BitmapData bad = new() { Scan0 = buffer, Stride = 4 };
			Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadWrite | ImageLockMode.UserInputBuffer, PixelFormat.Format32bppArgb, bad));
			Assert.Throws<ArgumentException>(() => bitmap.LockBits(new Rectangle(0, 0, 5, 4), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb));
			bitmap.SetPixel(0, 0, Color.Red);
			bitmap.MakeTransparent(Color.Red);
			BitmapData ok = bitmap.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
			bitmap.UnlockBits(ok);
		}
		finally
		{
			Marshal.FreeHGlobal(buffer);
		}
	}

	// -- Font -------------------------------------------------------------------------------------------------------

	// dotnet/winforms#8841: GDI+ can crash the process here; the documented result is an ArgumentException.
	[Fact]
	public void FontHeightOfADisposedGraphicsThrows()
	{
		using Bitmap bitmap = new(8, 8);
		using Font font = new("Arial", 10F);
		Graphics g = Graphics.FromImage(bitmap);
		Assert.Equal(font.GetHeight(g.DpiY), font.GetHeight(g));
		g.Dispose();
		ArgumentException error = Assert.Throws<ArgumentException>(() => font.GetHeight(g));
		Assert.Equal("Parameter is not valid.", error.Message);
	}

	// -- GraphicsPath -----------------------------------------------------------------------------------------------

	[Fact]
	public void DisposedPathMembersThrow()
	{
		GraphicsPath path = new();
		path.AddRectangle(new RectangleF(0, 0, 10, 10));
		path.Dispose();
		path.Dispose();

		Assert.Throws<ArgumentException>(() => path.PathPoints);
		Assert.Throws<ArgumentException>(() => path.PathTypes);
		Assert.Throws<ArgumentException>(() => path.PathData);
		Assert.Throws<ArgumentException>(() => path.PointCount);
		Assert.Throws<ArgumentException>(() => path.FillMode);
		Assert.Throws<ArgumentException>(() => path.FillMode = FillMode.Winding);
		Assert.Throws<ArgumentException>(() => path.Clone());
		Assert.Throws<ArgumentException>(() => path.AddLine(0, 0, 1, 1));
		Assert.Throws<ArgumentException>(() => path.AddRectangle(new Rectangle(0, 0, 1, 1)));
		Assert.Throws<ArgumentException>(() => path.AddEllipse(0, 0, 4, 4));
		Assert.Throws<ArgumentException>(() => path.AddPath(new GraphicsPath(), false));
		Assert.Throws<ArgumentException>(() => path.StartFigure());
		Assert.Throws<ArgumentException>(() => path.CloseFigure());
		Assert.Throws<ArgumentException>(() => path.CloseAllFigures());
		Assert.Throws<ArgumentException>(() => path.Reset());
		Assert.Throws<ArgumentException>(() => path.Reverse());
		Assert.Throws<ArgumentException>(() => path.Flatten());
		Assert.Throws<ArgumentException>(() => path.GetBounds());
		Assert.Throws<ArgumentException>(() => path.GetLastPoint());
		Assert.Throws<ArgumentException>(() => path.IsVisible(1, 1));
		Assert.Throws<ArgumentException>(() => path.IsOutlineVisible(1, 1, Pens.Black));
		Assert.Throws<ArgumentException>(() => path.Transform(new Matrix()));
		Assert.Throws<ArgumentException>(() => path.SetMarkers());
		Assert.Throws<ArgumentException>(() => path.ClearMarkers());
		Assert.Throws<ArgumentException>(() => path.Widen(Pens.Black));
		Assert.Throws<ArgumentException>(() => path.GetPathPoints(new PointF[8]));

		// A disposed path as an argument is invalid too.
		using GraphicsPath target = new();
		Assert.Throws<ArgumentException>(() => target.AddPath(path, false));
		using Bitmap bitmap = new(8, 8);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentException>(() => g.DrawPath(Pens.Black, path));
		Assert.Throws<ArgumentException>(() => g.FillPath(Brushes.Black, path));
		Assert.Throws<ArgumentException>(() => new Region(path));
	}

	[Fact]
	public void PathPointsAndTypesAreCopies()
	{
		using GraphicsPath path = new();
		path.AddLine(0, 0, 10, 0);
		path.AddLine(10, 0, 10, 10);

		PointF[] points = path.PathPoints;
		byte[] types = path.PathTypes;
		PathData data = path.PathData;
		Assert.NotSame(points, path.PathPoints);
		Assert.NotSame(types, path.PathTypes);
		Assert.NotSame(data.Points, path.PathData.Points);
		Assert.NotSame(data.Types, path.PathData.Types);

		points[0] = new PointF(99, 99);
		types[1] = (byte)PathPointType.Bezier;
		data.Points![1] = new PointF(77, 77);
		data.Types![0] = (byte)PathPointType.Line;

		Assert.Equal(new PointF(0, 0), path.PathPoints[0]);
		Assert.Equal(new PointF(10, 0), path.PathPoints[1]);
		Assert.Equal((byte)PathPointType.Line, path.PathTypes[1]);
		Assert.Equal((byte)PathPointType.Start, path.PathTypes[0]);
		using GraphicsPath clone = (GraphicsPath)path.Clone();
		Assert.Equal(path.PathPoints, clone.PathPoints);
		Assert.Equal(path.PathTypes, clone.PathTypes);
	}

	[Fact]
	public void AddCurveRejectsAnInvalidOffset()
	{
		PointF[] points = [new(0, 0), new(10, 10), new(20, 0), new(30, 10)];
		Point[] ints = [new(0, 0), new(10, 10), new(20, 0), new(30, 10)];
		using GraphicsPath path = new();
		Assert.Throws<ArgumentException>(() => path.AddCurve(points, -1, 1, 0.5F));
		Assert.Throws<ArgumentException>(() => path.AddCurve(ints, -1, 1, 0.5F));
		Assert.Throws<ArgumentException>(() => path.AddCurve(points, 4, 1, 0.5F));
		Assert.Throws<ArgumentException>(() => path.AddCurve(points, 3, 1, 0.5F));
		Assert.Throws<ArgumentException>(() => path.AddCurve(points, 2, 2, 0.5F));
		Assert.Throws<ArgumentException>(() => path.AddCurve(points, 0, 0, 0.5F));
		Assert.Equal(0, path.PointCount);

		path.AddCurve(points, 1, 2, 0.5F);
		Assert.Equal(7, path.PointCount);
		path.AddCurve(ints, 0, 3, 0.5F);
		Assert.Equal(7 + 10, path.PointCount);
	}

	// -- Matrix and Region ------------------------------------------------------------------------------------------

	[Fact]
	public void MatrixOverAnEmptyRectangleThrows()
	{
		Point[] points = [new(0, 0), new(10, 0), new(0, 10)];
		PointF[] pointsF = [new(0, 0), new(10, 0), new(0, 10)];
		Assert.Throws<StatusOutOfMemoryException>(() => new Matrix(new Rectangle(0, 0, 0, 10), points));
		Assert.Throws<StatusOutOfMemoryException>(() => new Matrix(new Rectangle(0, 0, 10, 0), points));
		Assert.Throws<StatusOutOfMemoryException>(() => new Matrix(new RectangleF(0, 0, 0F, 10), pointsF));
		Assert.Throws<StatusOutOfMemoryException>(() => new Matrix(new RectangleF(0, 0, 10, 0F), pointsF));

		Matrix m = new(new RectangleF(0, 0, 5, 5), pointsF);
		Assert.Equal(new float[] { 2, 0, 0, 2, 0, 0 }, m.Elements);
		m = new Matrix(new Rectangle(0, 0, 5, 5), points);
		Assert.Equal(new float[] { 2, 0, 0, 2, 0, 0 }, m.Elements);
	}

	[Fact]
	public void MatrixDisposeResetsAndNeedsNoFinalizer()
	{
		Matrix m = new(2, 0, 0, 2, 5, 5);
		m.Dispose();
		m.Dispose();
		Assert.True(m.IsIdentity);
		Assert.Null(typeof(Matrix).GetMethod("Finalize", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.DeclaredOnly));
	}

	[Fact]
	public void DisposedRegionArgumentThrows()
	{
		Region disposed = new(new Rectangle(0, 0, 10, 10));
		disposed.Dispose();
		using Region target = new(new Rectangle(5, 5, 10, 10));
		Assert.Throws<ArgumentException>(() => target.Union(disposed));
		Assert.Throws<ArgumentException>(() => target.Xor(disposed));
		Assert.Throws<ArgumentException>(() => target.Intersect(disposed));
		Assert.Throws<ArgumentException>(() => target.Exclude(disposed));
		Assert.Throws<ArgumentException>(() => target.Complement(disposed));

		// The target is unchanged by the failed calls.
		Assert.Equal(new RectangleF(5, 5, 10, 10), target.GetBounds(Graphics.FromImage(new Bitmap(4, 4))));

		Assert.Throws<ArgumentException>(() => disposed.Union(new Rectangle(0, 0, 1, 1)));
		using GraphicsPath disposedPath = new();
		disposedPath.Dispose();
		Assert.Throws<ArgumentException>(() => target.Union(disposedPath));
	}

	// -- FontFamily -------------------------------------------------------------------------------------------------

	[Fact]
	public void FamiliesIsConsistentUnderConcurrentReads()
	{
		int expected = FontFamily.Families.Length;
		int failures = 0;
		Parallel.For(0, 64, _ =>
		{
			for (int i = 0; i < 50; i++)
			{
				FontFamily[] families = FontFamily.Families;
				if (families.Length != expected || Array.IndexOf(families, null) >= 0)
				{
					Interlocked.Increment(ref failures);
				}
			}
		});
		Assert.Equal(0, failures);
	}

	// -- Bitmap over caller memory ----------------------------------------------------------------------------------

	[Fact]
	public void BitmapOverMemoryWithAnOverflowingSizeThrowsArgumentException()
	{
		IntPtr scan0 = Marshal.AllocHGlobal(64);
		try
		{
			// stride * (height - 1) does not fit in an int.
			ArgumentException e = Assert.Throws<ArgumentException>(() => new Bitmap(10, 70000, int.MaxValue - 3, PixelFormat.Format32bppArgb, scan0));
			Assert.Equal("Parameter is not valid.", e.Message);
			Assert.Throws<ArgumentException>(() => new Bitmap(10, 10, -40, PixelFormat.Format32bppArgb, scan0));
			Assert.Throws<ArgumentException>(() => new Bitmap(10, 10, 41, PixelFormat.Format32bppArgb, scan0));
			Assert.Throws<ArgumentException>(() => new Bitmap(10, 10, 4, PixelFormat.Format32bppArgb, scan0));
			using Bitmap ok = new(4, 4, 16, PixelFormat.Format32bppArgb, scan0);
			Assert.Equal(4, ok.Width);
		}
		finally
		{
			Marshal.FreeHGlobal(scan0);
		}
	}

	// -- Frame selection ----------------------------------------------------------------------------------------------

	private static byte[] CreateTwoPageTiff(int size)
	{
		ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
		using Bitmap first = new(size, size, PixelFormat.Format32bppArgb);
		using Bitmap second = new(size, size, PixelFormat.Format32bppArgb);
		first.SetPixel(0, 0, Color.Red);
		second.SetPixel(0, 0, Color.Blue);
		using MemoryStream stream = new();
		using (EncoderParameters start = new(1))
		{
			start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			first.Save(stream, codec, start);
		}

		using (EncoderParameters next = new(1))
		{
			next.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			first.SaveAdd(second, next);
		}

		using (EncoderParameters flush = new(1))
		{
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			first.SaveAdd(flush);
		}

		return stream.ToArray();
	}

	[Fact]
	public void SelectActiveFrameOfALockedBitmapThrowsWithoutDecoding()
	{
		// One 4000 x 4000 32 bpp page is 64 MB: a decode allocates far more than the bound below.
		using MemoryStream stream = new(CreateTwoPageTiff(4000));
		using Image image = Image.FromStream(stream);
		using Bitmap bitmap = (Bitmap)image;
		FrameDimension page = FrameDimension.Page;
		Assert.Equal(2, bitmap.GetFrameCount(page));
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			Assert.Throws<InvalidOperationException>(() => bitmap.SelectActiveFrame(page, 1));
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			Assert.True(allocated < (1 << 20), $"The rejected selection allocated {allocated} bytes.");
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		Assert.Equal(0, bitmap.SelectActiveFrame(page, 1));
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(0, bitmap.SelectActiveFrame(page, 0));
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void SelectActiveFrameBackAndForthDoesNotAccumulateTheDecoderLimit()
	{
		// 64 MB per page: 300 decodes are 18 GB, far more than the 2 GiB the decoder allows for one image.
		using MemoryStream stream = new(CreateTwoPageTiff(4000));
		using Image image = Image.FromStream(stream);
		FrameDimension page = FrameDimension.Page;
		for (int i = 0; i < 300; i++)
		{
			image.SelectActiveFrame(page, (i + 1) % 2);
		}

		using Bitmap bitmap = (Bitmap)image;
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		bitmap.SelectActiveFrame(page, 1);
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
	}
}
