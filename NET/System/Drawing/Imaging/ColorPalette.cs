// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Defines an array of colors that make up a color palette. The colors are 32-bit ARGB colors. Not inheritable.
	/// </summary>
	public sealed class ColorPalette
	{
		internal ColorPalette(Color[] entries)
			: this(entries, GetFlags(entries))
		{
		}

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

		private static int GetFlags(Color[] entries)
		{
			if (entries.Length == 0)
			{
				return 0x00000000;
			}

			for (int i = 0; i < entries.Length; i++)
			{
				Color color = entries[i];
				if (color.A < 255)
				{
					return 0x00000001;
				}
			}

			return 0x00000000;
		}
	}
}
