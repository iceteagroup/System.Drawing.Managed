// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// How GDI+ grid-fits text, per face and size: which <see cref="HintingMode"/> runs and whether the glyphs are
/// antialiased.
/// </summary>
/// <remarks>
/// <para>
/// GDI+ <c>AntiAliasGridFit</c> (and <c>SystemDefault</c> with font smoothing on) follows the <c>gasp</c> table
/// (OpenType "gasp — Grid-fitting And Scan-conversion Procedure"): at a size whose range has no
/// <c>GASP_DOGRAY</c> flag the text is drawn aliased exactly like <c>SingleBitPerPixelGridFit</c>, and at a size
/// without <c>GASP_GRIDFIT</c> it is smoothed without hinting. Verified against the goldens: Arial at 13 ppem
/// (gasp: grid-fit only up to 17 ppem) is pixel-identical in the three modes.
/// </para>
/// <para>
/// <c>SingleBitPerPixelGridFit</c> always hints. <c>ClearTypeGridFit</c> always hints and is drawn as grayscale
/// (no subpixel rendering). CFF outlines are never hinted (GDI+ applies the rasterizer's own CFF hinting, which is
/// not reproduced), only their advances are rounded.
/// </para>
/// </remarks>
internal static class HintingPolicy
{
	private const int GaspGridFit = 0x0001;
	private const int GaspDoGray = 0x0002;

	/// <summary>The <c>gasp</c> behaviour assumed for fonts without the table: grid-fit and smooth at every size.</summary>
	// GDI+ parity: unverified (the rasterizer default for TrueType fonts without a gasp table)
	private const int DefaultBehavior = GaspGridFit | GaspDoGray;

	/// <summary>
	/// Returns the size grid-fitted glyphs are hinted and drawn at: the em rounded to whole pixels. GDI+ realizes
	/// grid-fitted fonts at an integer pixel height (like a GDI <c>LOGFONT</c>); a 10 pt font at 96 dpi (13.33 px)
	/// is drawn with the glyphs and the advance widths of 13 ppem (verified against the goldens).
	/// </summary>
	/// <param name="pixelsPerEm">The pixels per em on the device.</param>
	/// <returns>The hinted pixels per em (at least 1).</returns>
	public static float GetHintedPixelsPerEm(float pixelsPerEm) => MathF.Max(1F, MathF.Floor(pixelsPerEm + 0.5F));

	/// <summary>Returns the hinting mode for <paramref name="face"/> at <paramref name="pixelsPerEm"/>.</summary>
	/// <param name="face">The face.</param>
	/// <param name="pixelsPerEm">The pixels per em on the device.</param>
	/// <param name="request">The requested grid fitting.</param>
	/// <returns>The hinting mode (<see cref="HintingMode.None"/> when the outline is only scaled).</returns>
	public static HintingMode GetHintingMode(OpenTypeFace face, float pixelsPerEm, GridFitMode request)
	{
		if (request == GridFitMode.None || face.OutlineFormat != OutlineFormat.TrueType
			|| !(pixelsPerEm > 0) || pixelsPerEm > HintingLimits.MaxHintedPixelsPerEm)
		{
			return HintingMode.None;
		}

		switch (request)
		{
			case GridFitMode.Monochrome:
				return HintingMode.Monochrome;
			case GridFitMode.ClearType:
				return HintingMode.ClearType;
			case GridFitMode.Subpixel:
				return HintingMode.Subpixel;
			default:
			{
				int behavior = GetBehavior(face, pixelsPerEm);
				if ((behavior & GaspGridFit) == 0)
				{
					return HintingMode.None;
				}

				return (behavior & GaspDoGray) != 0 ? HintingMode.Grayscale : HintingMode.Monochrome;
			}
		}
	}

	/// <summary>
	/// Returns whether glyphs of <paramref name="face"/> at <paramref name="pixelsPerEm"/> are antialiased:
	/// <paramref name="antialias"/> unless the request follows <c>gasp</c> and the size is not smoothed.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="pixelsPerEm">The pixels per em on the device.</param>
	/// <param name="request">The requested grid fitting.</param>
	/// <param name="antialias">Whether the rendering hint antialiases at all.</param>
	/// <returns>Whether to antialias.</returns>
	public static bool IsAntialiased(OpenTypeFace face, float pixelsPerEm, GridFitMode request, bool antialias)
	{
		if (!antialias || request != GridFitMode.Grayscale)
		{
			return antialias;
		}

		return (GetBehavior(face, pixelsPerEm) & GaspDoGray) != 0;
	}

	private static int GetBehavior(OpenTypeFace face, float pixelsPerEm)
	{
		GaspTable? gasp = face.Gasp;
		return gasp is null || gasp.Ranges.Count == 0 ? DefaultBehavior : gasp.GetBehavior((int)MathF.Floor(pixelsPerEm + 0.5F));
	}
}
