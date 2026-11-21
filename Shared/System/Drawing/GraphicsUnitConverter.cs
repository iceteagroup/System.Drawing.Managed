// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// A utility class for converting between <see cref="GraphicsUnit"/> values.
/// </summary>
internal static class GraphicsUnitConverter
{
	/// <summary>
	/// The resolution of the system in dots per inch.
	/// </summary>
	public const float SystemResolution = 96F;

	/// <summary>
	/// Converts a value from one <see cref="GraphicsUnit"/> to another.
	/// </summary>
	/// <param name="fromUnit">The graphics unit to convert from.</param>
	/// <param name="toUnit">The graphics unit to convert to.</param>
	/// <param name="value">The value in <paramref name="fromUnit"/>.</param>
	/// <param name="dpi">The resolution in dots per inch.</param>
	/// <param name="type">The type of graphics context (e.g., Screen or Printer).</param>
	/// <returns>The value in <paramref name="toUnit"/>.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="fromUnit"/> or <paramref name="toUnit"/> is not a valid <see cref="GraphicsUnit"/>.
	/// </exception>
	public static float Convert(
		GraphicsUnit fromUnit,
		GraphicsUnit toUnit,
		float value,
		float dpi,
		GraphicsType type)
	{
		float inches = fromUnit switch
		{
			GraphicsUnit.Display => type == GraphicsType.Print ? value / 100F : (float)(value / dpi),
			GraphicsUnit.Document => value / 300F,
			GraphicsUnit.Inch => value,
			GraphicsUnit.Millimeter => value / 25.4F,
			GraphicsUnit.Pixel or GraphicsUnit.World => (float)(value / dpi),
			GraphicsUnit.Point => value / 72f,
			_ => throw new ArgumentException("Invalid Graphics Unit."),
		};

		return toUnit switch
		{
			GraphicsUnit.Display => type == GraphicsType.Print ? inches * 100F : (float)(inches * dpi),
			GraphicsUnit.Document => inches * 300F,
			GraphicsUnit.Inch => inches,
			GraphicsUnit.Millimeter => inches * 25.4F,
			GraphicsUnit.Pixel or GraphicsUnit.World => (float)(inches * dpi),
			GraphicsUnit.Point => inches * 72F,
			_ => throw new ArgumentException("Invalid Graphics Unit."),
		};
	}

	/// <summary>
	/// Converts a <see cref="RectangleF"/> from one <see cref="GraphicsUnit"/> to another.
	/// </summary>
	/// <param name="fromUnit">The source <see cref="GraphicsUnit"/> to convert from.</param>
	/// <param name="toUnit">The target <see cref="GraphicsUnit"/> to convert to.</param>
	/// <param name="value">The <see cref="RectangleF"/> to convert.</param>
	/// <param name="dpiX">The horizontal DPI (dots per inch) value used for the conversion.</param>
	/// <param name="dpiY">The vertical DPI (dots per inch) value used for the conversion.</param>
	/// <param name="type">The type of graphics context (e.g., Screen or Printer).</param>
	/// <returns>
	/// A new <see cref="RectangleF"/> that represents the converted rectangle in the target <see cref="GraphicsUnit"/>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown if the conversion between the specified <see cref="GraphicsUnit"/> values is not supported.
	/// </exception>
	public static RectangleF Convert(
		GraphicsUnit fromUnit,
		GraphicsUnit toUnit,
		RectangleF value,
		float dpiX,
		float dpiY,
		GraphicsType type)
	{
		float x = Convert(fromUnit, toUnit, value.X, dpiX, type);
		float y = Convert(fromUnit, toUnit, value.Y, dpiY, type);
		float width = Convert(fromUnit, toUnit, value.Width, dpiX, type);
		float height = Convert(fromUnit, toUnit, value.Height, dpiY, type);

		return new RectangleF(x, y, width, height);
	}

	/// <summary>
	/// Converts a <see cref="SizeF"/> from one <see cref="GraphicsUnit"/> to another.
	/// </summary>
	/// <param name="fromUnit">The source <see cref="GraphicsUnit"/> to convert from.</param>
	/// <param name="toUnit">The target <see cref="GraphicsUnit"/> to convert to.</param>
	/// <param name="value">The <see cref="RectangleF"/> to convert.</param>
	/// <param name="dpiX">The horizontal DPI (dots per inch) value used for the conversion.</param>
	/// <param name="dpiY">The vertical DPI (dots per inch) value used for the conversion.</param>
	/// <param name="type">The type of graphics context (e.g., Screen or Printer).</param>
	/// <returns>
	/// A new <see cref="SizeF"/> that represents the converted rectangle in the target <see cref="GraphicsUnit"/>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown if the conversion between the specified <see cref="GraphicsUnit"/> values is not supported.
	/// </exception>
	public static SizeF Convert(
		GraphicsUnit fromUnit,
		GraphicsUnit toUnit,
		SizeF value,
		float dpiX,
		float dpiY,
		GraphicsType type)
	{
		float width = Convert(fromUnit, toUnit, value.Width, dpiX, type);
		float height = Convert(fromUnit, toUnit, value.Height, dpiY, type);

		return new SizeF(width, height);
	}
}

#pragma warning disable SA1201 // Elements should appear in the correct order
internal enum GraphicsType
#pragma warning restore SA1201 // Elements should appear in the correct order
{
	Screen,
	Print
}
