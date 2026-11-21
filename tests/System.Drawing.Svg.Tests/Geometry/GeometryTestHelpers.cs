// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Svg.Tests.Geometry;

/// <summary>Assertions and helpers shared by the geometry tests.</summary>
internal static class GeometryTestHelpers
{
	public static void Near(Vector2 expected, Vector2 actual, float tolerance = 1e-4f)
	{
		Assert.True(
			Vector2.Distance(expected, actual) <= tolerance,
			$"Expected {expected} but got {actual} (tolerance {tolerance}).");
	}

	public static void Near(float expected, float actual, float tolerance = 1e-4f)
	{
		Assert.True(Math.Abs(expected - actual) <= tolerance, $"Expected {expected} but got {actual} (tolerance {tolerance}).");
	}

	public static void AngleNear(double expected, float actual, double tolerance = 1e-4)
	{
		double diff = Math.IEEERemainder(actual - expected, 2 * Math.PI);
		Assert.True(Math.Abs(diff) <= tolerance, $"Expected angle {expected} but got {actual}.");
	}

	public static SvgPath Parse(string data)
	{
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.Null(error);
		return path;
	}

	/// <summary>Asserts that two paths have the same commands and (nearly) the same points.</summary>
	public static void SamePath(SvgPath expected, SvgPath actual, float tolerance = 1e-4f)
	{
		Assert.Equal(expected.Commands, actual.Commands);
		Assert.Equal(expected.Points.Count, actual.Points.Count);
		for (int i = 0; i < expected.Points.Count; i++)
		{
			Near(expected.Points[i], actual.Points[i], tolerance);
		}
	}

	/// <summary>Evaluates every cubic of a path at <paramref name="samples"/> parameters.</summary>
	public static IEnumerable<Vector2> SampleCubics(SvgPath path, int samples = 32)
	{
		Vector2 current = Vector2.Zero;
		int pi = 0;
		foreach (SvgPathCommand command in path.Commands)
		{
			switch (command)
			{
				case SvgPathCommand.MoveTo:
				case SvgPathCommand.LineTo:
					current = path.Points[pi++];
					break;
				case SvgPathCommand.CubicTo:
					Vector2 c1 = path.Points[pi], c2 = path.Points[pi + 1], p = path.Points[pi + 2];
					pi += 3;
					for (int i = 0; i <= samples; i++)
					{
						double t = (double)i / samples, u = 1 - t;
						yield return new Vector2(
							(float)((u * u * u * current.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * p.X)),
							(float)((u * u * u * current.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * p.Y)));
					}

					current = p;
					break;
			}
		}
	}
}
