// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A thread-safe LRU cache of glyph outlines keyed by (face, glyph, size bucket, hinting mode), bounded by an
/// estimate of the memory the outlines hold.
/// </summary>
/// <remarks>
/// <para>
/// Caches of 1 MB and more are split into <see cref="ShardCount"/> shards by key hash, each with its own lock, LRU list
/// and share of the capacity, so threads drawing text at the same time rarely wait for each other. Outlines are
/// immutable and shared by all threads.
/// </para>
/// </remarks>
/// <remarks>
/// Outlines for sizes up to <see cref="MaxBucketedPixelSize"/> pixels per em are stored pre-scaled to their bucket
/// (size quantized to 1/<see cref="BucketsPerPixel"/> px, y down, origin on the baseline), and replaying them only
/// needs a translation. Larger sizes share one unscaled entry (bucket 0, font units, y up) that is scaled on replay.
/// Grid-fitted (hinted) outlines are stored per exact size and hinting mode (<see cref="GetGridFitted"/>).
/// </remarks>
internal sealed class GlyphOutlineCache
{
	/// <summary>Largest pixels-per-em size stored pre-scaled per bucket.</summary>
	public const float MaxBucketedPixelSize = 128F;

	/// <summary>
	/// Size buckets per pixel.
	/// </summary>
	public const int BucketsPerPixel = 4;

	/// <summary>The number of shards of a cache of 1 MB or more.</summary>
	public const int ShardCount = 16;

	/// <summary>The default of <see cref="IdleMilliseconds"/>: 60 seconds.</summary>
	public const int DefaultIdleMilliseconds = 60_000;

	private readonly Shard[] shards;
	private bool idleTrimmed;
	private long hits;
	private long misses;

	/// <summary>Initializes a new instance of the <see cref="GlyphOutlineCache"/> class.</summary>
	/// <remarks>Initializes a cache holding at most <paramref name="capacityBytes"/> bytes of outlines.</remarks>
	public GlyphOutlineCache(long capacityBytes = 32L * 1024 * 1024)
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

	/// <summary>Gets a process-wide shared cache (32 MB).</summary>
	public static GlyphOutlineCache Shared { get; } = CreateShared();

	/// <summary>
	/// Gets or sets how long an entry of the shared cache may stay unused before the idle timer drops it
	/// (<see cref="IdleTrimmer"/>): an idle process gives the outlines back. Tests change it.
	/// </summary>
	internal static int IdleMilliseconds { get; set; } = DefaultIdleMilliseconds;

	/// <summary>Gets the memory cap in bytes.</summary>
	public long CapacityBytes { get; }

	/// <summary>Gets the estimated bytes currently held.</summary>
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

	/// <summary>Gets the number of cached outlines.</summary>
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

	/// <summary>Gets the number of lookups that decoded the glyph.</summary>
	public long Misses => Interlocked.Read(ref this.misses);

	/// <summary>Returns the size bucket of <paramref name="pixelsPerEm"/> (0 means unscaled, font units).</summary>
	public static int GetSizeBucket(float pixelsPerEm)
		=> pixelsPerEm > 0 && pixelsPerEm <= MaxBucketedPixelSize ? Math.Max(1, (int)MathF.Round(pixelsPerEm * BucketsPerPixel)) : 0;

	/// <summary>Returns the unscaled outline of <paramref name="glyph"/> (font units, y up).</summary>
	public GlyphOutline GetUnscaled(OpenTypeFace face, int glyph) => this.Get(face, glyph, 0);

	/// <summary>
	/// Returns the grid-fitted outline of <paramref name="glyph"/> at exactly <paramref name="pixelsPerEm"/> for
	/// <paramref name="mode"/>: pixels, y down, origin on the baseline (no further scaling), with
	/// <see cref="GlyphOutline.HintedAdvance"/> set. Cached under the exact size and the mode, apart from the
	/// unhinted entries.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The pixels per em (positive, finite).</param>
	/// <param name="mode">The hinting mode (not <see cref="HintingMode.None"/>).</param>
	/// <returns>The outline.</returns>
	public GlyphOutline GetGridFitted(OpenTypeFace face, int glyph, float pixelsPerEm, HintingMode mode)
	{
		Arguments.ThrowIfNull(face);
		return this.Get(face, glyph, MathCompat.SingleToInt32Bits(pixelsPerEm), mode);
	}

	/// <summary>
	/// Returns the outline of <paramref name="glyph"/> for <paramref name="pixelsPerEm"/> together with the transform
	/// that maps it to a y-down space where the em is <paramref name="pixelsPerEm"/> and the origin is (0, 0).
	/// </summary>
	public GlyphOutline Get(OpenTypeFace face, int glyph, float pixelsPerEm, out Matrix3x2 toPixels)
	{
		Arguments.ThrowIfNull(face);
		int bucket = GetSizeBucket(pixelsPerEm);
		GlyphOutline outline = this.Get(face, glyph, bucket);
		toPixels = GetToPixels(face, pixelsPerEm);
		return outline;
	}

	/// <summary>
	/// Returns the transform that <see cref="Get(OpenTypeFace, int, float, out Matrix3x2)"/> returns with the outline
	/// for <paramref name="pixelsPerEm"/>, without looking the outline up.
	/// </summary>
	public static Matrix3x2 GetToPixels(OpenTypeFace face, float pixelsPerEm)
	{
		Arguments.ThrowIfNull(face);
		int bucket = GetSizeBucket(pixelsPerEm);
		if (bucket == 0)
		{
			return face.GetScaleTransform(pixelsPerEm, PointF.Empty);
		}

		float residual = pixelsPerEm / ((float)bucket / BucketsPerPixel);
		return Matrix3x2.CreateScale(residual);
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

	/// <summary>Removes every entry of <paramref name="face"/>.</summary>
	public void Remove(OpenTypeFace face)
	{
		Arguments.ThrowIfNull(face);
		foreach (Shard shard in this.shards)
		{
			lock (shard)
			{
				LinkedListNode<Entry>? node = shard.Lru.First;
				while (node is not null)
				{
					LinkedListNode<Entry>? next = node.Next;
					if (node.Value.Key.FaceId == face.Id)
					{
						shard.RemoveNode(node);
					}

					node = next;
				}
			}
		}
	}

	private GlyphOutline Get(OpenTypeFace face, int glyph, int bucket, HintingMode mode = HintingMode.None)
	{
		var key = new Key(face.Id, glyph, bucket, mode);
		Shard shard = this.shards.Length == 1 ? this.shards[0] : this.shards[(int)((uint)key.GetHashCode() % (uint)this.shards.Length)];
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
				return node.Value.Outline;
			}
		}

		Interlocked.Increment(ref this.misses);

		// Decode outside the lock: two threads may decode the same glyph, the second insert is dropped.
		GlyphOutline outline;
		if (mode != HintingMode.None)
		{
			outline = HintingFace.GetGridFittedOutline(face, glyph, MathCompat.Int32BitsToSingle(bucket), mode);
		}
		else
		{
			outline = face.GetGlyphOutline(glyph);
			if (bucket != 0 && !outline.IsEmpty)
			{
				outline = outline.Transform(face.GetScaleTransform((float)bucket / BucketsPerPixel, PointF.Empty));
			}
		}

		lock (shard)
		{
			if (shard.Map.TryGetValue(key, out LinkedListNode<Entry>? existing))
			{
				return existing.Value.Outline;
			}

			var entry = new LinkedListNode<Entry>(new Entry(key, outline) { Stamp = IdleTrimmer.Now });
			shard.Lru.AddFirst(entry);
			shard.Map[key] = entry;
			shard.SizeBytes += outline.EstimatedSize;
			while (shard.SizeBytes > shard.CapacityBytes && shard.Lru.Last is { } last && last != entry)
			{
				shard.RemoveNode(last);
			}
		}

		if (this.idleTrimmed)
		{
			IdleTrimmer.Arm();
		}

		return outline;
	}

	/// <summary>Creates the shared cache, dropped entry by entry when idle.</summary>
	private static GlyphOutlineCache CreateShared()
	{
		GlyphOutlineCache cache = new() { idleTrimmed = true };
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

	/// <summary>A cache key: unhinted entries by size bucket, grid-fitted ones by the bits of the exact size and the mode.</summary>
	private readonly record struct Key(long FaceId, int Glyph, int Bucket, HintingMode Mode);

	/// <summary>A cached outline and the time it was last used (<see cref="IdleTrimmer.CoarseNow"/>).</summary>
	private record struct Entry(Key Key, GlyphOutline Outline)
	{
		public long Stamp { get; set; }
	}

	/// <summary>One shard: a map, an LRU list and a share of the capacity, guarded by locking the shard itself.</summary>
	private sealed class Shard
	{
		public Shard(long capacityBytes) => this.CapacityBytes = capacityBytes;

		public long CapacityBytes { get; }

		public Dictionary<Key, LinkedListNode<Entry>> Map { get; } = new();

		public LinkedList<Entry> Lru { get; } = new();

		public long SizeBytes { get; set; }

		public void RemoveNode(LinkedListNode<Entry> node)
		{
			this.Lru.Remove(node);
			this.Map.Remove(node.Value.Key);
			this.SizeBytes -= node.Value.Outline.EstimatedSize;
		}
	}
}
