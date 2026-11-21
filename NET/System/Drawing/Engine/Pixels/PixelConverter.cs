// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// Row conversions between every GDI+ pixel layout and the canonical formats: 32bpp ARGB (straight), 32bpp PARGB
/// (premultiplied), and the linear 64-bit forms (straight and premultiplied, 0..8192 scale) used for the wide formats.
/// </summary>
/// <remarks>
/// <para>Every method converts <c>count</c> pixels starting at pixel <c>x</c> of a row given as the row's bytes (as
/// returned by <see cref="PixelBuffer.Row"/>), so sub-byte layouts (1bpp, 4bpp) can start at any pixel.</para>
/// <para>Indexed layouts read through a palette (0xAARRGGBB entries; an index past the end of the palette reads as
/// opaque black) and write through a <see cref="PaletteMapper"/> (nearest colour).</para>
/// </remarks>
internal static partial class PixelConverter
{
	private const int Chunk = 256;

	/// <summary>Reads pixels as straight ARGB.</summary>
	public static void ToArgb(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<uint> destination)
	{
		int n = destination.Length;
		CheckRange(layout, row.Length, x, n);
		switch (layout)
		{
			case PixelLayout.Format1bppIndexed:
			case PixelLayout.Format4bppIndexed:
			case PixelLayout.Format8bppIndexed:
				ReadIndexed(layout, row, x, palette, destination);
				break;

			case PixelLayout.Format16bppGrayScale:
				row = row.Slice(x * 2);
				for (int i = 0; i < n; i++)
				{
					uint v = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(i * 2));

					// GDI+ parity: unverified (GDI+ supports almost no operation on 16bpp greyscale; 16-bit linear-in-code
					// greyscale rounded to 8 bits assumed).
					uint g = ((v * 255) + 32767) / 65535;
					destination[i] = 0xFF000000u | (g * 0x010101u);
				}

				break;

			case PixelLayout.Format16bppRgb555:
			case PixelLayout.Format16bppArgb1555:
				row = row.Slice(x * 2);
				bool alpha = layout == PixelLayout.Format16bppArgb1555;
				for (int i = 0; i < n; i++)
				{
					uint v = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(i * 2));
					uint a = alpha ? ((v & 0x8000) != 0 ? 0xFF000000u : 0u) : 0xFF000000u;
					destination[i] = a | (ColorMath.Expand5((v >> 10) & 31) << 16) | (ColorMath.Expand5((v >> 5) & 31) << 8) | ColorMath.Expand5(v & 31);
				}

				break;

			case PixelLayout.Format16bppRgb565:
				row = row.Slice(x * 2);
				for (int i = 0; i < n; i++)
				{
					uint v = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(i * 2));
					destination[i] = 0xFF000000u | (ColorMath.Expand5(v >> 11) << 16) | (ColorMath.Expand6((v >> 5) & 63) << 8) | ColorMath.Expand5(v & 31);
				}

				break;

			case PixelLayout.Format24bppRgb:
				Read24(row.Slice(x * 3, n * 3), destination);
				break;

			case PixelLayout.Format32bppRgb:
			{
				ReadOnlySpan<uint> src = MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4));
				OrAlpha(src, destination);
				break;
			}

			case PixelLayout.Format32bppArgb:
				MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4)).CopyTo(destination);
				break;

			case PixelLayout.Format32bppPArgb:
			{
				Unpremultiply(MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4)), destination);
				break;
			}

			case PixelLayout.Format48bppRgb:
				row = row.Slice(x * 6);
				for (int i = 0; i < n; i++)
				{
					ReadOnlySpan<byte> p = row.Slice(i * 6, 6);
					destination[i] = 0xFF000000u
						| ((uint)ColorMath.FromLinear(BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(4))) << 16)
						| ((uint)ColorMath.FromLinear(BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(2))) << 8)
						| ColorMath.FromLinear(BinaryPrimitives.ReadUInt16LittleEndian(p));
				}

				break;

			case PixelLayout.Format64bppArgb:
			{
				ReadOnlySpan<ulong> src = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				for (int i = 0; i < n; i++)
				{
					destination[i] = ColorMath.ArgbFromWide(FromLittleEndian(src[i]));
				}

				break;
			}

			case PixelLayout.Format64bppPArgb:
			{
				ReadOnlySpan<ulong> src = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				for (int i = 0; i < n; i++)
				{
					destination[i] = ColorMath.ArgbFromWide(ColorMath.UnpremultiplyWide(FromLittleEndian(src[i])));
				}

				break;
			}

			default:
				throw new ArgumentOutOfRangeException(nameof(layout));
		}
	}

	/// <summary>Reads pixels as premultiplied ARGB (the compositor's format).</summary>
	public static void ToPArgb(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<uint> destination)
	{
		if (layout == PixelLayout.Format32bppPArgb)
		{
			CheckRange(layout, row.Length, x, destination.Length);
			MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, destination.Length * 4)).CopyTo(destination);
			return;
		}

		if (layout == PixelLayout.Format32bppArgb)
		{
			CheckRange(layout, row.Length, x, destination.Length);
			Premultiply(MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, destination.Length * 4)), destination);
			return;
		}

		ToArgb(layout, row, x, palette, destination);
		if (layout == PixelLayout.Format16bppArgb1555 || layout == PixelLayout.Format64bppArgb ||
			layout == PixelLayout.Format64bppPArgb || PixelLayoutInfo.IsIndexed(layout))
		{
			PremultiplyInPlace(destination);
		}
	}

	/// <summary>Writes straight ARGB pixels in <paramref name="layout"/>.</summary>
	/// <param name="source">The colours.</param>
	/// <param name="layout">The destination layout.</param>
	/// <param name="row">The destination row bytes.</param>
	/// <param name="x">The first destination pixel.</param>
	/// <param name="mapper">The palette mapper; required for indexed layouts.</param>
	public static void FromArgb(ReadOnlySpan<uint> source, PixelLayout layout, Span<byte> row, int x, PaletteMapper? mapper)
	{
		int n = source.Length;
		CheckRange(layout, row.Length, x, n);
		switch (layout)
		{
			case PixelLayout.Format1bppIndexed:
			case PixelLayout.Format4bppIndexed:
			case PixelLayout.Format8bppIndexed:
				if (mapper == null)
				{
					throw new ArgumentNullException(nameof(mapper));
				}

				for (int i = 0; i < n; i++)
				{
					WriteIndex(layout, row, x + i, mapper.Map(source[i]));
				}

				break;

			case PixelLayout.Format16bppGrayScale:
				row = row.Slice(x * 2);
				for (int i = 0; i < n; i++)
				{
					BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(i * 2), (ushort)(ColorMath.Luminance(source[i]) * 257));
				}

				break;

			case PixelLayout.Format16bppRgb555:
			case PixelLayout.Format16bppArgb1555:
				row = row.Slice(x * 2);
				bool alpha = layout == PixelLayout.Format16bppArgb1555;
				for (int i = 0; i < n; i++)
				{
					uint c = source[i];

					// GDI+ parity: unverified (5-bit reduction by truncation; 1555 alpha bit set for alpha >= 128).
					uint v = (((c >> 19) & 31) << 10) | (((c >> 11) & 31) << 5) | ((c >> 3) & 31);
					if (alpha && (c >> 24) >= 128)
					{
						v |= 0x8000;
					}

					BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(i * 2), (ushort)v);
				}

				break;

			case PixelLayout.Format16bppRgb565:
				row = row.Slice(x * 2);
				for (int i = 0; i < n; i++)
				{
					uint c = source[i];
					uint v = (((c >> 19) & 31) << 11) | (((c >> 10) & 63) << 5) | ((c >> 3) & 31);
					BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(i * 2), (ushort)v);
				}

				break;

			case PixelLayout.Format24bppRgb:
				// GDI+ parity: unverified (alpha is dropped, not composited onto black or white).
				Write24(source, row.Slice(x * 3, n * 3));
				break;

			case PixelLayout.Format32bppRgb:
				// GDI+ goldens: the fourth byte keeps the source alpha (LockBits of a 32bppArgb bitmap as 32bppRgb);
				// readers ignore it.
				source.CopyTo(MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4)));
				break;

			case PixelLayout.Format32bppArgb:
				source.CopyTo(MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4)));
				break;

			case PixelLayout.Format32bppPArgb:
			{
				Premultiply(source, MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, n * 4)));
				break;
			}

			case PixelLayout.Format48bppRgb:
				row = row.Slice(x * 6);
				for (int i = 0; i < n; i++)
				{
					uint c = source[i];
					Span<byte> p = row.Slice(i * 6, 6);
					BinaryPrimitives.WriteUInt16LittleEndian(p, ColorMath.ToLinear(c));
					BinaryPrimitives.WriteUInt16LittleEndian(p.Slice(2), ColorMath.ToLinear(c >> 8));
					BinaryPrimitives.WriteUInt16LittleEndian(p.Slice(4), ColorMath.ToLinear(c >> 16));
				}

				break;

			case PixelLayout.Format64bppArgb:
			case PixelLayout.Format64bppPArgb:
			{
				Span<ulong> dst = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				bool pre = layout == PixelLayout.Format64bppPArgb;
				for (int i = 0; i < n; i++)
				{
					ulong w = ColorMath.ArgbToWide(source[i]);
					dst[i] = ToLittleEndian(pre ? ColorMath.PremultiplyWide(w) : w);
				}

				break;
			}

			default:
				throw new ArgumentOutOfRangeException(nameof(layout));
		}
	}

	/// <summary>Writes premultiplied ARGB pixels in <paramref name="layout"/>.</summary>
	public static void FromPArgb(ReadOnlySpan<uint> source, PixelLayout layout, Span<byte> row, int x, PaletteMapper? mapper)
	{
		if (layout == PixelLayout.Format32bppPArgb)
		{
			CheckRange(layout, row.Length, x, source.Length);
			source.CopyTo(MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, source.Length * 4)));
			return;
		}

		if (layout == PixelLayout.Format32bppArgb)
		{
			CheckRange(layout, row.Length, x, source.Length);
			Unpremultiply(source, MemoryMarshal.Cast<byte, uint>(row.Slice(x * 4, source.Length * 4)));
			return;
		}

		Span<uint> tmp = stackalloc uint[Chunk];
		for (int done = 0; done < source.Length; done += Chunk)
		{
			int n = Math.Min(Chunk, source.Length - done);
			Span<uint> t = tmp.Slice(0, n);
			ReadOnlySpan<uint> s = source.Slice(done, n);
			Unpremultiply(s, t);
			FromArgb(t, layout, row, x + done, mapper);
		}
	}

	/// <summary>Reads pixels as straight linear 64-bit colours (0..8192 scale).</summary>
	public static void ToArgb64(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<ulong> destination)
	{
		int n = destination.Length;
		CheckRange(layout, row.Length, x, n);
		switch (layout)
		{
			case PixelLayout.Format48bppRgb:
				row = row.Slice(x * 6);
				for (int i = 0; i < n; i++)
				{
					ReadOnlySpan<byte> p = row.Slice(i * 6, 6);
					destination[i] = ((ulong)ColorMath.WideOne << 48)
						| ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(4)) << 32)
						| ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(2)) << 16)
						| BinaryPrimitives.ReadUInt16LittleEndian(p);
				}

				break;

			case PixelLayout.Format64bppArgb:
			{
				ReadOnlySpan<ulong> src = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				for (int i = 0; i < n; i++)
				{
					destination[i] = FromLittleEndian(src[i]);
				}

				break;
			}

			case PixelLayout.Format64bppPArgb:
			{
				ReadOnlySpan<ulong> src = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				for (int i = 0; i < n; i++)
				{
					destination[i] = ColorMath.UnpremultiplyWide(FromLittleEndian(src[i]));
				}

				break;
			}

			default:
			{
				Span<uint> tmp = stackalloc uint[Chunk];
				for (int done = 0; done < n; done += Chunk)
				{
					int m = Math.Min(Chunk, n - done);
					Span<uint> t = tmp.Slice(0, m);
					ToArgb(layout, row, x + done, palette, t);
					Span<ulong> d = destination.Slice(done, m);
					for (int i = 0; i < m; i++)
					{
						d[i] = ColorMath.ArgbToWide(t[i]);
					}
				}

				break;
			}
		}
	}

	/// <summary>Reads pixels as premultiplied linear 64-bit colours (0..8192 scale).</summary>
	public static void ToPArgb64(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<ulong> destination)
	{
		if (layout == PixelLayout.Format64bppPArgb)
		{
			CheckRange(layout, row.Length, x, destination.Length);
			ReadOnlySpan<ulong> src = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, destination.Length * 8));
			for (int i = 0; i < destination.Length; i++)
			{
				destination[i] = FromLittleEndian(src[i]);
			}

			return;
		}

		ToArgb64(layout, row, x, palette, destination);
		for (int i = 0; i < destination.Length; i++)
		{
			destination[i] = ColorMath.PremultiplyWide(destination[i]);
		}
	}

	/// <summary>Writes straight linear 64-bit colours in <paramref name="layout"/>.</summary>
	public static void FromArgb64(ReadOnlySpan<ulong> source, PixelLayout layout, Span<byte> row, int x, PaletteMapper? mapper)
	{
		int n = source.Length;
		CheckRange(layout, row.Length, x, n);
		switch (layout)
		{
			case PixelLayout.Format48bppRgb:
				row = row.Slice(x * 6);
				for (int i = 0; i < n; i++)
				{
					ulong c = source[i];
					Span<byte> p = row.Slice(i * 6, 6);
					BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)c);
					BinaryPrimitives.WriteUInt16LittleEndian(p.Slice(2), (ushort)(c >> 16));
					BinaryPrimitives.WriteUInt16LittleEndian(p.Slice(4), (ushort)(c >> 32));
				}

				break;

			case PixelLayout.Format64bppArgb:
			case PixelLayout.Format64bppPArgb:
			{
				Span<ulong> dst = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, n * 8));
				bool pre = layout == PixelLayout.Format64bppPArgb;
				for (int i = 0; i < n; i++)
				{
					dst[i] = ToLittleEndian(pre ? ColorMath.PremultiplyWide(source[i]) : source[i]);
				}

				break;
			}

			default:
			{
				Span<uint> tmp = stackalloc uint[Chunk];
				for (int done = 0; done < n; done += Chunk)
				{
					int m = Math.Min(Chunk, n - done);
					Span<uint> t = tmp.Slice(0, m);
					ReadOnlySpan<ulong> s = source.Slice(done, m);
					for (int i = 0; i < m; i++)
					{
						t[i] = ColorMath.ArgbFromWide(s[i]);
					}

					FromArgb(t, layout, row, x + done, mapper);
				}

				break;
			}
		}
	}

	/// <summary>Writes premultiplied linear 64-bit colours in <paramref name="layout"/>.</summary>
	public static void FromPArgb64(ReadOnlySpan<ulong> source, PixelLayout layout, Span<byte> row, int x, PaletteMapper? mapper)
	{
		if (layout == PixelLayout.Format64bppPArgb)
		{
			CheckRange(layout, row.Length, x, source.Length);
			Span<ulong> dst = MemoryMarshal.Cast<byte, ulong>(row.Slice(x * 8, source.Length * 8));
			for (int i = 0; i < source.Length; i++)
			{
				dst[i] = ToLittleEndian(source[i]);
			}

			return;
		}

		Span<ulong> tmp = stackalloc ulong[Chunk];
		for (int done = 0; done < source.Length; done += Chunk)
		{
			int m = Math.Min(Chunk, source.Length - done);
			Span<ulong> t = tmp.Slice(0, m);
			ReadOnlySpan<ulong> s = source.Slice(done, m);
			for (int i = 0; i < m; i++)
			{
				t[i] = ColorMath.UnpremultiplyWide(s[i]);
			}

			FromArgb64(t, layout, row, x + done, mapper);
		}
	}

	/// <summary>
	/// Converts <paramref name="count"/> pixels from one layout to another. Equal layouts copy the bits (indices are
	/// copied as they are; the caller copies the palette). Conversions that involve a wide format go through the
	/// linear 64-bit form, all others through straight 32bpp ARGB.
	/// </summary>
	public static void ConvertRow(
		PixelLayout sourceLayout,
		ReadOnlySpan<byte> sourceRow,
		int sourceX,
		ReadOnlySpan<uint> sourcePalette,
		PixelLayout destinationLayout,
		Span<byte> destinationRow,
		int destinationX,
		PaletteMapper? destinationMapper,
		int count)
	{
		if (count < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(count));
		}

		CheckRange(sourceLayout, sourceRow.Length, sourceX, count);
		CheckRange(destinationLayout, destinationRow.Length, destinationX, count);
		if (sourceLayout == destinationLayout)
		{
			CopyPixels(sourceLayout, sourceRow, sourceX, destinationRow, destinationX, count);
			return;
		}

		if (IsWide(sourceLayout) || IsWide(destinationLayout))
		{
			Span<ulong> tmp = stackalloc ulong[Chunk];
			for (int done = 0; done < count; done += Chunk)
			{
				Span<ulong> t = tmp.Slice(0, Math.Min(Chunk, count - done));
				ToArgb64(sourceLayout, sourceRow, sourceX + done, sourcePalette, t);
				FromArgb64(t, destinationLayout, destinationRow, destinationX + done, destinationMapper);
			}

			return;
		}

		Span<uint> tmp32 = stackalloc uint[Chunk];
		for (int done = 0; done < count; done += Chunk)
		{
			Span<uint> t = tmp32.Slice(0, Math.Min(Chunk, count - done));
			ToArgb(sourceLayout, sourceRow, sourceX + done, sourcePalette, t);
			FromArgb(t, destinationLayout, destinationRow, destinationX + done, destinationMapper);
		}
	}

	/// <summary>Copies pixels of one layout, bit-exact (handles sub-byte layouts at any pixel offset).</summary>
	public static void CopyPixels(PixelLayout layout, ReadOnlySpan<byte> sourceRow, int sourceX, Span<byte> destinationRow, int destinationX, int count)
	{
		CheckRange(layout, sourceRow.Length, sourceX, count);
		CheckRange(layout, destinationRow.Length, destinationX, count);
		int bpp = PixelLayoutInfo.BitsPerPixel(layout);
		if (bpp >= 8)
		{
			int b = bpp / 8;
			sourceRow.Slice(sourceX * b, count * b).CopyTo(destinationRow.Slice(destinationX * b, count * b));
			return;
		}

		int i = 0;
		if (((sourceX * bpp) & 7) == 0 && ((destinationX * bpp) & 7) == 0)
		{
			int bytes = (count * bpp) / 8;
			sourceRow.Slice((sourceX * bpp) / 8, bytes).CopyTo(destinationRow.Slice((destinationX * bpp) / 8, bytes));
			i = (bytes * 8) / bpp;
		}

		for (; i < count; i++)
		{
			WriteIndex(layout, destinationRow, destinationX + i, ReadIndex(layout, sourceRow, sourceX + i));
		}
	}

	/// <summary>Reads the palette index of pixel <paramref name="x"/> of an indexed row.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int ReadIndex(PixelLayout layout, ReadOnlySpan<byte> row, int x)
	{
		switch (layout)
		{
			case PixelLayout.Format1bppIndexed:
				return (row[x >> 3] >> (7 - (x & 7))) & 1;
			case PixelLayout.Format4bppIndexed:
				return (x & 1) == 0 ? row[x >> 1] >> 4 : row[x >> 1] & 0xF;
			default:
				return row[x];
		}
	}

	/// <summary>Writes the palette index of pixel <paramref name="x"/> of an indexed row (other pixels unchanged).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void WriteIndex(PixelLayout layout, Span<byte> row, int x, int index)
	{
		switch (layout)
		{
			case PixelLayout.Format1bppIndexed:
			{
				int shift = 7 - (x & 7);
				row[x >> 3] = (byte)((row[x >> 3] & ~(1 << shift)) | ((index & 1) << shift));
				break;
			}

			case PixelLayout.Format4bppIndexed:
				row[x >> 1] = (x & 1) == 0
					? (byte)((row[x >> 1] & 0x0F) | ((index & 0xF) << 4))
					: (byte)((row[x >> 1] & 0xF0) | (index & 0xF));
				break;

			default:
				row[x] = (byte)index;
				break;
		}
	}

	/// <summary>Premultiplies straight ARGB colours in place.</summary>
	public static void PremultiplyInPlace(Span<uint> pixels) => Premultiply(pixels, pixels);

	/// <summary>Converts premultiplied ARGB colours to straight alpha in place.</summary>
	public static void UnpremultiplyInPlace(Span<uint> pixels) => Unpremultiply(pixels, pixels);

	/// <summary>Gets whether <paramref name="layout"/> stores 16 bits per channel (48bpp, 64bpp).</summary>
	public static bool IsWide(PixelLayout layout) =>
		layout == PixelLayout.Format48bppRgb || layout == PixelLayout.Format64bppArgb || layout == PixelLayout.Format64bppPArgb;

	/// <summary>Validates that pixels <paramref name="x"/>..x+count-1 lie inside a row of <paramref name="rowBytes"/> bytes.</summary>
	internal static void CheckRange(PixelLayout layout, int rowBytes, int x, int count)
	{
		int bpp = PixelLayoutInfo.BitsPerPixel(layout);
		if (bpp == 0)
		{
			throw new ArgumentOutOfRangeException(nameof(layout));
		}

		if (x < 0 || count < 0 || (((long)x + count) * bpp) > (long)rowBytes * 8)
		{
			throw new ArgumentOutOfRangeException(nameof(x));
		}
	}

	private static void ReadIndexed(PixelLayout layout, ReadOnlySpan<byte> row, int x, ReadOnlySpan<uint> palette, Span<uint> destination)
	{
		int n = destination.Length;
		if (layout == PixelLayout.Format8bppIndexed)
		{
			ReadOnlySpan<byte> src = row.Slice(x, n);
			if (palette.Length >= 256)
			{
				palette = palette.Slice(0, 256);
				for (int i = 0; i < n; i++)
				{
					destination[i] = palette[src[i]];
				}

				return;
			}

			for (int i = 0; i < n; i++)
			{
				destination[i] = Entry(palette, src[i]);
			}

			return;
		}

		for (int i = 0; i < n; i++)
		{
			destination[i] = Entry(palette, ReadIndex(layout, row, x + i));
		}
	}

	/// <remarks>GDI+ parity: unverified (colour of an index past the end of a short palette: opaque black assumed).</remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Entry(ReadOnlySpan<uint> palette, int index) => (uint)index < (uint)palette.Length ? palette[index] : 0xFF000000u;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ulong FromLittleEndian(ulong v) => BitConverter.IsLittleEndian ? v : BinaryPrimitives.ReverseEndianness(v);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ulong ToLittleEndian(ulong v) => BitConverter.IsLittleEndian ? v : BinaryPrimitives.ReverseEndianness(v);
}
