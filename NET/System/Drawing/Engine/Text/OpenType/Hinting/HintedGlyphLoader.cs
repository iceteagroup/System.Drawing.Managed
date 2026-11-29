// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// Loads a TrueType glyph and grid-fits it: scales the points to 26.6 pixels, adds the four phantom points, runs the
/// glyph program (each component of a composite with its own program, then the composite's program over the
/// assembled points; OpenType "glyf" composite flags <c>ROUND_XY_TO_GRID</c>, <c>USE_MY_METRICS</c>,
/// <c>WE_HAVE_INSTRUCTIONS</c>) and returns the hinted outline in pixels (y down, origin on the baseline) with the
/// hinted advance width.
/// </summary>
internal static class HintedGlyphLoader
{
	private const int ArgsAreWords = 0x0001;
	private const int ArgsAreXYValues = 0x0002;
	private const int RoundXYToGrid = 0x0004;
	private const int WeHaveAScale = 0x0008;
	private const int MoreComponents = 0x0020;
	private const int WeHaveAnXAndYScale = 0x0040;
	private const int WeHaveATwoByTwo = 0x0080;
	private const int WeHaveInstructions = 0x0100;
	private const int UseMyMetrics = 0x0200;
	private const int ScaledComponentOffset = 0x0800;
	private const int UnscaledComponentOffset = 0x1000;

	/// <summary>
	/// Hints <paramref name="glyph"/> at <paramref name="size"/>. Returns false (and nothing) when the glyph data is
	/// malformed or a program fails: the caller then uses the unhinted outline.
	/// </summary>
	/// <param name="face">The hinting data.</param>
	/// <param name="size">The size snapshot (usable).</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="outline">The hinted outline in pixels, y down, origin on the baseline.</param>
	/// <param name="advance">The hinted advance width in whole pixels.</param>
	/// <returns>Whether the glyph was hinted.</returns>
	/// <param name="dropout">The dropout control for aliased rendering (see <see cref="GraphicsState.Dropout"/>).</param>
	public static bool TryHint(HintingFace face, HintedSize size, int glyph, out GlyphOutline outline, out int advance, out byte dropout)
		=> TryHint(face, size, glyph, verticalOnly: false, out outline, out advance, out dropout);

	/// <summary>
	/// Hints <paramref name="glyph"/>; with <paramref name="verticalOnly"/> the hinted outline keeps the horizontal
	/// positions of the scaled (unhinted) points and origin (<see cref="HintingMode.Subpixel"/>).
	/// </summary>
	/// <param name="face">The hinting data.</param>
	/// <param name="size">The size snapshot (usable).</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="verticalOnly">Whether only the vertical positions of the hinted points are kept.</param>
	/// <param name="outline">The hinted outline in pixels, y down, origin on the baseline.</param>
	/// <param name="advance">The hinted advance width in whole pixels.</param>
	/// <param name="dropout">The dropout control for aliased rendering.</param>
	/// <returns>Whether the glyph was hinted.</returns>
	public static bool TryHint(HintingFace face, HintedSize size, int glyph, bool verticalOnly, out GlyphOutline outline, out int advance, out byte dropout)
	{
		outline = GlyphOutline.Empty;
		advance = 0;
		dropout = size.State.Dropout;
		TrueTypeInterpreter interpreter = TrueTypeInterpreter.Rent();
		try
		{
			interpreter.Budget = HintingLimits.MaxGlyphInstructions;
			var result = new Points();
			int components = 0;
			Load(face, size, interpreter, glyph, 0, ref components, result);
			outline = ToOutline(result, verticalOnly, out advance);
			if (result.Programs > 0)
			{
				dropout = interpreter.Dropout;
			}

			return true;
		}
		catch (Exception ex) when (ex is HintingException or InvalidDataException or OverflowException)
		{
			return false;
		}
		finally
		{
			TrueTypeInterpreter.Return(interpreter);
		}
	}

	private static GlyphOutline ToOutline(Points r, bool verticalOnly, out int advance)
	{
		int originX = verticalOnly ? r.PhantomOrgX[0] : RoundPixel(r.PhantomCurX[0]);
		advance = Math.Max(0, RoundPixel(r.PhantomCurX[1] - r.PhantomCurX[0]) / 64);
		if (r.Count == 0)
		{
			return GlyphOutline.Empty;
		}

		int[] xs = verticalOnly ? r.OrgX : r.CurX;
		var points = new GlyphPoints();
		points.EnsureCapacity(r.Count);
		for (int i = 0; i < r.Count; i++)
		{
			points.Add((xs[i] - originX) / 64F, -r.CurY[i] / 64F, r.On[i]);
		}

		for (int c = 0; c < r.ContourCount; c++)
		{
			points.AddContourEnd(r.ContourEnds[c]);
		}

		var builder = new GlyphOutlineBuilder();
		GlyfTable.Emit(points, builder);
		return builder.ToOutline();
	}

	/// <summary>Rounds 26.6 to whole pixels, halves up (the TrueType rounding).</summary>
	private static int RoundPixel(int v) => (int)(Math.Floor((v + 32) / 64.0) * 64);

	private static int Scale(double fu, double scale) => (int)Math.Floor((fu * scale) + 0.5);

	private static void Load(HintingFace face, HintedSize size, TrueTypeInterpreter interpreter, int glyph, int depth, ref int components, Points result)
	{
		if (depth > FontLimits.MaxCompositeDepth)
		{
			throw BigEndian.Invalid("Composite glyphs are nested too deeply.");
		}

		OpenTypeFace font = face.Face;
		GlyfTable glyf = font.Glyf!;
		if (!glyf.TryGetRange(glyph, out int offset, out int length))
		{
			throw BigEndian.Invalid("Glyph data out of range.");
		}

		double scale = size.Scale;
		short xMin = 0, yMax = 0;
		if (length >= 10)
		{
			xMin = BigEndian.I16(face.File.Span, offset + 2);
			yMax = BigEndian.I16(face.File.Span, offset + 8);
		}

		ReadOnlySpan<byte> g = length == 0 ? default : BigEndian.Slice(face.File.Span, offset, length);
		short contours = length == 0 ? (short)0 : BigEndian.I16(g, 0);
		GlyphPoints? points = null;
		int instructionOffset = 0, instructionLength = 0;
		int count = 0;
		if (contours >= 0 && length > 0)
		{
			points = new GlyphPoints();
			GlyfTable.LoadSimple(g, contours, points, out instructionOffset, out instructionLength);
			count = points.Count;
		}

		// An instance of a variable font: its gvar deltas, one per point (simple glyphs) or component offset
		// (composites), then the four phantom points. Hinting sees the varied points (FreeType and GDI alike).
		float[]? dx = null, dy = null;
		if (font.Variation is { } variation && font.Gvar is { } gvar)
		{
			if (contours < 0)
			{
				count = GlyfTable.CountComponents(g);
			}

			dx = new float[count + 4];
			dy = new float[count + 4];
			bool varied = points is not null
				? gvar.AddDeltas(glyph, variation, points.X.AsSpan(0, count), points.Y.AsSpan(0, count), points.ContourEnds.AsSpan(0, points.ContourCount), dx, dy)
				: gvar.AddDeltas(glyph, variation, default, default, default, dx, dy);
			if (!varied)
			{
				dx = dy = null;
			}
		}

		// Phantom points: origin, advance, top origin and advance height (OpenType "Instructing TrueType Glyphs"). An
		// instance's advance is HVAR's (the phantom points then keep their horizontal place), else the gvar phantom
		// deltas move them, in 1/64 font units like the outline points.
		int lsb = font.GetLeftSideBearing(glyph);
		double pp1 = xMin - lsb;
		double pp2 = pp1 + font.GetAdvanceWidth(glyph);
		double pp3 = yMax + font.GetTopSideBearing(glyph);
		double pp4 = pp3 - font.GetAdvanceHeight(glyph);
		if (dx is not null && dy is not null)
		{
			if (!font.HasAdvanceVariations)
			{
				pp2 = pp1 + font.GetDefaultAdvanceWidth(glyph) + RoundSixtyFourths(dx[count + 1]);
				pp1 += RoundSixtyFourths(dx[count]);
			}

			pp3 += RoundSixtyFourths(dy[count + 2]);
			pp4 += RoundSixtyFourths(dy[count + 3]);
		}

		result.SetPhantom(Scale(pp1, scale), Scale(pp2, scale), Scale(pp3, scale), Scale(pp4, scale));

		if (length == 0)
		{
			return;
		}

		if (points is not null)
		{
			result.EnsureCapacity(count, points.ContourCount);
			for (int i = 0; i < count; i++)
			{
				// The varied points keep their deltas in 1/64 font units (FreeType scales these unrounded points too).
				double fx = points.X[i], fy = points.Y[i];
				if (dx is not null && dy is not null)
				{
					fx += RoundSixtyFourths(dx[i]);
					fy += RoundSixtyFourths(dy[i]);
				}

				int x = Scale(fx, scale);
				int y = Scale(fy, scale);
				result.Add(x, y, x, y, points.On[i]);
			}

			for (int c = 0; c < points.ContourCount; c++)
			{
				result.AddContourEnd(points.ContourEnds[c]);
			}

			if (instructionLength > 0)
			{
				Run(face, size, interpreter, result, offset + instructionOffset, instructionLength);
			}

			return;
		}

		LoadComposite(face, size, interpreter, g, offset, depth, dx, dy, ref components, result);
	}

	/// <summary>Rounds a delta in font units to whole units, halves up (component offsets are whole units).</summary>
	private static double RoundUnits(float delta) => Math.Floor(delta + 0.5);

	/// <summary>Rounds a delta in font units to 1/64 units, halves up (the precision FreeType keeps for points).</summary>
	private static double RoundSixtyFourths(float delta) => Math.Floor((delta * 64.0) + 0.5) / 64.0;

	private static void LoadComposite(HintingFace face, HintedSize size, TrueTypeInterpreter interpreter, ReadOnlySpan<byte> g, int glyphOffset, int depth, float[]? offsetDx, float[]? offsetDy, ref int components, Points result)
	{
		var r = new BigEndianReader(g, 10);
		double scale = size.Scale;
		int flags;
		int component = 0;
		bool instructions = false;
		do
		{
			if (++components > FontLimits.MaxCompositeComponents)
			{
				throw BigEndian.Invalid("The composite glyph has too many components.");
			}

			flags = r.U16();
			int glyphIndex = r.U16();
			int arg1, arg2;
			if ((flags & ArgsAreWords) != 0)
			{
				arg1 = (flags & ArgsAreXYValues) != 0 ? r.I16() : r.U16();
				arg2 = (flags & ArgsAreXYValues) != 0 ? r.I16() : r.U16();
			}
			else
			{
				arg1 = (flags & ArgsAreXYValues) != 0 ? r.I8() : r.U8();
				arg2 = (flags & ArgsAreXYValues) != 0 ? r.I8() : r.U8();
			}

			double a = 1, b = 0, c = 0, d = 1;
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

			instructions |= (flags & WeHaveInstructions) != 0;

			var child = new Points();
			Load(face, size, interpreter, glyphIndex, depth + 1, ref components, child);
			result.Programs += child.Programs;
			bool transformed = a != 1 || b != 0 || c != 0 || d != 1;
			if (transformed)
			{
				child.Transform(a, b, c, d);
			}

			int orgDx, orgDy, curDx, curDy;
			if ((flags & ArgsAreXYValues) != 0)
			{
				double dx = arg1, dy = arg2;
				if (offsetDx is not null && offsetDy is not null && component < offsetDx.Length - 4)
				{
					// An instance: the gvar delta of the component offset, in whole font units.
					dx += RoundUnits(offsetDx[component]);
					dy += RoundUnits(offsetDy[component]);
				}

				if ((flags & ScaledComponentOffset) != 0 && (flags & UnscaledComponentOffset) == 0)
				{
					dx *= Math.Sqrt((a * a) + (b * b));
					dy *= Math.Sqrt((c * c) + (d * d));
				}

				orgDx = curDx = Scale(dx, scale);
				orgDy = curDy = Scale(dy, scale);
				if ((flags & RoundXYToGrid) != 0)
				{
					curDx = RoundPixel(curDx);
					curDy = RoundPixel(curDy);
				}
			}
			else
			{
				// Point matching: the child's point arg2 goes onto the (already placed) parent point arg1.
				if ((uint)arg1 >= (uint)result.Count || (uint)arg2 >= (uint)child.Count)
				{
					throw BigEndian.Invalid("Composite point index out of range.");
				}

				orgDx = result.OrgX[arg1] - child.OrgX[arg2];
				orgDy = result.OrgY[arg1] - child.OrgY[arg2];
				curDx = result.CurX[arg1] - child.CurX[arg2];
				curDy = result.CurY[arg1] - child.CurY[arg2];
			}

			if ((long)result.Count + child.Count > FontLimits.MaxGlyphPoints)
			{
				throw BigEndian.Invalid("The glyph has too many points.");
			}

			int baseIndex = result.Count;
			result.EnsureCapacity(baseIndex + child.Count, result.ContourCount + child.ContourCount);
			for (int i = 0; i < child.Count; i++)
			{
				result.Add(
					checked(child.OrgX[i] + orgDx),
					checked(child.OrgY[i] + orgDy),
					checked(child.CurX[i] + curDx),
					checked(child.CurY[i] + curDy),
					child.On[i]);
			}

			for (int i = 0; i < child.ContourCount; i++)
			{
				result.AddContourEnd(baseIndex + child.ContourEnds[i]);
			}

			if ((flags & UseMyMetrics) != 0)
			{
				result.CopyPhantom(child);
			}

			component++;
		}
		while ((flags & MoreComponents) != 0);

		if (instructions && r.Remaining >= 2)
		{
			int instructionLength = r.U16();
			int instructionOffset = r.Position;
			r.Skip(instructionLength);
			if (instructionLength > 0)
			{
				Run(face, size, interpreter, result, glyphOffset + instructionOffset, instructionLength);
			}
		}
	}

	/// <summary>Runs a glyph program over <paramref name="points"/> and stores the hinted positions back.</summary>
	private static void Run(HintingFace face, HintedSize size, TrueTypeInterpreter interpreter, Points points, int start, int length)
	{
		HintingZone zone = interpreter.Glyph;
		int n = points.Count;
		zone.EnsureCapacity(n + 4, points.ContourCount);
		Array.Copy(points.OrgX, zone.OrgX, n);
		Array.Copy(points.OrgY, zone.OrgY, n);
		Array.Copy(points.CurX, zone.CurX, n);
		Array.Copy(points.CurY, zone.CurY, n);
		Array.Copy(points.On, zone.OnCurve, n);
		Array.Clear(zone.Touched, 0, n + 4);
		for (int i = 0; i < 4; i++)
		{
			zone.OrgX[n + i] = points.PhantomOrgX[i];
			zone.OrgY[n + i] = points.PhantomOrgY[i];
			zone.CurX[n + i] = points.PhantomCurX[i];
			zone.CurY[n + i] = points.PhantomCurY[i];
			zone.OnCurve[n + i] = true;
		}

		Array.Copy(points.ContourEnds, zone.ContourEnds, points.ContourCount);
		zone.Count = n + 4;
		zone.ContourCount = points.ContourCount;

		interpreter.RunGlyph(face, size, start, length);
		points.Programs++;

		// A program that moves a point further than an em away from its outline position is broken: give up.
		long limit = (long)(size.Ppem + 4) * 64;
		for (int i = 0; i < n + 4; i++)
		{
			if (Math.Abs((long)zone.CurX[i] - zone.OrgX[i]) > limit || Math.Abs((long)zone.CurY[i] - zone.OrgY[i]) > limit)
			{
				throw new HintingException("A point moved too far.");
			}
		}

		Array.Copy(zone.CurX, points.CurX, n);
		Array.Copy(zone.CurY, points.CurY, n);
		Array.Copy(zone.OnCurve, points.On, n);
		for (int i = 0; i < 4; i++)
		{
			points.PhantomCurX[i] = zone.CurX[n + i];
			points.PhantomCurY[i] = zone.CurY[n + i];
		}
	}

	/// <summary>Points of a glyph being assembled: original and hinted positions (26.6), plus the phantom points.</summary>
	private sealed class Points
	{
		public int[] OrgX { get; private set; } = new int[16];

		public int[] OrgY { get; private set; } = new int[16];

		public int[] CurX { get; private set; } = new int[16];

		public int[] CurY { get; private set; } = new int[16];

		public bool[] On { get; private set; } = new bool[16];

		public int[] ContourEnds { get; private set; } = new int[4];

		public int[] PhantomOrgX { get; } = new int[4];

		public int[] PhantomOrgY { get; } = new int[4];

		public int[] PhantomCurX { get; } = new int[4];

		public int[] PhantomCurY { get; } = new int[4];

		public int Count { get; private set; }

		public int ContourCount { get; private set; }

		/// <summary>Gets or sets the number of glyph programs run (the components of a composite included).</summary>
		public int Programs { get; set; }

		/// <summary>Sets the phantom points from their scaled positions; the current ones are rounded to the grid.</summary>
		public void SetPhantom(int pp1, int pp2, int pp3, int pp4)
		{
			Array.Clear(this.PhantomOrgX, 0, this.PhantomOrgX.Length);
			Array.Clear(this.PhantomOrgY, 0, this.PhantomOrgY.Length);
			Array.Clear(this.PhantomCurX, 0, this.PhantomCurX.Length);
			Array.Clear(this.PhantomCurY, 0, this.PhantomCurY.Length);
			this.PhantomOrgX[0] = pp1;
			this.PhantomOrgX[1] = pp2;
			this.PhantomOrgY[2] = pp3;
			this.PhantomOrgY[3] = pp4;
			this.PhantomCurX[0] = RoundPixel(pp1);
			this.PhantomCurX[1] = RoundPixel(pp2);
			this.PhantomCurY[2] = RoundPixel(pp3);
			this.PhantomCurY[3] = RoundPixel(pp4);
		}

		public void CopyPhantom(Points other)
		{
			Array.Copy(other.PhantomOrgX, this.PhantomOrgX, 4);
			Array.Copy(other.PhantomOrgY, this.PhantomOrgY, 4);
			Array.Copy(other.PhantomCurX, this.PhantomCurX, 4);
			Array.Copy(other.PhantomCurY, this.PhantomCurY, 4);
		}

		public void EnsureCapacity(int points, int contours)
		{
			if (points > this.CurX.Length)
			{
				int n = Math.Max(points, this.CurX.Length * 2);
				this.OrgX = Resize(this.OrgX, n);
				this.OrgY = Resize(this.OrgY, n);
				this.CurX = Resize(this.CurX, n);
				this.CurY = Resize(this.CurY, n);
				this.On = Resize(this.On, n);
			}

			if (contours > this.ContourEnds.Length)
			{
				this.ContourEnds = Resize(this.ContourEnds, Math.Max(contours, this.ContourEnds.Length * 2));
			}
		}

		public void Add(int orgX, int orgY, int curX, int curY, bool on)
		{
			this.EnsureCapacity(this.Count + 1, this.ContourCount);
			this.OrgX[this.Count] = orgX;
			this.OrgY[this.Count] = orgY;
			this.CurX[this.Count] = curX;
			this.CurY[this.Count] = curY;
			this.On[this.Count] = on;
			this.Count++;
		}

		public void AddContourEnd(int end)
		{
			this.EnsureCapacity(this.Count, this.ContourCount + 1);
			this.ContourEnds[this.ContourCount++] = end;
		}

		/// <summary>Applies a component's 2 × 2 transformation to the original and hinted points.</summary>
		public void Transform(double a, double b, double c, double d)
		{
			for (int i = 0; i < this.Count; i++)
			{
				(this.OrgX[i], this.OrgY[i]) = Apply(this.OrgX[i], this.OrgY[i], a, b, c, d);
				(this.CurX[i], this.CurY[i]) = Apply(this.CurX[i], this.CurY[i], a, b, c, d);
			}
		}

		private static (int X, int Y) Apply(int x, int y, double a, double b, double c, double d)
			=> ((int)Math.Floor((x * a) + (y * c) + 0.5), (int)Math.Floor((x * b) + (y * d) + 0.5));

		private static T[] Resize<T>(T[] array, int size)
		{
			var result = new T[size];
			Array.Copy(array, result, Math.Min(array.Length, size));
			return result;
		}
	}
}
