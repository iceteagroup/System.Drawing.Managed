// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// A thread-safe cache of glyph coverage masks keyed by face, glyph, the glyph's linear device transformation (size,
/// scale, synthetic italic), synthetic bold, the sub-pixel position bucket and the rasterization mode, bounded by the
/// bytes the masks hold. Masks that are used survive eviction (second chance); the others are evicted in the order
/// they were added.
/// </summary>
/// <remarks>
/// <para>Masks are grouped in strikes (<see cref="GlyphStrikeKey"/>: one face at one size, transformation, bold, mode
/// and hinting), like the glyph caches of browser engines. Text looks its strike up once per run of glyphs
/// (<see cref="GetStrike"/>) and then every glyph by an integer (<see cref="GlyphStrikeKey.GlyphKey"/>).</para>
/// <para>A strike is an open-addressing table of mask references, read without a lock, and a cached mask is its own
/// cache entry (its key, reference flag and clock links are fields of <see cref="GlyphMask"/>): a hit reads one slot
/// and the mask, which is what drawing the glyph reads next anyway. Text drawn in many sizes and sub-pixel positions
/// touches thousands of masks per frame, and the dependent loads of a deeper structure (bucket, node, entry, mask)
/// would each wait for memory. Writers (adding, evicting) take the lock of the strike's shard; a reader that races
/// with a writer either finds the mask, or misses and builds it again, and <see cref="Add(Strike, int, GlyphMask)"/>
/// then returns the cached one.</para>
/// <para>Eviction is the CLOCK algorithm: a hand walks a circular list of each shard's masks, clears reference flags
/// and evicts the first mask that was not used since the hand last passed it. Masks are built outside the lock (two
/// threads may build the same mask, the second insert is dropped).</para>
/// <para>Faces are keyed by their process-unique id, so the cache keeps no face alive; masks of a face that is no
/// longer used age out.</para>
/// <para>The byte cap is a bound, not an allocation: <see cref="DefaultCapacityBytes"/> leaves room for text drawn in
/// many sizes at many sub-pixel positions (zooming, animations, dashboards) and costs nothing for an application that
/// uses less. The <see cref="AppContext"/> data value <c>System.Drawing.Managed.GlyphMaskCacheBytes</c> changes it.
/// Idle masks are released by the idle sweep either way.</para>
/// </remarks>
internal sealed class GlyphMaskCache
{
	/// <summary>The number of shards.</summary>
	public const int ShardCount = 16;

	/// <summary>The default of <see cref="IdleMilliseconds"/>: 60 seconds.</summary>
	public const int DefaultIdleMilliseconds = 60_000;

	/// <summary>The default byte cap of <see cref="Shared"/>: 32 MB.</summary>
	public const long DefaultCapacityBytes = 32L << 20;

	/// <summary>The name of the <see cref="AppContext"/> data value that sets the byte cap of <see cref="Shared"/>.</summary>
	public const string CapacitySwitch = "System.Drawing.Managed.GlyphMaskCacheBytes";

	/// <summary>
	/// Sub-pixel positions per pixel and axis: glyph origins are rounded to 1/<see cref="Subpixels"/> pixel (the golden
	/// corpus: 8 keeps every text case, 4 loses one, whole pixels lose ten).
	/// </summary>
	public const int Subpixels = 8;

	/// <summary>The largest mask side in pixels (larger glyphs are filled from their outlines).</summary>
	public const int MaxMaskSide = 256;

	private readonly Shard[] shards;

	// Statistics per thread: a shared counter written on every glyph would make every thread that draws text contend
	// for one cache line.
	private readonly ThreadLocal<Counters> counters = new(static () => new Counters(), trackAllValues: true);

	private bool idleTrimmed;

	/// <summary>The bytes of all shards (the cap is global, so a busy strike is not limited to one shard's share).</summary>
	private long sizeBytes;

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
			this.shards[i] = new Shard(this);
		}
	}

	/// <summary>Gets the process-wide cache (<see cref="DefaultCapacityBytes"/>, or <see cref="CapacitySwitch"/>).</summary>
	public static GlyphMaskCache Shared { get; } = CreateShared();

	/// <summary>
	/// Gets or sets how long a mask of the shared cache may stay unused before the idle sweep drops it
	/// (<see cref="IdleTrimmer"/>): an idle process gives the masks back. Tests change it.
	/// </summary>
	internal static int IdleMilliseconds { get; set; } = DefaultIdleMilliseconds;

	/// <summary>Gets the memory cap in bytes.</summary>
	public long CapacityBytes { get; }

	/// <summary>Gets the bytes the masks currently hold.</summary>
	public long SizeBytes => Interlocked.Read(ref this.sizeBytes);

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
					total += shard.Count;
				}
			}

			return total;
		}
	}

	/// <summary>Gets the number of lookups served from the cache.</summary>
	public long Hits => this.counters.Values.Sum(static c => Volatile.Read(ref c.Hits));

	/// <summary>Gets the number of lookups that built the mask.</summary>
	public long Misses => this.counters.Values.Sum(static c => Volatile.Read(ref c.Misses));

	/// <summary>Returns the cached mask of <paramref name="key"/>, or null.</summary>
	public GlyphMask? TryGet(in GlyphMaskKey key)
	{
		GlyphMask? mask = this.TryGet(this.GetStrike(key.Strike), key.GlyphInStrike);
		this.Record(mask is null ? 0 : 1, mask is null ? 1 : 0);
		return mask;
	}

	/// <summary>Adds a mask built for <paramref name="key"/>; returns the mask now cached for the key.</summary>
	public GlyphMask Add(in GlyphMaskKey key, GlyphMask mask) => this.Add(this.GetStrike(key.Strike), key.GlyphInStrike, mask);

	/// <summary>Returns the strike of <paramref name="key"/> (created when missing), to look its glyphs up by integer.</summary>
	public Strike GetStrike(in GlyphStrikeKey key)
	{
		Shard shard = this.shards.Length == 1 ? this.shards[0] : this.shards[(int)((uint)key.GetHashCode() % (uint)this.shards.Length)];
		lock (shard)
		{
			return shard.GetOrAddStrike(key);
		}
	}

	/// <summary>Returns the cached mask of glyph key <paramref name="glyph"/> (<see cref="GlyphStrikeKey.GlyphKey"/>) in a strike, or null.</summary>
	/// <remarks>
	/// Lock-free (see the remarks of the class); marking the mask used is a plain write. Not counted in
	/// <see cref="Hits"/> and <see cref="Misses"/>: the caller counts and calls <see cref="Record"/>.
	/// </remarks>
	public GlyphMask? TryGet(Strike strike, int glyph) => this.TryGet(strike, glyph, IdleTrimmer.CoarseNow);

	/// <summary><see cref="TryGet(Strike, int)"/> at a time the caller read from <see cref="IdleTrimmer.CoarseNow"/> (once for a run of glyphs).</summary>
	public GlyphMask? TryGet(Strike strike, int glyph, long now)
	{
		if (strike.Removed)
		{
			strike = this.GetStrike(strike.Key);
		}

		GlyphMask? mask = strike.Find(glyph);
		if (mask is not null)
		{
			// Second chance for the clock; the stamp is written only when it moves forward.
			if (!mask.CacheReferenced)
			{
				mask.CacheReferenced = true;
			}

			if (now > mask.CacheStamp)
			{
				mask.CacheStamp = now;
			}
		}

		return mask;
	}

	/// <summary>
	/// Adds lookup statistics counted by the caller (text counts its hits and misses per run and records them once,
	/// so the per-glyph lookup stays free of any shared or thread-local write).
	/// </summary>
	public void Record(int hits, int misses)
	{
		Counters c = this.counters.Value!;
		c.Hits += hits;
		c.Misses += misses;
	}

	/// <summary>Adds a mask built for glyph key <paramref name="glyph"/> of a strike; returns the mask now cached for it.</summary>
	public GlyphMask Add(Strike strike, int glyph, GlyphMask mask)
	{
		Arguments.ThrowIfNull(mask);
		Shard shard = strike.Shard;
		lock (shard)
		{
			if (strike.Removed)
			{
				strike = shard.GetOrAddStrike(strike.Key);
			}

			if (strike.Find(glyph) is { } existing)
			{
				return existing;
			}

			if (mask.EstimatedSize > this.CapacityBytes / this.shards.Length)
			{
				return mask;
			}

			// A mask is its own cache entry: one that is or was cached (or the shared empty mask) is cached as a copy.
			if (mask.CacheKey != -1 || ReferenceEquals(mask, GlyphMask.Empty))
			{
				mask = mask.CloneForCache();
			}

			mask.CacheKey = glyph;
			mask.CacheStamp = IdleTrimmer.Now;
			shard.Insert(strike, mask);

			// Over the cap, this shard evicts from its own masks (the ones it can touch under its lock).
			while (Interlocked.Read(ref this.sizeBytes) > this.CapacityBytes && shard.EvictOne(mask))
			{
			}
		}

		if (this.idleTrimmed)
		{
			IdleTrimmer.Touch();
		}

		return mask;
	}

	/// <summary>Removes every mask.</summary>
	public void Clear()
	{
		foreach (Shard shard in this.shards)
		{
			lock (shard)
			{
				shard.Clear();
			}
		}
	}

	/// <summary>
	/// The idle sweep: drops the masks not used for <see cref="IdleMilliseconds"/>. Returns whether masks remain.
	/// </summary>
	/// <param name="now">The current time of <see cref="IdleTrimmer.Clock"/>.</param>
	/// <returns>Whether the cache still holds masks.</returns>
	internal bool SweepIdle(long now)
	{
		bool held = false;
		foreach (Shard shard in this.shards)
		{
			lock (shard)
			{
				shard.RemoveWhere(m => now - m.CacheStamp >= IdleMilliseconds);
				held |= shard.Count > 0;
			}
		}

		return held;
	}

	/// <summary>Creates the shared cache, dropped mask by mask when idle.</summary>
	private static GlyphMaskCache CreateShared()
	{
		GlyphMaskCache cache = new(ReadCapacity()) { idleTrimmed = true };
		IdleTrimmer.Register(cache.SweepIdle);
		return cache;
	}

	/// <summary>Reads <see cref="CapacitySwitch"/> (bytes), or <see cref="DefaultCapacityBytes"/>.</summary>
	private static long ReadCapacity()
	{
		object? data = AppContext.GetData(CapacitySwitch);
		long value = data switch
		{
			long l => l,
			int i => i,
			string s when long.TryParse(s, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, out long parsed) => parsed,
			_ => DefaultCapacityBytes,
		};

		// At least 1 MB: below that a single large glyph would not fit a shard.
		return Math.Max(1L << 20, value);
	}

	/// <summary>One thread's lookup statistics (updated once per text run, see <see cref="Record"/>).</summary>
	private sealed class Counters
	{
#pragma warning disable SA1401 // Fields: counted with += and read with Volatile.Read.
		public long Hits;
		public long Misses;
#pragma warning restore SA1401
	}

	/// <summary>
	/// The masks of one strike (<see cref="GetStrike"/>): an open-addressing table of mask references with linear
	/// probing, keyed by <see cref="GlyphMask.CacheKey"/>, at most three quarters full (removed slots count until the
	/// table is rebuilt). Readers take no lock; writers hold the shard lock and publish slots and rebuilt tables with
	/// volatile writes. A strike that the idle sweep dropped while a caller still held it is replaced by a new one on the
	/// caller's next lookup.
	/// </summary>
	internal sealed class Strike
	{
		/// <summary>The mark of a removed slot (its key, -1, matches no glyph).</summary>
		private static readonly GlyphMask RemovedSlot = new(Array.Empty<byte>(), 0, 0, 0, 0);

		private GlyphMask?[] slots = new GlyphMask?[8];
		private int used;
		private bool removed;

		internal Strike(Shard shard, GlyphStrikeKey key)
		{
			this.Shard = shard;
			this.Key = key;
		}

		internal Shard Shard { get; }

		internal GlyphStrikeKey Key { get; }

		/// <summary>Gets the number of masks.</summary>
		internal int Count { get; private set; }

		/// <summary>Gets or sets a value indicating whether the strike was dropped from its shard.</summary>
		internal bool Removed
		{
			get => Volatile.Read(ref this.removed);
			set => Volatile.Write(ref this.removed, value);
		}

		/// <summary>Returns the mask of <paramref name="glyph"/>, or null (lock-free).</summary>
		internal GlyphMask? Find(int glyph)
		{
			GlyphMask?[] table = Volatile.Read(ref this.slots);
			int last = table.Length - 1;
			int i = Slot(glyph, last);
			for (int probe = 0; probe <= last; probe++)
			{
				GlyphMask? m = Volatile.Read(ref table[i]);
				if (m is null)
				{
					return null;
				}

				if (m.CacheKey == glyph)
				{
					return m;
				}

				i = (i + 1) & last;
			}

			return null;
		}

		/// <summary>Adds a mask that is not in the table (shard lock held).</summary>
		internal void Insert(GlyphMask mask)
		{
			if ((this.used + 1) * 4 > this.slots.Length * 3)
			{
				this.Rebuild();
			}

			GlyphMask?[] table = this.slots;
			int last = table.Length - 1;
			int i = Slot(mask.CacheKey, last);
			while (table[i] is { } m && !ReferenceEquals(m, RemovedSlot))
			{
				i = (i + 1) & last;
			}

			if (table[i] is null)
			{
				this.used++;
			}

			Volatile.Write(ref table[i], mask);
			this.Count++;
		}

		/// <summary>Removes a mask (shard lock held): its slot is marked removed, so that probes still pass it.</summary>
		internal void Remove(GlyphMask mask)
		{
			GlyphMask?[] table = this.slots;
			int last = table.Length - 1;
			int i = Slot(mask.CacheKey, last);
			for (int probe = 0; probe <= last && table[i] is { } m; probe++)
			{
				if (ReferenceEquals(m, mask))
				{
					Volatile.Write(ref table[i], RemovedSlot);
					this.Count--;
					return;
				}

				i = (i + 1) & last;
			}
		}

		/// <summary>Adds the masks of the strike to <paramref name="list"/> (shard lock held).</summary>
		internal void CopyTo(List<GlyphMask> list)
		{
			foreach (GlyphMask? m in this.slots)
			{
				if (m is not null && !ReferenceEquals(m, RemovedSlot))
				{
					list.Add(m);
				}
			}
		}

		/// <summary>Empties the strike (shard lock held).</summary>
		internal void Clear()
		{
			Volatile.Write(ref this.slots, new GlyphMask?[8]);
			this.used = 0;
			this.Count = 0;
		}

		private static int Slot(int glyph, int last) => (int)(((uint)glyph * 0x9E3779B1u) >> 8) & last;

		/// <summary>Rehashes the live masks into a table at most half full and publishes it.</summary>
		private void Rebuild()
		{
			int size = 8;
			while (size < (this.Count + 1) * 2)
			{
				size *= 2;
			}

			var table = new GlyphMask?[size];
			int last = size - 1;
			foreach (GlyphMask? m in this.slots)
			{
				if (m is not null && !ReferenceEquals(m, RemovedSlot))
				{
					int i = Slot(m.CacheKey, last);
					while (table[i] is not null)
					{
						i = (i + 1) & last;
					}

					table[i] = m;
				}
			}

			Volatile.Write(ref this.slots, table);
			this.used = this.Count;
		}
	}

	/// <summary>
	/// One shard: its strikes, a circular list of all their masks for the clock (in insertion order) and the cache's
	/// byte count, guarded by locking the shard.
	/// </summary>
	internal sealed class Shard
	{
		private readonly GlyphMaskCache owner;

		/// <summary>The clock hand: the next mask to look at (null when empty).</summary>
		private GlyphMask? hand;

		public Shard(GlyphMaskCache owner) => this.owner = owner;

		public Dictionary<GlyphStrikeKey, Strike> Strikes { get; } = new();

		public int Count { get; private set; }

		public Strike GetOrAddStrike(in GlyphStrikeKey key)
		{
			if (!this.Strikes.TryGetValue(key, out Strike? strike))
			{
				strike = new Strike(this, key);
				this.Strikes.Add(key, strike);
			}

			return strike;
		}

		public void Insert(Strike strike, GlyphMask mask)
		{
			mask.CacheStrike = strike;
			strike.Insert(mask);

			// A new mask goes just behind the hand: the hand reaches it last.
			if (this.hand is null)
			{
				mask.CacheNext = mask;
				mask.CachePrevious = mask;
				this.hand = mask;
			}
			else
			{
				GlyphMask before = this.hand.CachePrevious!;
				mask.CachePrevious = before;
				mask.CacheNext = this.hand;
				before.CacheNext = mask;
				this.hand.CachePrevious = mask;
			}

			this.Count++;
			Interlocked.Add(ref this.owner.sizeBytes, mask.EstimatedSize);
		}

		/// <summary>Evicts one mask (never <paramref name="keep"/>); false when nothing can be evicted.</summary>
		public bool EvictOne(GlyphMask keep)
		{
			// At most two turns: the first clears every reference flag, the second finds a mask to evict.
			int limit = 2 * this.Count;
			for (int step = 0; step < limit && this.hand is { } m; step++)
			{
				if (ReferenceEquals(m, keep) || m.CacheReferenced)
				{
					m.CacheReferenced = false;
					this.hand = m.CacheNext;
					continue;
				}

				this.Remove(m);
				return true;
			}

			return false;
		}

		/// <summary>
		/// Removes a mask from the ring and its strike (an empty strike stays until the idle sweep). The mask object
		/// stays valid for drawing (a reader may still hold it); its key stays set, so it is never cached again as is.
		/// </summary>
		public void Remove(GlyphMask mask)
		{
			if (ReferenceEquals(mask.CacheNext, mask))
			{
				this.hand = null;
			}
			else
			{
				mask.CachePrevious!.CacheNext = mask.CacheNext;
				mask.CacheNext!.CachePrevious = mask.CachePrevious;
				if (ReferenceEquals(this.hand, mask))
				{
					this.hand = mask.CacheNext;
				}
			}

			mask.CacheNext = null;
			mask.CachePrevious = null;
			mask.CacheStrike!.Remove(mask);
			mask.CacheStrike = null;
			this.Count--;
			Interlocked.Add(ref this.owner.sizeBytes, -mask.EstimatedSize);
		}

		/// <summary>Removes the masks for which <paramref name="drop"/> is true, then the strikes left empty.</summary>
		public void RemoveWhere(Func<GlyphMask, bool> drop)
		{
			var masks = new List<GlyphMask>();
			foreach (Strike strike in this.Strikes.Values)
			{
				strike.CopyTo(masks);
			}

			foreach (GlyphMask m in masks)
			{
				if (drop(m))
				{
					this.Remove(m);
				}
			}

			List<GlyphStrikeKey>? empty = null;
			foreach (KeyValuePair<GlyphStrikeKey, Strike> pair in this.Strikes)
			{
				if (pair.Value.Count == 0)
				{
					(empty ??= new List<GlyphStrikeKey>()).Add(pair.Key);
				}
			}

			if (empty is not null)
			{
				foreach (GlyphStrikeKey key in empty)
				{
					this.Strikes[key].Removed = true;
					this.Strikes.Remove(key);
				}
			}
		}

		public void Clear()
		{
			var masks = new List<GlyphMask>();
			foreach (Strike strike in this.Strikes.Values)
			{
				strike.CopyTo(masks);
				strike.Removed = true;
				strike.Clear();
			}

			long bytes = 0;
			foreach (GlyphMask m in masks)
			{
				bytes += m.EstimatedSize;
				m.CacheNext = null;
				m.CachePrevious = null;
				m.CacheStrike = null;
			}

			Interlocked.Add(ref this.owner.sizeBytes, -bytes);
			this.Strikes.Clear();
			this.hand = null;
			this.Count = 0;
		}
	}
}
