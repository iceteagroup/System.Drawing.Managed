// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// Hard limits of the TrueType interpreter, so that a malicious or broken font cannot hang or exhaust memory. The
/// sizes a font declares in <c>maxp</c> are honoured up to these caps.
/// </summary>
internal static class HintingLimits
{
	/// <summary>Instructions executed by the font program and the control value program of one size together.</summary>
	public const int MaxSetupInstructions = 2_000_000;

	/// <summary>Instructions executed for one glyph (all its components and their programs together).</summary>
	public const int MaxGlyphInstructions = 400_000;

	/// <summary>Nested function calls.</summary>
	public const int MaxCallDepth = 64;

	/// <summary>Largest stack, whatever <c>maxp.maxStackElements</c> says.</summary>
	public const int MaxStack = 16_384;

	/// <summary>Stack entries always available beyond <c>maxp.maxStackElements</c> (fonts often understate it).</summary>
	public const int StackSlack = 256;

	/// <summary>Function definitions always available (fonts often understate <c>maxp.maxFunctionDefs</c>).</summary>
	public const int MinFunctions = 64;

	/// <summary>Largest twilight zone.</summary>
	public const int MaxTwilightPoints = 16_384;

	/// <summary>Largest storage area.</summary>
	public const int MaxStorage = 16_384;

	/// <summary>Largest pixels-per-em size that is hinted (above it outlines are only scaled).</summary>
	public const float MaxHintedPixelsPerEm = 256F;

	/// <summary>Sizes whose control value program results one face keeps.</summary>
	public const int MaxCachedSizes = 24;
}
