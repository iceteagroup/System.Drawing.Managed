// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// A plane seen from any direction: maps the modules of a code to the picture.
/// </summary>
internal sealed class Perspective
{
	private readonly double[] m;

	private Perspective(double[] m) => this.m = m;

	/// <summary>Returns the mapping of four points, or <see langword="null"/> when three of them are on a line.</summary>
	/// <param name="from">Four points of the code, in modules.</param>
	/// <param name="to">Their places in the picture.</param>
	/// <returns>The mapping.</returns>
	public static Perspective? Create(ReadOnlySpan<Vector2> from, ReadOnlySpan<Vector2> to)
	{
		// x' = (ax + by + c) / (gx + hy + 1) and y' = (dx + ey + f) / (gx + hy + 1): eight linear equations, by elimination.
		double[,] e = new double[8, 9];
		for (int i = 0; i < 4; i++)
		{
			double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
			(e[i, 0], e[i, 1], e[i, 2], e[i, 6], e[i, 7], e[i, 8]) = (x, y, 1, -x * u, -y * u, u);
			(e[i + 4, 3], e[i + 4, 4], e[i + 4, 5], e[i + 4, 6], e[i + 4, 7], e[i + 4, 8]) = (x, y, 1, -x * v, -y * v, v);
		}

		for (int column = 0; column < 8; column++)
		{
			int pivot = column;
			for (int row = column + 1; row < 8; row++)
			{
				if (Math.Abs(e[row, column]) > Math.Abs(e[pivot, column]))
				{
					pivot = row;
				}
			}

			if (!(Math.Abs(e[pivot, column]) > 1e-9))
			{
				return null;
			}

			for (int k = column; k < 9; k++)
			{
				(e[pivot, k], e[column, k]) = (e[column, k], e[pivot, k]);
			}

			for (int row = 0; row < 8; row++)
			{
				if (row != column)
				{
					double factor = e[row, column] / e[column, column];
					for (int k = column; k < 9; k++)
					{
						e[row, k] -= factor * e[column, k];
					}
				}
			}
		}

		double[] m = new double[8];
		for (int i = 0; i < 8; i++)
		{
			m[i] = e[i, 8] / e[i, i];
		}

		return new Perspective(m);
	}

	/// <summary>Maps a point of the code to the picture.</summary>
	/// <param name="x">The column in modules.</param>
	/// <param name="y">The row in modules.</param>
	/// <returns>The place. It is not finite for a point on the horizon.</returns>
	public Vector2 Map(double x, double y)
	{
		double[] a = this.m;
		double w = (a[6] * x) + (a[7] * y) + 1;
		return new Vector2((float)(((a[0] * x) + (a[1] * y) + a[2]) / w), (float)(((a[3] * x) + (a[4] * y) + a[5]) / w));
	}

	/// <summary>Returns whether a module is dark in a picture: most of it, without its edges.</summary>
	/// <param name="image">The picture.</param>
	/// <param name="column">The column.</param>
	/// <param name="row">The row.</param>
	/// <returns>The value below (dark) or above 0 (light), up to 128 away.</returns>
	public float Sample(LevelImage image, int column, int row)
	{
		const double Part = 0.2;
		double x = column + 0.5, y = row + 0.5;
		float sum = image.Sample(this.Map(x, y))
			+ image.Sample(this.Map(x - Part, y - Part)) + image.Sample(this.Map(x + Part, y - Part))
			+ image.Sample(this.Map(x - Part, y + Part)) + image.Sample(this.Map(x + Part, y + Part));
		return (sum / 5) - 127.5F;
	}
}
