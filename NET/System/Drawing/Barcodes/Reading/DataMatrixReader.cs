// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// Finds Data Matrix symbols in a picture, at any angle, seen from the side and mirrored.
/// </summary>
/// <remarks>
/// The two solid edges of a symbol are one connected dark shape, and two long straight edges of its convex hull. The dashes of
/// the other two edges tell the size and where the last corner is.
/// </remarks>
internal sealed class DataMatrixReader
{
	private const int MaxShapes = 400;

	private readonly LevelImage image;

	private DataMatrixReader(LevelImage image) => this.image = image;

	/// <summary>Finds all symbols.</summary>
	/// <param name="image">The picture, in which values below 128 are dark.</param>
	/// <param name="found">Gets each symbol, and returns <see langword="false"/> to stop.</param>
	public static void Read(LevelImage image, Func<FoundCode, bool> found)
	{
		DataMatrixReader reader = new(image);
		foreach (Shape shape in reader.FindShapes())
		{
			if (reader.TryRead(shape) is { } code && !found(code))
			{
				return;
			}
		}
	}

	/// <summary>Finds the connected dark shapes that are large enough, the largest first.</summary>
	private List<Shape> FindShapes()
	{
		List<(int Y, int Left, int Right)> runs = new();
		List<int> parents = new();
		int previousStart = 0, previousEnd = 0;
		for (int y = 0; y < this.image.Height; y++)
		{
			ReadOnlySpan<byte> row = this.image.Row(y);
			int start = runs.Count;
			int above = previousStart;
			for (int x = 0; x < row.Length; x++)
			{
				if (row[x] >= 128)
				{
					continue;
				}

				int left = x;
				while (x < row.Length && row[x] < 128)
				{
					x++;
				}

				int index = runs.Count;
				runs.Add((y, left, x));
				parents.Add(index);

				// Runs that touch, also by a corner, are one shape.
				while (above < previousEnd && runs[above].Right < left)
				{
					above++;
				}

				for (int other = above; other < previousEnd && runs[other].Left <= x; other++)
				{
					int a = FindRoot(parents, other), b = FindRoot(parents, index);
					parents[Math.Max(a, b)] = Math.Min(a, b);
				}
			}

			previousStart = start;
			previousEnd = runs.Count;
		}

		Dictionary<int, Shape> shapes = new();
		for (int i = 0; i < runs.Count; i++)
		{
			(int Y, int Left, int Right) run = runs[i];
			int root = FindRoot(parents, i);
			if (!shapes.TryGetValue(root, out Shape? shape))
			{
				shapes.Add(root, shape = new Shape { Left = run.Left, Top = run.Y });
			}

			shape.Left = Math.Min(shape.Left, run.Left);
			shape.Right = Math.Max(shape.Right, run.Right);
			shape.Bottom = run.Y + 1;
			if (shape.Rows.Count > 0 && shape.Rows[shape.Rows.Count - 1].Y == run.Y)
			{
				(int y, int left, int right) = shape.Rows[shape.Rows.Count - 1];
				shape.Rows[shape.Rows.Count - 1] = (y, left, Math.Max(right, run.Right));
			}
			else
			{
				shape.Rows.Add((run.Y, run.Left, run.Right));
			}
		}

		List<Shape> result = new();
		foreach (Shape shape in shapes.Values)
		{
			int width = shape.Right - shape.Left, height = shape.Bottom - shape.Top;
			if (width >= 8 && height >= 8 && width < 6 * height && height < 6 * width)
			{
				result.Add(shape);
			}
		}

		result.Sort((a, b) => b.Size.CompareTo(a.Size));
		if (result.Count > MaxShapes)
		{
			result.RemoveRange(MaxShapes, result.Count - MaxShapes);
		}

		return result;
	}

	private static int FindRoot(List<int> parents, int index)
	{
		while (parents[index] != index)
		{
			parents[index] = parents[parents[index]];
			index = parents[index];
		}

		return index;
	}

	private FoundCode? TryRead(Shape shape)
	{
		List<Vector2> hull = GetHull(shape);
		float diagonal = Vector2.Distance(new Vector2(shape.Left, shape.Top), new Vector2(shape.Right, shape.Bottom));
		Simplify(hull, Math.Max(1, 0.015F * diagonal));
		Sharpen(hull, 0.1F * diagonal);
		int count = hull.Count;
		if (count < 3)
		{
			return null;
		}

		for (int i = 0; i < count; i++)
		{
			// The hull goes down on the left side and up on the right one: at the corner of the solid edges it comes from the upper
			// left corner of the symbol and goes on to the lower right one. In a mirrored symbol it is the other way around.
			Vector2 before = hull[(i + count - 1) % count], corner = hull[i], after = hull[(i + 1) % count];
			Vector2 a = before - corner, b = after - corner;
			float lengthA = a.Length(), lengthB = b.Length();
			if (Math.Min(lengthA, lengthB) < 7 || lengthA > 6 * lengthB || lengthB > 6 * lengthA || Math.Abs(Vector2.Dot(a, b)) > 0.6F * lengthA * lengthB)
			{
				continue;
			}

			if (!this.TryMeasure(before, corner, b / lengthB, out float moduleA) || !this.TryMeasure(corner, after, a / lengthA, out float moduleB))
			{
				continue;
			}

			float module = (moduleA + moduleB) / 2;
			if (Math.Min(lengthA, lengthB) < 6.5F * module || Math.Max(moduleA, moduleB) > 2.5F * Math.Min(moduleA, moduleB)
				|| !this.HasModules(corner, a, b, module) || !this.HasModules(corner, b, a, module))
			{
				continue;
			}

			if ((this.TryRead(corner, after, before, module) ?? this.TryRead(corner, before, after, module)) is { } code)
			{
				return code;
			}
		}

		return null;
	}

	/// <summary>Returns whether dark and light change as often along lines beside an edge as between modules: letters do so less.</summary>
	private bool HasModules(Vector2 corner, Vector2 along, Vector2 across, float module)
	{
		const int Lines = 7;
		float modules = along.Length() / module;
		int steps = (int)(modules * 2), changes = 0;
		for (int line = 1; line <= Lines; line++)
		{
			Vector2 from = corner + (across * ((float)line / (Lines + 1)));
			bool dark = true;
			for (int i = 0; i <= steps; i++)
			{
				bool value = this.image.Sample(from + (along * ((i + 0.5F) / (steps + 1)))) < 127.5F;
				changes += value != dark ? 1 : 0;
				dark = value;
			}
		}

		return changes > 0.28F * modules * Lines;
	}

	/// <summary>
	/// Checks that an edge is solid, and measures how thick it is: about half of the modules beside it are light, so that the
	/// lowest quarter of the distances to the next light place is the size of a module.
	/// </summary>
	private bool TryMeasure(Vector2 from, Vector2 to, Vector2 inward, out float module)
	{
		const int Count = 40;
		Span<float> distances = stackalloc float[Count];
		float length = Vector2.Distance(from, to);
		int solid = 0;
		for (int i = 0; i < Count; i++)
		{
			Vector2 place = Vector2.Lerp(from, to, (i + 1F) / (Count + 1));
			float distance = 0.5F;
			while (distance < 1.6F && this.image.Sample(place + (inward * distance)) >= 127.5F)
			{
				distance += 0.25F;
			}

			if (distance >= 1.6F)
			{
				distances[i] = 0;
				continue;
			}

			solid++;
			while (distance < length / 4 && this.image.Sample(place + (inward * distance)) < 127.5F)
			{
				distance += 0.25F;
			}

			distances[i] = distance;
		}

		module = 0;
		if (solid < 0.9F * Count)
		{
			return false;
		}

		// Sorted by insertion: there are few.
		for (int i = 1; i < Count; i++)
		{
			float value = distances[i];
			int j = i - 1;
			for (; j >= 0 && distances[j] > value; j--)
			{
				distances[j + 1] = distances[j];
			}

			distances[j + 1] = value;
		}

		module = distances[Count - solid + (solid / 4)];
		return module < length / 5;
	}

	private FoundCode? TryRead(Vector2 corner, Vector2 bottom, Vector2 left, float module)
	{
		float width = Vector2.Distance(corner, bottom), height = Vector2.Distance(corner, left);
		List<(float Score, short[] Size, Perspective Map)> fits = new();
		foreach (short[] size in DataMatrixEncoder.Sizes)
		{
			float across = width / size[1], down = height / size[0];
			if (across > 0.6F * module && across < 1.5F * module && down > 0.6F * module && down < 1.5F * module && across < 1.6F * down && down < 1.6F * across
				&& this.Fit(corner, bottom, left, size, out Perspective? map) is var score && score > 0.6F)
			{
				fits.Add((score, size, map!));
			}
		}

		fits.Sort((a, b) => b.Score.CompareTo(a.Score));
		for (int i = 0; i < Math.Min(3, fits.Count); i++)
		{
			(_, short[] size, Perspective map) = fits[i];
			int rows = size[0], columns = size[1];
			bool[] dark = new bool[rows * columns];
			for (int y = 0; y < rows; y++)
			{
				for (int x = 0; x < columns; x++)
				{
					dark[(y * columns) + x] = map.Sample(this.image, x, y) < 0;
				}
			}

			Vector2[] corners = { map.Map(0, 0), map.Map(columns, 0), map.Map(columns, rows), map.Map(0, rows) };
			if (DataMatrixDecoder.Decode(dark, size, corners) is { } code)
			{
				return code;
			}
		}

		return null;
	}

	/// <summary>Finds the last corner, at which the dashes of a size are seen best, and returns how well they are: up to 1.</summary>
	private float Fit(Vector2 corner, Vector2 bottom, Vector2 left, short[] size, out Perspective? map)
	{
		int rows = size[0], columns = size[1];
		Span<Vector2> from = stackalloc Vector2[] { new(0, rows), new(columns, rows), new(0, 0), new(columns, 0) };
		Span<Vector2> to = stackalloc Vector2[] { corner, bottom, left, bottom + left - corner };
		Vector2 u = (bottom - corner) / columns, v = (corner - left) / rows;
		map = Perspective.Create(from, to);
		float best = map is null ? -1 : this.Score(map, size);
		for (float step = Math.Max(1, Math.Max(rows, columns) / 16F); step >= 0.2F; step /= 2)
		{
			for (int tries = 0; tries < 6; tries++)
			{
				Vector2 start = to[3], place = start;
				for (int y = -2; y <= 2; y++)
				{
					for (int x = -2; x <= 2; x++)
					{
						to[3] = start + (u * (x * step)) + (v * (y * step));
						if ((x != 0 || y != 0) && Perspective.Create(from, to) is { } other && this.Score(other, size) is float score && score > best)
						{
							best = score;
							map = other;
							place = to[3];
						}
					}
				}

				to[3] = place;
				if (place == start)
				{
					break;
				}
			}

			// The solid edges alone give a third. Of the right size, more than that is seen from about the right place.
			if (best < 0.5F)
			{
				return best;
			}
		}

		return best;
	}

	/// <summary>Compares the edges of all data regions, and the light place beside the dashes.</summary>
	private float Score(Perspective map, short[] size)
	{
		int rows = size[0], columns = size[1], regionRows = size[2], regionColumns = size[3];
		int right = 0, all = 0;
		void Test(double x, double y, bool dark)
		{
			right += this.image.Sample(map.Map(x, y)) < 127.5F == dark ? 1 : -1;
			all++;
		}

		for (int x = 0; x < columns; x++)
		{
			for (int y = 0; y < rows; y += regionRows)
			{
				Test(x + 0.5, y + 0.5, (x % regionColumns) % 2 == 0);
				Test(x + 0.5, y + regionRows - 0.5, true);
			}

			Test(x + 0.5, -0.5, false);
		}

		for (int y = 0; y < rows; y++)
		{
			for (int x = 0; x < columns; x += regionColumns)
			{
				Test(x + 0.5, y + 0.5, true);
				Test(x + regionColumns - 0.5, y + 0.5, (y % regionRows) % 2 == 1);
			}

			Test(columns + 0.5, y + 0.5, false);
		}

		return (float)right / all;
	}

	/// <summary>Returns the convex hull of a shape (Andrew's monotone chain, from top to bottom and back).</summary>
	private static List<Vector2> GetHull(Shape shape)
	{
		List<Vector2> hull = new();
		static void Add(List<Vector2> points, int first, Vector2 point)
		{
			while (points.Count - first >= 2)
			{
				Vector2 a = points[points.Count - 2], b = points[points.Count - 1];
				if (((b.X - a.X) * (point.Y - a.Y)) - ((b.Y - a.Y) * (point.X - a.X)) < 0)
				{
					break;
				}

				points.RemoveAt(points.Count - 1);
			}

			points.Add(point);
		}

		foreach ((int y, int left, _) in shape.Rows)
		{
			Add(hull, 0, new Vector2(left, y));
			Add(hull, 0, new Vector2(left, y + 1));
		}

		int start = hull.Count;
		for (int i = shape.Rows.Count - 1; i >= 0; i--)
		{
			(int y, _, int right) = shape.Rows[i];
			Add(hull, start, new Vector2(right, y + 1));
			Add(hull, start, new Vector2(right, y));
		}

		return hull;
	}

	/// <summary>Puts the corners back that pixels or blur have cut off: where the two edges beside a short one meet.</summary>
	private static void Sharpen(List<Vector2> points, float limit)
	{
		for (int i = 0; i < points.Count && points.Count > 3; i++)
		{
			int before = (i + points.Count - 1) % points.Count, next = (i + 1) % points.Count, after = (i + 2) % points.Count;
			Vector2 a = points[i] - points[before], b = points[after] - points[next], gap = points[next] - points[i];
			float cross = (a.X * b.Y) - (a.Y * b.X);
			if (gap.Length() >= limit || a.Length() < limit || b.Length() < limit || Math.Abs(cross) < 0.3F * a.Length() * b.Length())
			{
				continue;
			}

			Vector2 corner = points[i] + (a * (((gap.X * b.Y) - (gap.Y * b.X)) / cross));
			if (Vector2.Distance(corner, points[i]) < 1.5F * limit)
			{
				points[i] = corner;
				points.RemoveAt(next);
			}
		}
	}

	/// <summary>Takes points off a closed polygon that are near the line between two others (Douglas and Peucker).</summary>
	private static void Simplify(List<Vector2> points, float tolerance)
	{
		// The two points that are farthest from each other stay.
		int first = 0, second = 0;
		for (int pass = 0; pass < 3; pass++)
		{
			float most = -1;
			int farthest = 0;
			for (int i = 0; i < points.Count; i++)
			{
				float distance = Vector2.DistanceSquared(points[first], points[i]);
				if (distance > most)
				{
					most = distance;
					farthest = i;
				}
			}

			second = first;
			first = farthest;
		}

		if (first == second)
		{
			points.Clear();
			return;
		}

		bool[] kept = new bool[points.Count];
		kept[first] = kept[second] = true;
		Keep(first, second);
		Keep(second, first);
		for (int i = points.Count - 1; i >= 0; i--)
		{
			if (!kept[i])
			{
				points.RemoveAt(i);
			}
		}

		void Keep(int from, int to)
		{
			Vector2 a = points[from], line = points[to] - a;
			float length = line.Length();
			float most = tolerance;
			int index = -1;
			for (int i = (from + 1) % points.Count; i != to; i = (i + 1) % points.Count)
			{
				Vector2 p = points[i] - a;
				float distance = length > 0 ? Math.Abs((line.X * p.Y) - (line.Y * p.X)) / length : p.Length();
				if (distance > most)
				{
					most = distance;
					index = i;
				}
			}

			if (index >= 0)
			{
				kept[index] = true;
				Keep(from, index);
				Keep(index, to);
			}
		}
	}

	private sealed class Shape
	{
		public readonly List<(int Y, int Left, int Right)> Rows = new();
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;

		public long Size => (long)(this.Right - this.Left) * (this.Bottom - this.Top);
	}
}
