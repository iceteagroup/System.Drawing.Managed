// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Specifies flags that are passed to the flags parameter of the <see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/>
	/// method. The<see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/> method locks a portion of
	/// an image so that you can read or write the pixel data.
	/// </summary>
	public enum ImageLockMode
	{
		/// <summary>
		/// Specifies that a portion of the image is locked for reading.
		/// </summary>
		ReadOnly = 1,

		/// <summary>
		/// Specifies that a portion of the image is locked for writing.
		/// </summary>
		WriteOnly,

		/// <summary>
		/// Specifies that a portion of the image is locked for reading or writing.
		/// </summary>
		ReadWrite,

		/// <summary>
		/// Specifies that the buffer used for reading or writing pixel data is allocated
		/// by the user. If this flag is set, the flags parameter of the <see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/>
		/// method serves as an input parameter (and possibly as an output parameter). If
		/// this flag is cleared, then the flags parameter serves only as an output parameter.
		/// </summary>
		UserInputBuffer
	}
}
