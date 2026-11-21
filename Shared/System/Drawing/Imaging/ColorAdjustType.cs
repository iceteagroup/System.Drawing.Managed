// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies which GDI+ objects use color adjustment information.
/// </summary>
public enum ColorAdjustType
{
	/// <summary>
	/// Defines color adjustment information that is used by all GDI+ objects that do not have their own color
	/// adjustment information.
	/// </summary>
	Default = 0,

	/// <summary>
	/// Defines color adjustment information for <see cref="Drawing.Bitmap"/> objects.
	/// </summary>
	Bitmap = 1,

	/// <summary>
	/// Defines color adjustment information for <see cref="Drawing.Brush"/> objects.
	/// </summary>
	Brush = 2,

	/// <summary>
	/// Defines color adjustment information for <see cref="Drawing.Pen"/> objects.
	/// </summary>
	Pen = 3,

	/// <summary>
	/// Defines color adjustment information for text.
	/// </summary>
	Text = 4,

	/// <summary>
	/// Specifies the number of types specified.
	/// </summary>
	Count = 5,

	/// <summary>
	/// Specifies the number of types specified.
	/// </summary>
	Any = 6
}
