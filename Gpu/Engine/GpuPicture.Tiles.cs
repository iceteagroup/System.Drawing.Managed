// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>
/// Collects the short rows of a shape in tiles of coverage. The outlines of a page of text have tens of thousands of
/// them, a few pixels each, and a rectangle costs a GPU as much as many pixels.
/// </summary>
internal sealed unsafe partial class GpuPicture
{
	private const int TileShift = 4;
	private const int TileSize = 1 << TileShift;
	private const int TileBytes = TileSize * TileSize;

	// The tiles of the shape, and for every tile of the picture the offset of its coverage plus one, or 0.
	private readonly GpuList<int> tiles = new();
	private int[]? tileOffsets;
	private int tilesPitch;

	// Whether the short rows of the shape go to tiles.
	private bool tiled;

	// The pixels of these rows.
	private long tilePixels;

	/// <summary>Adds a row no longer than a tile.</summary>
	private void AddToTiles(int x, int y, ReadOnlySpan<byte> coverage)
	{
		this.tilePixels += coverage.Length;
		int inside = x & (TileSize - 1), left = Math.Min(coverage.Length, TileSize - inside);
		int row = (y & (TileSize - 1)) << TileShift, cell = ((y >> TileShift) * this.tilesPitch) + (x >> TileShift);
		Copy(coverage.Slice(0, left), this.TileRow(cell, row, inside));
		if (left < coverage.Length)
		{
			Copy(coverage.Slice(left), this.TileRow(cell + 1, row, 0));
		}

		// These are few: a loop takes less time than a call.
		static void Copy(ReadOnlySpan<byte> from, Span<byte> to)
		{
			to = to.Slice(0, from.Length);
			for (int i = 0; i < from.Length; i++)
			{
				to[i] = from[i];
			}
		}
	}

	private void AddToTiles(int x, int y, int width, byte coverage)
	{
		Span<byte> row = stackalloc byte[TileSize];
		row.Fill(coverage);
		this.AddToTiles(x, y, row.Slice(0, width));
	}

	private Span<byte> TileRow(int cell, int row, int inside)
	{
		GpuList<byte> data = this.recording.Data;
		int offset = this.tileOffsets![cell] - 1;
		if (offset < 0)
		{
			offset = data.Extend(TileBytes);
			data.Items.AsSpan(offset, TileBytes).Clear();
			this.tileOffsets[cell] = offset + 1;
			this.tiles.Add(cell);
		}

		return data.Items.AsSpan(offset + row + inside, TileSize - inside);
	}

	private void BeginTiles()
	{
		this.tiled = this.paint is null;
		this.tilePixels = 0;
		for (int i = 0; i < this.tiles.Count; i++)
		{
			// The shape before was not completed.
			this.tileOffsets![this.tiles.Items[i]] = 0;
		}

		this.tiles.Count = 0;
		if (this.tileOffsets is null)
		{
			this.tilesPitch = ((this.whole.Width - 1) >> TileShift) + 1;
			this.tileOffsets = new int[this.tilesPitch * (((this.whole.Height - 1) >> TileShift) + 1)];
		}
	}

	/// <summary>Adds the tiles to the rectangles of the shape.</summary>
	private void EndTiles()
	{
		byte[] data = this.recording.Data.Items;
		for (int i = 0; i < this.tiles.Count; i++)
		{
			int cell = this.tiles.Items[i], offset = this.tileOffsets![cell] - 1;
			this.tileOffsets[cell] = 0;
			int x = (cell % this.tilesPitch) << TileShift, y = (cell / this.tilesPitch) << TileShift;
			int width = Math.Min(TileSize, this.whole.Width - x), height = Math.Min(TileSize, this.whole.Height - y);
			if (width < TileSize)
			{
				// The rows of a coverage follow each other.
				for (int row = 1; row < height; row++)
				{
					Array.Copy(data, offset + (row * TileSize), data, offset + (row * width), width);
				}
			}

			this.tilePixels -= width * height;
			this.recording.Instances.Add(new GpuInstance(x, y, width, height, 0, (uint)offset));
		}

		this.tiles.Count = 0;
	}
}
