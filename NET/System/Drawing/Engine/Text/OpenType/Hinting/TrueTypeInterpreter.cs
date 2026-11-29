// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// The TrueType bytecode interpreter (Apple TrueType Reference Manual, "Instructing Fonts" and "The TrueType
/// Instruction Set"; Microsoft OpenType "TrueType Instructions" and "TrueType hinting"). Runs the font program, the
/// control value program and glyph programs over a twilight zone and a glyph zone in 26.6 fixed point pixels.
/// </summary>
/// <remarks>
/// <para>
/// An instance is mutable working state and is used by one thread at a time: <see cref="Rent"/> hands out a
/// per-thread instance (a new one when it is already in use, e.g. reentrancy). Everything a glyph program may change
/// (stack, control value table, storage, twilight zone, graphics state) is reset from the immutable
/// <see cref="HintedSize"/> snapshot before each glyph program, so results never depend on earlier glyphs.
/// </para>
/// <para>
/// Every failure (invalid opcode or operand, stack under- or overflow, point or zone out of range, exceeded
/// instruction budget or call depth) throws <see cref="HintingException"/>; callers then draw the glyph unhinted.
/// </para>
/// </remarks>
internal sealed partial class TrueTypeInterpreter
{
	/// <summary>The version <c>GETINFO</c> reports (a Microsoft rasterizer that knows grayscale).</summary>
	public const int RasterizerVersion = 35;

	/// <summary>The rasterizer version <c>GETINFO</c> reports in <see cref="HintingMode.Subpixel"/> (a ClearType rasterizer).</summary>
	public const int SubpixelRasterizerVersion = 40;

	/// <summary>Arrays larger than this many elements are not kept by the per-thread instance.</summary>
	private const int MaxCachedElements = 1 << 16;

	[ThreadStatic]
	private static TrueTypeInterpreter? cached;

	private readonly HintingZone twilight = new(16);
	private readonly HintingZone glyph = new(64);
	private CallFrame[] calls = new CallFrame[8];
	private int[] stack = new int[256];
	private int[] cvt = [];
	private int[] storage = [];
	private FunctionDefinition[] functions = [];
	private FunctionDefinition[] idefs = new FunctionDefinition[256];
	// The font file the programs are read from (an array or a read-only mapping).
	private ReadOnlyMemory<byte> code;

	/// <summary>Gets the bytes of the font file the programs are read from.</summary>
	private ReadOnlySpan<byte> Code => this.code.Span;
	private GraphicsState gs;
	private int sp;
	private int stackLimit;
	private int callDepth;
	private int budget;
	private int ppem;
	private double scale;
	private HintingMode mode;
	private bool variable;
	private ProgramKind kind;
	private bool inUse;

	/// <summary>The program being run (some instructions are allowed only in some programs).</summary>
	private enum ProgramKind : byte
	{
		/// <summary>The font program (<c>fpgm</c>).</summary>
		Font,

		/// <summary>The control value program (<c>prep</c>).</summary>
		ControlValue,

		/// <summary>A glyph program.</summary>
		Glyph,
	}

	/// <summary>Gets the dropout control the last glyph program left (see <see cref="GraphicsState.Dropout"/>).</summary>
	public byte Dropout => this.gs.Dropout;

	/// <summary>Gets the glyph zone (filled by the glyph loader before <see cref="RunGlyph"/>).</summary>
	public HintingZone Glyph => this.glyph;

	/// <summary>Gets or sets the instructions the current glyph may still execute (all its programs together).</summary>
	public int Budget
	{
		get => this.budget;
		set => this.budget = value;
	}

	/// <summary>Returns the per-thread interpreter, or a new one when it is in use.</summary>
	/// <returns>An interpreter; give it back with <see cref="Return"/>.</returns>
	public static TrueTypeInterpreter Rent()
	{
		TrueTypeInterpreter? interpreter = cached;
		if (interpreter is null || interpreter.inUse)
		{
			interpreter = new TrueTypeInterpreter();
			cached ??= interpreter;
		}

		interpreter.inUse = true;
		return interpreter;
	}

	/// <summary>Gives back an interpreter obtained from <see cref="Rent"/>.</summary>
	/// <param name="interpreter">The interpreter.</param>
	public static void Return(TrueTypeInterpreter interpreter)
	{
		interpreter.inUse = false;
		interpreter.code = default;
		interpreter.functions = [];
		if (ReferenceEquals(cached, interpreter)
			&& (interpreter.glyph.Capacity > MaxCachedElements || interpreter.twilight.Capacity > MaxCachedElements
				|| interpreter.stack.Length > MaxCachedElements || interpreter.cvt.Length > MaxCachedElements
				|| interpreter.storage.Length > MaxCachedElements))
		{
			cached = null;
		}
	}

	/// <summary>
	/// Runs the font program and the control value program of <paramref name="face"/> for one size and returns the
	/// snapshot glyph programs start from. A failing program gives an unusable snapshot (glyphs drawn unhinted).
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="pixelsPerEm">The pixels per em.</param>
	/// <param name="mode">The hinting mode.</param>
	/// <returns>The snapshot.</returns>
	public HintedSize RunSetup(HintingFace face, float pixelsPerEm, HintingMode mode)
	{
		Arguments.ThrowIfNull(face);
		double sizeScale = pixelsPerEm * 64.0 / face.UnitsPerEm;
		this.code = face.File.Memory;
		this.mode = mode;
		this.variable = face.IsVariable;
		this.scale = sizeScale;
		this.ppem = Math.Max(1, (int)MathF.Round(pixelsPerEm));
		this.EnsureStack(face.StackSize);
		this.functions = new FunctionDefinition[face.FunctionCount];
		this.idefs = new FunctionDefinition[256];
		int[] cvtValues = face.ScaleCvt(sizeScale);
		this.cvt = cvtValues;
		int[] store = new int[face.StorageSize];
		this.storage = store;
		this.twilight.Reset(face.TwilightPoints);
		this.gs = GraphicsState.Default;
		this.budget = HintingLimits.MaxSetupInstructions;
		bool usable = true;
		try
		{
			if (face.FontProgram.Length > 0)
			{
				this.kind = ProgramKind.Font;
				this.Execute(face.FontProgram.Offset, face.FontProgram.Offset + face.FontProgram.Length);
			}

			this.gs = GraphicsState.Default;
			if (face.ControlValueProgram.Length > 0)
			{
				this.kind = ProgramKind.ControlValue;
				this.Execute(face.ControlValueProgram.Offset, face.ControlValueProgram.Offset + face.ControlValueProgram.Length);
			}
		}
		catch (HintingException)
		{
			usable = false;
		}

		var zone = new HintingZone(this.twilight.Count);
		zone.CopyFrom(this.twilight);
		usable &= (this.gs.InstructControl & 1) == 0;
		var snapshot = new HintedSize(pixelsPerEm, mode, sizeScale, cvtValues, store, zone, this.gs, this.functions, this.idefs, usable);

		// The snapshot owns these arrays now: the next run allocates its own.
		this.cvt = [];
		this.storage = [];
		this.functions = [];
		this.idefs = new FunctionDefinition[256];
		return snapshot;
	}

	/// <summary>
	/// Runs a glyph program over <see cref="Glyph"/> (points, phantom points and contours already loaded) from the
	/// state of <paramref name="size"/>.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="size">The size snapshot (must be usable).</param>
	/// <param name="start">The offset of the program in the font file.</param>
	/// <param name="length">The length of the program.</param>
	/// <exception cref="HintingException">The program failed.</exception>
	public void RunGlyph(HintingFace face, HintedSize size, int start, int length)
	{
		Arguments.ThrowIfNull(face);
		Arguments.ThrowIfNull(size);
		this.code = face.File.Memory;
		this.mode = size.Mode;
		this.variable = face.IsVariable;
		this.scale = size.Scale;
		this.ppem = size.Ppem;
		this.EnsureStack(face.StackSize);
		this.functions = size.Functions;
		this.idefs = size.Instructions;
		CopyInto(ref this.cvt, size.Cvt);
		CopyInto(ref this.storage, size.Storage);
		this.twilight.CopyFrom(size.Twilight);
		this.gs = size.DefaultStateForGlyphs ? GraphicsState.Default : size.State.ForGlyph();
		this.kind = ProgramKind.Glyph;
		this.Execute(start, start + length);
	}

	private static void CopyInto(ref int[] target, int[] source)
	{
		if (target.Length != source.Length)
		{
			target = new int[source.Length];
		}

		Array.Copy(source, target, source.Length);
	}

	private void EnsureStack(int size)
	{
		if (this.stack.Length < size)
		{
			this.stack = new int[size];
		}

		// The face's own limit, not the array length: a larger array left by another face must not change results.
		this.stackLimit = size;
		this.sp = 0;
		this.callDepth = 0;
	}

	private static HintingException Fail(string message) => new(message);

	private int Pop()
	{
		if (this.sp <= 0)
		{
			throw Fail("Stack underflow.");
		}

		return this.stack[--this.sp];
	}

	private void Push(int value)
	{
		if (this.sp >= this.stackLimit)
		{
			throw Fail("Stack overflow.");
		}

		this.stack[this.sp++] = value;
	}

	private HintingZone Zone(int pointer) => pointer == 0 ? this.twilight : this.glyph;

	private static int Point(HintingZone zone, int index)
	{
		if ((uint)index >= (uint)zone.Count)
		{
			throw Fail("Point out of range.");
		}

		return index;
	}

	private static int ZonePointer(int value)
	{
		if ((uint)value > 1u)
		{
			throw Fail("Invalid zone pointer.");
		}

		return value;
	}

	private int ReadCvt(int index) => (uint)index < (uint)this.cvt.Length ? this.cvt[index] : 0;

	private void WriteCvt(int index, int value)
	{
		if ((uint)index < (uint)this.cvt.Length)
		{
			this.cvt[index] = value;
		}
	}

	/// <summary>Scales a value in font units to 26.6 pixels.</summary>
	private int ScaleFUnits(int value) => Clamp(Math.Floor((value * this.scale) + 0.5));

	private static int Clamp(double value)
		=> value >= int.MaxValue ? int.MaxValue : value <= int.MinValue ? int.MinValue : double.IsNaN(value) ? 0 : (int)value;

	private static int MulDiv(long a, long b, long c)
	{
		if (c == 0)
		{
			return 0;
		}

		// Rounded to the nearest, halves away from zero.
		long p = a * b;
		long half = Math.Abs(c) / 2;
		long q = (p + (p >= 0 ? half : -half)) / c;
		return q > int.MaxValue ? int.MaxValue : q < int.MinValue ? int.MinValue : (int)q;
	}

	/// <summary>Projects a vector onto the projection vector.</summary>
	private int Project(int dx, int dy)
		=> (int)((((long)dx * this.gs.ProjX) + ((long)dy * this.gs.ProjY) + 0x2000) >> 14);

	/// <summary>Projects a vector onto the dual projection vector.</summary>
	private int DualProject(int dx, int dy)
		=> (int)((((long)dx * this.gs.DualX) + ((long)dy * this.gs.DualY) + 0x2000) >> 14);

	/// <summary>Projects the current position of a point.</summary>
	private int ProjectCurrent(HintingZone zone, int p) => this.Project(zone.CurX[p], zone.CurY[p]);

	/// <summary>
	/// Moves a point along the freedom vector so that its projection changes by <paramref name="distance"/>, and
	/// marks it touched on the axes the freedom vector has a component on.
	/// </summary>
	private void Move(HintingZone zone, int p, int distance, bool touch = true)
	{
		ref GraphicsState s = ref this.gs;
		if (s.FreeY == 0 && s.ProjY == 0)
		{
			zone.CurX[p] = unchecked(zone.CurX[p] + distance);
			if (touch)
			{
				zone.Touched[p] |= HintingZone.TouchX;
			}

			return;
		}

		if (s.FreeX == 0 && s.ProjX == 0)
		{
			zone.CurY[p] = unchecked(zone.CurY[p] + distance);
			if (touch)
			{
				zone.Touched[p] |= HintingZone.TouchY;
			}

			return;
		}

		long dot = (((long)s.FreeX * s.ProjX) + ((long)s.FreeY * s.ProjY) + 0x2000) >> 14;
		if (Math.Abs(dot) < 0x400)
		{
			// Freedom and projection vectors (nearly) perpendicular: move along the freedom vector by the distance.
			dot = 0x4000;
		}

		if (s.FreeX != 0)
		{
			zone.CurX[p] = unchecked(zone.CurX[p] + MulDiv(distance, s.FreeX, dot));
			if (touch)
			{
				zone.Touched[p] |= HintingZone.TouchX;
			}
		}

		if (s.FreeY != 0)
		{
			zone.CurY[p] = unchecked(zone.CurY[p] + MulDiv(distance, s.FreeY, dot));
			if (touch)
			{
				zone.Touched[p] |= HintingZone.TouchY;
			}
		}
	}

	/// <summary>Rounds a distance with the rounding state (engine compensation is 0).</summary>
	private int Round(int d)
	{
		ref GraphicsState s = ref this.gs;
		long v = d;
		long a = Math.Abs(v);
		long r;
		switch (s.Round)
		{
			case RoundState.Grid:
				r = (a + 32) & ~63L;
				break;
			case RoundState.HalfGrid:
				r = (a & ~63L) + 32;
				break;
			case RoundState.DoubleGrid:
				r = (a + 16) & ~31L;
				break;
			case RoundState.DownToGrid:
				r = a & ~63L;
				break;
			case RoundState.UpToGrid:
				r = (a + 63) & ~63L;
				break;
			case RoundState.Super:
			{
				long period = Math.Max(1, s.RoundPeriod);
				long t = a - s.RoundPhase + s.RoundThreshold;
				t = t >= 0 ? t - (t % period) : -((-t + period - 1) / period * period);
				r = t + s.RoundPhase;
				if (r < 0)
				{
					r = s.RoundPhase;
				}

				break;
			}

			default:
				return d;
		}

		r = v < 0 ? -r : r;
		return r > int.MaxValue ? int.MaxValue : r < int.MinValue ? int.MinValue : (int)r;
	}

	/// <summary>Sets the super rounding parameters from an <c>SROUND</c>/<c>S45ROUND</c> operand.</summary>
	private void SetSuperRound(int n, bool diagonal)
	{
		double unit = diagonal ? 64 * Math.Sqrt(2) / 2 : 64;
		double period = ((n >> 6) & 3) switch
		{
			0 => unit / 2,
			2 => unit * 2,
			_ => unit,
		};

		int p = Math.Max(1, (int)Math.Round(period));
		ref GraphicsState s = ref this.gs;
		s.Round = RoundState.Super;
		s.RoundPeriod = p;
		s.RoundPhase = ((n >> 4) & 3) * p / 4;
		int threshold = n & 15;
		s.RoundThreshold = threshold == 0 ? p - 1 : (threshold - 4) * p / 8;
	}

	/// <summary>Normalizes a vector to 2.14 (a zero vector becomes the x axis).</summary>
	private static void Normalize(double x, double y, out int vx, out int vy)
	{
		double length = Math.Sqrt((x * x) + (y * y));
		if (!(length > 1E-9) || !MathCompat.IsFinite(length))
		{
			vx = 0x4000;
			vy = 0;
			return;
		}

		vx = (int)Math.Round(x * 16384 / length, MidpointRounding.AwayFromZero);
		vy = (int)Math.Round(y * 16384 / length, MidpointRounding.AwayFromZero);
	}

	/// <summary>Returns the length of the instruction at <paramref name="pc"/> (push data included).</summary>
	private int InstructionLength(int pc, int end)
	{
		byte op = this.Code[pc];
		int length = op switch
		{
			0x40 => pc + 1 < end ? 2 + this.Code[pc + 1] : -1,
			0x41 => pc + 1 < end ? 2 + (2 * this.Code[pc + 1]) : -1,
			>= 0xB0 and <= 0xB7 => 1 + (op - 0xAF),
			>= 0xB8 and <= 0xBF => 1 + (2 * (op - 0xB7)),
			_ => 1,
		};

		if (length < 0 || pc + length > end)
		{
			throw Fail("Truncated instruction.");
		}

		return length;
	}

	/// <summary>Records one call frame.</summary>
	private struct CallFrame
	{
		/// <summary>Where execution continues after the call.</summary>
		public int ReturnPc;

		/// <summary>The start of the calling program.</summary>
		public int ReturnStart;

		/// <summary>The end of the calling program.</summary>
		public int ReturnEnd;

		/// <summary>The start of the function body.</summary>
		public int BodyStart;

		/// <summary>The remaining repetitions (<c>LOOPCALL</c>).</summary>
		public int Count;
	}
}
