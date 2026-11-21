// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using System.Numerics;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines a rectangular brush with a hatch style, a foreground color, and a background color.
/// This class cannot be inherited.
/// </summary>
public sealed class HatchBrush : Brush
{
	/// <summary>
	/// Initializes a new instance of the <see cref="HatchBrush" /> class with the specified
	/// <see cref="HatchStyle" /> enumeration and foreground color.
	/// </summary>
	/// <param name="hatchstyle">
	/// One of the <see cref="HatchStyle" /> values that represents the pattern drawn by this <see cref="HatchBrush" />.
	/// </param>
	/// <param name="foreColor">
	/// The <see cref="Color" /> structure that represents the color of lines drawn by this <see cref="HatchBrush" />.
	/// </param>
	public HatchBrush(HatchStyle hatchstyle, Color foreColor)
		: this(hatchstyle, foreColor, Color.Black)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="HatchBrush" /> class with the specified
	/// <see cref="Drawing2D.HatchStyle" /> enumeration, foreground color, and background color.
	/// </summary>
	/// <param name="hatchstyle">
	/// One of the <see cref="HatchStyle" /> values that represents the pattern drawn by this <see cref="HatchBrush" />.
	/// </param>
	/// <param name="foreColor">
	/// The <see cref="Color" /> structure that represents the color of lines drawn by this <see cref="HatchBrush" />.
	/// </param>
	/// <param name="backColor">
	/// The <see cref="Color" /> structure that represents the color of spaces between the lines drawn by this <see cref="HatchBrush" />.
	/// </param>
	public HatchBrush(HatchStyle hatchstyle, Color foreColor, Color backColor)
		: base(BrushType.HatchFill, false)
	{
		if ((uint)hatchstyle > (uint)HatchStyle.SolidDiamond)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hatchstyle));
		}

		this.HatchStyle = hatchstyle;
		this.ForegroundColor = foreColor;
		this.BackgroundColor = backColor;
	}

	/// <summary>
	/// Gets the hatch style of this <see cref="HatchBrush" /> object.
	/// </summary>
	/// <returns>One of the <see cref="Drawing2D.HatchStyle" /> values that represents the pattern of this <see cref="HatchBrush" />.</returns>
	public HatchStyle HatchStyle { get; }

	/// <summary>
	/// Gets the color of hatch lines drawn by this <see cref="HatchBrush" /> object.
	/// </summary>
	/// <returns>A <see cref="Color" /> structure that represents the foreground color for this <see cref="HatchBrush" />.</returns>
	public Color ForegroundColor { get; }

	/// <summary>
	/// Gets the color of spaces between the hatch lines drawn by this <see cref="HatchBrush" /> object.
	/// </summary>
	/// <returns>A <see cref="Color" /> structure that represents the background color for this <see cref="HatchBrush" />.</returns>
	public Color BackgroundColor { get; }

	/// <summary>
	/// Creates an exact copy of this <see cref="HatchBrush" /> object.
	/// </summary>
	/// <returns>The <see cref="HatchBrush" /> this method creates, cast as an object.</returns>
	public override object Clone()
		=> new HatchBrush(this.HatchStyle, this.ForegroundColor, this.BackgroundColor);

	/// <inheritdoc/>
	internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
	{
		// GDI+ draws hatch patterns in device pixels aligned to the rendering origin.
		solidArgb = 0;
		return new HatchPaint((PaintHatchStyle)this.HatchStyle, (uint)this.ForegroundColor.ToArgb(), (uint)this.BackgroundColor.ToArgb(), graphics.RenderingOrigin);
	}
}
