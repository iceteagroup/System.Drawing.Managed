// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// The engine's path: GDI+ path data (points plus <see cref="PathPointFlags"/> type bytes) with the GDI+ figure rules,
/// shape builders producing GDI+'s point sequences, and the path operations (transform, bounds, flatten, widen, warp,
/// reverse, hit testing). It is also an <see cref="IPathSink"/>, so glyph outlines and metafile players can write
/// into it.
/// </summary>
/// <remarks>
/// <para>Figure rules (as GDI+): a figure begins at a point of type <see cref="PathPointFlags.Start"/> and ends at a
/// point carrying <see cref="PathPointFlags.CloseSubpath"/> (closed) or before the next start (open). After
/// <see cref="StartFigure"/> or <see cref="CloseFigure"/> the next point added starts a new figure; otherwise the
/// <c>Add*</c> methods that GDI+ documents as connecting (lines, curves, arcs, Béziers) continue the open figure.</para>
/// <para>Malformed data (from <c>new GraphicsPath(points, types)</c>) is read leniently: unknown segment types are
/// lines, an incomplete Bézier group becomes lines, and any point after a closed point starts a new figure.</para>
/// </remarks>
internal sealed partial class PathGeometry : IPathSink
{
	private PointF[] points;
	private byte[] types;
	private int count;
	private bool startNewFigure = true;

	/// <summary>Initializes a new instance of the <see cref="PathGeometry"/> class.Initializes an empty path.</summary>
	public PathGeometry(FillRule fillRule = FillRule.EvenOdd)
	{
		this.points = new PointF[16];
		this.types = new byte[16];
		this.FillRule = fillRule;
	}

	/// <summary>Initializes a new instance of the <see cref="PathGeometry"/> class.Initializes a path from GDI+ path data (copied). The arrays must have the same length.</summary>
	public PathGeometry(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, FillRule fillRule = FillRule.EvenOdd)
	{
		if (points.Length != types.Length)
		{
			throw new ArgumentException("Points and types must have the same length.");
		}

		this.points = new PointF[Math.Max(16, points.Length)];
		this.types = new byte[this.points.Length];
		points.CopyTo(this.points);
		types.CopyTo(this.types);
		this.count = points.Length;
		this.FillRule = fillRule;
		this.startNewFigure = this.count == 0 || (types[^1] & (byte)PathPointFlags.CloseSubpath) != 0;
	}

	/// <summary>Gets or sets the fill rule (GDI+ <c>FillMode</c>: Alternate = even-odd, the default).</summary>
	public FillRule FillRule { get; set; }

	/// <summary>Gets the number of points.</summary>
	public int Count => this.count;

	/// <summary>Gets the number of points the buffers hold without growing.</summary>
	public int Capacity => this.points.Length;

	/// <summary>Gets the points.</summary>
	public ReadOnlySpan<PointF> Points => new(this.points, 0, this.count);

	/// <summary>Gets the point types.</summary>
	public ReadOnlySpan<byte> Types => new(this.types, 0, this.count);

	/// <summary>Gets a value indicating whether gets whether the path contains Bézier segments.</summary>
	public bool HasCurves
	{
		get
		{
			for (int i = 0; i < this.count; i++)
			{
				if ((this.types[i] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Bezier)
				{
					return true;
				}
			}

			return false;
		}
	}

	/// <summary>Gets the last point, or <see cref="PointF.Empty"/> when the path is empty.</summary>
	public PointF LastPoint => this.count > 0 ? this.points[this.count - 1] : PointF.Empty;

	/// <summary>Returns a deep copy.</summary>
	public PathGeometry Clone()
	{
		var clone = new PathGeometry(this.Points, this.Types, this.FillRule);
		clone.startNewFigure = this.startNewFigure;
		return clone;
	}

	/// <summary>Removes all points.</summary>
	public void Reset()
	{
		this.count = 0;
		this.startNewFigure = true;
	}

	/// <summary>Ends the open figure without closing it; the next point starts a new figure.</summary>
	public void StartFigure() => this.startNewFigure = true;

	/// <summary>Closes the open figure (marks its last point); the next point starts a new figure.</summary>
	public void CloseFigure()
	{
		if (this.count > 0 && !this.startNewFigure)
		{
			this.types[this.count - 1] |= (byte)PathPointFlags.CloseSubpath;
		}

		this.startNewFigure = true;
	}

	/// <summary>Closes every figure (GDI+ <c>CloseAllFigures</c>).</summary>
	public void CloseAllFigures()
	{
		for (int i = 0; i < this.count; i++)
		{
			if (i == this.count - 1 || (this.types[i + 1] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Start)
			{
				this.types[i] |= (byte)PathPointFlags.CloseSubpath;
			}
		}

		this.startNewFigure = true;
	}

	/// <summary>Sets a marker on the last point (GDI+ <c>SetMarkers</c>).</summary>
	public void SetMarker()
	{
		if (this.count > 0)
		{
			this.types[this.count - 1] |= (byte)PathPointFlags.PathMarker;
		}
	}

	/// <summary>Removes all markers (GDI+ <c>ClearMarkers</c>).</summary>
	public void ClearMarkers()
	{
		for (int i = 0; i < this.count; i++)
		{
			this.types[i] &= unchecked((byte)~PathPointFlags.PathMarker);
		}
	}

	/// <summary>Replaces the contents with the given data.</summary>
	public void SetData(ReadOnlySpan<PointF> newPoints, ReadOnlySpan<byte> newTypes)
	{
		if (newPoints.Length != newTypes.Length)
		{
			throw new ArgumentException("Points and types must have the same length.");
		}

		this.count = 0;
		this.EnsureCapacity(newPoints.Length);
		newPoints.CopyTo(this.points);
		newTypes.CopyTo(this.types);
		this.count = newPoints.Length;
		this.startNewFigure = this.count == 0 || (newTypes[^1] & (byte)PathPointFlags.CloseSubpath) != 0;
	}

	/// <summary>Transforms every point.</summary>
	public void Transform(in Matrix3x2 matrix)
	{
		if (matrix.IsIdentity)
		{
			return;
		}

		for (int i = 0; i < this.count; i++)
		{
			this.points[i] = GeometryMath.Transform(matrix, this.points[i]);
		}
	}

	/// <summary>Writes the path to <paramref name="sink"/> (figures, lines, cubics, closes).</summary>
	public void Replay(IPathSink sink)
	{
		var reader = new FigureReader(this.Points, this.Types);
		while (reader.NextFigure(out int start, out int end, out bool closed))
		{
			sink.MoveTo(this.points[start]);
			int i = start + 1;
			while (i <= end)
			{
				if (reader.IsBezierAt(i, end))
				{
					sink.CubicTo(this.points[i], this.points[i + 1], this.points[i + 2]);
					i += 3;
				}
				else
				{
					sink.LineTo(this.points[i]);
					i++;
				}
			}

			if (closed)
			{
				sink.Close();
			}
		}
	}

	/// <inheritdoc/>
	void IPathSink.MoveTo(PointF point)
	{
		this.startNewFigure = true;
		this.Append(point, PathPointFlags.Start);
	}

	/// <inheritdoc/>
	void IPathSink.LineTo(PointF point)
	{
		this.Append(point, PathPointFlags.Line);
	}

	/// <inheritdoc/>
	void IPathSink.QuadraticTo(PointF control, PointF end)
	{
		// Degree elevation: c1 = p0 + 2/3 (c − p0), c2 = end + 2/3 (c − end).
		PointF p0 = this.startNewFigure || this.count == 0 ? control : this.points[this.count - 1];
		var c1 = new PointF(p0.X + (2f / 3f * (control.X - p0.X)), p0.Y + (2f / 3f * (control.Y - p0.Y)));
		var c2 = new PointF(end.X + (2f / 3f * (control.X - end.X)), end.Y + (2f / 3f * (control.Y - end.Y)));
		this.AppendBezier(c1, c2, end);
	}

	/// <inheritdoc/>
	void IPathSink.CubicTo(PointF control1, PointF control2, PointF end)
	{
		this.AppendBezier(control1, control2, end);
	}

	/// <inheritdoc/>
	void IPathSink.Close() => this.CloseFigure();

	/// <summary>Appends a point; it becomes a start point when a new figure is pending.</summary>
	internal void Append(PointF point, PathPointFlags type)
	{
		if (this.startNewFigure || this.count == 0)
		{
			type = PathPointFlags.Start;
			this.startNewFigure = false;
		}

		this.EnsureCapacity(this.count + 1);
		this.points[this.count] = point;
		this.types[this.count] = (byte)type;
		this.count++;
	}

	/// <summary>Appends the first point of a connecting shape: it starts a figure when one is pending, is skipped
	/// when it equals the current point, and is otherwise joined with a line.</summary>
	// GDI+ parity: unverified (whether GDI+ drops the connecting point when it equals the last point, e.g. AddLine
	// after AddLine sharing an end point: 3 points expected, not 4).
	internal void AppendConnecting(PointF point)
	{
		if (!this.startNewFigure && this.count > 0 && this.points[this.count - 1] == point)
		{
			return;
		}

		this.Append(point, PathPointFlags.Line);
	}

	/// <summary>Appends a cubic Bézier from the current point.</summary>
	internal void AppendBezier(PointF c1, PointF c2, PointF end)
	{
		if (this.startNewFigure || this.count == 0)
		{
			// A curve needs a current point; GDI+ data cannot start with a Bézier point.
			this.Append(c1, PathPointFlags.Start);
		}

		this.EnsureCapacity(this.count + 3);
		this.points[this.count] = c1;
		this.points[this.count + 1] = c2;
		this.points[this.count + 2] = end;
		this.types[this.count] = this.types[this.count + 1] = this.types[this.count + 2] = (byte)PathPointFlags.Bezier;
		this.count += 3;
	}

	private void EnsureCapacity(int needed)
	{
		if (needed > this.points.Length)
		{
			int size = Math.Max(needed, checked(this.points.Length * 2));
			Array.Resize(ref this.points, size);
			Array.Resize(ref this.types, size);
		}
	}

	/// <summary>
	/// Reads figures and segments from GDI+ path data with lenient rules for malformed data (see
	/// <see cref="PathGeometry"/>).
	/// </summary>
	internal ref struct FigureReader
	{
		private readonly ReadOnlySpan<byte> types;
		private readonly int count;
		private int next;

		/// <summary>Initializes a new instance of the <see cref="FigureReader"/> struct.Initializes a reader.</summary>
		public FigureReader(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types)
		{
			this.types = types;
			this.count = Math.Min(points.Length, types.Length);
			this.next = 0;
		}

		/// <summary>Reads the next figure: points <paramref name="start"/>..<paramref name="end"/> inclusive.</summary>
		public bool NextFigure(out int start, out int end, out bool closed)
		{
			start = this.next;
			if (start >= this.count)
			{
				end = -1;
				closed = false;
				return false;
			}

			int i = start;
			closed = false;
			while (true)
			{
				if ((this.types[i] & (byte)PathPointFlags.CloseSubpath) != 0)
				{
					closed = true;
					break;
				}

				if (i + 1 >= this.count || (this.types[i + 1] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Start)
				{
					break;
				}

				i++;
			}

			end = i;
			this.next = i + 1;
			return true;
		}

		/// <summary>Whether a complete Bézier group (three points) starts at <paramref name="i"/> within the figure.</summary>
		public readonly bool IsBezierAt(int i, int end)
			=> i + 2 <= end
				&& (this.types[i] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Bezier
				&& (this.types[i + 1] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Bezier
				&& (this.types[i + 2] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Bezier;
	}
}
