// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a map for converting colors.
/// </summary>
public sealed class ColorMap
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ColorMap"/> class.
	/// </summary>
	public ColorMap()
	{
	}

	/// <summary>
	/// Gets or sets the existing <see cref="Color"/> to be converted.
	/// </summary>
	public Color OldColor { get; set; }

	/// <summary>
	/// Gets or sets the new <see cref="Color"/> to which to convert.
	/// </summary>
	public Color NewColor { get; set; }
}
