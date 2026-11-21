// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// The glyphs of one shaping run in logical order, with their positions. Grows within the limits of
/// <see cref="ShapingLimits"/>; reused by the per-thread shaper.
/// </summary>
internal sealed class GlyphBuffer
{
	private GlyphInfo[] info = new GlyphInfo[64];
	private GlyphPosition[] pos = new GlyphPosition[64];
	private int capacityLimit = int.MaxValue;
	private ushort nextLigatureId;

	/// <summary>Gets the number of glyphs.</summary>
	public int Count { get; private set; }

	/// <summary>Gets the glyph infos.</summary>
	public Span<GlyphInfo> Info => new(this.info, 0, this.Count);

	/// <summary>Gets the glyph positions.</summary>
	public Span<GlyphPosition> Positions => new(this.pos, 0, this.Count);

	/// <summary>Gets or sets a value indicating whether the run is right to left.</summary>
	public bool RightToLeft { get; set; }

	/// <summary>Gets a value indicating whether an insertion was refused because the run reached its growth limit.</summary>
	public bool Overflowed { get; private set; }

	/// <summary>Gets the info of glyph <paramref name="index"/>.</summary>
	public ref GlyphInfo this[int index] => ref this.info[index];

	/// <summary>Gets the position of glyph <paramref name="index"/>.</summary>
	public ref GlyphPosition PositionAt(int index) => ref this.pos[index];

	/// <summary>Clears the buffer for a run of <paramref name="length"/> characters.</summary>
	/// <param name="length">The number of characters of the run (sets the growth limit).</param>
	public void Clear(int length)
	{
		this.Count = 0;
		this.Overflowed = false;
		this.nextLigatureId = 0;
		this.capacityLimit = (int)Math.Min(int.MaxValue / 2, ((long)length * ShapingLimits.GrowthFactor) + ShapingLimits.GrowthMargin);
		this.Ensure(length);
	}

	/// <summary>Releases large arrays (after a long run) so the per-thread instance stays small.</summary>
	/// <param name="maxKept">The largest capacity kept.</param>
	public void Trim(int maxKept)
	{
		if (this.info.Length > maxKept)
		{
			this.info = new GlyphInfo[64];
			this.pos = new GlyphPosition[64];
			this.Count = 0;
		}
	}

	/// <summary>Appends a glyph.</summary>
	public void Add(in GlyphInfo glyph)
	{
		this.Ensure(this.Count + 1);
		this.info[this.Count] = glyph;
		this.pos[this.Count] = new GlyphPosition { AttachTo = -1, CursiveParent = -1 };
		this.Count++;
	}

	/// <summary>Returns a new ligature id (never 0).</summary>
	public ushort NewLigatureId()
	{
		this.nextLigatureId++;
		if (this.nextLigatureId == 0)
		{
			this.nextLigatureId = 1;
		}

		return this.nextLigatureId;
	}

	/// <summary>Inserts <paramref name="glyph"/> at <paramref name="index"/>; returns false when the run reached its growth limit.</summary>
	public bool Insert(int index, in GlyphInfo glyph)
	{
		if (this.Count >= this.capacityLimit)
		{
			this.Overflowed = true;
			return false;
		}

		this.Ensure(this.Count + 1);
		Array.Copy(this.info, index, this.info, index + 1, this.Count - index);
		Array.Copy(this.pos, index, this.pos, index + 1, this.Count - index);
		this.info[index] = glyph;
		this.pos[index] = new GlyphPosition { AttachTo = -1, CursiveParent = -1 };
		this.Count++;
		return true;
	}

	/// <summary>Removes glyph <paramref name="index"/>.</summary>
	public void RemoveAt(int index)
	{
		Array.Copy(this.info, index + 1, this.info, index, this.Count - index - 1);
		Array.Copy(this.pos, index + 1, this.pos, index, this.Count - index - 1);
		this.Count--;
	}

	/// <summary>Moves glyph <paramref name="from"/> to index <paramref name="to"/> (the glyphs between shift by one).</summary>
	public void Move(int from, int to)
	{
		if (from == to)
		{
			return;
		}

		GlyphInfo g = this.info[from];
		GlyphPosition p = this.pos[from];
		if (from < to)
		{
			Array.Copy(this.info, from + 1, this.info, from, to - from);
			Array.Copy(this.pos, from + 1, this.pos, from, to - from);
		}
		else
		{
			Array.Copy(this.info, to, this.info, to + 1, from - to);
			Array.Copy(this.pos, to, this.pos, to + 1, from - to);
		}

		this.info[to] = g;
		this.pos[to] = p;
	}

	/// <summary>Sets the cluster of glyphs [<paramref name="start"/>, <paramref name="end"/>) to their smallest cluster.</summary>
	public void MergeClusters(int start, int end)
	{
		if (end - start < 2)
		{
			return;
		}

		int min = int.MaxValue;
		for (int i = start; i < end; i++)
		{
			min = Math.Min(min, this.info[i].Cluster);
		}

		for (int i = start; i < end; i++)
		{
			this.info[i].Cluster = min;
		}
	}

	private void Ensure(int size)
	{
		if (this.info.Length < size)
		{
			int n = Math.Max(size, this.info.Length * 2);
			Array.Resize(ref this.info, n);
			Array.Resize(ref this.pos, n);
		}
	}
}
