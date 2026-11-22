// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Defines an array of colors that make up a color palette. The colors are 32-bit ARGB colors. Not inheritable.
	/// </summary>
	public sealed partial class ColorPalette
	{
		internal ColorPalette(Color[] entries, int flags)
		{
			this.Entries = entries;
			this.Flags = flags;
		}

		/// <summary>
		/// Gets how to interpret the color information in the array of colors.
		/// </summary>
		public int Flags { get; }

		/// <summary>
		/// Gets an array of color structures.
		/// </summary>
		public Color[] Entries { get; }

		internal static ColorPalette Default => new([], 0x0000000);
	}
}
