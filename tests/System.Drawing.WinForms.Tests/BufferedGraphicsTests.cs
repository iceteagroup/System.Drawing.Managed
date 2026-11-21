// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class BufferedGraphicsTests
{
	[Fact]
	public void BufferDrawsInTargetCoordinatesAndRendersAtTheTargetRectangle()
	{
		using Bitmap target = new(60, 40, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.Blue);
		using BufferedGraphicsContext context = new();
		using (BufferedGraphics buffer = context.Allocate(g, new Rectangle(10, 5, 30, 20)))
		{
			buffer.Graphics.FillRectangle(Brushes.Red, 10, 5, 10, 10);
			buffer.Graphics.FillRectangle(Brushes.Lime, 0, 0, 60, 4);

			// Nothing reaches the target before Render.
			Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(12, 7).ToArgb());
			buffer.Render();
		}

		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(10, 5).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(19, 14).ToArgb());

		// The rest of the buffer was never drawn and lands opaque black (GDI+ golden
		// misc/buffered-graphics-render-sourcecopy); outside the rectangle the target is unchanged.
		Assert.Equal(Color.Black.ToArgb(), target.GetPixel(25, 20).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(9, 5).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(40, 5).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(20, 2).ToArgb());
	}

	[Fact]
	public void RenderCopiesPremultipliedColorsOpaqueLikeBitBlt()
	{
		using Bitmap target = new(20, 20, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.Yellow);

		// The target's own state does not apply: world transform, page unit, clip, compositing mode (GDI+ golden
		// misc/buffered-graphics-render-target-transform).
		g.TranslateTransform(7, 3);
		g.PageUnit = GraphicsUnit.Millimeter;
		g.SetClip(new RectangleF(0, 0, 1, 1));
		using BufferedGraphicsContext context = new();
		using BufferedGraphics buffer = context.Allocate(g, new Rectangle(0, 0, 20, 20));
		using (SolidBrush translucent = new(Color.FromArgb(128, 0, 0, 255)))
		{
			buffer.Graphics.FillRectangle(translucent, 0, 0, 10, 20);
		}

		buffer.Render(g);
		// Premultiplied colors made opaque: half-transparent blue becomes opaque half blue, the rest black.
		Color left = target.GetPixel(2, 2);
		Assert.Equal(255, left.A);
		Assert.Equal(0, left.R);
		Assert.Equal(0, left.G);
		Assert.InRange(left.B, 126, 130);
		Assert.Equal(Color.Black.ToArgb(), target.GetPixel(15, 2).ToArgb());
		Assert.Equal(GraphicsUnit.Millimeter, g.PageUnit);
		Assert.Equal(CompositingMode.SourceOver, g.CompositingMode);
		Assert.Equal(7F, g.Transform.OffsetX);
	}

	// GDI+ golden misc/buffered-graphics-context: the infinite clip in world coordinates of the buffer's translation.
	[Fact]
	public void BufferClipBoundsAreTheInfiniteClipInWorldCoordinates()
	{
		using Bitmap target = new(60, 40);
		using Graphics g = Graphics.FromImage(target);
		using BufferedGraphicsContext context = new();
		using BufferedGraphics buffer = context.Allocate(g, new Rectangle(7, 9, 30, 20));
		Assert.Equal(new RectangleF(-4194297, -4194295, 8388608, 8388608), buffer.Graphics.ClipBounds);
	}

	[Fact]
	public void BufferIsReusedClearedAndKeptWithinTheMaximum()
	{
		using Bitmap target = new(100, 100);
		using Graphics g = Graphics.FromImage(target);
		using BufferedGraphicsContext context = new();
		Assert.Equal(new Size(225, 96), context.MaximumBuffer);

		Bitmap first;
		using (BufferedGraphics a = context.Allocate(g, new Rectangle(0, 0, 50, 40)))
		{
			first = Kept(context)!;
			Assert.NotNull(first);
			a.Graphics.Clear(Color.Red);
		}

		using (BufferedGraphics b = context.Allocate(g, new Rectangle(5, 5, 40, 30)))
		{
			// The same buffer, cleared.
			Assert.Same(first, Kept(context));
			b.Render();
			Assert.Equal(Color.Black.ToArgb(), target.GetPixel(10, 10).ToArgb());

			// In use: another allocation gets a temporary buffer.
			using BufferedGraphics c = context.Allocate(g, new Rectangle(0, 0, 10, 10));
			Assert.Same(first, Kept(context));
			Assert.NotSame(first, Buffer(c));
		}

		// Larger than the maximum: a temporary buffer.
		using (BufferedGraphics d = context.Allocate(g, new Rectangle(0, 0, 300, 50)))
		{
			Assert.Same(first, Kept(context));
			Assert.Equal(300, Buffer(d)!.Width);
		}

		// Larger than the kept buffer but within the maximum: the kept buffer grows.
		using (BufferedGraphics e = context.Allocate(g, new Rectangle(0, 0, 60, 30)))
		{
			Assert.NotSame(first, Kept(context));
			Assert.Equal(new Size(60, 40), Kept(context)!.Size);
		}

		context.Invalidate();
		Assert.Null(Kept(context));
	}

	[Fact]
	public void DisposeAndInvalidateWhileInUse()
	{
		using Bitmap target = new(30, 30);
		using Graphics g = Graphics.FromImage(target);
		BufferedGraphicsContext context = new();
		BufferedGraphics buffer = context.Allocate(g, new Rectangle(0, 0, 30, 30));
		context.Invalidate();
		buffer.Graphics.FillRectangle(Brushes.Red, 0, 0, 5, 5);
		buffer.Render();
		buffer.Dispose();
		Assert.Throws<ObjectDisposedException>(() => buffer.Graphics);
		buffer.Render();
		buffer.Dispose();
		Assert.Null(Kept(context));
		context.Dispose();
		Assert.Throws<ObjectDisposedException>(() => context.Allocate(g, new Rectangle(0, 0, 5, 5)));
	}

	[Fact]
	public void MaximumBufferRejectsEmptySizes()
	{
		using BufferedGraphicsContext context = new();
		Assert.Throws<ArgumentException>(() => context.MaximumBuffer = new Size(0, 10));
		Assert.Throws<ArgumentException>(() => context.MaximumBuffer = new Size(10, -1));
		context.MaximumBuffer = new Size(10, 10);
		Assert.Equal(new Size(10, 10), context.MaximumBuffer);
	}

	[Fact]
	public void DeviceContextOverloadsAreWindowsOnly()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		using Bitmap target = new(10, 10);
		using Graphics g = Graphics.FromImage(target);
		using BufferedGraphicsContext context = new();
		Assert.Throws<PlatformNotSupportedException>(() => context.Allocate(new IntPtr(1), new Rectangle(0, 0, 5, 5)));
		using BufferedGraphics buffer = context.Allocate(g, new Rectangle(0, 0, 5, 5));
		Assert.Throws<PlatformNotSupportedException>(() => buffer.Render(new IntPtr(1)));
	}

	[Fact]
	public void CurrentIsOneContextSharedByThreads()
	{
		Assert.Same(BufferedGraphicsManager.Current, BufferedGraphicsManager.Current);
		var errors = new List<Exception>();
		Thread[] threads = new Thread[8];
		for (int t = 0; t < threads.Length; t++)
		{
			int seed = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					for (int i = 0; i < 50; i++)
					{
						using Bitmap target = new(40, 30, PixelFormat.Format32bppArgb);
						using Graphics g = Graphics.FromImage(target);
						using (BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(g, new Rectangle(0, 0, 40, 30)))
						{
							Color color = Color.FromArgb(255, seed * 30, i, 0);
							buffer.Graphics.Clear(color);
							buffer.Render();
							Assert.Equal(color.ToArgb(), target.GetPixel(20, 15).ToArgb());
						}
					}
				}
				catch (Exception ex)
				{
					lock (errors)
					{
						errors.Add(ex);
					}
				}
			});
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Empty(errors);
	}

	private static Bitmap? Kept(BufferedGraphicsContext context)
		=> (Bitmap?)typeof(BufferedGraphicsContext).GetField("buffer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(context);

	private static Bitmap? Buffer(BufferedGraphics buffer)
		=> (Bitmap?)typeof(BufferedGraphics).GetField("buffer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(buffer);
}
