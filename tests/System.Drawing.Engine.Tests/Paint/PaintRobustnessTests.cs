// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Paint;

/// <summary>
/// Randomized robustness (fixed seed): brushes built from extreme or degenerate values either throw the documented
/// GDI+ exception when they are created, or render spans without throwing.
/// </summary>
public class PaintRobustnessTests
{
	private static readonly float[] Specials = [0, -0f, 1, -1, 0.5f, 1e-7f, -1e-7f, 1e7f, -1e7f, 3e38f, -3e38f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.Epsilon];

	private static float Value(Random random)
		=> random.Next(4) == 0 ? Specials[random.Next(Specials.Length)] : (float)((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-3, 6)));

	private static Matrix3x2 RandomMatrix(Random random)
		=> random.Next(3) == 0 ? Matrix3x2.Identity : new Matrix3x2(Value(random), Value(random), Value(random), Value(random), Value(random), Value(random));

	private static void Render(IPaintSource paint, Random random)
	{
		uint[] span = new uint[random.Next(1, 300)];
		for (int i = 0; i < 4; i++)
		{
			int x = random.Next(4) == 0 ? (random.Next(2) == 0 ? int.MinValue / 2 : int.MaxValue / 2) : random.Next(-5000, 5000);
			paint.GetSpan(x, random.Next(-5000, 5000), span);
		}
	}

	private static bool Expected(Exception e) => e is ArgumentException or OutOfMemoryException;

	[Fact]
	public void RandomGradientsNeverThrowWhileRendering()
	{
		Random random = new(20261114);
		for (int iteration = 0; iteration < 3000; iteration++)
		{
			IPaintSource paint;
			try
			{
				paint = random.Next(3) switch
				{
					0 => CreateLinear(random),
					1 => CreatePath(random),
					_ => CreateTexture(random),
				};
			}
			catch (Exception e) when (Expected(e))
			{
				continue;
			}

			Render(paint, random);
		}
	}

	private static IPaintSource CreateLinear(Random random)
	{
		LinearGradientDescription d = random.Next(3) switch
		{
			0 => LinearGradientDescription.FromPoints(new PointF(Value(random), Value(random)), new PointF(Value(random), Value(random)), (uint)random.Next(), (uint)random.Next()),
			1 => LinearGradientDescription.FromRectangle(new RectangleF(Value(random), Value(random), Value(random), Value(random)), (uint)random.Next(), (uint)random.Next(), (PaintLinearGradientMode)random.Next(-1, 5)),
			_ => LinearGradientDescription.FromAngle(new RectangleF(Value(random), Value(random), Value(random), Value(random)), (uint)random.Next(), (uint)random.Next(), Value(random), random.Next(2) == 0),
		};
		if (random.Next(3) == 0)
		{
			d.Blend = random.Next(2) == 0 ? GradientBlend.SigmaBell((float)random.NextDouble(), (float)random.NextDouble()) : GradientBlend.Triangular(Value(random), Value(random));
		}

		if (random.Next(4) == 0)
		{
			d.InterpolationColors = new GradientColorBlend([(uint)random.Next(), (uint)random.Next(), (uint)random.Next()], [0, Value(random), 1]);
		}

		d.GammaCorrection = random.Next(2) == 0;
		d.WrapMode = (PaintWrapMode)random.Next(4);
		d.Transform = RandomMatrix(random);
		return d.CreatePaint(RandomMatrix(random), random.Next(2) * 0.5f);
	}

	private static IPaintSource CreatePath(Random random)
	{
		PointF[] points = new PointF[random.Next(0, 9)];
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = new PointF(Value(random), Value(random));
		}

		PathGradientDescription d = new(points)
		{
			CenterColor = (uint)random.Next(),
			GammaCorrection = random.Next(2) == 0,
		};
		if (random.Next(2) == 0)
		{
			d.CenterPoint = new PointF(Value(random), Value(random));
		}

		d.SurroundColors = Enumerable.Range(0, random.Next(1, points.Length + 1)).Select(_ => (uint)random.Next()).ToArray();
		d.FocusScales = new PointF(Value(random), Value(random));
		if (random.Next(3) == 0)
		{
			d.Blend = GradientBlend.Triangular((float)random.NextDouble(), (float)random.NextDouble());
		}

		if (random.Next(4) == 0)
		{
			d.InterpolationColors = new GradientColorBlend([(uint)random.Next(), (uint)random.Next()], [0, 1]);
		}

		d.WrapMode = (PaintWrapMode)random.Next(5);
		d.Transform = RandomMatrix(random);
		return d.CreatePaint(RandomMatrix(random), random.Next(2) * 0.5f);
	}

	private static IPaintSource CreateTexture(Random random)
	{
		PixelBuffer image = new(random.Next(1, 9), random.Next(1, 9), random.Next(2) == 0 ? PixelLayout.Format32bppPArgb : PixelLayout.Format32bppArgb);
		random.NextBytes(image.Span);
		Rectangle? rect = random.Next(2) == 0 ? null : new Rectangle(random.Next(-1, 4), random.Next(-1, 4), random.Next(0, 9), random.Next(0, 9));
		TextureDescription d = new(image, rect)
		{
			WrapMode = (PaintWrapMode)random.Next(5),
		};
		d.Transform = RandomMatrix(random);
		return d.CreatePaint(RandomMatrix(random), random.Next(2) * 0.5f, (PaintInterpolationMode)random.Next(0, 8));
	}
}
