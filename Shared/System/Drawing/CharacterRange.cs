// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// Specifies a range of character positions within a string.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CharacterRange : IEquatable<CharacterRange>
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CharacterRange"/> struct, specifying a range of character
	/// positions within a string.
	/// </summary>
	/// <param name="First">The position of the first character in the range.</param>
	/// <param name="Length">The number of positions in the range.</param>
#pragma warning disable SA1313 // Parameter names should begin with lower-case letter: the names of System.Drawing.CharacterRange
	public CharacterRange(int First, int Length)
#pragma warning restore SA1313 // Parameter names should begin with lower-case letter
	{
		this.First = First;
		this.Length = Length;
	}

	/// <summary>
	/// Gets or sets the position in the string of the first character of this <see cref="CharacterRange"/>.
	/// </summary>
	public int First { get; set; }

	/// <summary>
	/// Gets or sets the number of positions in this <see cref="CharacterRange"/>.
	/// </summary>
	public int Length { get; set; }

	/// <summary>
	/// Compares two <see cref="CharacterRange"/> objects.
	/// Gets a value indicating whether the <see cref="First"/> and <see cref="Length"/> values of the
	/// two <see cref="CharacterRange"/> objects are equal.
	/// </summary>
	/// <param name="left">A <see cref="CharacterRange"/> to compare for equality.</param>
	/// <param name="right">A second <see cref="CharacterRange"/> to compare for equality.</param>
	/// <returns>
	/// <c>true</c> to indicate the two <see cref="CharacterRange"/> objects have the same
	/// <see cref="First"/> and <see cref="Length"/> values; otherwise, <c>false</c>.
	/// </returns>
	public static bool operator ==(CharacterRange left, CharacterRange right)
		=> left.Equals(right);

	/// <summary>
	/// Compares two <see cref="CharacterRange"/> objects.
	/// Gets a value indicating whether the <see cref="First"/> and <see cref="Length"/> values of the
	/// two <see cref="CharacterRange"/> objects are not equal.
	/// </summary>
	/// <param name="left">A <see cref="CharacterRange"/> to compare for inequality.</param>
	/// <param name="right">A second <see cref="CharacterRange"/> to compare for inequality.</param>
	/// <returns>
	/// <c>true</c> to indicate if either <see cref="First"/> and <see cref="Length"/> values of
	/// the <see cref="CharacterRange"/> objects differ; otherwise, <c>false</c>.
	/// </returns>
	public static bool operator !=(CharacterRange left, CharacterRange right)
		=> !(left == right);

	/// <inheritdoc/>
	public override readonly bool Equals(object? obj)
		=> obj is CharacterRange range && this.Equals(range);

	/// <inheritdoc/>
	public readonly bool Equals(CharacterRange other)
		=> this.First == other.First && this.Length == other.Length;

	/// <inheritdoc/>
	public override readonly int GetHashCode()
		=> HashCode.Combine(this.First, this.Length);
}
