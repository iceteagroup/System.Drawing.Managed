// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>An INDEX structure of CFF (16-bit count) or CFF2 (32-bit count), bounds-checked.</summary>
internal readonly struct CffIndex
{
	private readonly ReadOnlyMemory<byte> data;
	private readonly int offsetsStart;
	private readonly int offSize;
	private readonly int dataStart;

	private CffIndex(ReadOnlyMemory<byte> data, int count, int offSize, int offsetsStart, int dataStart, int end)
	{
		this.data = data;
		this.Count = count;
		this.offSize = offSize;
		this.offsetsStart = offsetsStart;
		this.dataStart = dataStart;
		this.End = end;
	}

	/// <summary>Gets the number of objects.</summary>
	public int Count { get; }

	/// <summary>Gets the offset just after the INDEX.</summary>
	public int End { get; }

	/// <summary>Reads an INDEX at <paramref name="offset"/> of <paramref name="data"/>.</summary>
	public static CffIndex Read(ReadOnlyMemory<byte> data, int offset, bool cff2)
	{
		ReadOnlySpan<byte> d = data.Span;
		uint count = cff2 ? BigEndian.U32(d, offset) : BigEndian.U16(d, offset);
		int header = cff2 ? 4 : 2;
		if (count == 0)
		{
			return new CffIndex(data, 0, 1, offset + header, offset + header, offset + header);
		}

		int offSize = BigEndian.U8(d, offset + header);
		if (offSize is < 1 or > 4)
		{
			throw BigEndian.Invalid("Invalid CFF INDEX offset size.");
		}

		long offsetsStart = offset + header + 1L;
		long offsetsLength = (count + 1L) * offSize;
		if (!BigEndian.InRange(d, offsetsStart, offsetsLength))
		{
			throw BigEndian.Truncated();
		}

		int dataStart = (int)(offsetsStart + offsetsLength - 1);
		var index = new CffIndex(data, (int)count, offSize, (int)offsetsStart, dataStart, 0);
		long last = index.ReadOffset((int)count);
		long end = dataStart + last;
		if (last < 1 || end > d.Length)
		{
			throw BigEndian.Truncated();
		}

		return new CffIndex(data, (int)count, offSize, (int)offsetsStart, dataStart, (int)end);
	}

	/// <summary>Returns the bounds of object <paramref name="i"/> in the underlying data.</summary>
	public (int Offset, int Length) GetRange(int i)
	{
		if ((uint)i >= (uint)this.Count)
		{
			throw BigEndian.Invalid("CFF INDEX entry out of range.");
		}

		long start = this.ReadOffset(i);
		long end = this.ReadOffset(i + 1);
		if (start < 1 || end < start || this.dataStart + end > this.End)
		{
			throw BigEndian.Invalid("Invalid CFF INDEX offsets.");
		}

		return ((int)(this.dataStart + start), (int)(end - start));
	}

	/// <summary>Returns object <paramref name="i"/>.</summary>
	public ReadOnlySpan<byte> Get(int i)
	{
		(int o, int l) = this.GetRange(i);
		return this.data.Span.Slice(o, l);
	}

	private long ReadOffset(int i)
	{
		ReadOnlySpan<byte> d = this.data.Span;
		int at = this.offsetsStart + (i * this.offSize);
		return this.offSize switch
		{
			1 => d[at],
			2 => BigEndian.U16(d, at),
			3 => BigEndian.U24(d, at),
			_ => BigEndian.U32(d, at),
		};
	}
}
