// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class DrawImageAbortTests
{
	public static TheoryData<int> Overloads()
	{
		TheoryData<int> data = new();
		for (int i = 0; i < 8; i++)
		{
			data.Add(i);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Overloads))]
	public void FalseDrawsAndTrueThrows(int overload)
	{
		var calls = new List<IntPtr>();
		int[] drawn = Draw(overload, data => { calls.Add(data); return false; });
		Assert.Single(calls);
		Assert.Equal(ExpectedData(overload), calls[0]);
		Assert.Equal(Color.Red.ToArgb(), drawn[(10 * 20) + 10]);

		// GDI+ golden drawimage/abort-callback-true: an abort throws ExternalException and draws nothing.
		calls.Clear();
		using (Bitmap target = new(20, 20, PixelFormat.Format32bppArgb))
		{
			Assert.Throws<ExternalException>(() => Draw(overload, data => { calls.Add(data); return true; }, target));
			Assert.Single(calls);
			Assert.All(RoundedRectangleTests.Pixels(target), p => Assert.Equal(Color.White.ToArgb(), p));
		}

		// A null callback draws like the overload without one.
		Assert.Equal(drawn, Draw(overload, null));
	}

	[Fact]
	public void InvalidArgumentsThrowBeforeTheCallback()
	{
		using Bitmap image = new(4, 4);
		using Bitmap target = new(4, 4);
		using Graphics g = Graphics.FromImage(target);
		bool called = false;
		Graphics.DrawImageAbort callback = _ => called = true;
		Assert.Throws<ArgumentNullException>(() => g.DrawImage(null!, new Rectangle(0, 0, 4, 4), 0, 0, 4, 4, GraphicsUnit.Pixel, null, callback));
		Assert.Throws<ArgumentException>(() => g.DrawImage(image, new PointF[2], new RectangleF(0, 0, 4, 4), GraphicsUnit.Pixel, null, callback));
		Assert.Throws<ArgumentNullException>(() => g.DrawImage(image, (Point[])null!, new Rectangle(0, 0, 4, 4), GraphicsUnit.Pixel, null, callback));
		Assert.False(called);
	}

	private static IntPtr ExpectedData(int overload) => overload switch
	{
		1 or 3 => 42,
		5 or 7 => 4242,
		_ => IntPtr.Zero,
	};

	private static int[] Draw(int overload, Graphics.DrawImageAbort? callback)
	{
		using Bitmap target = new(20, 20, PixelFormat.Format32bppArgb);
		Draw(overload, callback, target);
		return RoundedRectangleTests.Pixels(target);
	}

	private static void Draw(int overload, Graphics.DrawImageAbort? callback, Bitmap target)
	{
		using Bitmap image = new(10, 10, PixelFormat.Format32bppArgb);
		using (Graphics ig = Graphics.FromImage(image))
		{
			ig.Clear(Color.Red);
		}

		using Graphics g = Graphics.FromImage(target);
		g.Clear(Color.White);
		PointF[] pointsF = [new(5, 5), new(15, 5), new(5, 15)];
		Point[] points = [new(5, 5), new(15, 5), new(5, 15)];
		var dest = new Rectangle(5, 5, 10, 10);
		switch (overload)
		{
			case 0: g.DrawImage(image, pointsF, new RectangleF(0, 0, 10, 10), GraphicsUnit.Pixel, null, callback); break;
			case 1: g.DrawImage(image, pointsF, new RectangleF(0, 0, 10, 10), GraphicsUnit.Pixel, null, callback, 42); break;
			case 2: g.DrawImage(image, points, new Rectangle(0, 0, 10, 10), GraphicsUnit.Pixel, null, callback); break;
			case 3: g.DrawImage(image, points, new Rectangle(0, 0, 10, 10), GraphicsUnit.Pixel, null, callback, 42); break;
			case 4: g.DrawImage(image, dest, 0F, 0F, 10F, 10F, GraphicsUnit.Pixel, null, callback); break;
			case 5: g.DrawImage(image, dest, 0F, 0F, 10F, 10F, GraphicsUnit.Pixel, null, callback, 4242); break;
			case 6: g.DrawImage(image, dest, 0, 0, 10, 10, GraphicsUnit.Pixel, null, callback); break;
			default: g.DrawImage(image, dest, 0, 0, 10, 10, GraphicsUnit.Pixel, new ImageAttributes(), callback, 4242); break;
		}
	}
}
