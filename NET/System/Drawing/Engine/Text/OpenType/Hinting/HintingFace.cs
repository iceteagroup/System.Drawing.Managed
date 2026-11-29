// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// The hinting data of one TrueType face (font program, control value program, control values and the interpreter
/// limits from <c>maxp</c>) and its cache of per-size snapshots. Thread-safe: snapshots are immutable and the cache is
/// locked.
/// </summary>
internal sealed class HintingFace
{
	/// <summary>The oversampling of <see cref="HintingMode.Grayscale"/> outlines in each direction.</summary>
	public const int GrayscaleOversampling = 4;

	private static long hintedGlyphs;
	private static long failedGlyphs;

	private readonly float[] cvtValues;
	private readonly List<HintedSize> sizes = new();

	private HintingFace(OpenTypeFace face)
	{
		this.Face = face;
		this.File = face.File;
		this.UnitsPerEm = face.UnitsPerEm;
		face.Directory.TryGet(Tags.Fpgm, out TableRecord fpgm);
		face.Directory.TryGet(Tags.Prep, out TableRecord prep);
		this.FontProgram = fpgm;
		this.ControlValueProgram = prep;
		ReadOnlySpan<byte> cvt = face.GetTable(Tags.Cvt);
		this.cvtValues = new float[cvt.Length / 2];
		for (int i = 0; i < this.cvtValues.Length; i++)
		{
			this.cvtValues[i] = BigEndian.I16(cvt, 2 * i);
		}

		// An instance of a variable font: the control values move by the cvar deltas, in 1/64 font units (FreeType keeps
		// them so too), before the control value program sees them scaled. A malformed cvar is ignored.
		this.IsVariable = face.Fvar is { Axes.Count: > 0 };
		if (face.Variation is { } variation && this.cvtValues.Length > 0 && face.Directory.Contains(Tags.Cvar))
		{
			var deltas = new float[this.cvtValues.Length];
			try
			{
				if (CvarTable.AddDeltas(face.GetTable(Tags.Cvar), variation, deltas))
				{
					for (int i = 0; i < deltas.Length; i++)
					{
						this.cvtValues[i] += MathF.Floor((deltas[i] * 64F) + 0.5F) / 64F;
					}
				}
			}
			catch (InvalidDataException)
			{
			}
		}

		MaxpTable maxp = face.Maxp;
		this.StackSize = Math.Min(HintingLimits.MaxStack, maxp.MaxStackElements + HintingLimits.StackSlack);
		this.FunctionCount = Math.Max(HintingLimits.MinFunctions, (int)maxp.MaxFunctionDefs);
		this.StorageSize = Math.Min(HintingLimits.MaxStorage, (int)maxp.MaxStorage);
		this.TwilightPoints = Math.Min(HintingLimits.MaxTwilightPoints, (int)maxp.MaxTwilightPoints);
	}

	/// <summary>Gets the face.</summary>
	public OpenTypeFace Face { get; }

	/// <summary>Gets the font file the programs live in.</summary>
	public FontData File { get; }

	/// <summary>Gets the units per em.</summary>
	public int UnitsPerEm { get; }

	/// <summary>Gets the location of the font program (length 0 when missing).</summary>
	public TableRecord FontProgram { get; }

	/// <summary>Gets the location of the control value program (length 0 when missing).</summary>
	public TableRecord ControlValueProgram { get; }

	/// <summary>Gets the interpreter stack size.</summary>
	public int StackSize { get; }

	/// <summary>Gets the number of function definitions.</summary>
	public int FunctionCount { get; }

	/// <summary>Gets the size of the storage area.</summary>
	public int StorageSize { get; }

	/// <summary>Gets the number of twilight zone points.</summary>
	public int TwilightPoints { get; }

	/// <summary>
	/// Gets a value indicating whether the face is a variable font (an instance or the default one): <c>GETINFO</c>
	/// reports font variations (selector bit 3, result bit 10).
	/// </summary>
	public bool IsVariable { get; }

	/// <summary>Gets the number of snapshots computed (for statistics and tests).</summary>
	public int SetupRuns { get; private set; }

	/// <summary>Gets the number of glyphs hinted by all faces (statistics).</summary>
	public static long HintedGlyphs => Interlocked.Read(ref hintedGlyphs);

	/// <summary>Gets the number of glyphs whose hinting failed and that were drawn unhinted (statistics).</summary>
	public static long FailedGlyphs => Interlocked.Read(ref failedGlyphs);

	/// <summary>
	/// Returns the grid-fitted outline of <paramref name="glyph"/> for <paramref name="face"/> at
	/// <paramref name="pixelsPerEm"/>, in pixels with y down and the origin on the baseline, with
	/// <see cref="GlyphOutline.HintedAdvance"/> set. Faces without TrueType outlines (CFF is not hinted), sizes
	/// above <see cref="HintingLimits.MaxHintedPixelsPerEm"/> and glyphs whose programs fail get the scaled outline
	/// and the rounded scaled advance.
	/// </summary>
	/// <remarks>
	/// <see cref="HintingMode.Grayscale"/> outlines are hinted at <see cref="GrayscaleOversampling"/> times the size and
	/// scaled back, like the Windows grayscale rasterizer that hints and renders on a 4 × 4 oversampled grid (stems
	/// land on quarter pixels); their advance widths are hinted at the size itself.
	/// </remarks>
	/// <param name="face">The face.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The pixels per em.</param>
	/// <param name="mode">The hinting mode.</param>
	/// <returns>The outline.</returns>
	public static GlyphOutline GetGridFittedOutline(OpenTypeFace face, int glyph, float pixelsPerEm, HintingMode mode)
	{
		Arguments.ThrowIfNull(face);
		HintingFace? hinting = mode != HintingMode.None && pixelsPerEm > 0 && pixelsPerEm <= HintingLimits.MaxHintedPixelsPerEm ? face.Hinting : null;
		if (hinting is not null && (uint)glyph < (uint)face.GlyphCount)
		{
			HintedSize size = hinting.GetSize(pixelsPerEm, mode);
			if (size.Usable)
			{
				if (HintedGlyphLoader.TryHint(hinting, size, glyph, mode == HintingMode.Subpixel, out GlyphOutline hinted, out int advance, out byte dropout))
				{
					if (mode == HintingMode.Grayscale && !hinted.IsEmpty)
					{
						HintedSize oversampled = hinting.GetSize(pixelsPerEm * GrayscaleOversampling, mode);
						if (oversampled.Usable && HintedGlyphLoader.TryHint(hinting, oversampled, glyph, out GlyphOutline fine, out _, out _))
						{
							hinted = fine.IsEmpty ? fine : fine.Transform(Matrix3x2.CreateScale(1F / GrayscaleOversampling));
						}
					}

					Interlocked.Increment(ref hintedGlyphs);
					return hinted.WithHintedAdvance(advance, dropout);
				}

				Interlocked.Increment(ref failedGlyphs);
			}
		}

		GlyphOutline outline = face.GetGlyphOutline(glyph);
		if (!outline.IsEmpty)
		{
			outline = outline.Transform(face.GetScaleTransform(pixelsPerEm, PointF.Empty));
		}

		return outline.WithHintedAdvance(MathF.Round(face.GetAdvanceWidth(glyph) * pixelsPerEm / face.UnitsPerEm));
	}

	/// <summary>Returns the hinting data of <paramref name="face"/>, or null when it has no TrueType outlines.</summary>
	/// <param name="face">The face.</param>
	/// <returns>The hinting data, or null.</returns>
	public static HintingFace? Create(OpenTypeFace face)
	{
		Arguments.ThrowIfNull(face);
		return face.OutlineFormat == OutlineFormat.TrueType && face.Glyf is not null && face.UnitsPerEm > 0 ? new HintingFace(face) : null;
	}

	/// <summary>Returns the control values (an instance's varied by cvar) scaled to 26.6 pixels.</summary>
	/// <param name="scale">The scale from font units to 26.6 pixels.</param>
	/// <returns>A new array.</returns>
	public int[] ScaleCvt(double scale)
	{
		int[] result = new int[this.cvtValues.Length];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = (int)Math.Floor((this.cvtValues[i] * scale) + 0.5);
		}

		return result;
	}

	/// <summary>
	/// Returns the snapshot for <paramref name="pixelsPerEm"/> and <paramref name="mode"/>, running the font and
	/// control value programs on a miss.
	/// </summary>
	/// <param name="pixelsPerEm">The pixels per em.</param>
	/// <param name="mode">The hinting mode (not <see cref="HintingMode.None"/>).</param>
	/// <returns>The snapshot.</returns>
	public HintedSize GetSize(float pixelsPerEm, HintingMode mode)
	{
		lock (this.sizes)
		{
			for (int i = 0; i < this.sizes.Count; i++)
			{
				HintedSize s = this.sizes[i];
				if (s.PixelsPerEm == pixelsPerEm && s.Mode == mode)
				{
					if (i > 0)
					{
						this.sizes.RemoveAt(i);
						this.sizes.Insert(0, s);
					}

					return s;
				}
			}
		}

		// Run outside the lock: two threads may compute the same snapshot; they are equal and the first one is kept.
		TrueTypeInterpreter interpreter = TrueTypeInterpreter.Rent();
		HintedSize size;
		try
		{
			size = interpreter.RunSetup(this, pixelsPerEm, mode);
		}
		finally
		{
			TrueTypeInterpreter.Return(interpreter);
		}

		lock (this.sizes)
		{
			foreach (HintedSize s in this.sizes)
			{
				if (s.PixelsPerEm == pixelsPerEm && s.Mode == mode)
				{
					return s;
				}
			}

			this.SetupRuns++;
			this.sizes.Insert(0, size);
			if (this.sizes.Count > HintingLimits.MaxCachedSizes)
			{
				this.sizes.RemoveAt(this.sizes.Count - 1);
			}
		}

		return size;
	}
}
