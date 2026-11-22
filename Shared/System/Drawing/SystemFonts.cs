// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
//
// Copyright (C) 2005, 2007 Novell, Inc (http://www.novell.com)
//
// Permission is hereby granted, free of charge, to any person obtaining
// a copy of this software and associated documentation files (the
// "Software"), to deal in the Software without restriction, including
// without limitation the rights to use, copy, modify, merge, publish,
// distribute, sublicense, and/or sell copies of the Software, and to
// permit persons to whom the Software is furnished to do so, subject to
// the following conditions:
//
// The above copyright notice and this permission notice shall be
// included in all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
// EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
// MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
// LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
// OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
// WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// Authors:
//    Jordi Mas i Hernandez <jordimash@gmail.com>
//    Sebastien Pouliot  <sebastien@ximian.com>
//
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
//
namespace System.Drawing;

/// <summary>
/// Specifies the fonts used to display text in Windows display elements.
/// </summary>
public static class SystemFonts
{
	/// <summary>
	/// Gets a Font that is used to display text in the title bars of windows.
	/// </summary>
	public static Font CaptionFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(CaptionFont)); }
	}

	/// <summary>
	/// Gets the default font that applications can use for dialog boxes and forms.
	/// </summary>
	public static Font DefaultFont
	{
		get { return new Font("Microsoft Sans Serif", 8.25f, nameof(DefaultFont)); }
	}

	/// <summary>
	/// Gets a font that applications can use for dialog boxes and forms.
	/// </summary>
	public static Font DialogFont
	{
		get { return new Font("Tahoma", 8, nameof(DialogFont)); }
	}

	/// <summary>
	/// Gets a Font that is used for icon titles.
	/// </summary>
	public static Font IconTitleFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(IconTitleFont)); }
	}

	/// <summary>
	/// Gets a Font that is used for menus.
	/// </summary>
	public static Font MenuFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(MenuFont)); }
	}

	/// <summary>
	/// Gets a Font that is used for message boxes.
	/// </summary>
	public static Font MessageBoxFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(MessageBoxFont)); }
	}

	/// <summary>
	/// Gets a Font that is used to display text in the title bars of small windows, such as tool windows.
	/// </summary>
	public static Font SmallCaptionFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(SmallCaptionFont)); }
	}

	/// <summary>
	/// Gets a Font that is used to display text in the status bar.
	/// </summary>
	public static Font StatusFont
	{
		get { return new Font("Microsoft Sans Serif", 11, nameof(StatusFont)); }
	}

	/// <summary>
	/// Returns a font object that corresponds to the specified system font name.
	/// </summary>
	/// <returns>A <see cref="Font" /> if the specified name matches a value in <see cref="SystemFonts" />; otherwise, <see langword="null" />.</returns>
	/// <param name="systemFontName">The name of the system font you need a font object for.</param>
	public static Font? GetFontByName(string systemFontName)
	{
		if (nameof(CaptionFont).Equals(systemFontName))
		{
			return CaptionFont;
		}
		else if (nameof(DefaultFont).Equals(systemFontName))
		{
			return DefaultFont;
		}
		else if (nameof(DialogFont).Equals(systemFontName))
		{
			return DialogFont;
		}
		else if (nameof(IconTitleFont).Equals(systemFontName))
		{
			return IconTitleFont;
		}
		else if (nameof(MenuFont).Equals(systemFontName))
		{
			return MenuFont;
		}
		else if (nameof(MessageBoxFont).Equals(systemFontName))
		{
			return MessageBoxFont;
		}
		else if (nameof(SmallCaptionFont).Equals(systemFontName))
		{
			return SmallCaptionFont;
		}
		else if (nameof(StatusFont).Equals(systemFontName))
		{
			return StatusFont;
		}

		return null;
	}
}
