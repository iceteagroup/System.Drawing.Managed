// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Base class for all effects.
/// </summary>
/// <remarks>
/// SDM computes the effects with its own code from the documented behaviour of the GDI+ effects; the results are not
/// compared with GDI+ pixel for pixel. Color effects work on straight (not premultiplied) ARGB values.
/// </remarks>
public abstract class Effect : IDisposable
{
	private protected Effect()
	{
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="Effect"/> class.
	/// </summary>
	~Effect() => this.Dispose(false);

	/// <summary>
	/// A function that changes the pixels of one row in place: blue, green, red, alpha (straight) per pixel.
	/// </summary>
	/// <param name="bgra">The pixels of the row.</param>
	internal delegate void RowOperation(Span<byte> bgra);

	/// <summary>
	/// Releases the resources of this <see cref="Effect"/>.
	/// </summary>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Applies the effect to <paramref name="area"/> of <paramref name="bitmap"/> in place.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="area">The pixels to change, inside the bitmap and not empty.</param>
	internal abstract void Apply(Bitmap bitmap, Rectangle area);

	/// <summary>
	/// Releases the resources of this <see cref="Effect"/>.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> from <see cref="Dispose()"/>, <see langword="false"/> from the finalizer.</param>
	protected virtual void Dispose(bool disposing)
	{
	}

	/// <summary>Changes the pixels of <paramref name="area"/> row by row, as straight 32bpp ARGB.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="area">The area.</param>
	/// <param name="operation">The function applied to each row.</param>
	private protected static unsafe void ApplyRows(Bitmap bitmap, Rectangle area, RowOperation operation)
	{
		BitmapData data = bitmap.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		try
		{
			for (int y = 0; y < area.Height; y++)
			{
				operation(new Span<byte>((byte*)data.Scan0 + ((long)y * data.Stride), area.Width * 4));
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Maps each channel of the pixels of <paramref name="area"/> through a lookup table.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="area">The area.</param>
	/// <param name="red">The table of the red channel (256 entries).</param>
	/// <param name="green">The table of the green channel.</param>
	/// <param name="blue">The table of the blue channel.</param>
	/// <param name="alpha">The table of the alpha channel, or <see langword="null"/> to keep it.</param>
	private protected static void ApplyTables(Bitmap bitmap, Rectangle area, byte[] red, byte[] green, byte[] blue, byte[]? alpha)
		=> ApplyRows(bitmap, area, row =>
		{
			for (int i = 0; i < row.Length; i += 4)
			{
				row[i] = blue[row[i]];
				row[i + 1] = green[row[i + 1]];
				row[i + 2] = red[row[i + 2]];
				if (alpha is not null)
				{
					row[i + 3] = alpha[row[i + 3]];
				}
			}
		});

	/// <summary>Returns the table of a curve on [0, 1].</summary>
	/// <param name="curve">The curve.</param>
	/// <returns>The 256 entries.</returns>
	private protected static byte[] Table(Func<float, float> curve)
	{
		byte[] table = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			table[i] = ToByte(curve(i / 255F));
		}

		return table;
	}

	/// <summary>Returns the identity table.</summary>
	/// <returns>The 256 entries.</returns>
	private protected static byte[] Identity() => Table(x => x);

	/// <summary>Converts a value on [0, 1] to a byte (rounded, clamped).</summary>
	/// <param name="value">The value.</param>
	/// <returns>The byte.</returns>
	private protected static byte ToByte(float value)
		=> float.IsNaN(value) ? (byte)0 : (byte)Math.Clamp((int)MathF.Round(value * 255F), 0, 255);

	/// <summary>The contrast factor of a contrast level from -100 to 100 (1 for 0; 100 makes a threshold).</summary>
	/// <param name="level">The level.</param>
	/// <returns>The slope around the middle grey.</returns>
	private protected static float ContrastFactor(int level)
		=> level >= 0 ? 1F / Math.Max(0.01F, 1F - (level / 100F)) : 1F + (level / 100F);

	/// <summary>Throws the <see cref="ArgumentException"/> of GDI+ for a parameter out of range.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The smallest valid value.</param>
	/// <param name="max">The largest valid value.</param>
	/// <param name="name">The name of the parameter.</param>
	private protected static void CheckRange(float value, float min, float max, string name)
	{
		if (!(value >= min && value <= max))
		{
			throw new ArgumentException("Parameter is not valid.", name);
		}
	}
}
#endif
