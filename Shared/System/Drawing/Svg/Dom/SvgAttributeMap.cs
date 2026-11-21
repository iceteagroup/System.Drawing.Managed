// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// A small string → string map for the attributes and the specified (cascaded) properties of an element: its entries
/// in one array, in insertion order, searched linearly (ordinal comparison), with a hash index only once it holds more
/// than <see cref="IndexThreshold"/> entries.
/// </summary>
/// <remarks>
/// <para>
/// Elements have a handful of attributes and specified properties; a <see cref="Dictionary{TKey, TValue}"/> per map
/// cost two objects and two arrays (and their regrowth while loading) per element and per map, the largest part of a
/// loaded document. This map costs one object and one array. The index keeps adversarial input (an element with
/// thousands of attributes, a style attribute with thousands of declarations) linear.
/// </para>
/// <para>
/// Semantics are those of the dictionary it replaces, as used here: setting an existing key replaces its value in
/// place (the entry keeps its position), enumeration is in insertion order, <see cref="Clear"/> empties the map.
/// Entries are never removed one by one. Not thread-safe for writing; the loader writes, renders only read.
/// </para>
/// </remarks>
internal sealed class SvgAttributeMap : IReadOnlyDictionary<string, string>
{
	/// <summary>The number of entries up to which lookups are linear.</summary>
	internal const int IndexThreshold = 16;

	private string[] items = [];
	private int count;
	private Dictionary<string, int>? index;

	/// <inheritdoc/>
	public int Count => this.count;

	/// <inheritdoc/>
	public IEnumerable<string> Keys
	{
		get
		{
			for (int i = 0; i < this.count; i++)
			{
				yield return this.items[2 * i];
			}
		}
	}

	/// <inheritdoc/>
	public IEnumerable<string> Values
	{
		get
		{
			for (int i = 0; i < this.count; i++)
			{
				yield return this.items[(2 * i) + 1];
			}
		}
	}

	/// <summary>Gets or sets the value of <paramref name="key"/>; setting adds the key or replaces its value.</summary>
	/// <param name="key">The key.</param>
	/// <returns>The value.</returns>
	/// <exception cref="KeyNotFoundException">Getting a key that is not in the map.</exception>
	public string this[string key]
	{
		get => this.TryGetValue(key, out string? value) ? value : throw new KeyNotFoundException($"The key '{key}' is not in the map.");
		set => this.Set(key, value);
	}

	/// <inheritdoc/>
	public bool ContainsKey(string key) => this.IndexOf(key) >= 0;

	/// <inheritdoc/>
#if NETFRAMEWORK
	public bool TryGetValue(string key, out string value)
#else
	public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
#endif
	{
		int i = this.IndexOf(key);
		if (i < 0)
		{
			value = null!;
			return false;
		}

		value = this.items[(2 * i) + 1];
		return true;
	}

	/// <summary>Adds <paramref name="key"/> or replaces its value.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Set(string key, string value)
	{
		if (key == null)
		{
			throw new ArgumentNullException(nameof(key));
		}

		int i = this.IndexOf(key);
		if (i >= 0)
		{
			this.items[(2 * i) + 1] = value;
			return;
		}

		if (2 * this.count == this.items.Length)
		{
			Array.Resize(ref this.items, this.items.Length == 0 ? 8 : this.items.Length * 2);
		}

		this.items[2 * this.count] = key;
		this.items[(2 * this.count) + 1] = value;
		if (this.index != null)
		{
			this.index[key] = this.count;
		}
		else if (this.count == IndexThreshold)
		{
			this.index = new Dictionary<string, int>(2 * IndexThreshold, StringComparer.Ordinal);
			for (int k = 0; k <= this.count; k++)
			{
				this.index[this.items[2 * k]] = k;
			}
		}

		this.count++;
	}

	/// <summary>Removes every entry (the storage is kept).</summary>
	public void Clear()
	{
		Array.Clear(this.items, 0, 2 * this.count);
		this.count = 0;
		this.index = null;
	}

	/// <summary>Returns an enumerator over the entries in insertion order (a struct: <c>foreach</c> does not allocate).</summary>
	/// <returns>The enumerator.</returns>
	public Enumerator GetEnumerator() => new(this);

	/// <inheritdoc/>
	IEnumerator<KeyValuePair<string, string>> IEnumerable<KeyValuePair<string, string>>.GetEnumerator() => this.GetEnumerator();

	/// <inheritdoc/>
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

	private int IndexOf(string key)
	{
		if (this.index != null)
		{
			return this.index.TryGetValue(key, out int found) ? found : -1;
		}

		string[] entries = this.items;
		for (int i = 0; i < this.count; i++)
		{
			if (string.Equals(entries[2 * i], key, StringComparison.Ordinal))
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Enumerates the entries of a <see cref="SvgAttributeMap"/> in insertion order.</summary>
	public struct Enumerator : IEnumerator<KeyValuePair<string, string>>
	{
		private readonly SvgAttributeMap map;
		private int position;

		internal Enumerator(SvgAttributeMap map)
		{
			this.map = map;
			this.position = -1;
		}

		/// <inheritdoc/>
		public readonly KeyValuePair<string, string> Current
			=> new(this.map.items[2 * this.position], this.map.items[(2 * this.position) + 1]);

		/// <inheritdoc/>
		readonly object IEnumerator.Current => this.Current;

		/// <inheritdoc/>
		public bool MoveNext() => ++this.position < this.map.count;

		/// <inheritdoc/>
		public void Reset() => this.position = -1;

		/// <inheritdoc/>
		public readonly void Dispose()
		{
		}
	}
}
