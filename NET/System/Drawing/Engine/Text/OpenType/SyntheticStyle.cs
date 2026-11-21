// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Parameters GDI+ uses to simulate a style the family lacks: emboldening of the outline and the
/// oblique shear for italic.
/// </summary>
// GDI+ parity: unverified (exact emboldening amount and shear of GDI+ simulated bold/italic; values match the ones the
// earlier SDM renderer was tuned to: total stroke widening of em/24 and a shear of about 12 degrees)
internal static class SyntheticStyle
{
	/// <summary>Total outline widening of simulated bold, as a fraction of the em size (each side gets half).</summary>
	public const float BoldStrength = 1F / 24F;

	/// <summary>Horizontal shear of simulated italic (x += shear × height above the baseline), about 12 degrees.</summary>
	public const float ItalicShear = 0.21F;

	/// <summary>Returns how much simulated bold widens each side of the outline, in the units of <paramref name="emSize"/>.</summary>
	public static float GetBoldOffset(float emSize) => emSize * BoldStrength / 2F;

	/// <summary>
	/// Returns the extra advance width simulated bold adds to each glyph, in the units of <paramref name="emSize"/>.
	/// </summary>
	// GDI+ parity: unverified (GDI adds one device pixel per glyph to simulated-bold advances; GDI+ is assumed to widen
	// advances by the emboldening amount)
	public static float GetBoldAdvance(float emSize) => emSize * BoldStrength;

	/// <summary>
	/// Returns the oblique transform for a y-down space whose baseline is at <paramref name="baselineY"/>.
	/// </summary>
	public static Matrix3x2 GetItalicTransform(float baselineY) => new(1, 0, -ItalicShear, 1, ItalicShear * baselineY, 0);
}
