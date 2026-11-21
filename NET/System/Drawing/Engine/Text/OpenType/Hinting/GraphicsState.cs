// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// The TrueType graphics state (Apple TrueType Reference Manual, "Graphics State Summary"; OpenType "TrueType
/// Instructions" overview). Vectors are 2.14 fixed point, distances 26.6 fixed point. A value type: the state left by
/// the control value program is copied into every glyph program.
/// </summary>
internal struct GraphicsState
{
	/// <summary>The projection vector, x component.</summary>
	public int ProjX;

	/// <summary>The projection vector, y component.</summary>
	public int ProjY;

	/// <summary>The dual projection vector, x component.</summary>
	public int DualX;

	/// <summary>The dual projection vector, y component.</summary>
	public int DualY;

	/// <summary>The freedom vector, x component.</summary>
	public int FreeX;

	/// <summary>The freedom vector, y component.</summary>
	public int FreeY;

	/// <summary>Reference point 0.</summary>
	public int Rp0;

	/// <summary>Reference point 1.</summary>
	public int Rp1;

	/// <summary>Reference point 2.</summary>
	public int Rp2;

	/// <summary>Zone pointer 0 (0 twilight, 1 glyph).</summary>
	public int Zp0;

	/// <summary>Zone pointer 1.</summary>
	public int Zp1;

	/// <summary>Zone pointer 2.</summary>
	public int Zp2;

	/// <summary>The loop counter.</summary>
	public int Loop;

	/// <summary>The minimum distance (26.6).</summary>
	public int MinimumDistance;

	/// <summary>The control value cut-in (26.6).</summary>
	public int ControlValueCutIn;

	/// <summary>The single width cut-in (26.6).</summary>
	public int SingleWidthCutIn;

	/// <summary>The single width value (26.6).</summary>
	public int SingleWidthValue;

	/// <summary>The delta base.</summary>
	public int DeltaBase;

	/// <summary>The delta shift.</summary>
	public int DeltaShift;

	/// <summary>The auto flip flag.</summary>
	public bool AutoFlip;

	/// <summary>The rounding state.</summary>
	public RoundState Round;

	/// <summary>The super rounding period (26.6).</summary>
	public int RoundPeriod;

	/// <summary>The super rounding phase (26.6).</summary>
	public int RoundPhase;

	/// <summary>The super rounding threshold (26.6).</summary>
	public int RoundThreshold;

	/// <summary>The instruction control flags (set by <c>INSTCTRL</c> in the control value program).</summary>
	public int InstructControl;

	/// <summary>Whether dropout control is on at this size (<c>SCANCTRL</c>).</summary>
	public bool ScanControl;

	/// <summary>The scan conversion mode (<c>SCANTYPE</c>).</summary>
	public int ScanType;

	/// <summary>
	/// Gets the dropout control the scan converter applies with this state: 0 none, 1 simple (left or lower pixel),
	/// 2 smart (the pixel nearer the middle of the dropout).
	/// </summary>
	public readonly byte Dropout => !this.ScanControl ? (byte)0 : this.ScanType switch
	{
		0 or 1 => (byte)1,
		4 or 5 => (byte)2,
		_ => (byte)0,
	};

	/// <summary>Gets the default graphics state.</summary>
	public static GraphicsState Default => new()
	{
		ProjX = 0x4000,
		DualX = 0x4000,
		FreeX = 0x4000,
		Zp0 = 1,
		Zp1 = 1,
		Zp2 = 1,
		Loop = 1,
		MinimumDistance = 64,
		ControlValueCutIn = 68,
		DeltaBase = 9,
		DeltaShift = 3,
		AutoFlip = true,
		Round = RoundState.Grid,
		RoundPeriod = 64,
	};

	/// <summary>
	/// Returns the state a glyph program starts with: the state the control value program left, with the zone
	/// pointers, reference points, loop and vectors back at their defaults.
	/// </summary>
	/// <returns>The glyph start state.</returns>
	public readonly GraphicsState ForGlyph()
	{
		GraphicsState s = this;
		s.ProjX = s.DualX = s.FreeX = 0x4000;
		s.ProjY = s.DualY = s.FreeY = 0;
		s.Rp0 = s.Rp1 = s.Rp2 = 0;
		s.Zp0 = s.Zp1 = s.Zp2 = 1;
		s.Loop = 1;
		return s;
	}
}
