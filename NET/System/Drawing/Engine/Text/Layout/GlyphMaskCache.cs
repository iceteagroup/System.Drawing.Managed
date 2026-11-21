// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// A thread-safe LRU cache of glyph coverage masks keyed by face, glyph, the glyph's linear device transformation
/// (size, scale, synthetic italic), synthetic bold, the sub-pixel position bucket and the rasterization mode, bounded
/// by the bytes the masks hold.
/// </summary>
/// <remarks>
/// <para>Same layout as <see cref="OpenType.GlyphOutlineCache"/>: <see cref="ShardCount"/> shards by key hash, each
/// with its own lock, LRU list and share of the byte cap. Lookups take the shard lock only to find and promote the
/// entry; masks are built outside the lock (two threads may build the same mask, the second insert is dropped).</para>
/// <para>Faces are keyed by their process-unique id, so the cache keeps no face alive; entries of a face that is no
/// longer used age out of the LRU.</para>
/// </remarks>
internal sealed class GlyphMaskCache
{
	/// <summary>The number of shards.</summary>
	public const int ShardCount = 16;

	/// <summary>The default of <see cref="IdleMilliseconds"/>: 60 seconds.</summary>
	public const int DefaultIdleMilliseconds = 60_000;

	/// <summary>
	/// Sub-pixel positions per pixel and axis: glyph origins are rounded to 1/<see cref="Subpixels"/> pixel (the golden
	/// corpus: 8 keeps every text case, 4 loses one, whole pixels lose ten).
	/// </summary>
	public const int Subpixels = 8;

	/// <summary>The largest mask side in pixels (larger glyphs are filled from their outlines).</summary>
	public const int MaxMaskSide = 256;

	private readonly Shard[] shards;
	private bool idleTrimmed;
	private long hits;
	private long misses;

	/// <summary>Initializes a new instance of the <see cref="GlyphMaskCache"/> class.</summary>
	/// <param name="capacityBytes">The most bytes the masks may hold.</param>
	public GlyphMaskCache(long capacityBytes = 8L * 1024 * 1024)
	{
		Arguments.ThrowIfNegativeOrZero(capacityBytes);
		this.CapacityBytes = capacityBytes;
		int count = capacityBytes >= 1 << 20 ? ShardCount : 1;
		this.shards = new Shard[count];
		for (int i = 0; i < count; i++)
		{
			this.shards[i] = new Shard(Math.Max(1, capacityBytes / count));
		}
	}

	/// <summary>Gets the process-wide cache (8 MB).</summary>
	public static GlyphMaskCache Shared { get; } = CreateShared();

	/// <summary>
	/// Gets or sets how long an entry of the shared cache may stay unused before the idle timer drops it
	/// (<see cref="IdleTrimmer"/>): an idle process gives the masks back. Tests change it.
	/// </summary>
	internal static int IdleMilliseconds { get; set; } = DefaultIdleMilliseconds;

	/// <summary>Gets the memory cap in bytes.</summary>
	public long CapacityBytes { get; }

	/// <summary>Gets the bytes the masks currently hold.</summary>
	public long SizeBytes
	{
		get
		{
			long total = 0;
			foreach (Shard shard in this.shards)
			{
				lock (shard)
				{
					total += shard.SizeBytes;
				}
			}

			return total;
		}
	}

	/// <summary>Gets the number of cached masks.</summary>
	public int Count
	{
		get
		{
			int total = 0;
			foreach (Shard shard in this.shards)
			{
				lock (shard)
				{
					total += shard.Map.Count;
				}
			}

			return total;
		}
	}

	/// <summary>Gets the number of lookups served from the cache.</summary>
	public long Hits => Interlocked.Read(ref this.hits);

	/// <summary>Gets the number of lookups that built the mask.</summary>
	public long Misses => Interlocked.Read(ref this.misses);

	/// <summary>Returns the cached mask of <paramref name="key"/>, or null.</summary>
	public GlyphMask? TryGet(in GlyphMaskKey key)
	{
		Shard shard = this.ShardOf(key);
		lock (shard)
		{
			if (shard.Map.TryGetValue(key, out LinkedListNode<Entry>? node))
			{
				if (shard.Lru.First != node)
				{
					shard.Lru.Remove(node);
					shard.Lru.AddFirst(node);
				}

				// The coarse clock (updated by each idle sweep) keeps a hit to a volatile read; never move a stamp back.
				Entry used = node.Value;
				used.Stamp = Math.Max(used.Stamp, IdleTrimmer.CoarseNow);
				node.Value = used;
				Interlocked.Increment(ref this.hits);
				return node.Value.Mask;
			}
		}

		Interlocked.Increment(ref this.misses);
		return null;
	}

	/// <summary>Adds a mask built for <paramref name="key"/>; returns the mask now cached for the key.</summary>
	public GlyphMask Add(in GlyphMaskKey key, GlyphMask mask)
	{
		Arguments.ThrowIfNull(mask);
		Shard shard = this.ShardOf(key);
		lock (shard)
		{
			if (shard.Map.TryGetValue(key, out LinkedListNode<Entry>? existing))
			{
				return existing.Value.Mask;
			}

			if (mask.EstimatedSize > shard.CapacityBytes)
			{
				return mask;
			}

			var entry = new LinkedListNode<Entry>(new Entry(key, mask) { Stamp = IdleTrimmer.Now });
			shard.Lru.AddFirst(entry);
			shard.Map[key] = entry;
			shard.SizeBytes += mask.EstimatedSize;
			while (shard.SizeBytes > shard.CapacityBytes && shard.Lru.Last is { } last && last != entry)
			{
				shard.RemoveNode(last);
			}
		}

		if (this.idleTrimmed)
		{
			IdleTrimmer.Arm();
		}

		return mask;
	}

	/// <summary>Removes every entry.</summary>
	public void Clear()
	{
		foreach (Shard shard in this.shards)
		{
			lock (shard)
			{
				shard.Map.Clear();
				shard.Lru.Clear();
				shard.SizeBytes = 0;
			}
		}
	}

	private Shard ShardOf(in GlyphMaskKey key)
		=> this.shards.Length == 1 ? this.shards[0] : this.shards[(int)((uint)key.GetHashCode() % (uint)this.shards.Length)];

	/// <summary>Creates the shared cache, dropped entry by entry when idle.</summary>
	private static GlyphMaskCache CreateShared()
	{
		GlyphMaskCache cache = new() { idleTrimmed = true };
		IdleTrimmer.Register(cache.SweepIdle);
		return cache;
	}

	/// <summary>
	/// The idle sweep: drops the entries not used for <see cref="IdleMilliseconds"/>, from the least recently used end
	/// of each shard. Returns whether entries remain.
	/// </summary>
	/// <param name="now">The current time of <see cref="IdleTrimmer.Clock"/>.</param>
	/// <returns>Whether the cache still holds entries.</returns>
	internal bool SweepIdle(long now)
	{
		bool held = false;
		foreach (Shard shard in this.shards)
		{
			lock (shard)
			{
				while (shard.Lru.Last is { } last && now - last.Value.Stamp >= IdleMilliseconds)
				{
					shard.RemoveNode(last);
				}

				held |= shard.Lru.Count > 0;
			}
		}

		return held;
	}

	/// <summary>A cached mask and the time it was last used (<see cref="IdleTrimmer.CoarseNow"/>).</summary>
	private record struct Entry(GlyphMaskKey Key, GlyphMask Mask)
	{
		public long Stamp { get; set; }
	}

	/// <summary>One shard: a map, an LRU list and a share of the capacity, guarded by locking the shard itself.</summary>
	private sealed class Shard
	{
		public Shard(long capacityBytes) => this.CapacityBytes = capacityBytes;

		public long CapacityBytes { get; }

		public Dictionary<GlyphMaskKey, LinkedListNode<Entry>> Map { get; } = new();

		public LinkedList<Entry> Lru { get; } = new();

		public long SizeBytes { get; set; }

		public void RemoveNode(LinkedListNode<Entry> node)
		{
			this.Lru.Remove(node);
			this.Map.Remove(node.Value.Key);
			this.SizeBytes -= node.Value.Mask.EstimatedSize;
		}
	}
}
