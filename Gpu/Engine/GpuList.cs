// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>An array that grows, reused by one recording after the other.</summary>
internal sealed class GpuList<T>
	where T : struct
{
	private T[] items = new T[64];

	public int Count { get; set; }

	public T[] Items => this.items;

	/// <summary>Adds elements with undefined contents, and returns the index of the first.</summary>
	public int Extend(int count)
	{
		int first = this.Count, end = checked(first + count);
		if (end > this.items.Length)
		{
			Array.Resize(ref this.items, Math.Max(end, (int)Math.Min(this.items.Length * 2L, int.MaxValue / 2)));
		}

		this.Count = end;
		return first;
	}

	public void Add(in T item)
	{
		if (this.Count == this.items.Length)
		{
			Array.Resize(ref this.items, this.items.Length * 2);
		}

		this.items[this.Count++] = item;
	}
}
