// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>
/// Packs the small rectangles of a shape into tiles of coverage. The outlines of a page of text have tens of thousands
/// of them, a few pixels each, and a rectangle costs a GPU as much as many pixels.
/// </summary>
internal sealed unsafe partial class GpuPicture
{
	/// <summary>The rectangles from which a shape is worth the search.</summary>
	private const int MinPacked = 64;

	/// <summary>The pixels up to which a rectangle is small.</summary>
	private const int SmallPixels = 64;

	/// <summary>The small rectangles that are worth a tile.</summary>
	private const int TileParts = 6;

	/// <summary>The tiles per rectangle that are looked at: a line across the picture touches few of them.</summary>
	private const int MaxCells = 16;

	private const int TileShift = 4;
	private const int TileSize = 1 << TileShift;
	private const int TileBytes = TileSize * TileSize;

	// For every tile of the shape: the small rectangles that begin in it, then the offset of its coverage or -1.
	private int[] tiles = Array.Empty<int>();

	/// <summary>Replaces small rectangles of the last shape, which do not overlap, by tiles.</summary>
	/// <param name="count">The instances of the shape.</param>
	/// <param name="bounds">What they cover.</param>
	/// <returns>The instances that are left.</returns>
	private int PackTiles(int count, Rectangle bounds)
	{
		int pitch = ((bounds.Width - 1) >> TileShift) + 1, cells = pitch * (((bounds.Height - 1) >> TileShift) + 1);
		if (cells > count * MaxCells)
		{
			return count;
		}

		if (this.tiles.Length < cells)
		{
			this.tiles = new int[cells];
		}

		GpuList<GpuInstance> all = this.recording.Instances;
		Span<GpuInstance> shapes = all.Items.AsSpan(this.first, count);
		Span<int> grid = this.tiles.AsSpan(0, cells);
		grid.Clear();
		foreach (ref readonly GpuInstance one in shapes)
		{
			if (IsSmall(one))
			{
				// By its first pixel: it may touch another tile.
				int x = (int)(one.Position & 0xFFFF) - bounds.X, y = (int)(one.Position >> 16) - bounds.Y;
				grid[((y >> TileShift) * pitch) + (x >> TileShift)]++;
			}
		}

		int used = 0;
		foreach (ref int cell in grid)
		{
			cell = cell < TileParts ? -1 : used++ * TileBytes;
		}

		if (used == 0)
		{
			return count;
		}

		GpuList<byte> data = this.recording.Data;
		int start = data.Extend(used * TileBytes), left = 0;
		byte[] bytes = data.Items;
		Array.Clear(bytes, start, used * TileBytes);
		for (int i = 0; i < count; i++)
		{
			GpuInstance one = shapes[i];
			if (!IsSmall(one) || !Pack(one, bounds, grid, pitch, bytes, start))
			{
				shapes[left++] = one;
			}
		}

		all.Count = this.first + left;
		for (int cell = 0; cell < cells; cell++)
		{
			if (this.tiles[cell] >= 0)
			{
				int x = (cell % pitch) << TileShift, y = (cell / pitch) << TileShift;
				int width = Math.Min(TileSize, bounds.Width - x), height = Math.Min(TileSize, bounds.Height - y);
				int offset = start + this.tiles[cell];
				if (width < TileSize)
				{
					// The rows of a coverage follow each other.
					for (int row = 1; row < height; row++)
					{
						Array.Copy(bytes, offset + (row * TileSize), bytes, offset + (row * width), width);
					}
				}

				all.Add(new GpuInstance(bounds.X + x, bounds.Y + y, width, height, 0, (uint)offset));
			}
		}

		return all.Count - this.first;
	}

	private static bool IsSmall(in GpuInstance one)
	{
		uint width = one.Size & 0xFFFF, height = one.Size >> 16;
		return width <= TileSize && height <= TileSize && width * height <= SmallPixels
			&& ((one.Coverage & GpuInstance.Constant) == 0 || (one.Coverage & (GpuInstance.Shape | GpuInstance.Corners)) == GpuInstance.Constant);
	}

	/// <summary>Writes a small rectangle into its tiles, when it has all of them.</summary>
	private static bool Pack(in GpuInstance one, Rectangle bounds, ReadOnlySpan<int> grid, int pitch, byte[] bytes, int start)
	{
		int width = (int)(one.Size & 0xFFFF), height = (int)(one.Size >> 16);
		int x = (int)(one.Position & 0xFFFF) - bounds.X, y = (int)(one.Position >> 16) - bounds.Y;
		int x0 = x >> TileShift, x1 = (x + width - 1) >> TileShift, y0 = (y >> TileShift) * pitch, y1 = ((y + height - 1) >> TileShift) * pitch;
		if ((grid[y0 + x0] | grid[y0 + x1] | grid[y1 + x0] | grid[y1 + x1]) < 0)
		{
			return false;
		}

		// The pixels in the left one of two tiles. They are few: a loop is faster than a call.
		int split = x0 == x1 ? width : (x1 << TileShift) - x;
		bool constant = (one.Coverage & GpuInstance.Constant) != 0;
		int from = constant ? 0 : (int)one.Coverage;
		for (int row = y; row < y + height; row++)
		{
			int cells = (row >> TileShift) * pitch, line = start + ((row & (TileSize - 1)) << TileShift);
			int a = grid[cells + x0] + line + (x & (TileSize - 1)), b = grid[cells + x1] + line - split;
			if (constant)
			{
				for (int i = 0; i < width; i++)
				{
					bytes[(i < split ? a : b) + i] = (byte)one.Coverage;
				}
			}
			else
			{
				for (int i = 0; i < width; i++)
				{
					bytes[(i < split ? a : b) + i] = bytes[from++];
				}
			}
		}

		return true;
	}
}
