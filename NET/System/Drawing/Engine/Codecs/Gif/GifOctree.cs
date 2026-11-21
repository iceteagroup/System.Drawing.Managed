// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// Octree colour quantizer (Gervautz and Purgathofer, 1988): colours are inserted into an 8-level tree indexed by
/// the bits of R, G and B; whenever there are more leaves than allowed, the deepest inner node is folded into a leaf
/// holding the average of its children. Leaves become the palette.
/// </summary>
/// <remarks>
/// Nodes live in flat arrays (no per-node objects). Lookup walks the tree to the leaf of a colour; colours that do not
/// reach a leaf (possible after dithering) fall back to a nearest-colour search cached per 6-bit-per-channel bucket.
/// </remarks>
internal sealed class GifOctree
{
	private const int MaxDepth = 8;

	private readonly int maxLeaves;
	private readonly int[] reducibleHead = new int[MaxDepth];
	private int[] children = new int[8 * 64];
	private long[] sumR = new long[64];
	private long[] sumG = new long[64];
	private long[] sumB = new long[64];
	private long[] count = new long[64];
	private bool[] leaf = new bool[64];
	private int[] nextReducible = new int[64];
	private int[] paletteIndex = new int[64];
	private int nodeCount;
	private int leafCount;
	private int lastLeaf = -1;
	private int lastR;
	private int lastG;
	private int lastB;
	private uint[]? palette;
	private short[]? nearestCache;

	/// <summary>Initializes a new instance of the <see cref="GifOctree"/> class.</summary>
	/// <param name="maxLeaves">The largest number of colours to keep (1 to 256).</param>
	public GifOctree(int maxLeaves)
	{
		this.maxLeaves = MathCompat.Clamp(maxLeaves, 1, 256);
		this.reducibleHead.AsSpan().Fill(-1);
		this.NewNode(0);
	}

	/// <summary>Adds <paramref name="weight"/> pixels of a colour.</summary>
	public void Add(int r, int g, int b, long weight)
	{
		int node = 0;
		for (int level = 0; ; level++)
		{
			if (this.leaf[node])
			{
				break;
			}

			int child = ChildIndex(r, g, b, level);
			int next = this.children[(node * 8) + child];
			if (next == 0)
			{
				next = this.NewNode(level + 1);
				this.children[(node * 8) + child] = next;
			}

			node = next;
		}

		this.sumR[node] += r * weight;
		this.sumG[node] += g * weight;
		this.sumB[node] += b * weight;
		this.count[node] += weight;
		this.lastLeaf = node;
		this.lastR = r;
		this.lastG = g;
		this.lastB = b;

		while (this.leafCount > this.maxLeaves)
		{
			this.Reduce();
		}
	}

	/// <summary>Adds pixels to the colour added last (a cheap path for runs of one colour).</summary>
	public void AddToLast(long weight)
	{
		int node = this.lastLeaf;
		if (node < 0 || !this.leaf[node] || this.count[node] == 0)
		{
			throw new InvalidOperationException("No colour was added.");
		}

		// The leaf may have been folded into an ancestor since; lastLeaf follows it, so add the colour itself.
		this.sumR[node] += this.lastR * weight;
		this.sumG[node] += this.lastG * weight;
		this.sumB[node] += this.lastB * weight;
		this.count[node] += weight;
	}

	/// <summary>Assigns palette indices to the leaves and returns the palette (opaque ARGB).</summary>
	public uint[] BuildPalette()
	{
		var colors = new List<uint>(this.leafCount);
		for (int node = 0; node < this.nodeCount; node++)
		{
			if (this.leaf[node] && this.count[node] > 0 && this.IsLive(node))
			{
				long n = this.count[node];
				uint r = (uint)((this.sumR[node] + (n / 2)) / n);
				uint g = (uint)((this.sumG[node] + (n / 2)) / n);
				uint b = (uint)((this.sumB[node] + (n / 2)) / n);
				this.paletteIndex[node] = colors.Count;
				colors.Add(0xFF000000u | (r << 16) | (g << 8) | b);
			}
			else
			{
				this.paletteIndex[node] = -1;
			}
		}

		this.palette = colors.ToArray();
		this.nearestCache = null;
		return this.palette;
	}

	/// <summary>Returns the palette index for a colour (call <see cref="BuildPalette"/> first).</summary>
	public int IndexOf(int r, int g, int b)
	{
		uint[] palette = this.palette ?? throw new InvalidOperationException("BuildPalette was not called.");
		int node = 0;
		for (int level = 0; level < MaxDepth && !this.leaf[node]; level++)
		{
			int next = this.children[(node * 8) + ChildIndex(r, g, b, level)];
			if (next == 0)
			{
				node = -1;
				break;
			}

			node = next;
		}

		if (node >= 0 && this.leaf[node] && this.paletteIndex[node] >= 0)
		{
			return this.paletteIndex[node];
		}

		return this.Nearest(palette, r, g, b);
	}

	private int Nearest(uint[] palette, int r, int g, int b)
	{
		if (palette.Length == 0)
		{
			return 0;
		}

		short[] cache = this.nearestCache ??= CreateCache();
		int key = ((r >> 2) << 12) | ((g >> 2) << 6) | (b >> 2);
		int cached = cache[key];
		if (cached >= 0)
		{
			return cached;
		}

		// Search from the bucket centre so the cached answer does not depend on which colour came first.
		int cr = ((r >> 2) << 2) + 2;
		int cg = ((g >> 2) << 2) + 2;
		int cb = ((b >> 2) << 2) + 2;
		int best = 0;
		int bestDistance = int.MaxValue;
		for (int i = 0; i < palette.Length; i++)
		{
			uint c = palette[i];
			int dr = cr - (int)((c >> 16) & 0xFF);
			int dg = cg - (int)((c >> 8) & 0xFF);
			int db = cb - (int)(c & 0xFF);
			int d = (dr * dr) + (dg * dg) + (db * db);
			if (d < bestDistance)
			{
				bestDistance = d;
				best = i;
			}
		}

		cache[key] = (short)best;
		return best;
	}

	private static short[] CreateCache()
	{
		short[] cache = new short[1 << 18];
		cache.AsSpan().Fill(-1);
		return cache;
	}

	private static int ChildIndex(int r, int g, int b, int level)
	{
		int shift = 7 - level;
		return (((r >> shift) & 1) << 2) | (((g >> shift) & 1) << 1) | ((b >> shift) & 1);
	}

	/// <summary>Gets whether a node is still reachable (children of reduced nodes are detached).</summary>
	private bool IsLive(int node) => this.count[node] >= 0;

	private int NewNode(int level)
	{
		if (this.nodeCount == this.leaf.Length)
		{
			int size = this.leaf.Length * 2;
			Array.Resize(ref this.children, size * 8);
			Array.Resize(ref this.sumR, size);
			Array.Resize(ref this.sumG, size);
			Array.Resize(ref this.sumB, size);
			Array.Resize(ref this.count, size);
			Array.Resize(ref this.leaf, size);
			Array.Resize(ref this.nextReducible, size);
			Array.Resize(ref this.paletteIndex, size);
		}

		int node = this.nodeCount++;
		if (level >= MaxDepth)
		{
			this.leaf[node] = true;
			this.leafCount++;
		}
		else
		{
			this.nextReducible[node] = this.reducibleHead[level];
			this.reducibleHead[level] = node;
		}

		return node;
	}

	/// <summary>Folds the most recently created inner node of the deepest level into a leaf.</summary>
	private void Reduce()
	{
		int level = MaxDepth - 1;
		while (level > 0 && this.reducibleHead[level] < 0)
		{
			level--;
		}

		int node = this.reducibleHead[level];
		if (node < 0)
		{
			return;
		}

		this.reducibleHead[level] = this.nextReducible[node];
		int removed = 0;
		for (int i = 0; i < 8; i++)
		{
			int child = this.children[(node * 8) + i];
			if (child != 0)
			{
				this.sumR[node] += this.sumR[child];
				this.sumG[node] += this.sumG[child];
				this.sumB[node] += this.sumB[child];
				this.count[node] += this.count[child];
				this.count[child] = -1; // detached
				this.leaf[child] = false;
				this.children[(node * 8) + i] = 0;
				if (this.lastLeaf == child)
				{
					this.lastLeaf = node;
				}

				removed++;
			}
		}

		this.leaf[node] = true;
		this.leafCount += 1 - removed;
	}
}
