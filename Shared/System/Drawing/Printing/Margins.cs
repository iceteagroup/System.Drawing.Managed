// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies the dimensions of the margins of a printed page.
/// </summary>
[TypeConverter(typeof(MarginsConverter))]
public class Margins : ICloneable
{
	private int left;
	private int right;
	private int top;
	private int bottom;

	/// <summary>
	/// Initializes a new instance of the <see cref="Margins"/> class with 1-inch wide margins.
	/// </summary>
	public Margins()
		: this(100, 100, 100, 100)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Margins"/> class with the specified left, right, top, and bottom
	/// margins.
	/// </summary>
	/// <param name="left">The left margin, in hundredths of an inch.</param>
	/// <param name="right">The right margin, in hundredths of an inch.</param>
	/// <param name="top">The top margin, in hundredths of an inch.</param>
	/// <param name="bottom">The bottom margin, in hundredths of an inch.</param>
	/// <exception cref="ArgumentException">A margin is less than 0.</exception>
	public Margins(int left, int right, int top, int bottom)
	{
		this.left = CheckMargin(left, nameof(left));
		this.right = CheckMargin(right, nameof(right));
		this.top = CheckMargin(top, nameof(top));
		this.bottom = CheckMargin(bottom, nameof(bottom));
	}

	/// <summary>
	/// Gets or sets the left margin width, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than 0.</exception>
	public int Left
	{
		get => this.left;
		set => this.left = CheckMargin(value, nameof(value));
	}

	/// <summary>
	/// Gets or sets the right margin width, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than 0.</exception>
	public int Right
	{
		get => this.right;
		set => this.right = CheckMargin(value, nameof(value));
	}

	/// <summary>
	/// Gets or sets the top margin width, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than 0.</exception>
	public int Top
	{
		get => this.top;
		set => this.top = CheckMargin(value, nameof(value));
	}

	/// <summary>
	/// Gets or sets the bottom margin, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than 0.</exception>
	public int Bottom
	{
		get => this.bottom;
		set => this.bottom = CheckMargin(value, nameof(value));
	}

	/// <summary>
	/// Compares two <see cref="Margins"/> to determine if they have the same dimensions.
	/// </summary>
	/// <param name="m1">The first <see cref="Margins"/> to compare for equality.</param>
	/// <param name="m2">The second <see cref="Margins"/> to compare for equality.</param>
	/// <returns><see langword="true"/> if all four margins are equal, or both are <see langword="null"/>.</returns>
	public static bool operator ==(Margins? m1, Margins? m2)
		=> m1 is null ? m2 is null : m1.Equals(m2);

	/// <summary>
	/// Compares two <see cref="Margins"/> to determine whether they are of unequal width.
	/// </summary>
	/// <param name="m1">The first <see cref="Margins"/> to compare for inequality.</param>
	/// <param name="m2">The second <see cref="Margins"/> to compare for inequality.</param>
	/// <returns><see langword="true"/> if a margin differs; otherwise, <see langword="false"/>.</returns>
	public static bool operator !=(Margins? m1, Margins? m2) => !(m1 == m2);

	/// <summary>
	/// Retrieves a duplicate of this object, member by member.
	/// </summary>
	/// <returns>A duplicate of this object.</returns>
	public object Clone() => this.MemberwiseClone();

	/// <summary>
	/// Compares this <see cref="Margins"/> to the specified <see cref="object"/> to determine whether they have the
	/// same dimensions.
	/// </summary>
	/// <param name="obj">The object to which to compare this <see cref="Margins"/>.</param>
	/// <returns>
	/// <see langword="true"/> if <paramref name="obj"/> is a <see cref="Margins"/> with the same <see cref="Left"/>,
	/// <see cref="Right"/>, <see cref="Top"/> and <see cref="Bottom"/> values; otherwise, <see langword="false"/>.
	/// </returns>
	public override bool Equals(object? obj)
		=> obj is Margins m && m.left == this.left && m.right == this.right && m.top == this.top && m.bottom == this.bottom;

	/// <summary>
	/// Calculates and retrieves a hash code based on the width of the left, right, top, and bottom margins.
	/// </summary>
	/// <returns>A hash code based on the left, right, top, and bottom margins.</returns>
	public override int GetHashCode()
	{
		// Mutable like the System.Drawing class: the hash follows the current values.
		uint l = (uint)this.left, r = (uint)this.right, t = (uint)this.top, b = (uint)this.bottom;
		return unchecked((int)(l ^ ((r << 13) | (r >> 19)) ^ ((t << 26) | (t >> 6)) ^ ((b << 7) | (b >> 25))));
	}

	/// <summary>
	/// Converts the <see cref="Margins"/> to a string.
	/// </summary>
	/// <returns>A string of the form <c>[Margins Left=100 Right=100 Top=100 Bottom=100]</c>.</returns>
	public override string ToString()
		=> string.Format(
			CultureInfo.InvariantCulture,
			"[Margins Left={0} Right={1} Top={2} Bottom={3}]",
			this.left,
			this.right,
			this.top,
			this.bottom);

	private static int CheckMargin(int value, string name)
		=> value >= 0
			? value
			: throw new ArgumentException($"Value of '{value}' is not valid for '{name}'. The margin must be greater than or equal to 0.", name);
}
