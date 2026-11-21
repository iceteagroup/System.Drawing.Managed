// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The embedded bitmaps of a face: the strikes of the <c>EBLC</c>/<c>EBDT</c> tables (monochrome and grayscale
/// bitmaps), the <c>CBLC</c>/<c>CBDT</c> tables (color PNG images) and the <c>sbix</c> table (color PNG images), and the
/// decoded bitmap of a glyph in a strike.
/// </summary>
/// <remarks>
/// <para>Written from the OpenType specification. <c>EBLC</c>/<c>CBLC</c>: index subtable formats 1 to 5;
/// <c>EBDT</c>: image formats 1, 2, 5, 6, 7 (bit depths 1, 2, 4 and 8, byte- or bit-aligned rows) and the composite
/// formats 8 and 9; <c>CBDT</c>: image formats 17, 18 and 19 (PNG with small, big or no metrics); <c>sbix</c>: PNG
/// graphics and <c>dupe</c> references. PNG data is decoded with the engine's own decoder.</para>
/// <para>Malformed data makes a glyph missing (null), never an exception. Decoded glyphs are kept in a small cache.</para>
/// </remarks>
internal sealed class BitmapStrikes
{
	/// <summary>The most bytes of decoded glyphs kept per face.</summary>
	private const long CacheBytes = 4L << 20;

	/// <summary>The deepest nesting of composite bitmaps (and of <c>sbix</c> <c>dupe</c> references).</summary>
	private const int MaxDepth = 4;

	/// <summary>The largest bitmap side accepted.</summary>
	private const int MaxSide = 4096;

	private const uint PngType = 0x706E6720; // 'png '
	private const uint DupeType = 0x64757065; // 'dupe'

	private readonly byte[] file;
	private readonly TableRecord eblc;
	private readonly TableRecord ebdt;
	private readonly TableRecord cblc;
	private readonly TableRecord cbdt;
	private readonly TableRecord sbix;
	private readonly int glyphCount;
	private readonly int unitsPerEm;
	private readonly Func<int, int> advanceWidth;
	private readonly List<BitmapStrike> strikes = new();
	private readonly Dictionary<(int Strike, int Glyph), BitmapGlyph?> cache = new();
	private long cachedBytes;

	private BitmapStrikes(byte[] file, SfntDirectory directory, int glyphCount, int unitsPerEm, Func<int, int> advanceWidth)
	{
		this.file = file;
		this.glyphCount = glyphCount;
		this.unitsPerEm = Math.Max(1, unitsPerEm);
		this.advanceWidth = advanceWidth;
		if (directory.TryGet(Tags.Eblc, out this.eblc) && directory.TryGet(Tags.Ebdt, out this.ebdt))
		{
			this.ReadLocationStrikes(BitmapStrikeSource.Ebdt, this.eblc);
		}

		if (directory.TryGet(Tags.Cblc, out this.cblc) && directory.TryGet(Tags.Cbdt, out this.cbdt))
		{
			this.ReadLocationStrikes(BitmapStrikeSource.Cbdt, this.cblc);
		}

		if (directory.TryGet(Tags.Sbix, out this.sbix))
		{
			this.ReadSbixStrikes();
		}

		this.Strikes = this.strikes.AsReadOnly();
		foreach (BitmapStrike s in this.strikes)
		{
			if (s.IsColor)
			{
				this.HasColor = true;
			}
			else
			{
				this.HasMonochrome = true;
			}
		}
	}

	/// <summary>Gets the strikes of every bitmap table (<c>EBLC</c>, then <c>CBLC</c>, then <c>sbix</c>).</summary>
	public IReadOnlyList<BitmapStrike> Strikes { get; }

	/// <summary>Gets a value indicating whether the face has color strikes (<c>CBDT</c> or <c>sbix</c>).</summary>
	public bool HasColor { get; }

	/// <summary>Gets a value indicating whether the face has monochrome or grayscale strikes (<c>EBDT</c>).</summary>
	public bool HasMonochrome { get; }

	/// <summary>Returns the embedded bitmaps of <paramref name="face"/>, or null when it has no usable strike.</summary>
	/// <param name="face">The face.</param>
	/// <returns>The strikes, or null.</returns>
	public static BitmapStrikes? Create(OpenTypeFace face)
	{
		Arguments.ThrowIfNull(face);
		SfntDirectory d = face.Directory;
		if (!(d.Contains(Tags.Eblc) && d.Contains(Tags.Ebdt)) && !(d.Contains(Tags.Cblc) && d.Contains(Tags.Cbdt)) && !d.Contains(Tags.Sbix))
		{
			return null;
		}

		try
		{
			var strikes = new BitmapStrikes(face.File, d, face.Maxp.NumGlyphs, face.UnitsPerEm, face.GetAdvanceWidth);
			return strikes.Strikes.Count > 0 ? strikes : null;
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	/// <summary>Returns the distinct sizes (vertical pixels per em) of the strikes, ascending.</summary>
	/// <param name="color">True for the color strikes, false for the monochrome and grayscale ones.</param>
	/// <returns>The sizes.</returns>
	public int[] GetSizes(bool color)
	{
		var sizes = new SortedSet<int>();
		foreach (BitmapStrike s in this.strikes)
		{
			if (s.IsColor == color)
			{
				sizes.Add(s.PixelsPerEmY);
			}
		}

		return sizes.ToArray();
	}

	/// <summary>Returns whether <paramref name="strike"/> has a bitmap for <paramref name="glyph"/>.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="strike">The strike (one of <see cref="Strikes"/>).</param>
	/// <returns>True when the strike has a bitmap for the glyph.</returns>
	public bool Contains(int glyph, BitmapStrike strike)
	{
		Arguments.ThrowIfNull(strike);
		try
		{
			return strike.Source == BitmapStrikeSource.Sbix
				? this.LocateSbix(strike, glyph, 0, out _, out _)
				: this.Locate(strike, glyph, out _);
		}
		catch (InvalidDataException)
		{
			return false;
		}
	}

	/// <summary>
	/// Returns the strike to draw <paramref name="glyph"/> from at <paramref name="pixelsPerEm"/>: among the strikes of
	/// the kind that have the glyph, the smallest at least as large as the size, else the largest (as FreeType based
	/// renderers pick a strike to scale); null when no strike has the glyph.
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size in pixels per em.</param>
	/// <param name="color">True for the color strikes, false for the monochrome and grayscale ones.</param>
	/// <returns>The strike, or null.</returns>
	public BitmapStrike? SelectStrike(int glyph, float pixelsPerEm, bool color)
	{
		BitmapStrike? above = null, largest = null;
		foreach (BitmapStrike s in this.strikes)
		{
			if (s.IsColor != color || (uint)glyph >= (uint)this.glyphCount || !this.Contains(glyph, s))
			{
				continue;
			}

			if (s.PixelsPerEmY >= pixelsPerEm && (above is null || s.PixelsPerEmY < above.PixelsPerEmY))
			{
				above = s;
			}

			if (largest is null || s.PixelsPerEmY > largest.PixelsPerEmY)
			{
				largest = s;
			}
		}

		return above ?? largest;
	}

	/// <summary>Returns the bitmap of <paramref name="glyph"/> from the strike <see cref="SelectStrike"/> picks, or null.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size in pixels per em.</param>
	/// <param name="color">True for the color strikes, false for the monochrome and grayscale ones.</param>
	/// <returns>The bitmap, or null.</returns>
	public BitmapGlyph? GetGlyph(int glyph, float pixelsPerEm, bool color)
		=> this.SelectStrike(glyph, pixelsPerEm, color) is { } strike ? this.GetGlyph(glyph, strike) : null;

	/// <summary>Returns the decoded bitmap of <paramref name="glyph"/> in <paramref name="strike"/>, or null.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="strike">The strike (one of <see cref="Strikes"/>).</param>
	/// <returns>The bitmap, or null when the strike has none or its data is malformed.</returns>
	public BitmapGlyph? GetGlyph(int glyph, BitmapStrike strike)
	{
		Arguments.ThrowIfNull(strike);
		if ((uint)glyph >= (uint)this.glyphCount)
		{
			return null;
		}

		int key = this.strikes.IndexOf(strike);
		lock (this.cache)
		{
			if (this.cache.TryGetValue((key, glyph), out BitmapGlyph? cached))
			{
				return cached;
			}
		}

		BitmapGlyph? result;
		try
		{
			result = strike.Source == BitmapStrikeSource.Sbix ? this.LoadSbix(strike, glyph) : this.LoadLocated(strike, glyph, 0);
		}
		catch (InvalidDataException)
		{
			result = null;
		}

		lock (this.cache)
		{
			int size = result?.EstimatedSize ?? 16;
			if (this.cachedBytes + size > CacheBytes)
			{
				this.cache.Clear();
				this.cachedBytes = 0;
			}

			if (this.cache.TryAdd((key, glyph), result))
			{
				this.cachedBytes += size;
			}
		}

		return result;
	}

	/// <summary>Converts packed bitmap rows (MSB first, 1, 2, 4 or 8 bits per pixel) to 8-bit coverage.</summary>
	/// <param name="data">The bitmap data.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="bitDepth">The bits per pixel.</param>
	/// <param name="bitAligned">True when rows follow each other bit by bit, false when each row starts on a byte.</param>
	/// <returns>The coverage, <paramref name="width"/> bytes per row; bits past the data read as 0.</returns>
	internal static byte[] ToCoverage(ReadOnlySpan<byte> data, int width, int height, int bitDepth, bool bitAligned)
	{
		byte[] coverage = new byte[width * height];
		int max = (1 << bitDepth) - 1;
		long rowBits = bitAligned ? (long)width * bitDepth : (((long)width * bitDepth) + 7) / 8 * 8;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				long bit = (y * rowBits) + ((long)x * bitDepth);
				long index = bit >> 3;
				if (index >= data.Length)
				{
					return coverage;
				}

				int value = (data[(int)index] >> (8 - bitDepth - (int)(bit & 7))) & max;

				// 255 is a multiple of 1, 3, 15 and 255: every level maps exactly.
				coverage[(y * width) + x] = (byte)(value * 255 / max);
			}
		}

		return coverage;
	}

	/// <summary>Reads the <c>BitmapSize</c> records of an <c>EBLC</c> or <c>CBLC</c> table.</summary>
	private void ReadLocationStrikes(BitmapStrikeSource source, TableRecord table)
	{
		ReadOnlySpan<byte> loc = this.Span(table);
		long numSizes = BigEndian.U32(loc, 4);
		numSizes = Math.Min(numSizes, (loc.Length - 8) / 48);
		for (int i = 0; i < numSizes; i++)
		{
			int r = 8 + (48 * i);
			int listOffset = BigEndian.Offset32(loc, r);
			long subtables = BigEndian.U32(loc, r + 8);
			int ppemX = loc[r + 44], ppemY = loc[r + 45], bitDepth = loc[r + 46];
			bool depthOk = source == BitmapStrikeSource.Cbdt || bitDepth is 1 or 2 or 4 or 8;
			if (!depthOk || ppemY == 0 || subtables <= 0 || !BigEndian.InRange(loc, listOffset, subtables * 8))
			{
				continue;
			}

			this.strikes.Add(new BitmapStrike(source, i, ppemX, ppemY, bitDepth, r)
			{
				IndexSubtableListOffset = listOffset,
				IndexSubtableCount = (int)subtables,
				Ascender = (sbyte)loc[r + 16],
				Descender = (sbyte)loc[r + 17],
				StartGlyph = BigEndian.U16(loc, r + 40),
				EndGlyph = BigEndian.U16(loc, r + 42),
				Flags = loc[r + 47],
			});
		}
	}

	/// <summary>Reads the strike headers of the <c>sbix</c> table.</summary>
	private void ReadSbixStrikes()
	{
		ReadOnlySpan<byte> table = this.Span(this.sbix);
		long numStrikes = BigEndian.U32(table, 4);
		numStrikes = Math.Min(numStrikes, (table.Length - 8) / 4);
		for (int i = 0; i < numStrikes; i++)
		{
			int offset = BigEndian.Offset32(table, 8 + (4 * i));
			if (!BigEndian.InRange(table, offset, 4 + (4L * (this.glyphCount + 1))))
			{
				continue;
			}

			int ppem = BigEndian.U16(table, offset);
			if (ppem == 0)
			{
				continue;
			}

			this.strikes.Add(new BitmapStrike(BitmapStrikeSource.Sbix, i, ppem, ppem, 32, offset)
			{
				PixelsPerInch = BigEndian.U16(table, offset + 2),
				EndGlyph = Math.Max(0, this.glyphCount - 1),
			});
		}
	}

	/// <summary>
	/// Finds the image data of <paramref name="glyph"/> in an <c>EBLC</c>/<c>CBLC</c> strike: the first index subtable
	/// whose range holds the glyph decides (index formats 1 to 5).
	/// </summary>
	private bool Locate(BitmapStrike strike, int glyph, out Location location)
	{
		location = default;
		ReadOnlySpan<byte> loc = this.Span(strike.Source == BitmapStrikeSource.Cbdt ? this.cblc : this.eblc);
		int list = strike.IndexSubtableListOffset;
		for (int k = 0; k < strike.IndexSubtableCount; k++)
		{
			int rec = list + (8 * k);
			int first = BigEndian.U16(loc, rec);
			int last = BigEndian.U16(loc, rec + 2);
			if (glyph < first || glyph > last)
			{
				continue;
			}

			int sub = list + BigEndian.Offset32(loc, rec + 4);
			int indexFormat = BigEndian.U16(loc, sub);
			int imageFormat = BigEndian.U16(loc, sub + 2);
			long imageData = BigEndian.Offset32(loc, sub + 4);
			long offset, length;
			bool hasMetrics = false;
			GlyphMetrics metrics = default;
			int i = glyph - first;
			switch (indexFormat)
			{
				case 1:
				{
					long o0 = BigEndian.Offset32(loc, sub + 8 + (4 * i));
					long o1 = BigEndian.Offset32(loc, sub + 8 + (4 * (i + 1)));
					offset = imageData + o0;
					length = o1 - o0;
					break;
				}

				case 2:
				{
					long size = BigEndian.U32(loc, sub + 8);
					metrics = ReadBigMetrics(loc, sub + 12);
					hasMetrics = true;
					offset = imageData + (i * size);
					length = size;
					break;
				}

				case 3:
				{
					int o0 = BigEndian.U16(loc, sub + 8 + (2 * i));
					int o1 = BigEndian.U16(loc, sub + 8 + (2 * (i + 1)));
					offset = imageData + o0;
					length = o1 - o0;
					break;
				}

				case 4:
				{
					long numGlyphs = BigEndian.U32(loc, sub + 8);
					long lo = 0, hi = numGlyphs - 1;
					offset = length = 0;
					while (lo <= hi)
					{
						long mid = (lo + hi) >> 1;
						int pair = sub + 12 + (int)(4 * mid);
						int id = BigEndian.U16(loc, pair);
						if (id == glyph)
						{
							int o0 = BigEndian.U16(loc, pair + 2);
							int o1 = BigEndian.U16(loc, pair + 6);
							offset = imageData + o0;
							length = o1 - o0;
							break;
						}

						if (id < glyph)
						{
							lo = mid + 1;
						}
						else
						{
							hi = mid - 1;
						}
					}

					break;
				}

				case 5:
				{
					long size = BigEndian.U32(loc, sub + 8);
					metrics = ReadBigMetrics(loc, sub + 12);
					hasMetrics = true;
					long numGlyphs = BigEndian.U32(loc, sub + 20);
					long lo = 0, hi = numGlyphs - 1;
					offset = length = 0;
					while (lo <= hi)
					{
						long mid = (lo + hi) >> 1;
						int id = BigEndian.U16(loc, sub + 24 + (int)(2 * mid));
						if (id == glyph)
						{
							offset = imageData + (mid * size);
							length = size;
							break;
						}

						if (id < glyph)
						{
							lo = mid + 1;
						}
						else
						{
							hi = mid - 1;
						}
					}

					break;
				}

				default:
					return false;
			}

			TableRecord data = strike.Source == BitmapStrikeSource.Cbdt ? this.cbdt : this.ebdt;
			if (length <= 0 || !BigEndian.InRange(this.Span(data), offset, length))
			{
				return false;
			}

			location = new Location(imageFormat, data.Offset + (int)offset, (int)length, hasMetrics, metrics);
			return true;
		}

		return false;
	}

	/// <summary>Decodes the bitmap of <paramref name="glyph"/> in an <c>EBLC</c>/<c>CBLC</c> strike.</summary>
	private BitmapGlyph? LoadLocated(BitmapStrike strike, int glyph, int depth)
	{
		if (depth > MaxDepth || !this.Locate(strike, glyph, out Location location))
		{
			return null;
		}

		ReadOnlySpan<byte> d = new(this.file, location.Offset, location.Length);
		GlyphMetrics m = location.Metrics;
		int p = 0;
		switch (location.ImageFormat)
		{
			case 1 or 2 or 8 or 17:
				m = ReadSmallMetrics(d, 0);
				p = 5;
				break;
			case 6 or 7 or 9 or 18:
				m = ReadBigMetrics(d, 0);
				p = 8;
				break;
			case 5 or 19:
				if (!location.HasMetrics)
				{
					return null;
				}

				break;
			default:
				return null;
		}

		bool color = strike.Source == BitmapStrikeSource.Cbdt;
		if (color != (location.ImageFormat is 17 or 18 or 19) || m.Width > MaxSide || m.Height > MaxSide)
		{
			return null;
		}

		switch (location.ImageFormat)
		{
			case 1 or 6:
			case 2 or 5 or 7:
			{
				if (m.Width == 0 || m.Height == 0)
				{
					return m.ToGlyph(strike, 0, 0, [], null);
				}

				bool bitAligned = location.ImageFormat is 2 or 5 or 7;
				byte[] coverage = ToCoverage(d.Slice(Math.Min(p, d.Length)), m.Width, m.Height, strike.BitDepth, bitAligned);
				return m.ToGlyph(strike, m.Width, m.Height, coverage, null);
			}

			case 8 or 9:
			{
				if (location.ImageFormat == 8)
				{
					p++; // pad
				}

				int count = BigEndian.U16(d, p);
				p += 2;
				byte[] coverage = new byte[m.Width * m.Height];
				for (int c = 0; c < count; c++)
				{
					int component = BigEndian.U16(d, p + (4 * c));
					int dx = (sbyte)BigEndian.U8(d, p + (4 * c) + 2);
					int dy = (sbyte)BigEndian.U8(d, p + (4 * c) + 3);
					if (this.LoadLocated(strike, component, depth + 1) is { Coverage: { } part } g)
					{
						Blit(part, g.Width, g.Height, coverage, m.Width, m.Height, dx, dy);
					}
				}

				return m.ToGlyph(strike, m.Width, m.Height, coverage, null);
			}

			default:
			{
				int length = BigEndian.Offset32(d, p);
				if (!BigEndian.InRange(d, p + 4, length))
				{
					return null;
				}

				return this.DecodePng(location.Offset + p + 4, length) is { } png
					? m.ToGlyph(strike, png.Width, png.Height, null, png.Pixels)
					: null;
			}
		}
	}

	/// <summary>Finds the glyph data of <paramref name="glyph"/> in an <c>sbix</c> strike, following <c>dupe</c> references.</summary>
	private bool LocateSbix(BitmapStrike strike, int glyph, int depth, out int offset, out int length)
	{
		offset = length = 0;
		if ((uint)glyph >= (uint)this.glyphCount || depth > MaxDepth)
		{
			return false;
		}

		ReadOnlySpan<byte> table = this.Span(this.sbix);
		int o0 = BigEndian.Offset32(table, strike.Offset + 4 + (4 * glyph));
		int o1 = BigEndian.Offset32(table, strike.Offset + 4 + (4 * (glyph + 1)));
		long start = (long)strike.Offset + o0;
		long size = (long)o1 - o0;
		if (size < 8 || !BigEndian.InRange(table, start, size))
		{
			return false;
		}

		if (BigEndian.U32(table, (int)start + 4) == DupeType)
		{
			return size >= 10 && this.LocateSbix(strike, BigEndian.U16(table, (int)start + 8), depth + 1, out offset, out length);
		}

		offset = (int)start;
		length = (int)size;
		return true;
	}

	/// <summary>Decodes the graphic of <paramref name="glyph"/> in an <c>sbix</c> strike (PNG only).</summary>
	private BitmapGlyph? LoadSbix(BitmapStrike strike, int glyph)
	{
		if (!this.LocateSbix(strike, glyph, 0, out int offset, out int length))
		{
			return null;
		}

		ReadOnlySpan<byte> table = this.Span(this.sbix);
		int originX = BigEndian.I16(table, offset);
		int originY = BigEndian.I16(table, offset + 2);
		if (BigEndian.U32(table, offset + 4) != PngType || this.DecodePng(this.sbix.Offset + offset + 8, length - 8) is not { } png)
		{
			return null;
		}

		// The origin offsets place the lower left corner of the graphic relative to the glyph origin, in strike pixels;
		// sbix has no bitmap advances: the hmtx advance scaled to the strike.
		int advance = (int)MathF.Round(this.advanceWidth(glyph) * (float)strike.PixelsPerEmX / this.unitsPerEm);
		return new BitmapGlyph(strike, png.Width, png.Height, null, png.Pixels)
		{
			BearingX = originX,
			BearingY = originY + png.Height,
			Advance = advance,
			VerticalBearingX = originX,
			VerticalBearingY = originY,
			VerticalAdvance = strike.PixelsPerEmY,
		};
	}

	/// <summary>Decodes PNG data of the file to premultiplied ARGB pixels, or null.</summary>
	private (int Width, int Height, uint[] Pixels)? DecodePng(int offset, int length)
	{
		try
		{
			DecodedImage image = PngDecoder.Decode(new ReadOnlyMemory<byte>(this.file, offset, length));
			PixelBuffer buffer = image.Frames[0].Pixels;
			int w = buffer.Width, h = buffer.Height;
			if (w <= 0 || h <= 0 || w > MaxSide || h > MaxSide)
			{
				return null;
			}

			uint[] pixels = new uint[w * h];
			for (int y = 0; y < h; y++)
			{
				PixelConverter.ToPArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, pixels.AsSpan(y * w, w));
			}

			return (w, h, pixels);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException or InvalidOperationException or OverflowException)
		{
			return null;
		}
	}

	/// <summary>Draws a component bitmap into a composite (the larger coverage wins).</summary>
	private static void Blit(byte[] part, int width, int height, byte[] target, int targetWidth, int targetHeight, int dx, int dy)
	{
		for (int y = 0; y < height; y++)
		{
			int ty = y + dy;
			if ((uint)ty >= (uint)targetHeight)
			{
				continue;
			}

			for (int x = 0; x < width; x++)
			{
				int tx = x + dx;
				if ((uint)tx < (uint)targetWidth)
				{
					int i = (ty * targetWidth) + tx;
					target[i] = Math.Max(target[i], part[(y * width) + x]);
				}
			}
		}
	}

	private static GlyphMetrics ReadSmallMetrics(ReadOnlySpan<byte> d, int p)
	{
		// Small metrics serve both directions (the strike's flags say which one they were made for).
		int height = BigEndian.U8(d, p), width = BigEndian.U8(d, p + 1);
		int bx = (sbyte)BigEndian.U8(d, p + 2), by = (sbyte)BigEndian.U8(d, p + 3), advance = BigEndian.U8(d, p + 4);
		return new GlyphMetrics(width, height, bx, by, advance, bx, by, advance);
	}

	private static GlyphMetrics ReadBigMetrics(ReadOnlySpan<byte> d, int p)
		=> new(
			BigEndian.U8(d, p + 1),
			BigEndian.U8(d, p),
			(sbyte)BigEndian.U8(d, p + 2),
			(sbyte)BigEndian.U8(d, p + 3),
			BigEndian.U8(d, p + 4),
			(sbyte)BigEndian.U8(d, p + 5),
			(sbyte)BigEndian.U8(d, p + 6),
			BigEndian.U8(d, p + 7));

	private ReadOnlySpan<byte> Span(TableRecord table) => new(this.file, table.Offset, table.Length);

	/// <summary>Where the image data of a glyph lies and the metrics its index subtable gives (formats 2 and 5).</summary>
	private readonly record struct Location(int ImageFormat, int Offset, int Length, bool HasMetrics, GlyphMetrics Metrics);

	/// <summary>The big glyph metrics of a bitmap (small metrics fill both directions), in strike pixels.</summary>
	private readonly record struct GlyphMetrics(int Width, int Height, int BearingX, int BearingY, int Advance, int VerticalBearingX, int VerticalBearingY, int VerticalAdvance)
	{
		public BitmapGlyph ToGlyph(BitmapStrike strike, int width, int height, byte[]? coverage, uint[]? pixels)
			=> new(strike, width, height, coverage, pixels)
			{
				BearingX = this.BearingX,
				BearingY = this.BearingY,
				Advance = this.Advance,
				VerticalBearingX = this.VerticalBearingX,
				VerticalBearingY = this.VerticalBearingY,
				VerticalAdvance = this.VerticalAdvance,
			};
	}
}
