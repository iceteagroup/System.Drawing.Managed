// Copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
using System.Drawing.Imaging.Effects;

namespace System.Drawing;

/// <summary>
/// <see cref="ApplyEffect"/>: the effects of <see cref="System.Drawing.Imaging.Effects"/> (.NET 9 and later).
/// </summary>
public partial class Bitmap
{
	/// <summary>
	/// Alters the bitmap by applying the given <paramref name="effect"/>.
	/// </summary>
	/// <param name="effect">The effect to apply.</param>
	/// <param name="area">The area to apply to, or <see cref="Rectangle.Empty"/> for the entire image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
	/// <remarks>The area is clipped to the bitmap; the pixels outside it are not changed.</remarks>
	public void ApplyEffect(Effect effect, Rectangle area = default)
	{
		Arguments.ThrowIfNull(effect);
		Rectangle bounds = new(0, 0, this.Width, this.Height);
		Rectangle r = area.IsEmpty ? bounds : Rectangle.Intersect(area, bounds);
		if (r.Width > 0 && r.Height > 0)
		{
			effect.Apply(this, r);
		}
	}
}
#endif
