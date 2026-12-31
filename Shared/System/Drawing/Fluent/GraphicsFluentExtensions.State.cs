// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing.Fluent;

/// <content>The transform, the clip and the settings. A setting has the name of its property.</content>
public static partial class GraphicsFluentExtensions
{
	/// <summary>Fills the whole drawing surface, or the clip, with a color.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="color">The color.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.Clear(Color)"/>
	public static Graphics Background(this Graphics graphics, Color color)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.Clear(color);
		return graphics;
	}

	/// <summary>Moves the origin.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="dx">The horizontal distance.</param>
	/// <param name="dy">The vertical distance.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.TranslateTransform(float, float)"/>
	public static Graphics Translate(this Graphics graphics, float dx, float dy)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TranslateTransform(dx, dy);
		return graphics;
	}

	/// <summary>Moves the origin.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="dx">The horizontal distance.</param>
	/// <param name="dy">The vertical distance.</param>
	/// <param name="order">Whether the transform is applied before or after the current one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.TranslateTransform(float, float, MatrixOrder)"/>
	public static Graphics Translate(this Graphics graphics, float dx, float dy, MatrixOrder order)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TranslateTransform(dx, dy, order);
		return graphics;
	}

	/// <summary>Rotates what is drawn next.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="angle">The angle, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.RotateTransform(float)"/>
	public static Graphics Rotate(this Graphics graphics, float angle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.RotateTransform(angle);
		return graphics;
	}

	/// <summary>Rotates what is drawn next.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="angle">The angle, in degrees clockwise.</param>
	/// <param name="order">Whether the transform is applied before or after the current one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.RotateTransform(float, MatrixOrder)"/>
	public static Graphics Rotate(this Graphics graphics, float angle, MatrixOrder order)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.RotateTransform(angle, order);
		return graphics;
	}

	/// <summary>Scales what is drawn next.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="sx">The horizontal factor.</param>
	/// <param name="sy">The vertical factor.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.ScaleTransform(float, float)"/>
	public static Graphics Scale(this Graphics graphics, float sx, float sy)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.ScaleTransform(sx, sy);
		return graphics;
	}

	/// <summary>Scales what is drawn next.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="sx">The horizontal factor.</param>
	/// <param name="sy">The vertical factor.</param>
	/// <param name="order">Whether the transform is applied before or after the current one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.ScaleTransform(float, float, MatrixOrder)"/>
	public static Graphics Scale(this Graphics graphics, float sx, float sy, MatrixOrder order)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.ScaleTransform(sx, sy, order);
		return graphics;
	}

	/// <summary>Limits the clip to its intersection with a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.IntersectClip(Rectangle)"/>
	public static Graphics ClipTo(this Graphics graphics, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.IntersectClip(rect);
		return graphics;
	}

	/// <summary>Limits the clip to its intersection with a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.IntersectClip(RectangleF)"/>
	public static Graphics ClipTo(this Graphics graphics, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.IntersectClip(rect);
		return graphics;
	}

	/// <summary>Limits the clip to its intersection with a region.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="region">The region.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.IntersectClip(Region)"/>
	public static Graphics ClipTo(this Graphics graphics, Region region)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.IntersectClip(region);
		return graphics;
	}

	/// <summary>Limits the clip to its intersection with a path.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics ClipTo(this Graphics graphics, GraphicsPath path)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.SetClip(path, CombineMode.Intersect);
		return graphics;
	}

	/// <summary>Takes a rectangle out of the clip.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.ExcludeClip(Rectangle)"/>
	public static Graphics ClipOut(this Graphics graphics, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.ExcludeClip(rect);
		return graphics;
	}

	/// <summary>Takes a rectangle out of the clip.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics ClipOut(this Graphics graphics, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.SetClip(rect, CombineMode.Exclude);
		return graphics;
	}

	/// <summary>Takes a region out of the clip.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="region">The region.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.ExcludeClip(Region)"/>
	public static Graphics ClipOut(this Graphics graphics, Region region)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.ExcludeClip(region);
		return graphics;
	}

	/// <summary>Takes a path out of the clip.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics ClipOut(this Graphics graphics, GraphicsPath path)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.SetClip(path, CombineMode.Exclude);
		return graphics;
	}

	/// <summary>
	/// Draws with settings of its own: saves the state of the graphics, calls <paramref name="draw"/> and restores the
	/// state, also when <paramref name="draw"/> throws.
	/// </summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="draw">What to draw. It gets <paramref name="graphics"/>.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <remarks>
	/// The transform, the clip and the settings that <see cref="Graphics.Save"/> saves are the same after the call as
	/// before it.
	/// </remarks>
	public static Graphics Isolate(this Graphics graphics, Action<Graphics> draw)
	{
		Arguments.ThrowIfNull(graphics);
		Arguments.ThrowIfNull(draw);
		GraphicsState state = graphics.Save();
		try
		{
			draw(graphics);
		}
		finally
		{
			graphics.Restore(state);
		}

		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.Clip"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics Clip(this Graphics graphics, Region value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.Clip = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.CompositingMode"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics CompositingMode(this Graphics graphics, CompositingMode value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.CompositingMode = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.CompositingQuality"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics CompositingQuality(this Graphics graphics, CompositingQuality value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.CompositingQuality = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.AdditiveBlending"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics AdditiveBlending(this Graphics graphics, bool value = true)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.AdditiveBlending = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.BlurRadius"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics BlurRadius(this Graphics graphics, float value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.BlurRadius = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.CrispRoundedRectangles"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics CrispRoundedRectangles(this Graphics graphics, bool value = true)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.CrispRoundedRectangles = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.CssTextOptions"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics CssTextOptions(this Graphics graphics, CssTextOptions? value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.CssTextOptions = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.FractionalGridFitAdvances"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics FractionalGridFitAdvances(this Graphics graphics, bool value = true)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FractionalGridFitAdvances = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.InterpolationMode"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics InterpolationMode(this Graphics graphics, InterpolationMode value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.InterpolationMode = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.PageScale"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics PageScale(this Graphics graphics, float value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.PageScale = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.PageUnit"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics PageUnit(this Graphics graphics, GraphicsUnit value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.PageUnit = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.PixelOffsetMode"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics PixelOffsetMode(this Graphics graphics, PixelOffsetMode value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.PixelOffsetMode = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.RenderingOrigin"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics RenderingOrigin(this Graphics graphics, Point value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.RenderingOrigin = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.SmoothingMode"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics SmoothingMode(this Graphics graphics, SmoothingMode value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.SmoothingMode = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.StrictPixelOffset"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics StrictPixelOffset(this Graphics graphics, bool value = true)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.StrictPixelOffset = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextContrast"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextContrast(this Graphics graphics, int value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextContrast = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextEnhancedContrast"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextEnhancedContrast(this Graphics graphics, float value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextEnhancedContrast = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextGamma"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextGamma(this Graphics graphics, float value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextGamma = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextLayoutMode"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextLayoutMode(this Graphics graphics, TextLayoutMode value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextLayoutMode = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextRenderingHint"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextRenderingHint(this Graphics graphics, TextRenderingHint value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextRenderingHint = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TextSubpixelOrder"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TextSubpixelOrder(this Graphics graphics, TextSubpixelOrder value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TextSubpixelOrder = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.Transform"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics Transform(this Graphics graphics, Matrix value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.Transform = value;
		return graphics;
	}

	/// <summary>Sets <see cref="Graphics.TransformElements"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	public static Graphics TransformElements(this Graphics graphics, Matrix3x2 value)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.TransformElements = value;
		return graphics;
	}
}
