// Copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// The palettes of .NET 9 and later: custom, fixed (<see cref="PaletteType"/>) and optimal.
/// </summary>
public sealed partial class ColorPalette
{
	/// <summary>Initializes a new instance of the <see cref="ColorPalette"/> class with custom colors.</summary>
	/// <param name="customColors">The colors (the array is used as it is).</param>
	public ColorPalette(params Color[] customColors)
		: this(customColors ?? throw new ArgumentNullException(nameof(customColors)), 0)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ColorPalette"/> class with a fixed palette.</summary>
	/// <param name="fixedPaletteType">One of the fixed palette types.</param>
	/// <exception cref="ArgumentException"><paramref name="fixedPaletteType"/> is <see cref="PaletteType.Custom"/>,
	/// <see cref="PaletteType.Optimal"/> or not a palette type.</exception>
	public ColorPalette(PaletteType fixedPaletteType)
		: this(ToColors(FixedPalettes.Create(fixedPaletteType, false, out int flags)), flags)
	{
	}

	/// <summary>Creates a palette with the colors that best represent a bitmap.</summary>
	/// <param name="colors">The number of colors, 1 to 256 (the transparent color included).</param>
	/// <param name="useTransparentColor">Whether the palette ends with the transparent color.</param>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The palette: at most <paramref name="colors"/> colors.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="bitmap"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="colors"/> is not between 1 and 256.</exception>
	/// <remarks>The colors are those of an octree quantization of the opaque and translucent pixels.</remarks>
	// GDI+ parity: unverified (GDI+'s quantizer, the order of the colors and the place of the transparent color).
	public static ColorPalette CreateOptimalPalette(int colors, bool useTransparentColor, Bitmap bitmap)
	{
		Arguments.ThrowIfNull(bitmap);
		if (colors is < 1 or > 256)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(colors));
		}

		int opaque = Math.Max(1, useTransparentColor ? colors - 1 : colors);
		GifOctree octree = new(opaque);
		PixelBuffer argb = PixelOperations.Clone(bitmap.Raster, new Rectangle(0, 0, bitmap.Width, bitmap.Height), PixelLayout.Format32bppArgb);
		try
		{
			for (int y = 0; y < argb.Height; y++)
			{
				ReadOnlySpan<byte> row = argb.Row(y);
				for (int x = 0; x < argb.Width; x++)
				{
					int i = x * 4;
					if (row[i + 3] != 0)
					{
						octree.Add(row[i + 2], row[i + 1], row[i], 1);
					}
				}
			}
		}
		finally
		{
			argb.Release();
		}

		uint[] entries = octree.BuildPalette();
		if (useTransparentColor && entries.Length < colors)
		{
			Array.Resize(ref entries, entries.Length + 1);
		}

		return new ColorPalette(ToColors(entries), (int)Palettes.DescribeFlags(entries));
	}

	private static Color[] ToColors(uint[] entries)
	{
		Color[] colors = new Color[entries.Length];
		for (int i = 0; i < entries.Length; i++)
		{
			colors[i] = Color.FromArgb(unchecked((int)entries[i]));
		}

		return colors;
	}
}

/// <summary>The fixed palettes of <see cref="PaletteType"/>.</summary>
/// <remarks>
/// Built from the documentation of the GDI+ palette types: the 16 system colors, then the color cube without the 8
/// colors the system colors already have (35, 72, 133 and 224 colors), or the cube alone (252 and 256 colors); the
/// levels are 255 i / (n - 1), blue varying fastest. GDI+ parity: unverified (the order of the entries, the flags, and
/// where the transparent color goes).
/// </remarks>
internal static class FixedPalettes
{
	/// <summary>Creates the entries of a fixed palette.</summary>
	/// <param name="type">The palette type.</param>
	/// <param name="transparent">Whether the palette includes the transparent color (appended; it replaces the last
	/// color of <see cref="PaletteType.FixedHalftone256"/>).</param>
	/// <param name="flags">Receives the palette flags.</param>
	/// <returns>The entries (0xAARRGGBB).</returns>
	/// <exception cref="ArgumentException"><paramref name="type"/> is not a fixed palette type.</exception>
	public static uint[] Create(PaletteType type, bool transparent, out int flags)
	{
		List<uint> entries = type switch
		{
			PaletteType.FixedBlackAndWhite => [0xFF000000, 0xFFFFFFFF],
			PaletteType.FixedHalftone8 => [.. Palettes.System16],
			PaletteType.FixedHalftone27 => WithSystemColors(3),
			PaletteType.FixedHalftone64 => WithSystemColors(4),
			PaletteType.FixedHalftone125 => WithSystemColors(5),
			PaletteType.FixedHalftone216 => WithSystemColors(6),
			PaletteType.FixedHalftone252 => Cube(6, 7, 6),
			PaletteType.FixedHalftone256 => Cube(8, 8, 4),
			_ => throw new ArgumentException("Parameter is not valid.", nameof(type)),
		};

		if (transparent)
		{
			if (entries.Count == 256)
			{
				entries[^1] = 0;
			}
			else
			{
				entries.Add(0);
			}
		}

		uint[] result = [.. entries];
		flags = (int)Palettes.DescribeFlags(result) | (type == PaletteType.FixedBlackAndWhite ? 0 : (int)PaletteFlagsKind.Halftone);
		return result;
	}

	private static List<uint> WithSystemColors(int levels)
	{
		List<uint> entries = [.. Palettes.System16];
		HashSet<uint> system = [.. entries];
		foreach (uint color in Cube(levels, levels, levels))
		{
			if (!system.Contains(color))
			{
				entries.Add(color);
			}
		}

		return entries;
	}

	private static List<uint> Cube(int red, int green, int blue)
	{
		List<uint> entries = new(red * green * blue);
		for (int r = 0; r < red; r++)
		{
			for (int g = 0; g < green; g++)
			{
				for (int b = 0; b < blue; b++)
				{
					entries.Add(0xFF000000u | ((uint)Level(r, red) << 16) | ((uint)Level(g, green) << 8) | (uint)Level(b, blue));
				}
			}
		}

		return entries;
	}

	private static int Level(int i, int levels) => 255 * i / (levels - 1);
}
#endif
