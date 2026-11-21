// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Paint;

/// <summary>
/// The tint of <see cref="SvgRenderOptions.TintColor"/>: applied where a paint colour is resolved, it replaces the
/// red, green and blue of the colour and keeps its alpha.
/// </summary>
internal static class SvgTint
{
	/// <summary>
	/// Returns <paramref name="color"/> with the red, green and blue of <paramref name="tint"/> and its own alpha, or
	/// <paramref name="color"/> unchanged when <paramref name="tint"/> is <see cref="Color.Empty"/>.
	/// </summary>
	/// <param name="color">The paint colour.</param>
	/// <param name="tint">The tint, or <see cref="Color.Empty"/>.</param>
	/// <returns>The colour to paint.</returns>
	public static Color Apply(Color color, Color tint)
		=> tint.IsEmpty ? color : Color.FromArgb(color.A, tint.R, tint.G, tint.B);

	/// <summary>Returns the colours with the tint applied (the same array when there is no tint).</summary>
	/// <param name="colors">The colours.</param>
	/// <param name="tint">The tint, or <see cref="Color.Empty"/>.</param>
	/// <returns>The colours to paint.</returns>
	public static Color[] Apply(Color[] colors, Color tint)
	{
		if (tint.IsEmpty)
		{
			return colors;
		}

		var tinted = new Color[colors.Length];
		for (int i = 0; i < colors.Length; i++)
		{
			tinted[i] = Apply(colors[i], tint);
		}

		return tinted;
	}
}
