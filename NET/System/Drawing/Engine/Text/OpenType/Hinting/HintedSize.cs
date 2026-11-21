// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// The immutable result of the font program and the control value program of one face for one size and mode: the
/// scaled and adjusted control value table, the storage area, the twilight zone, the graphics state and the function
/// and instruction definitions. Every glyph program starts from a copy of this snapshot, so a hinted glyph depends
/// only on (glyph, size, mode), never on the glyphs hinted before it or on other threads.
/// </summary>
internal sealed class HintedSize
{
	/// <summary>Initializes a new instance of the <see cref="HintedSize"/> class.</summary>
	/// <param name="pixelsPerEm">The pixels per em (may be fractional).</param>
	/// <param name="mode">The hinting mode.</param>
	/// <param name="scale">The scale from font units to 26.6 pixels.</param>
	/// <param name="cvt">The control value table after the control value program (not copied).</param>
	/// <param name="storage">The storage area after the control value program (not copied).</param>
	/// <param name="twilight">The twilight zone after the control value program (not copied).</param>
	/// <param name="state">The graphics state after the control value program.</param>
	/// <param name="functions">The function definitions (not copied).</param>
	/// <param name="instructions">The instruction definitions, indexed by opcode (not copied).</param>
	/// <param name="usable">Whether the programs ran without error and glyph programs may run.</param>
	public HintedSize(
		float pixelsPerEm,
		HintingMode mode,
		double scale,
		int[] cvt,
		int[] storage,
		HintingZone twilight,
		GraphicsState state,
		FunctionDefinition[] functions,
		FunctionDefinition[] instructions,
		bool usable)
	{
		this.PixelsPerEm = pixelsPerEm;
		this.Mode = mode;
		this.Scale = scale;
		this.Ppem = Math.Max(1, (int)MathF.Round(pixelsPerEm));
		this.Cvt = cvt;
		this.Storage = storage;
		this.Twilight = twilight;
		this.State = state;
		this.Functions = functions;
		this.Instructions = instructions;
		this.Usable = usable;
	}

	/// <summary>Gets the pixels per em.</summary>
	public float PixelsPerEm { get; }

	/// <summary>Gets the integer pixels per em reported by <c>MPPEM</c> and used by delta instructions.</summary>
	public int Ppem { get; }

	/// <summary>Gets the hinting mode.</summary>
	public HintingMode Mode { get; }

	/// <summary>Gets the scale from font units to 26.6 fixed point pixels.</summary>
	public double Scale { get; }

	/// <summary>Gets the control value table (read only: copied by every glyph program).</summary>
	public int[] Cvt { get; }

	/// <summary>Gets the storage area (read only).</summary>
	public int[] Storage { get; }

	/// <summary>Gets the twilight zone (read only).</summary>
	public HintingZone Twilight { get; }

	/// <summary>Gets the graphics state left by the control value program.</summary>
	public GraphicsState State { get; }

	/// <summary>Gets the function definitions (read only).</summary>
	public FunctionDefinition[] Functions { get; }

	/// <summary>Gets the instruction definitions by opcode (read only).</summary>
	public FunctionDefinition[] Instructions { get; }

	/// <summary>
	/// Gets a value indicating whether glyph programs run: false when the font or control value program failed or
	/// the control value program inhibited glyph instructions (<c>INSTCTRL</c>).
	/// </summary>
	public bool Usable { get; }

	/// <summary>Gets a value indicating whether glyph programs start from the default graphics state (<c>INSTCTRL</c> selector 2).</summary>
	public bool DefaultStateForGlyphs => (this.State.InstructControl & 2) != 0;
}
