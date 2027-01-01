// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// Finds QR Codes in a picture, at any angle, seen from the side and mirrored.
/// </summary>
/// <remarks>
/// The three finder patterns are found by their bars, 1:1:3:1:1, in rows and columns. The timing patterns between them tell
/// the size, and the alignment patterns the perspective; in larger codes each of them also where its part of the code is, so
/// that codes on curved paper can be read.
/// </remarks>
internal sealed class QrReader
{
	private const int MaxFinders = 60;
	private const int MaxAttempts = 300;

	private readonly LevelImage image;
	private readonly List<Finder> finders = new();

	private QrReader(LevelImage image) => this.image = image;

	/// <summary>Finds all codes.</summary>
	/// <param name="image">The picture, in which values below 128 are dark.</param>
	/// <param name="found">Gets each code, and returns <see langword="false"/> to stop.</param>
	public static void Read(LevelImage image, Func<FoundCode, bool> found)
	{
		QrReader reader = new(image);
		reader.FindFinders();
		reader.ReadCodes(found);
	}

	private void FindFinders()
	{
		int width = this.image.Width, height = this.image.Height;
		int step = height > 1000 ? 2 : 1;
		int[] edges = new int[width + 2];
		for (int y = step / 2; y < height; y += step)
		{
			ReadOnlySpan<byte> row = this.image.Row(y);

			// The places where the color changes, from light at first: bars start at even indexes.
			int count = 0;
			bool dark = false;
			for (int x = 0; x < row.Length; x++)
			{
				if (row[x] < 128 != dark)
				{
					dark = !dark;
					edges[count++] = x;
				}
			}

			edges[count] = width;
			for (int i = 0; i + 5 <= count; i += 2)
			{
				int a = edges[i + 1] - edges[i], b = edges[i + 2] - edges[i + 1], c = edges[i + 3] - edges[i + 2], d = edges[i + 4] - edges[i + 3], e = edges[i + 5] - edges[i + 4];
				if (IsFinder(a, b, c, d, e))
				{
					this.AddFinder(edges[i + 2] + (c / 2F), y, a + b + c + d + e);
				}
			}
		}

		this.finders.RemoveAll(f => f.Count * step < f.Module);
		this.finders.Sort((a, b) => (b.Count / b.Module).CompareTo(a.Count / a.Module));
		if (this.finders.Count > MaxFinders)
		{
			this.finders.RemoveRange(MaxFinders, this.finders.Count - MaxFinders);
		}
	}

	private static bool IsFinder(float a, float b, float c, float d, float e)
	{
		float module = (a + b + c + d + e) / 7;
		float tolerance = (0.55F * module) + 0.35F;
		return module >= 0.9F
			&& Math.Abs(a - module) < tolerance && Math.Abs(b - module) < tolerance && Math.Abs(d - module) < tolerance && Math.Abs(e - module) < tolerance
			&& Math.Abs(c - (3 * module)) < 2 * tolerance
			&& c > a && c > b && c > d && c > e;
	}

	private void AddFinder(float x, int y, int total)
	{
		float module = total / 7F;
		foreach (Finder known in this.finders)
		{
			if (Math.Abs(known.Center.X - x) < 1.5F * known.Module && Math.Abs(known.Center.Y - y - 0.5F) < 2 * known.Module && Math.Abs(known.Module - module) < 0.5F * known.Module)
			{
				known.Count++;
				return;
			}
		}

		// The same bars must be in the column, and again in the row through the middle of it.
		if (!this.TryCenter(new Vector2(x, y + 0.5F), new Vector2(0, 1), module, out Vector2 center, out float high)
			|| !this.TryCenter(center, new Vector2(1, 0), module, out center, out float wide))
		{
			return;
		}

		// And a light ring with a dark one around it, in the diagonals too.
		for (int i = 0; i < 2; i++)
		{
			if (!this.TryCenter(center, new Vector2(0.7071F, i == 0 ? 0.7071F : -0.7071F), module, out _, out _))
			{
				return;
			}
		}

		this.finders.Add(new Finder { Center = center, Module = (float)Math.Sqrt(high * wide), Count = 1 });
	}

	/// <summary>Checks the bars along a line through a dark place, and returns the middle of them.</summary>
	private bool TryCenter(Vector2 from, Vector2 direction, float module, out Vector2 center, out float size)
	{
		Span<float> ends = stackalloc float[6];
		center = from;
		size = 0;
		float limit = 7 * module;
		if (!this.TryWalk(from, direction, limit, ends.Slice(0, 3)) || !this.TryWalk(from, -direction, limit, ends.Slice(3, 3)))
		{
			return false;
		}

		center = from + (direction * ((ends[0] - ends[3]) / 2));
		size = (ends[2] + ends[5]) / 7;
		return size > 0.45F * module && size < 2.2F * module
			&& IsFinder(ends[2] - ends[1], ends[1] - ends[0], ends[0] + ends[3], ends[4] - ends[3], ends[5] - ends[4]);
	}

	/// <summary>Walks from a dark place, and returns where it becomes light, dark and light again.</summary>
	private bool TryWalk(Vector2 from, Vector2 direction, float limit, Span<float> ends)
	{
		int count = 0;
		float previous = this.image.Sample(from);
		if (previous >= 127.5F)
		{
			return false;
		}

		for (float distance = 0.5F; distance <= limit; distance += 0.5F)
		{
			float value = this.image.Sample(from + (direction * distance));
			if (value < 127.5F != previous < 127.5F)
			{
				ends[count++] = distance - (0.5F * (value - 127.5F) / (value - previous));
				if (count == ends.Length)
				{
					return true;
				}
			}

			previous = value;
		}

		return false;
	}

	private void ReadCodes(Func<FoundCode, bool> found)
	{
		List<(float Error, Finder Corner, Finder Right, Finder Below)> groups = new();
		for (int i = 0; i < this.finders.Count; i++)
		{
			for (int j = i + 1; j < this.finders.Count; j++)
			{
				for (int k = j + 1; k < this.finders.Count; k++)
				{
					this.AddGroup(groups, this.finders[i], this.finders[j], this.finders[k]);
				}
			}
		}

		groups.Sort((a, b) => a.Error.CompareTo(b.Error));
		int attempts = 0;
		foreach ((_, Finder corner, Finder right, Finder below) in groups)
		{
			if (corner.Used || right.Used || below.Used)
			{
				continue;
			}

			if (++attempts > MaxAttempts)
			{
				return;
			}

			if (this.TryRead(corner.Center, right.Center, below.Center, (corner.Module + right.Module + below.Module) / 3) is { } code)
			{
				corner.Used = right.Used = below.Used = true;
				if (!found(code))
				{
					return;
				}
			}
		}
	}

	/// <summary>Adds three finder patterns if they can be those of a code: about a right angle with sides of about the same length.</summary>
	private void AddGroup(List<(float Error, Finder Corner, Finder Right, Finder Below)> groups, Finder a, Finder b, Finder c)
	{
		float least = Math.Min(a.Module, Math.Min(b.Module, c.Module)), most = Math.Max(a.Module, Math.Max(b.Module, c.Module));
		if (most > 1.8F * least)
		{
			return;
		}

		float ab = Vector2.Distance(a.Center, b.Center), bc = Vector2.Distance(b.Center, c.Center), ca = Vector2.Distance(c.Center, a.Center);
		if (ab >= bc && ab >= ca)
		{
			(a, c) = (c, a);
			(ab, bc) = (bc, ab);
		}
		else if (ca >= bc && ca >= ab)
		{
			(a, b) = (b, a);
			(ca, bc) = (bc, ca);
		}

		// Now a is opposite the longest side.
		float shorter = Math.Min(ab, ca), longer = Math.Max(ab, ca);
		float angle = Math.Abs(((bc * bc) - (ab * ab) - (ca * ca)) / (2 * ab * ca));
		if (shorter < 9 * least || longer > 190 * most || longer > 1.9F * shorter || angle > 0.5F)
		{
			return;
		}

		Vector2 right = b.Center - a.Center, below = c.Center - a.Center;
		if ((right.X * below.Y) - (right.Y * below.X) < 0)
		{
			(b, c) = (c, b);
		}

		groups.Add(((longer / shorter) - 1 + angle + ((most / least) - 1), a, b, c));
	}

	private FoundCode? TryRead(Vector2 corner, Vector2 right, Vector2 below, float module)
	{
		Vector2 across = right - corner, down = below - corner;
		float width = across.Length(), height = down.Length();
		Vector2 u = across / width, v = down / height;

		// The size of a module at each finder pattern, along both sides.
		float cornerU = this.Measure(corner, u, module), cornerV = this.Measure(corner, v, module);
		float rightU = this.Measure(right, u, module), rightV = this.Measure(right, v, module);
		float belowU = this.Measure(below, u, module), belowV = this.Measure(below, v, module);

		Span<int> sizes = stackalloc int[10];
		int count = 0;
		void Add(Span<int> list, double size)
		{
			int value = (Math.Min(40, Math.Max(1, (int)Math.Round((size - 17) / 4))) * 4) + 17;
			if (count < list.Length && list.Slice(0, count).IndexOf(value) < 0)
			{
				list[count++] = value;
			}
		}

		double estimate = (width / (cornerU + rightU)) + (height / (cornerV + belowV)) + 7;
		if (estimate > 38)
		{
			int version = this.ReadVersion(right, u * rightU, v * rightV, false);
			version = version == 0 ? this.ReadVersion(below, u * belowU, v * belowV, true) : version;
			if (version != 0)
			{
				Add(sizes, (version * 4) + 17);
			}
		}

		// The timing patterns change color with every module from one finder pattern to the next.
		int changes = this.CountChanges(corner + (u * 3 * cornerU) + (v * 3 * cornerV), right - (u * 3 * rightU) + (v * 3 * rightV));
		int changesDown = this.CountChanges(corner + (u * 3 * cornerU) + (v * 3 * cornerV), below + (u * 3 * belowU) - (v * 3 * belowV));
		if (Math.Abs(changes + 13 - estimate) < 0.3 * estimate && changes % 4 == 0)
		{
			Add(sizes, changes + 13);
		}

		if (Math.Abs(changesDown + 13 - estimate) < 0.3 * estimate && changesDown % 4 == 0)
		{
			Add(sizes, changesDown + 13);
		}

		Add(sizes, estimate);
		Add(sizes, estimate + (Math.Round((estimate - 17) / 4) * 4 > estimate - 17 ? -4 : 4));
		for (int i = 0; i < count; i++)
		{
			if (this.TryRead(corner, right, below, sizes[i]) is { } code)
			{
				return code;
			}
		}

		return null;
	}

	/// <summary>Returns the size of a module in one direction: from the middle of a finder pattern, its edges are 3.5 away.</summary>
	private float Measure(Vector2 center, Vector2 direction, float module)
	{
		Span<float> ends = stackalloc float[3];
		float sum = 0;
		int count = 0;
		for (int side = -1; side <= 1; side += 2)
		{
			if (this.TryWalk(center, direction * side, 7 * module, ends) && ends[2] > 2 * module && ends[2] < 6.5F * module)
			{
				sum += ends[2] / 3.5F;
				count++;
			}
		}

		return count == 0 ? module : sum / count;
	}

	/// <summary>Reads the version information beside a finder pattern.</summary>
	private int ReadVersion(Vector2 center, Vector2 u, Vector2 v, bool below)
	{
		int bits = 0;
		for (int i = 0; i < 18; i++)
		{
			float near = (i % 3) - 7, along = (i / 3) - 3;
			bits |= this.image.Sample(center + (below ? (u * along) + (v * near) : (u * near) + (v * along))) < 127.5F ? 1 << i : 0;
		}

		return QrDecoder.FindVersion(bits);
	}

	private int CountChanges(Vector2 from, Vector2 to)
	{
		int steps = (int)(Vector2.Distance(from, to) * 2) + 1;
		int count = 0;
		bool dark = true;
		for (int i = 0; i <= steps; i++)
		{
			// A little distance from the limit keeps noise from counting.
			float value = this.image.Sample(Vector2.Lerp(from, to, (float)i / steps));
			if (dark ? value > 135 : value < 120)
			{
				dark = !dark;
				count++;
			}
		}

		return count;
	}

	private FoundCode? TryRead(Vector2 corner, Vector2 right, Vector2 below, int size)
	{
		Vector2 u = (right - corner) / (size - 7), v = (below - corner) / (size - 7);
		Vector2 opposite = right + below - corner;
		Span<Vector2> from = stackalloc Vector2[] { new(3.5F, 3.5F), new(size - 3.5F, 3.5F), new(3.5F, size - 3.5F), new(size - 3.5F, size - 3.5F) };
		Span<Vector2> to = stackalloc Vector2[] { corner, right, below, opposite };
		bool aligned = false;
		if (size > 21)
		{
			// The last alignment pattern shows the perspective. Without it, the code is taken for a parallelogram.
			Vector2 expected = corner + (u * (size - 10)) + (v * (size - 10));
			if (this.FindAlignment(expected, u, v, 3 + (size / 8F)) is { } place)
			{
				from[3] = new Vector2(size - 6.5F, size - 6.5F);
				to[3] = place;
				aligned = true;
			}
		}

		Perspective? map = Perspective.Create(from, to);
		if (map is null)
		{
			return null;
		}

		if (this.TryDecode(map, size, null) is { } code)
		{
			return code;
		}

		if (!this.Fit(from, to, size, aligned, ref map))
		{
			return null;
		}

		return this.TryDecode(map, size, null) ?? (size >= 45 ? this.TryDecode(map, size, this.FindMesh(map, size)) : null);
	}

	/// <summary>
	/// Moves the last point to where the function patterns are seen best. Returns <see langword="false"/> when they are hardly
	/// seen at all: then this is no code.
	/// </summary>
	private bool Fit(Span<Vector2> from, Span<Vector2> to, int size, bool aligned, ref Perspective map)
	{
		float best = this.Score(map, size);
		float module = Vector2.Distance(to[0], to[1]) / (size - 7);
		for (float step = aligned ? 0.5F : Math.Max(1, size / 20F); step >= 0.2F; step /= 2)
		{
			for (int tries = 0; tries < 8; tries++)
			{
				Vector2 start = to[3], place = start;
				for (int i = 0; i < 8; i++)
				{
					to[3] = start + (step * module * new Vector2((float)Math.Cos(i * Math.PI / 4), (float)Math.Sin(i * Math.PI / 4)));
					if (Perspective.Create(from, to) is { } other && this.Score(other, size) is float score && score > best)
					{
						best = score;
						map = other;
						place = to[3];
					}
				}

				to[3] = place;
				if (place == start)
				{
					break;
				}
			}
		}

		return best > 0.5F;
	}

	/// <summary>Returns how well the finder and timing patterns are seen: 1 when all of them are, about 0 for anything else.</summary>
	private float Score(Perspective map, int size)
	{
		int right = 0, all = 0;
		void Test(int x, int y, bool dark)
		{
			right += this.image.Sample(map.Map(x + 0.5, y + 0.5)) < 127.5F == dark ? 1 : -1;
			all++;
		}

		for (int i = 8; i < size - 8; i++)
		{
			Test(i, 6, i % 2 == 0);
			Test(6, i, i % 2 == 0);
		}

		for (int i = 0; i < 8; i++)
		{
			foreach ((int x, int y) in new[] { (size - 1 - i, 7), (size - 8, i), (size - 1 - i, 6), (size - 7, i), (i, size - 8), (7, size - 1 - i), (i, size - 7), (6, size - 1 - i) })
			{
				int cx = x >= size - 8 ? size - 4 : 3, cy = y >= size - 8 ? size - 4 : 3;
				int ring = Math.Max(Math.Abs(x - cx), Math.Abs(y - cy));
				Test(x, y, ring is not (2 or 4));
			}
		}

		return (float)right / all;
	}

	/// <summary>Finds the alignment pattern that is most like one near a place: a dark module, a light ring and a dark one.</summary>
	private Vector2? FindAlignment(Vector2 expected, Vector2 u, Vector2 v, float reach)
	{
		float best = 0;
		Vector2 place = expected;
		int steps = (int)Math.Ceiling(reach * 2);
		for (int y = -steps; y <= steps; y++)
		{
			for (int x = -steps; x <= steps; x++)
			{
				Vector2 center = expected + (u * (x / 2F)) + (v * (y / 2F));
				if (this.image.Sample(center) < 127.5F)
				{
					// The nearer one wins among equal ones.
					float score = this.ScoreAlignment(center, u, v) - (0.02F * (Math.Abs(x) + Math.Abs(y)) / steps);
					if (score > best)
					{
						best = score;
						place = center;
					}
				}
			}
		}

		if (best < 0.7F)
		{
			return null;
		}

		// Then to the middle of it: the center is dark for about half a module in each direction.
		Span<float> ends = stackalloc float[2];
		for (int i = 0; i < 2; i++)
		{
			foreach (Vector2 direction in new[] { u, v })
			{
				float length = direction.Length();
				Vector2 unit = direction / length;
				if (this.TryWalk(place, unit, 1.6F * length, ends.Slice(0, 1)) && this.TryWalk(place, -unit, 1.6F * length, ends.Slice(1, 1)))
				{
					place += unit * ((ends[0] - ends[1]) / 2);
				}
			}
		}

		return place;
	}

	private float ScoreAlignment(Vector2 center, Vector2 u, Vector2 v)
	{
		int right = 0;
		for (int y = -2; y <= 2; y++)
		{
			for (int x = -2; x <= 2; x++)
			{
				bool dark = Math.Max(Math.Abs(x), Math.Abs(y)) != 1;
				right += this.image.Sample(center + (u * x) + (v * y)) < 127.5F == dark ? 1 : -1;
			}

			if (right < (5 * y) + 2)
			{
				return 0;
			}
		}

		return right / 25F;
	}

	/// <summary>Finds all alignment patterns of a larger code, which may be on curved paper.</summary>
	private Vector2[,] FindMesh(Perspective map, int size)
	{
		int[] centers = QrEncoder.AlignmentCenters((size - 17) / 4);
		int count = centers.Length;
		Vector2[,] places = new Vector2[count, count];
		Vector2[,] moves = new Vector2[count, count];
		for (int row = 0; row < count; row++)
		{
			for (int column = 0; column < count; column++)
			{
				float x = centers[column] + 0.5F, y = centers[row] + 0.5F;
				Vector2 place = map.Map(x, y);
				places[row, column] = place;
				if ((column == 0 && (row == 0 || row == count - 1)) || (row == 0 && column == count - 1))
				{
					continue;
				}

				// Those found before tell how far this one has moved.
				Vector2 move = row == 0 ? moves[0, column - 1] : column == 0 ? moves[row - 1, 0] : (moves[row - 1, column] + moves[row, column - 1]) / 2;
				Vector2 u = map.Map(x + 1, y) - place, v = map.Map(x, y + 1) - place;
				if (this.FindAlignment(place + move, u, v, 2.5F) is { } seen)
				{
					move = seen - place;
				}

				moves[row, column] = move;
				places[row, column] = place + move;
			}
		}

		return places;
	}

	private FoundCode? TryDecode(Perspective map, int size, Vector2[,]? mesh)
	{
		bool[] dark = new bool[size * size];
		if (mesh is null)
		{
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					dark[(y * size) + x] = map.Sample(this.image, x, y) < 0;
				}
			}
		}
		else
		{
			// Each part between four alignment patterns has a perspective of its own. Those at the edge go on to the edge.
			int[] centers = QrEncoder.AlignmentCenters((size - 17) / 4);
			int cells = centers.Length - 1;
			Span<Vector2> from = stackalloc Vector2[4], to = stackalloc Vector2[4];
			for (int row = 0; row < cells; row++)
			{
				for (int column = 0; column < cells; column++)
				{
					for (int i = 0; i < 4; i++)
					{
						from[i] = new Vector2(centers[column + (i & 1)] + 0.5F, centers[row + (i >> 1)] + 0.5F);
						to[i] = mesh[row + (i >> 1), column + (i & 1)];
					}

					Perspective part = Perspective.Create(from, to) ?? map;
					int left = column == 0 ? 0 : centers[column], right = column == cells - 1 ? size : centers[column + 1];
					int top = row == 0 ? 0 : centers[row], bottom = row == cells - 1 ? size : centers[row + 1];
					for (int y = top; y < bottom; y++)
					{
						for (int x = left; x < right; x++)
						{
							dark[(y * size) + x] = part.Sample(this.image, x, y) < 0;
						}
					}
				}
			}
		}

		Vector2[] corners = { map.Map(0, 0), map.Map(size, 0), map.Map(size, size), map.Map(0, size) };
		if (QrDecoder.Decode(dark, size, corners) is { } code)
		{
			return code;
		}

		// A mirrored code has its rows and columns exchanged.
		bool[] mirrored = new bool[dark.Length];
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				mirrored[(x * size) + y] = dark[(y * size) + x];
			}
		}

		return QrDecoder.Decode(mirrored, size, new[] { corners[0], corners[3], corners[2], corners[1] });
	}

	private sealed class Finder
	{
		public Vector2 Center;
		public float Module;
		public int Count;
		public bool Used;
	}
}
