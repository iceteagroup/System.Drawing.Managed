// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A range of the bytes of a font that the parser of a table keeps without copying it: a part of the array of a font
/// in memory, or of the bytes behind a pointer that stays valid for the life of the process (the read-only mapping of
/// an installed font file or a font embedded in this assembly, see <see cref="FontData"/>).
/// </summary>
/// <remarks>
/// The tables a face keeps (<c>cmap</c>, <c>post</c>, <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c>) were copied into arrays of
/// their own: private memory for bytes the mapping already provides as clean, shared pages, and a second copy of the
/// tables of every font held in memory. The value converts implicitly to a span, so parsers read it as they read an
/// array.
/// </remarks>
internal readonly unsafe struct FontBytes
{
	private readonly byte[]? array;
	private readonly byte* pointer;
	private readonly int offset;
	private readonly int length;

	/// <summary>Initializes a new instance of the <see cref="FontBytes"/> struct over a whole array (not copied).</summary>
	/// <param name="array">The bytes, which must not change afterwards.</param>
	public FontBytes(byte[] array)
	{
		Arguments.ThrowIfNull(array);
		this.array = array;
		this.pointer = null;
		this.offset = 0;
		this.length = array.Length;
	}

	/// <summary>Initializes a new instance of the <see cref="FontBytes"/> struct over memory that is never released.</summary>
	/// <param name="pointer">The first byte.</param>
	/// <param name="length">The number of bytes.</param>
	public FontBytes(byte* pointer, int length)
	{
		Arguments.ThrowIfNegative(length);
		this.array = null;
		this.pointer = pointer;
		this.offset = 0;
		this.length = length;
	}

	private FontBytes(byte[]? array, byte* pointer, int offset, int length)
	{
		this.array = array;
		this.pointer = pointer;
		this.offset = offset;
		this.length = length;
	}

	/// <summary>Gets the number of bytes.</summary>
	public int Length => this.length;

	/// <summary>Gets the bytes.</summary>
	public ReadOnlySpan<byte> Span
		=> this.array is { } a ? new ReadOnlySpan<byte>(a, this.offset, this.length) : new ReadOnlySpan<byte>(this.pointer, this.length);

	/// <summary>Returns the bytes as a span.</summary>
	/// <param name="bytes">The bytes.</param>
	public static implicit operator ReadOnlySpan<byte>(FontBytes bytes) => bytes.Span;

	/// <summary>Returns a private copy of <paramref name="bytes"/> (for callers that may change or reuse their buffer).</summary>
	/// <param name="bytes">The bytes to copy.</param>
	/// <returns>The copy.</returns>
	public static FontBytes Copy(ReadOnlySpan<byte> bytes) => new(bytes.ToArray());

	/// <summary>Returns a part of the bytes (not copied).</summary>
	/// <param name="start">The offset of the part.</param>
	/// <param name="count">Its length.</param>
	/// <returns>The part.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The part is outside the bytes.</exception>
	public FontBytes Slice(int start, int count)
	{
		if ((uint)start > (uint)this.length || (uint)count > (uint)(this.length - start))
		{
			throw new ArgumentOutOfRangeException(nameof(start));
		}

		return this.array is not null
			? new FontBytes(this.array, null, this.offset + start, count)
			: new FontBytes(null, this.pointer + start, 0, count);
	}
}
