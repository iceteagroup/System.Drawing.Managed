// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Geometry;

/// <content>Path length, point at length and marker vertices.</content>
internal sealed partial class SvgPath
{
	/// <summary>The total length (sum of all subpaths, including closing lines), within 0.1% for curves.</summary>
	public float GetLength() => this.GetMeasure().Length;

	/// <summary>
	/// The point and tangent angle (radians) at a distance along the path; clamps to the ends. At segment
	/// boundaries the direction is the one at the start of the following non-zero-length segment (SVG 2 §9.4).
	/// The first call builds a length table that later calls reuse, so calling this per glyph is cheap.
	/// </summary>
	public (Vector2 Point, float Angle) GetPointAtLength(float distance) => this.GetMeasure().GetPointAtLength(distance);

	/// <summary>
	/// The vertices used for marker placement (SVG 1.1 §11.6.2, SVG 2 §13.7): every explicit MoveTo point and
	/// every segment end point (including the end of ClosePath), with the incoming and outgoing directions
	/// (radians) resolved per SVG 2 §9.4: zero-length segments take their direction from the neighbouring
	/// non-zero-length segments of the subpath; the first and last vertex of a closed subpath use the closing
	/// segment as incoming and the first segment as outgoing direction; at the ends of an open subpath both
	/// angles are the path direction. <see cref="SvgPathVertex.Angle"/> gives the <c>orient="auto"</c> angle.
	/// </summary>
	public IReadOnlyList<SvgPathVertex> GetVertices()
	{
		var segments = new List<VertexSegment>(this.commandCount);
		var subpaths = new List<Subpath>();
		Vector2 current = Vector2.Zero, start = Vector2.Zero;
		bool subpathOpen = false;
		int pi = 0;

		for (int i = 0; i < this.commandCount; i++)
		{
			SvgPathCommand command = this.commands[i];
			if (command == SvgPathCommand.MoveTo)
			{
				current = start = this.points[pi++];
				subpaths.Add(new Subpath { HasMoveVertex = this.IsVertex(i), Start = start, FirstSegment = segments.Count });
				subpathOpen = true;
				continue;
			}

			if (!subpathOpen)
			{
				// A drawing command after ClosePath without a MoveTo starts a new subpath at the same point.
				subpaths.Add(new Subpath { HasMoveVertex = false, Start = start, FirstSegment = segments.Count });
				subpathOpen = true;
			}

			Subpath sub = subpaths[subpaths.Count - 1];
			switch (command)
			{
				case SvgPathCommand.LineTo:
				{
					Vector2 p = this.points[pi++];
					segments.Add(VertexSegment.Line(current, p));
					current = p;
					break;
				}

				case SvgPathCommand.CubicTo:
				{
					Vector2 c1 = this.points[pi], c2 = this.points[pi + 1], p = this.points[pi + 2];
					pi += 3;
					bool zero = current == c1 && c1 == c2 && c2 == p;
					segments.Add(new VertexSegment(p, zero, this.IsVertex(i), zero ? 0f : SvgPathMeasure.StartDirection(current, c1, c2, p), zero ? 0f : SvgPathMeasure.EndDirection(current, c1, c2, p)));
					current = p;
					break;
				}

				case SvgPathCommand.Close:
					segments.Add(VertexSegment.Line(current, start));
					current = start;
					sub.Closed = true;
					subpathOpen = false;
					break;
			}

			sub.SegmentCount = segments.Count - sub.FirstSegment;
			subpaths[subpaths.Count - 1] = sub;
		}

		ResolveZeroLengthDirections(segments, subpaths);

		var vertices = new List<SvgPathVertex>(segments.Count + subpaths.Count);
		foreach (Subpath sub in subpaths)
		{
			int first = sub.FirstSegment;
			int count = sub.SegmentCount;
			if (count == 0)
			{
				if (sub.HasMoveVertex)
				{
					float angle = LoneMoveAngle(segments, first);
					vertices.Add(new SvgPathVertex(sub.Start, angle, angle, SvgVertexKind.Mid));
				}

				continue;
			}

			VertexSegment firstSeg = segments[first];
			VertexSegment lastSeg = segments[first + count - 1];
			if (sub.HasMoveVertex)
			{
				float inAngle = sub.Closed ? lastSeg.EndAngle : firstSeg.StartAngle;
				vertices.Add(new SvgPathVertex(sub.Start, inAngle, firstSeg.StartAngle, SvgVertexKind.Mid));
			}

			for (int j = 0; j < count; j++)
			{
				VertexSegment seg = segments[first + j];
				if (!seg.IsVertex)
				{
					continue;
				}

				float outAngle = j < count - 1 ? segments[first + j + 1].StartAngle : sub.Closed ? firstSeg.StartAngle : seg.EndAngle;
				vertices.Add(new SvgPathVertex(seg.End, seg.EndAngle, outAngle, SvgVertexKind.Mid));
			}
		}

		if (vertices.Count > 0)
		{
			vertices[0] = vertices[0] with { Kind = SvgVertexKind.Start };
			if (vertices.Count > 1)
			{
				vertices[vertices.Count - 1] = vertices[vertices.Count - 1] with { Kind = SvgVertexKind.End };
			}
		}

		return vertices;
	}

	private SvgPathMeasure GetMeasure()
	{
		SvgPathMeasure? m = this.measure;
		if (m == null)
		{
			m = SvgPathMeasure.Build(this);
			this.measure = m;
		}

		return m;
	}

	private static void ResolveZeroLengthDirections(List<VertexSegment> segments, List<Subpath> subpaths)
	{
		foreach (Subpath sub in subpaths)
		{
			int end = sub.FirstSegment + sub.SegmentCount;
			for (int j = sub.FirstSegment; j < end; j++)
			{
				if (!segments[j].IsZero)
				{
					continue;
				}

				int prev = -1, next = -1;
				for (int k = j - 1; k >= sub.FirstSegment; k--)
				{
					if (!segments[k].IsZero)
					{
						prev = k;
						break;
					}
				}

				for (int k = j + 1; k < end; k++)
				{
					if (!segments[k].IsZero)
					{
						next = k;
						break;
					}
				}

				if (prev < 0 && next < 0)
				{
					// The whole subpath has zero length: use the rest of the path, else the positive x-axis.
					for (int k = sub.FirstSegment - 1; k >= 0 && prev < 0; k--)
					{
						prev = segments[k].IsZero ? -1 : k;
					}

					for (int k = end; k < segments.Count && next < 0 && prev < 0; k++)
					{
						next = segments[k].IsZero ? -1 : k;
					}
				}

				float startAngle = prev >= 0 ? segments[prev].EndAngle : next >= 0 ? segments[next].StartAngle : 0f;
				float endAngle = next >= 0 && next > j ? segments[next].StartAngle : startAngle;

				// Zero-length segments stay flagged so later ones still look past them.
				segments[j] = segments[j] with { StartAngle = startAngle, EndAngle = endAngle };
			}
		}
	}

	private static float LoneMoveAngle(List<VertexSegment> segments, int nextSegment)
	{
		for (int k = nextSegment; k < segments.Count; k++)
		{
			if (!segments[k].IsZero)
			{
				return segments[k].StartAngle;
			}
		}

		for (int k = nextSegment - 1; k >= 0; k--)
		{
			if (!segments[k].IsZero)
			{
				return segments[k].EndAngle;
			}
		}

		return 0f;
	}

	/// <summary>A drawing segment reduced to what marker placement needs.</summary>
	private readonly record struct VertexSegment(Vector2 End, bool IsZero, bool IsVertex, float StartAngle, float EndAngle)
	{
		public static VertexSegment Line(Vector2 from, Vector2 to)
		{
			bool zero = from == to;
			float angle = zero ? 0f : (float)Math.Atan2(to.Y - from.Y, to.X - from.X);
			return new VertexSegment(to, zero, true, angle, angle);
		}
	}

	/// <summary>A subpath's span of segments.</summary>
	private struct Subpath
	{
		public bool HasMoveVertex;
		public bool Closed;
		public Vector2 Start;
		public int FirstSegment;
		public int SegmentCount;
	}
}
