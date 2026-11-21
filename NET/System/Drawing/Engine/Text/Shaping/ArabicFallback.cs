// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Arabic shaping for fonts without joining-form lookups: the Arabic Presentation Forms-B characters of the cursive
/// forms and of the mandatory lam-alef ligatures (Unicode chapter 9.2), mapped through the font's cmap.
/// </summary>
internal static class ArabicFallback
{
	/// <summary>
	/// Returns the Arabic Presentation Forms-B character of <paramref name="c"/> in <paramref name="form"/>, or 0.
	/// </summary>
	/// <param name="c">The letter.</param>
	/// <param name="form">The form: 0 isolated, 1 final, 2 initial, 3 medial.</param>
	/// <returns>The presentation form, or 0.</returns>
	public static int GetPresentationForm(int c, int form)
	{
		(int first, int count) = c switch
		{
			0x0621 => (0xFE80, 1),
			0x0622 => (0xFE81, 2),
			0x0623 => (0xFE83, 2),
			0x0624 => (0xFE85, 2),
			0x0625 => (0xFE87, 2),
			0x0626 => (0xFE89, 4),
			0x0627 => (0xFE8D, 2),
			0x0628 => (0xFE8F, 4),
			0x0629 => (0xFE93, 2),
			0x062A => (0xFE95, 4),
			0x062B => (0xFE99, 4),
			0x062C => (0xFE9D, 4),
			0x062D => (0xFEA1, 4),
			0x062E => (0xFEA5, 4),
			0x062F => (0xFEA9, 2),
			0x0630 => (0xFEAB, 2),
			0x0631 => (0xFEAD, 2),
			0x0632 => (0xFEAF, 2),
			0x0633 => (0xFEB1, 4),
			0x0634 => (0xFEB5, 4),
			0x0635 => (0xFEB9, 4),
			0x0636 => (0xFEBD, 4),
			0x0637 => (0xFEC1, 4),
			0x0638 => (0xFEC5, 4),
			0x0639 => (0xFEC9, 4),
			0x063A => (0xFECD, 4),
			0x0641 => (0xFED1, 4),
			0x0642 => (0xFED5, 4),
			0x0643 => (0xFED9, 4),
			0x0644 => (0xFEDD, 4),
			0x0645 => (0xFEE1, 4),
			0x0646 => (0xFEE5, 4),
			0x0647 => (0xFEE9, 4),
			0x0648 => (0xFEED, 2),
			0x0649 => (0xFEEF, 2),
			0x064A => (0xFEF1, 4),
			_ => (0, 0),
		};

		// The forms are stored isolated, final, initial, medial.
		return count == 0 || form >= count ? (count == 0 ? 0 : first) : first + form;
	}

	/// <summary>Returns the presentation form of lam followed by <paramref name="alef"/>, or 0.</summary>
	/// <param name="alef">The alef variant.</param>
	/// <param name="final">Whether the lam joins to the previous letter.</param>
	/// <returns>The ligature character, or 0.</returns>
	public static int GetLamAlef(int alef, bool final)
	{
		int k = alef switch
		{
			0x0622 => 0,
			0x0623 => 1,
			0x0625 => 2,
			0x0627 => 3,
			_ => -1,
		};
		return k < 0 ? 0 : 0xFEF5 + (2 * k) + (final ? 1 : 0);
	}

	/// <summary>Returns whether <paramref name="c"/> is an alef that forms a mandatory ligature after lam.</summary>
	/// <param name="c">The character.</param>
	/// <returns><see langword="true"/> for alef and its hamza and madda variants.</returns>
	public static bool IsLigatingAlef(int c) => c is 0x0622 or 0x0623 or 0x0625 or 0x0627;
}
