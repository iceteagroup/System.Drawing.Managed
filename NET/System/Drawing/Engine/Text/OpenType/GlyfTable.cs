// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// TrueType outlines: the <c>loca</c> and <c>glyf</c> tables (OpenType 1.9 "glyf — Glyph Data", Apple TrueType
/// Reference Manual "glyf"). Simple glyphs, composite glyphs with every flag and transform, and point matching.
/// Quadratic contours are emitted with their implied on-curve points.
/// </summary>
internal sealed class GlyfTable
{
	private const int OnCurve = 0x01;
	private const int XShort = 0x02;
	private const int YShort = 0x04;
	private const int Repeat = 0x08;
	private const int XSameOrPositive = 0x10;
	private const int YSameOrPositive = 0x20;

	private const int Arg1And2AreWords = 0x0001;
	private const int ArgsAreXYValues = 0x0002;
	private const int WeHaveAScale = 0x0008;
	private const int MoreComponents = 0x0020;
	private const int WeHaveAnXAndYScale = 0x0040;
	private const int WeHaveATwoByTwo = 0x0080;
	private const int ScaledComponentOffset = 0x0800;
	private const int UnscaledComponentOffset = 0x1000;

	[ThreadStatic]
	private static GlyphPoints? threadPoints;

	private readonly FontData file;
	private readonly int glyfOffset;
	private readonly int glyfLength;
	private readonly int locaOffset;
	private readonly bool longOffsets;

	/// <summary>Initializes a new instance of the <see cref="GlyfTable"/> class.</summary>
	/// <remarks>Initializes the table over the font file.</remarks>
	/// <param name="file">The font file.</param>
	/// <param name="glyf">The <c>glyf</c> record.</param>
	/// <param name="loca">The <c>loca</c> record.</param>
	/// <param name="indexToLocFormat">The <c>head.indexToLocFormat</c>.</param>
	/// <param name="numGlyphs">The <c>maxp.numGlyphs</c> (bounded by the <c>loca</c> size here).</param>
	public GlyfTable(FontData file, TableRecord glyf, TableRecord loca, int indexToLocFormat, int numGlyphs)
	{
		this.file = file;
		this.glyfOffset = glyf.Offset;
		this.glyfLength = glyf.Length;
		this.locaOffset = loca.Offset;
		this.longOffsets = indexToLocFormat != 0;
		int entries = loca.Length / (this.longOffsets ? 4 : 2);
		this.GlyphCount = Math.Max(0, Math.Min(numGlyphs, entries - 1));
	}

	/// <summary>Gets the number of glyphs addressable through <c>loca</c>.</summary>
	public int GlyphCount { get; }

	/// <summary>Returns the byte range of <paramref name="glyph"/> inside <c>glyf</c> (length 0 for empty glyphs).</summary>
	public bool TryGetRange(int glyph, out int offset, out int length)
	{
		offset = length = 0;
		if ((uint)glyph >= (uint)this.GlyphCount)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.file.Span;
		long start, end;
		if (this.longOffsets)
		{
			start = BigEndian.U32(d, this.locaOffset + (4 * glyph));
			end = BigEndian.U32(d, this.locaOffset + (4 * glyph) + 4);
		}
		else
		{
			start = 2L * BigEndian.U16(d, this.locaOffset + (2 * glyph));
			end = 2L * BigEndian.U16(d, this.locaOffset + (2 * glyph) + 2);
		}

		if (end <= start)
		{
			// Empty glyph (or decreasing offsets, tolerated as empty).
			return true;
		}

		if (end > this.glyfLength)
		{
			return false;
		}

		offset = this.glyfOffset + (int)start;
		length = (int)(end - start);
		return true;
	}

	/// <summary>Reads the bounding box stored in the glyph header, or returns false for empty or missing glyphs.</summary>
	public bool TryGetStoredBounds(int glyph, out short xMin, out short yMin, out short xMax, out short yMax)
	{
		xMin = yMin = xMax = yMax = 0;
		if (!this.TryGetRange(glyph, out int offset, out int length) || length < 10)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.file.Span;
		xMin = BigEndian.I16(d, offset + 2);
		yMin = BigEndian.I16(d, offset + 4);
		xMax = BigEndian.I16(d, offset + 6);
		yMax = BigEndian.I16(d, offset + 8);
		return true;
	}

	/// <summary>Returns whether <paramref name="glyph"/> is a composite glyph.</summary>
	public bool IsComposite(int glyph)
		=> this.TryGetRange(glyph, out int offset, out int length) && length >= 10 && BigEndian.I16(this.file.Span, offset) < 0;

	/// <summary>
	/// Decodes <paramref name="glyph"/> (composites resolved) and emits it into <paramref name="sink"/> in font units.
	/// </summary>
	/// <exception cref="InvalidDataException">The glyph data is malformed or exceeds a limit.</exception>
	public void Decompose(int glyph, IPathSink sink)
		=> this.Decompose(glyph, sink, null, null);

	/// <summary>
	/// Decodes <paramref name="glyph"/> of the instance <paramref name="variation"/> of a variable font (its gvar
	/// deltas applied to the points and the component offsets) and emits it into <paramref name="sink"/>.
	/// </summary>
	/// <exception cref="InvalidDataException">The glyph data is malformed or exceeds a limit.</exception>
	public void Decompose(int glyph, IPathSink sink, GvarTable? gvar, FontVariation? variation)
	{
		GlyphPoints points = threadPoints ??= new GlyphPoints();
		points.Clear();
		int components = 0;
		this.Load(glyph, points, 0, ref components, gvar, variation);
		Emit(points, sink);
	}

	/// <summary>
	/// Returns the advance width delta of <paramref name="glyph"/> at <paramref name="variation"/> from its phantom
	/// points (variable fonts without HVAR).
	/// </summary>
	public float GetPhantomAdvanceDelta(int glyph, GvarTable gvar, FontVariation variation)
	{
		if (!this.TryGetRange(glyph, out int offset, out int length) || length < 10)
		{
			return 0F;
		}

		ReadOnlySpan<byte> g = BigEndian.Slice(this.file.Span, offset, length);
		short contours = BigEndian.I16(g, 0);
		int n = contours >= 0 ? (contours == 0 ? 0 : BigEndian.U16(g, 10 + (2 * (contours - 1))) + 1) : CountComponents(g);
		var dx = new float[n + 4];
		var dy = new float[n + 4];
		gvar.AddDeltas(glyph, variation, default, default, default, dx, dy);
		return dx[n + 1] - dx[n];
	}

	/// <summary>Decodes <paramref name="glyph"/> into points without emitting (point and contour counts for tests).</summary>
	internal GlyphPoints LoadPoints(int glyph)
	{
		var points = new GlyphPoints();
		int components = 0;
		this.Load(glyph, points, 0, ref components, null, null);
		return points;
	}

	/// <summary>Emits the contours of <paramref name="points"/> into <paramref name="sink"/>.</summary>
	internal static void Emit(GlyphPoints points, IPathSink sink)
	{
		int start = 0;
		for (int c = 0; c < points.ContourCount; c++)
		{
			int end = points.ContourEnds[c];
			int count = end - start + 1;
			if (count >= 2)
			{
				EmitContour(points, start, end, sink);
			}

			start = end + 1;
		}
	}

	private static void EmitContour(GlyphPoints pts, int start, int end, IPathSink sink)
	{
		PointF first;
		int from, to;
		if (pts.On[start])
		{
			first = pts.Point(start);
			from = start + 1;
			to = end;
		}
		else if (pts.On[end])
		{
			first = pts.Point(end);
			from = start;
			to = end - 1;
		}
		else
		{
			first = Mid(pts.Point(end), pts.Point(start));
			from = start;
			to = end;
		}

		sink.MoveTo(first);
		bool hasControl = false;
		PointF control = default;
		for (int i = from; i <= to; i++)
		{
			PointF p = pts.Point(i);
			if (pts.On[i])
			{
				if (hasControl)
				{
					sink.QuadraticTo(control, p);
					hasControl = false;
				}
				else
				{
					sink.LineTo(p);
				}
			}
			else
			{
				if (hasControl)
				{
					sink.QuadraticTo(control, Mid(control, p));
				}

				control = p;
				hasControl = true;
			}
		}

		if (hasControl)
		{
			sink.QuadraticTo(control, first);
		}

		sink.Close();
	}

	private static PointF Mid(PointF a, PointF b) => new((a.X + b.X) * 0.5F, (a.Y + b.Y) * 0.5F);

	private void Load(int glyph, GlyphPoints points, int depth, ref int components, GvarTable? gvar, FontVariation? variation)
	{
		if (depth > FontLimits.MaxCompositeDepth)
		{
			throw BigEndian.Invalid("Composite glyphs are nested too deeply.");
		}

		if (!this.TryGetRange(glyph, out int offset, out int length))
		{
			throw BigEndian.Invalid("Glyph data out of range.");
		}

		if (length == 0)
		{
			return;
		}

		ReadOnlySpan<byte> g = BigEndian.Slice(this.file.Span, offset, length);
		short contours = BigEndian.I16(g, 0);
		if (contours >= 0)
		{
			int first = points.Count, firstContour = points.ContourCount;
			LoadSimple(g, contours, points, out _, out _);
			if (gvar is not null && variation is not null)
			{
				VarySimple(glyph, points, first, firstContour, gvar, variation);
			}
		}
		else
		{
			float[]? offsets = null;
			if (gvar is not null && variation is not null)
			{
				// One delta per component (its offset), then the four phantom points.
				int count = CountComponents(g);
				var dx = new float[count + 4];
				var dy = new float[count + 4];
				if (gvar.AddDeltas(glyph, variation, default, default, default, dx, dy))
				{
					offsets = new float[2 * count];
					for (int i = 0; i < count; i++)
					{
						offsets[2 * i] = dx[i];
						offsets[(2 * i) + 1] = dy[i];
					}
				}
			}

			this.LoadComposite(g, points, depth, ref components, gvar, variation, offsets);
		}
	}

	/// <summary>Moves the points of the simple glyph just loaded at <paramref name="first"/> by its gvar deltas.</summary>
	private static void VarySimple(int glyph, GlyphPoints points, int first, int firstContour, GvarTable gvar, FontVariation variation)
	{
		int n = points.Count - first;
		if (n == 0)
		{
			return;
		}

		float[] x = points.X.AsSpan(first, n).ToArray();
		float[] y = points.Y.AsSpan(first, n).ToArray();
		int[] ends = new int[points.ContourCount - firstContour];
		for (int c = 0; c < ends.Length; c++)
		{
			ends[c] = points.ContourEnds[firstContour + c] - first;
		}

		var dx = new float[n + 4];
		var dy = new float[n + 4];
		if (!gvar.AddDeltas(glyph, variation, x, y, ends, dx, dy))
		{
			return;
		}

		for (int i = 0; i < n; i++)
		{
			points.X[first + i] += dx[i];
			points.Y[first + i] += dy[i];
		}
	}

	/// <summary>Returns the number of components of the composite glyph <paramref name="g"/>.</summary>
	internal static int CountComponents(ReadOnlySpan<byte> g)
	{
		var r = new BigEndianReader(g, 10);
		int count = 0;
		int flags;
		do
		{
			flags = r.U16();
			r.Skip(2 + ((flags & Arg1And2AreWords) != 0 ? 4 : 2));
			r.Skip((flags & WeHaveAScale) != 0 ? 2 : (flags & WeHaveAnXAndYScale) != 0 ? 4 : (flags & WeHaveATwoByTwo) != 0 ? 8 : 0);
			count++;
		}
		while ((flags & MoreComponents) != 0 && count < FontLimits.MaxCompositeComponents);

		return count;
	}

	/// <summary>
	/// Appends the points and contours of the simple glyph <paramref name="g"/> to <paramref name="points"/> and
	/// returns where its instructions are inside <paramref name="g"/>.
	/// </summary>
	/// <param name="g">The glyph data (header included).</param>
	/// <param name="contours">The number of contours (from the header).</param>
	/// <param name="points">The receiving points (font units).</param>
	/// <param name="instructionOffset">The offset of the instructions inside <paramref name="g"/>.</param>
	/// <param name="instructionLength">The length of the instructions.</param>
	/// <exception cref="InvalidDataException">The glyph data is malformed or exceeds a limit.</exception>
	internal static void LoadSimple(ReadOnlySpan<byte> g, int contours, GlyphPoints points, out int instructionOffset, out int instructionLength)
	{
		instructionOffset = instructionLength = 0;
		if (contours == 0)
		{
			return;
		}

		var r = new BigEndianReader(g, 10);
		int baseIndex = points.Count;
		int[] ends = new int[contours];
		int last = -1;
		for (int i = 0; i < contours; i++)
		{
			int e = r.U16();
			if (e < last)
			{
				throw BigEndian.Invalid("Contour end points are not increasing.");
			}

			ends[i] = e;
			last = e;
		}

		int numPoints = last + 1;
		if (points.Count + numPoints > FontLimits.MaxGlyphPoints)
		{
			throw BigEndian.Invalid("The glyph has too many points.");
		}

		instructionLength = r.U16();
		instructionOffset = r.Position;
		r.Skip(instructionLength);

		// numPoints is at most 65536 (bounded above), so this allocation is bounded.
		Span<byte> flags = numPoints <= 1024 ? stackalloc byte[numPoints] : new byte[numPoints];
		for (int i = 0; i < numPoints;)
		{
			byte f = r.U8();
			flags[i++] = f;
			if ((f & Repeat) != 0)
			{
				int n = r.U8();
				for (int k = 0; k < n && i < numPoints; k++)
				{
					flags[i++] = f;
				}
			}
		}

		points.EnsureCapacity(points.Count + numPoints);
		int x = 0;
		for (int i = 0; i < numPoints; i++)
		{
			byte f = flags[i];
			if ((f & XShort) != 0)
			{
				int dx = r.U8();
				x += (f & XSameOrPositive) != 0 ? dx : -dx;
			}
			else if ((f & XSameOrPositive) == 0)
			{
				x += r.I16();
			}

			points.Add(x, 0, (f & OnCurve) != 0);
		}

		int y = 0;
		for (int i = 0; i < numPoints; i++)
		{
			byte f = flags[i];
			if ((f & YShort) != 0)
			{
				int dy = r.U8();
				y += (f & YSameOrPositive) != 0 ? dy : -dy;
			}
			else if ((f & YSameOrPositive) == 0)
			{
				y += r.I16();
			}

			points.Y[baseIndex + i] = y;
		}

		foreach (int e in ends)
		{
			points.AddContourEnd(baseIndex + e);
		}
	}

	private void LoadComposite(ReadOnlySpan<byte> g, GlyphPoints points, int depth, ref int components, GvarTable? gvar, FontVariation? variation, float[]? offsets)
	{
		var r = new BigEndianReader(g, 10);
		int flags;
		int component = 0;
		do
		{
			if (++components > FontLimits.MaxCompositeComponents)
			{
				throw BigEndian.Invalid("The composite glyph has too many components.");
			}

			flags = r.U16();
			int glyphIndex = r.U16();
			int arg1, arg2;
			if ((flags & Arg1And2AreWords) != 0)
			{
				if ((flags & ArgsAreXYValues) != 0)
				{
					arg1 = r.I16();
					arg2 = r.I16();
				}
				else
				{
					arg1 = r.U16();
					arg2 = r.U16();
				}
			}
			else if ((flags & ArgsAreXYValues) != 0)
			{
				arg1 = r.I8();
				arg2 = r.I8();
			}
			else
			{
				arg1 = r.U8();
				arg2 = r.U8();
			}

			float a = 1, b = 0, c = 0, d = 1;
			if ((flags & WeHaveAScale) != 0)
			{
				a = d = r.F2Dot14();
			}
			else if ((flags & WeHaveAnXAndYScale) != 0)
			{
				a = r.F2Dot14();
				d = r.F2Dot14();
			}
			else if ((flags & WeHaveATwoByTwo) != 0)
			{
				a = r.F2Dot14();
				b = r.F2Dot14();
				c = r.F2Dot14();
				d = r.F2Dot14();
			}

			// Load the component into a scratch buffer, transform it, then position it.
			var child = new GlyphPoints();
			this.Load(glyphIndex, child, depth + 1, ref components, gvar, variation);
			for (int i = 0; i < child.Count; i++)
			{
				float px = child.X[i], py = child.Y[i];
				child.X[i] = (px * a) + (py * c);
				child.Y[i] = (px * b) + (py * d);
			}

			float dx, dy;
			if ((flags & ArgsAreXYValues) != 0)
			{
				dx = arg1;
				dy = arg2;
				if (offsets is not null && (2 * component) + 1 < offsets.Length)
				{
					dx += offsets[2 * component];
					dy += offsets[(2 * component) + 1];
				}

				// OpenType default: offsets are not scaled (UNSCALED_COMPONENT_OFFSET); Apple fonts may ask otherwise.
				if ((flags & ScaledComponentOffset) != 0 && (flags & UnscaledComponentOffset) == 0)
				{
					float sx = MathF.Sqrt((a * a) + (b * b));
					float sy = MathF.Sqrt((c * c) + (d * d));
					dx *= sx;
					dy *= sy;
				}
			}
			else
			{
				// Point matching: align the child's point arg2 with the parent's (already composed) point arg1.
				if (arg1 >= points.Count || arg2 >= child.Count)
				{
					throw BigEndian.Invalid("Composite point index out of range.");
				}

				dx = points.X[arg1] - child.X[arg2];
				dy = points.Y[arg1] - child.Y[arg2];
			}

			if (points.Count + child.Count > FontLimits.MaxGlyphPoints)
			{
				throw BigEndian.Invalid("The glyph has too many points.");
			}

			int baseIndex = points.Count;
			points.EnsureCapacity(baseIndex + child.Count);
			for (int i = 0; i < child.Count; i++)
			{
				points.Add(child.X[i] + dx, child.Y[i] + dy, child.On[i]);
			}

			for (int i = 0; i < child.ContourCount; i++)
			{
				points.AddContourEnd(baseIndex + child.ContourEnds[i]);
			}

			component++;
		}
		while ((flags & MoreComponents) != 0);
	}
}
