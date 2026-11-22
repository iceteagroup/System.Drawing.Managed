// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Allows modification of the color components of an image. Individual color component values are changed to entries
/// in a series of lookup tables.
/// </summary>
public class ColorLookupTableEffect : Effect
{
	// Blue, green, red and alpha tables, 256 entries each (the missing entries of a shorter table are 0).
	private readonly byte[] bytes = new byte[1024];

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorLookupTableEffect"/> class.
	/// </summary>
	/// <param name="redLookupTable">The lookup table for the red channel.</param>
	/// <param name="greenLookupTable">The lookup table for the green channel.</param>
	/// <param name="blueLookupTable">The lookup table for the blue channel.</param>
	/// <param name="alphaLookupTable">The lookup table for the alpha channel.</param>
	/// <exception cref="ArgumentException">A lookup table parameter is longer than 256 bytes.</exception>
	public ColorLookupTableEffect(byte[] redLookupTable, byte[] greenLookupTable, byte[] blueLookupTable, byte[] alphaLookupTable)
		: this(redLookupTable.AsSpan(), greenLookupTable, blueLookupTable, alphaLookupTable)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorLookupTableEffect"/> class.
	/// </summary>
	/// <param name="redLookupTable">The lookup table for the red channel.</param>
	/// <param name="greenLookupTable">The lookup table for the green channel.</param>
	/// <param name="blueLookupTable">The lookup table for the blue channel.</param>
	/// <param name="alphaLookupTable">The lookup table for the alpha channel.</param>
	/// <exception cref="ArgumentException">A lookup table parameter is longer than 256 bytes.</exception>
	public ColorLookupTableEffect(ReadOnlySpan<byte> redLookupTable, ReadOnlySpan<byte> greenLookupTable, ReadOnlySpan<byte> blueLookupTable, ReadOnlySpan<byte> alphaLookupTable)
	{
		ArgumentOutOfRangeException.ThrowIfGreaterThan(redLookupTable.Length, 256, nameof(redLookupTable));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(greenLookupTable.Length, 256, nameof(greenLookupTable));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(blueLookupTable.Length, 256, nameof(blueLookupTable));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(alphaLookupTable.Length, 256, nameof(alphaLookupTable));
		Span<byte> b = this.bytes;
		blueLookupTable.CopyTo(b);
		greenLookupTable.CopyTo(b[256..]);
		redLookupTable.CopyTo(b[512..]);
		alphaLookupTable.CopyTo(b[768..]);
	}

	/// <summary>
	/// Gets the lookup table for the blue channel.
	/// </summary>
	public ReadOnlyMemory<byte> BlueLookupTable => new(this.bytes, 0, 256);

	/// <summary>
	/// Gets the lookup table for the green channel.
	/// </summary>
	public ReadOnlyMemory<byte> GreenLookupTable => new(this.bytes, 256, 256);

	/// <summary>
	/// Gets the lookup table for the red channel.
	/// </summary>
	public ReadOnlyMemory<byte> RedLookupTable => new(this.bytes, 512, 256);

	/// <summary>
	/// Gets the lookup table for the alpha channel.
	/// </summary>
	public ReadOnlyMemory<byte> AlphaLookupTable => new(this.bytes, 768, 256);

	/// <inheritdoc/>
	// GDI+ parity: unverified (each channel of each pixel, alpha included, is replaced by its table entry).
	internal override void Apply(Bitmap bitmap, Rectangle area)
		=> ApplyTables(bitmap, area, this.bytes[512..768], this.bytes[256..512], this.bytes[..256], this.bytes[768..]);
}
#endif
