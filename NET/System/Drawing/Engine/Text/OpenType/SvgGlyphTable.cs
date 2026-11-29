// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The glyphs of an OpenType <c>SVG</c> table: SVG documents (plain or gzip-compressed), each for a range of glyphs,
/// glyph N being the element with id <c>glyphN</c>. A glyph is drawn by rendering its element with SDM's SVG renderer
/// (<see cref="ISvgGlyphRenderer"/>), into an image trimmed to what it draws.
/// </summary>
/// <remarks>
/// <para>
/// Written from the OpenType specification (SVG table): the glyph's user space is the font's design space with the y
/// axis down, its origin at the glyph origin on the baseline, one user unit per font unit; a <c>viewBox</c> on the
/// root element scales it to the em (as FreeType's reference hooks do). Only the glyph's element is rendered, with
/// the definitions of its document; the root element's width, height and viewport mapping are not used.
/// </para>
/// <para>
/// Documents are prepared on first use and kept (a large document is not parsed whole: see SvgGlyphRenderer); they are
/// loaded with the safe defaults (no external resources). A document that cannot be read draws nothing (the glyph falls
/// back to its outline).
/// </para>
/// </remarks>
internal sealed class SvgGlyphTable
{
	private readonly ReadOnlyMemory<byte> data;
	private readonly int[] starts;
	private readonly int[] ends;
	private readonly int[] offsets;
	private readonly int[] lengths;
	private readonly Lazy<object?>[] documents;

	private SvgGlyphTable(ReadOnlyMemory<byte> data, int[] starts, int[] ends, int[] offsets, int[] lengths)
	{
		this.data = data;
		this.starts = starts;
		this.ends = ends;
		this.offsets = offsets;
		this.lengths = lengths;
		this.documents = new Lazy<object?>[starts.Length];
		for (int i = 0; i < starts.Length; i++)
		{
			int index = i;
			this.documents[i] = new Lazy<object?>(() => this.Load(index), LazyThreadSafetyMode.ExecutionAndPublication);
		}
	}

	/// <summary>
	/// Gets or sets the renderer of the SVG documents (SDM's SVG renderer, registered by System.Drawing.Managed); without
	/// one, SVG glyphs are drawn from their outlines.
	/// </summary>
	internal static ISvgGlyphRenderer? Renderer { get; set; }

	/// <summary>Gets the number of documents.</summary>
	public int Count => this.starts.Length;

	/// <summary>Reads an SVG table, or returns null when it has no documents or is malformed.</summary>
	/// <param name="svg">The table.</param>
	/// <param name="glyphCount">The number of glyphs of the face.</param>
	/// <returns>The table, or null.</returns>
	public static SvgGlyphTable? Create(ReadOnlyMemory<byte> svg, int glyphCount)
	{
		ReadOnlySpan<byte> d = svg.Span;
		if (d.Length < 10 || BigEndian.U16(d, 0) != 0)
		{
			return null;
		}

		long list = BigEndian.U32(d, 2);
		if (list + 2 > d.Length)
		{
			return null;
		}

		int count = Math.Min(BigEndian.U16(d, (int)list), (int)((d.Length - list - 2) / 12));
		var starts = new List<int>(count);
		var ends = new List<int>(count);
		var offsets = new List<int>(count);
		var lengths = new List<int>(count);
		for (int i = 0; i < count; i++)
		{
			int r = (int)list + 2 + (12 * i);
			int start = BigEndian.U16(d, r), end = BigEndian.U16(d, r + 2);
			long offset = list + BigEndian.U32(d, r + 4), length = BigEndian.U32(d, r + 8);
			if (start <= end && start < glyphCount && length > 0 && offset + length <= d.Length && (starts.Count == 0 || start > ends[^1]))
			{
				starts.Add(start);
				ends.Add(end);
				offsets.Add((int)offset);
				lengths.Add((int)length);
			}
		}

		return starts.Count == 0 ? null : new SvgGlyphTable(svg, starts.ToArray(), ends.ToArray(), offsets.ToArray(), lengths.ToArray());
	}

	/// <summary>Returns whether a document has <paramref name="glyph"/> in its range (and a renderer is registered).</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when one has.</returns>
	public bool Contains(int glyph) => Renderer is not null && this.Find(glyph) >= 0;

	/// <summary>Returns whether the document of <paramref name="glyph"/> takes the text color (<c>currentColor</c>, <c>context-fill</c>).</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when its image may depend on the text color.</returns>
	public bool UsesForeground(int glyph)
	{
		int i = this.Find(glyph);
		return i >= 0 && Renderer is { } renderer && this.documents[i].Value is { } document && renderer.UsesForeground(document, glyph);
	}

	/// <summary>
	/// Draws <paramref name="glyph"/> at <paramref name="pixelsPerEm"/>, or returns null when no renderer is registered
	/// or its document has no element for it, cannot be parsed or draws nothing.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size.</param>
	/// <param name="foreground">The straight ARGB text color (currentColor).</param>
	/// <param name="maxSide">The largest width or height of the image: a larger glyph is drawn smaller.</param>
	/// <returns>The image and its placement, or null.</returns>
	public BitmapGlyph? Render(OpenTypeFace face, int glyph, float pixelsPerEm, uint foreground, int maxSide)
	{
		int i = this.Find(glyph);
		if (i < 0 || !(pixelsPerEm > 0) || !MathCompat.IsFinite(pixelsPerEm) || Renderer is not { } renderer || this.documents[i].Value is not { } document)
		{
			return null;
		}

		// The area drawn, in font units (y down, origin at the glyph origin): the advance and the em, with a margin, as
		// glyphs may overhang. The image is trimmed to what was drawn.
		float upem = face.UnitsPerEm;
		float advance = Math.Max(face.GetAdvanceWidth(glyph), upem);
		RectangleF area = RectangleF.FromLTRB(-upem * 0.5F, -upem * 1.5F, advance + (upem * 0.5F), upem * 0.75F);
		float scale = pixelsPerEm / upem;
		float largest = Math.Max(area.Width, area.Height) * scale;
		float drawn = scale;
		if (largest > maxSide * 2)
		{
			// The trimmed image of a large glyph must fit maxSide: draw smaller.
			drawn = scale * maxSide * 2 / largest;
		}

		int left = (int)MathF.Floor(area.Left * drawn), top = (int)MathF.Floor(area.Top * drawn);
		int width = (int)MathF.Ceiling(area.Right * drawn) - left, height = (int)MathF.Ceiling(area.Bottom * drawn) - top;
		if (width <= 0 || height <= 0)
		{
			return null;
		}

		uint[] pixels = new uint[width * height];
		if (!renderer.Render(document, glyph, upem, drawn, -left, -top, foreground | 0xFF000000u, pixels, width, height))
		{
			return null;
		}

		// Trimmed to the drawn pixels.
		int minX = width, minY = height, maxX = -1, maxY = -1;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				if (pixels[(y * width) + x] != 0)
				{
					minX = Math.Min(minX, x);
					maxX = Math.Max(maxX, x);
					minY = Math.Min(minY, y);
					maxY = Math.Max(maxY, y);
				}
			}
		}

		if (maxX < 0)
		{
			return null;
		}

		int w = maxX - minX + 1, h = maxY - minY + 1;
		if (w > maxSide || h > maxSide)
		{
			return null;
		}

		uint[] trimmed = new uint[w * h];
		for (int y = 0; y < h; y++)
		{
			Array.Copy(pixels, ((minY + y) * width) + minX, trimmed, y * w, w);
		}

		float size = drawn * upem;
		var strike = new BitmapStrike(BitmapStrikeSource.Painted, 0, Math.Max(1, (int)MathF.Round(size)), Math.Max(1, (int)MathF.Round(size)), 32, 0);
		return new BitmapGlyph(strike, w, h, null, trimmed)
		{
			BearingX = left + minX,
			BearingY = -(top + minY),
			Advance = (int)MathF.Round(face.GetAdvanceWidth(glyph) * drawn),
			PixelsPerEmX = size,
			PixelsPerEmY = size,
		};
	}

	private int Find(int glyph)
	{
		int lo = 0, hi = this.starts.Length - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			if (glyph < this.starts[mid])
			{
				hi = mid - 1;
			}
			else if (glyph > this.ends[mid])
			{
				lo = mid + 1;
			}
			else
			{
				return mid;
			}
		}

		return -1;
	}

	private object? Load(int index)
	{
		if (Renderer is not { } renderer)
		{
			return null;
		}

		try
		{
			return renderer.Load(this.data.Slice(this.offsets[index], this.lengths[index]));
		}
		catch (Exception ex) when (ex is FormatException or InvalidDataException or NotSupportedException or OverflowException or ArgumentException or EndOfStreamException or IOException)
		{
			return null;
		}
	}
}
