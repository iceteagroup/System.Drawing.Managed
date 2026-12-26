// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The splines of a frame: curves through control points, whose color and thickness vary along them, such as hairs
/// (ISO/IEC 18181-1, K.4).
/// </summary>
internal sealed unsafe class JxlSplines
{
	private const int QuantizationContext = 0;
	private const int StartContext = 1;
	private const int CountContext = 2;
	private const int PointCountContext = 3;
	private const int PointContext = 4;
	private const int CoefficientContext = 5;
	private const int Contexts = 6;

	private const int CoefficientCount = 32;
	private const int SigmaIndex = 3;
	private const int PointsPerSegment = 16;
	private const int BandHeight = 32;
	private const long PositionLimit = 1 << 23;
	private const long DeltaLimit = 1 << 30;

	private static readonly float[] Weights = { 0.0042f, 0.075f, 0.07f, 0.3333f };

	private readonly List<Spline> splines = new();
	private float inverseQuantization;

	private JxlSplines()
	{
	}

	/// <summary>Reads the splines of a frame.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="header">The frame header.</param>
	/// <returns>The splines.</returns>
	public static JxlSplines Read(JxlBitReader reader, JxlFrameHeader header)
	{
		JxlSplines result = new();
		JxlSymbolReader symbols = new(JxlEntropyCode.Read(reader, Contexts), reader);
		long maxPoints = Math.Min(1 << 20, (long)header.Width * header.Height / 2);
		long count = symbols.ReadUint(CountContext) + 1L;
		if (count > maxPoints)
		{
			throw new InvalidDataException("A JPEG XL frame has too many splines.");
		}

		long x = 0;
		long y = 0;
		(int X, int Y)[] starts = new (int, int)[count];
		for (int i = 0; i < starts.Length; i++)
		{
			uint dx = symbols.ReadUint(StartContext);
			uint dy = symbols.ReadUint(StartContext);
			x = i == 0 ? dx : x + JxlSymbolReader.UnpackSigned(dx);
			y = i == 0 ? dy : y + JxlSymbolReader.UnpackSigned(dy);
			starts[i] = CheckPosition(x, y);
		}

		int quantization = JxlSymbolReader.UnpackSigned(symbols.ReadUint(QuantizationContext));
		result.inverseQuantization = quantization >= 0 ? 1f / (1f + (0.125f * quantization)) : 1f - (0.125f * quantization);
		long points = count;
		foreach ((int X, int Y) start in starts)
		{
			long pointCount = symbols.ReadUint(PointCountContext);
			points += pointCount;
			if (points > maxPoints)
			{
				throw new InvalidDataException("The splines of a JPEG XL frame have too many points.");
			}

			result.splines.Add(ReadSpline(symbols, start, (int)pointCount));
			reader.CheckEnd();
		}

		symbols.CheckFinalState();
		return result;
	}

	/// <summary>Draws the splines.</summary>
	/// <param name="planes">The color planes: X, Y and B.</param>
	/// <param name="header">The frame header.</param>
	/// <param name="yToX">The share of Y in X.</param>
	/// <param name="yToB">The share of Y in B.</param>
	public void Draw(JxlPlane[] planes, JxlFrameHeader header, float yToX, float yToB)
	{
		long area = 0;
		long areaLimit = Math.Min((8L * header.UpsampledWidth * header.UpsampledHeight) + (1 << 25), 1 << 30);
		foreach (Spline spline in this.splines)
		{
			this.Dequantize(spline, yToX, yToB, areaLimit, ref area);
		}

		int width = planes[0].Width;
		int height = planes[0].Height;
		List<Segment> segments = new();
		foreach (Spline spline in this.splines)
		{
			AddSegments(spline, height, segments);
		}

		if (segments.Count == 0)
		{
			return;
		}

		Segment[] all = segments.ToArray();
		int bands = (height + BandHeight - 1) / BandHeight;
		ParallelRows.For(0, bands, (long)width * BandHeight, band =>
		{
			int top = band * BandHeight;
			int bottom = Math.Min(height, top + BandHeight);
			fixed (float* x = planes[0].Samples, y = planes[1].Samples, b = planes[2].Samples)
			{
				float** rows = stackalloc float*[3];
				foreach (Segment segment in all)
				{
					for (int row = Math.Max(top, segment.Top); row < Math.Min(bottom, segment.Bottom); row++)
					{
						rows[0] = x + planes[0].Start(row);
						rows[1] = y + planes[1].Start(row);
						rows[2] = b + planes[2].Start(row);
						DrawRow(segment, row, width, rows);
					}
				}
			}
		});
	}

	private static (int X, int Y) CheckPosition(long x, long y) => Math.Abs(x) < PositionLimit && Math.Abs(y) < PositionLimit
		? ((int)x, (int)y)
		: throw new InvalidDataException("A JPEG XL spline is outside the image.");

	private static Spline ReadSpline(JxlSymbolReader symbols, (int X, int Y) start, int pointCount)
	{
		Spline spline = new(pointCount + 1);
		(long x, long y) = start;
		long deltaX = 0;
		long deltaY = 0;
		spline.Points[0] = (start.X, start.Y);
		for (int i = 1; i <= pointCount; i++)
		{
			long changeX = JxlSymbolReader.UnpackSigned(symbols.ReadUint(PointContext));
			long changeY = JxlSymbolReader.UnpackSigned(symbols.ReadUint(PointContext));
			if (Math.Abs(changeX) >= DeltaLimit || Math.Abs(changeY) >= DeltaLimit)
			{
				throw new InvalidDataException("A JPEG XL spline is outside the image.");
			}

			deltaX += changeX;
			deltaY += changeY;
			CheckPosition(deltaX, deltaY);
			if (deltaX == 0 && deltaY == 0)
			{
				throw new InvalidDataException("A JPEG XL spline has the same point twice in a row.");
			}

			spline.Length += Math.Abs(deltaX) + Math.Abs(deltaY);
			x += deltaX;
			y += deltaY;
			spline.Points[i] = CheckPosition(x, y);
		}

		foreach (float[] coefficients in spline.Coefficients)
		{
			for (int i = 0; i < CoefficientCount; i++)
			{
				coefficients[i] = JxlSymbolReader.UnpackSigned(symbols.ReadUint(CoefficientContext));
			}
		}

		return spline;
	}

	/// <summary>Returns the points of a curve through the control points, 16 for each pair of them.</summary>
	private static List<(float X, float Y)> Interpolate((float X, float Y)[] points)
	{
		List<(float X, float Y)> result = new();
		if (points.Length == 1)
		{
			result.Add(points[0]);
			return result;
		}

		int last = points.Length - 1;
		(float X, float Y)[] extended = new (float, float)[points.Length + 2];
		points.CopyTo(extended, 1);
		extended[0] = Along(points[1], points[0], 2);
		extended[last + 2] = Along(points[last - 1], points[last], 2);
		Span<float> distance = stackalloc float[3];
		Span<float> knots = stackalloc float[4];
		Span<(float X, float Y)> first = stackalloc (float, float)[3];
		Span<(float X, float Y)> second = stackalloc (float, float)[2];
		knots[0] = 0;
		for (int start = 0; start < last; start++)
		{
			ReadOnlySpan<(float X, float Y)> p = extended.AsSpan(start, 4);
			result.Add(p[1]);
			for (int k = 0; k < 3; k++)
			{
				distance[k] = MathF.Sqrt(Distance(p[k], p[k + 1]));
				knots[k + 1] = knots[k] + distance[k];
			}

			for (int i = 1; i < PointsPerSegment; i++)
			{
				float t = distance[0] + ((float)i / PointsPerSegment * distance[1]);
				for (int k = 0; k < 3; k++)
				{
					first[k] = Along(p[k], p[k + 1], (t - knots[k]) / distance[k]);
				}

				for (int k = 0; k < 2; k++)
				{
					second[k] = Along(first[k], first[k + 1], (t - knots[k]) / (distance[k] + distance[k + 1]));
				}

				result.Add(Along(second[0], second[1], (t - knots[1]) / distance[1]));
			}
		}

		result.Add(points[last]);
		return result;
	}

	private static (float X, float Y) Along((float X, float Y) from, (float X, float Y) to, float position) =>
		(from.X + (position * (to.X - from.X)), from.Y + (position * (to.Y - from.Y)));

	private static float Distance((float X, float Y) a, (float X, float Y) b)
	{
		float x = b.X - a.X;
		float y = b.Y - a.Y;
		return MathF.Sqrt((x * x) + (y * y));
	}

	/// <summary>Returns points at a distance of 1 along a curve, and the distance the last one stands for.</summary>
	private static List<(float X, float Y)> Resample(List<(float X, float Y)> points, out float lastDistance)
	{
		List<(float X, float Y)> result = new() { points[0] };
		(float X, float Y) current = points[0];
		int next = 0;
		while (true)
		{
			(float X, float Y) previous = current;
			float travelled = 0;
			while (true)
			{
				if (next == points.Count)
				{
					result.Add(previous);
					lastDistance = travelled;
					return result;
				}

				float step = Distance(previous, points[next]);
				if (travelled + step >= 1f)
				{
					current = Along(previous, points[next], (1f - travelled) / step);
					result.Add(current);
					break;
				}

				travelled += step;
				previous = points[next++];
			}
		}
	}

	private static float Evaluate(float[] coefficients, float position)
	{
		double sum = 0;
		for (int i = 0; i < CoefficientCount; i++)
		{
			if (coefficients[i] != 0)
			{
				sum += coefficients[i] * Math.Cos(Math.PI / CoefficientCount * i * (position + 0.5));
			}
		}

		return (float)(Math.Sqrt(2) * sum);
	}

	private static void AddSegments(Spline spline, int height, List<Segment> segments)
	{
		List<(float X, float Y)> points = Resample(Interpolate(Array.ConvertAll(spline.Points, p => ((float)p.X, (float)p.Y))), out float lastDistance);
		float length = points.Count - 2 + lastDistance;
		if (length <= 0)
		{
			return;
		}

		for (int i = 0; i < points.Count; i++)
		{
			float intensity = i == points.Count - 1 ? lastDistance : 1f;
			float position = Math.Min(1f, i / length) * (CoefficientCount - 1);
			float sigma = Evaluate(spline.Coefficients[SigmaIndex], position);
			float inverseSigma = 1f / sigma;
			if (sigma == 0 || float.IsNaN(sigma) || float.IsInfinity(sigma) || float.IsInfinity(inverseSigma))
			{
				continue;
			}

			float x = Evaluate(spline.Coefficients[0], position);
			float y = Evaluate(spline.Coefficients[1], position);
			float b = Evaluate(spline.Coefficients[2], position);
			float maxColor = Math.Max(0.01f, intensity * Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(b))));
			double radius = Math.Sqrt(-2.0 * sigma * sigma * ((Math.Log(0.1) * 5) - Math.Log(maxColor)));
			double top = Math.Round(points[i].Y - radius, MidpointRounding.AwayFromZero);
			double bottom = Math.Round(points[i].Y + radius, MidpointRounding.AwayFromZero) + 1;
			double left = Math.Round(points[i].X - radius, MidpointRounding.AwayFromZero);
			double right = Math.Round(points[i].X + radius, MidpointRounding.AwayFromZero) + 1;
			if (!(bottom > 0) || !(top < height) || !(right > 0) || double.IsInfinity(radius))
			{
				continue;
			}

			segments.Add(new Segment
			{
				X = points[i].X,
				Y = points[i].Y,
				Top = (int)Math.Max(0, top),
				Bottom = (int)Math.Min(height, bottom),
				Left = (int)Math.Max(0, Math.Min(int.MaxValue, left)),
				Right = (int)Math.Min(int.MaxValue, right),
				InverseSigma = inverseSigma,
				Intensity = 0.25f * sigma * intensity,
				ColorX = x,
				ColorY = y,
				ColorB = b,
			});
		}
	}

	private static void DrawRow(in Segment segment, int y, int width, float** rows)
	{
		int right = Math.Min(width, segment.Right);
		int lanes = Vector<float>.Count;
		float* ramp = stackalloc float[lanes];
		for (int i = 0; i < lanes; i++)
		{
			ramp[i] = i;
		}

		Vector<float> offsets = JxlPlane.Load(ramp);
		float distanceY = y - segment.Y;
		Vector<float> squaredY = new(distanceY * distanceY);
		for (int x = segment.Left; x < right; x += lanes)
		{
			Vector<float> distanceX = new Vector<float>(x) + offsets - new Vector<float>(segment.X);
			Vector<float> distance = Vector.SquareRoot((distanceX * distanceX) + squaredY) * 0.5f;
			Vector<float> edge = new(0.353553391f);
			Vector<float> factor = ErrorFunction((distance + edge) * segment.InverseSigma) - ErrorFunction((distance - edge) * segment.InverseSigma);
			Vector<float> intensity = factor * factor * segment.Intensity;
			if (x + lanes <= right)
			{
				JxlPlane.Store(rows[0] + x, JxlPlane.Load(rows[0] + x) + (intensity * segment.ColorX));
				JxlPlane.Store(rows[1] + x, JxlPlane.Load(rows[1] + x) + (intensity * segment.ColorY));
				JxlPlane.Store(rows[2] + x, JxlPlane.Load(rows[2] + x) + (intensity * segment.ColorB));
				continue;
			}

			for (int i = 0; x + i < right; i++)
			{
				rows[0][x + i] += intensity[i] * segment.ColorX;
				rows[1][x + i] += intensity[i] * segment.ColorY;
				rows[2][x + i] += intensity[i] * segment.ColorB;
			}
		}
	}

	/// <summary>Approximates the error function.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<float> ErrorFunction(Vector<float> x)
	{
		Vector<float> size = Vector.Abs(x);
		Vector<float> divisor = (size * 7.77394369e-02f) + new Vector<float>(2.05260015e-04f);
		divisor = (divisor * size) + new Vector<float>(2.32120216e-01f);
		divisor = (divisor * size) + new Vector<float>(2.77820801e-01f);
		divisor = (divisor * size) + Vector<float>.One;
		divisor *= divisor;
		Vector<float> inverse = Vector<float>.One / divisor;
		Vector<float> result = Vector<float>.One - (inverse * inverse);
		return Vector.ConditionalSelect(Vector.LessThanOrEqual(x, Vector<float>.Zero), -result, result);
	}

	private void Dequantize(Spline spline, float yToX, float yToB, long areaLimit, ref long area)
	{
		double x = 0;
		double y = 0;
		double b = 0;
		double sigmas = 0;
		for (int i = 0; i < CoefficientCount; i++)
		{
			x += Math.Ceiling(this.inverseQuantization * Math.Abs(spline.Coefficients[0][i]));
			y += Math.Ceiling(this.inverseQuantization * Math.Abs(spline.Coefficients[1][i]));
			b += Math.Ceiling(this.inverseQuantization * Math.Abs(spline.Coefficients[2][i]));
			double sigma = Math.Max(1, Math.Ceiling(this.inverseQuantization * Math.Abs(spline.Coefficients[SigmaIndex][i])));
			sigmas += sigma * sigma;
		}

		x += Math.Ceiling(Math.Abs(yToX)) * y;
		b += Math.Ceiling(Math.Abs(yToB)) * y;
		double logColor = Math.Max(1, Math.Ceiling(Math.Log(1 + Math.Max(x, Math.Max(y, b)), 2)));
		double estimate = sigmas * logColor * spline.Length;
		if (!(estimate + area <= areaLimit))
		{
			throw new InvalidDataException("The splines of a JPEG XL frame are too large.");
		}

		area += (long)estimate;
		for (int c = 0; c < spline.Coefficients.Length; c++)
		{
			float[] coefficients = spline.Coefficients[c];
			for (int i = 0; i < CoefficientCount; i++)
			{
				coefficients[i] *= (i == 0 ? 0.70710678f : 1f) * Weights[c] * this.inverseQuantization;
			}
		}

		for (int i = 0; i < CoefficientCount; i++)
		{
			spline.Coefficients[0][i] += yToX * spline.Coefficients[1][i];
			spline.Coefficients[2][i] += yToB * spline.Coefficients[1][i];
		}
	}

	private struct Segment
	{
		public float X;
		public float Y;
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
		public float InverseSigma;
		public float Intensity;
		public float ColorX;
		public float ColorY;
		public float ColorB;
	}

	/// <summary>A curve, with the cosine coefficients of X, Y, B and the thickness along it.</summary>
	private sealed class Spline
	{
		public Spline(int points) => this.Points = new (int, int)[points];

		public (int X, int Y)[] Points { get; }

		public long Length { get; set; }

		public float[][] Coefficients { get; } = { new float[CoefficientCount], new float[CoefficientCount], new float[CoefficientCount], new float[CoefficientCount] };
	}
}
