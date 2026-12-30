// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A linear gradient (GDI+ <c>LinearGradientBrush</c>) bound to a world-to-device transform and a pixel offset.
/// Create it with <see cref="LinearGradientDescription.CreatePaint"/>.
/// </summary>
/// <remarks>
/// The gradient position t is affine in device coordinates, so a span needs no per-pixel division: t is turned into a
/// 32-bit fixed-point phase in which one wrap period is 2^32, which makes Tile and TileFlip wrapping free (integer
/// overflow), and the colour is one table lookup per pixel. For TileFlipX/TileFlipXY the period is two bands and the
/// table holds the mirrored band. TileFlipY flips tiles across the gradient, which leaves a linear gradient unchanged.
/// When the world transform is singular or not finite the source paints nothing (transparent): GDI+ draws nothing
/// with such a transform.
/// </remarks>
internal sealed class LinearGradientPaint : IPaintSource
{
	private readonly uint[] lut;
	private readonly int shift;
	private readonly double phaseX;
	private readonly double phaseY;
	private readonly double phase0;
	private readonly bool valid;

	/// <summary>Initializes a new instance of the <see cref="LinearGradientPaint"/> class.</summary>
	public LinearGradientPaint(LinearGradientDescription description, Matrix3x2 worldToDevice, float pixelOffset)
	{
		Arguments.ThrowIfNull(description);
		PaintMath.ValidatePixelOffset(pixelOffset);
		bool flip = description.WrapMode is PaintWrapMode.TileFlipX or PaintWrapMode.TileFlipXY;
		this.lut = description.GetLut(flip);
		this.shift = flip ? 32 - 11 : 32 - 10;
		if (this.lut.Length != 1 << (32 - this.shift))
		{
			throw new InvalidOperationException("Gradient table size mismatch.");
		}

		this.IsOpaque = description.IsOpaque;

		PaintAffine toDevice = description.GradientAffine
			.Then(PaintAffine.From(description.Transform))
			.Then(PaintAffine.From(worldToDevice));
		if (!toDevice.TryInvert(out PaintAffine toGradient))
		{
			return;
		}

		// t = (gx - left) / width, in periods (one band, or two bands when flipping).
		RectangleF rect = description.Rectangle;
		double scale = 1.0 / rect.Width / (flip ? 2 : 1);
		this.phaseX = toGradient.M11 * scale;
		this.phaseY = toGradient.M21 * scale;
		this.phase0 = (toGradient.Dx - rect.X) * scale;
		this.phase0 += (this.phaseX + this.phaseY) * pixelOffset;
		this.valid = MathCompat.IsFinite(this.phaseX) && MathCompat.IsFinite(this.phaseY) && MathCompat.IsFinite(this.phase0);
	}

	/// <inheritdoc/>
	public bool IsOpaque { get; }

	/// <summary>Describes the gradient for an accelerator, which looks the colours up like <see cref="GetSpan"/>.</summary>
	/// <param name="colors">The table of one period.</param>
	/// <param name="tableShift">The bits of a 32-bit phase below the index into the table.</param>
	/// <param name="stepX">The periods from one column to the next.</param>
	/// <param name="stepY">The periods from one row to the next.</param>
	/// <returns><see langword="false"/> when the gradient paints nothing.</returns>
	internal bool TryDescribe(out uint[] colors, out int tableShift, out double stepX, out double stepY)
	{
		colors = this.lut;
		tableShift = this.shift;
		stepX = this.phaseX;
		stepY = this.phaseY;
		return this.valid;
	}

	/// <summary>Gets the gradient position (in periods, before wrapping) sampled for a device pixel.</summary>
	internal double PositionAt(int x, int y) => this.phase0 + (this.phaseX * x) + (this.phaseY * y);

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void GetSpan(int x, int y, Span<uint> destination)
	{
		if (!this.valid)
		{
			destination.Clear();
			return;
		}

		const double OnePeriod = 4294967296.0;
		double t = this.PositionAt(x, y);
		uint phase = (uint)(ulong)(long)((t - Math.Floor(t)) * OnePeriod);
		double step = this.phaseX - Math.Floor(this.phaseX);
		uint dPhase = (uint)(ulong)(long)Math.Round(step * OnePeriod);
		uint[] table = this.lut;
		int s = this.shift;

		if (dPhase == 0)
		{
			// Constant along the row (vertical gradient in device space).
			destination.Fill(table[phase >> s]);
			return;
		}

		// Resynchronise the accumulated phase every 1024 pixels to bound the rounding drift of dPhase.
		int i = 0;
		while (i < destination.Length)
		{
			int end = Math.Min(destination.Length, i + 1024);
			if (i != 0)
			{
				t = this.PositionAt(x + i, y);
				phase = (uint)(ulong)(long)((t - Math.Floor(t)) * OnePeriod);
			}

			// The table has exactly 2^(32 - s) entries, so phase >> s is always inside it: index without bounds checks.
			ref uint lutRef = ref ArrayCompat.GetDataReference(table);
			ref uint dst = ref MemoryMarshal.GetReference(destination);
			int k = i;
			for (; k + 4 <= end; k += 4)
			{
				Unsafe.Add(ref dst, k) = Unsafe.Add(ref lutRef, (int)(phase >> s));
				phase += dPhase;
				Unsafe.Add(ref dst, k + 1) = Unsafe.Add(ref lutRef, (int)(phase >> s));
				phase += dPhase;
				Unsafe.Add(ref dst, k + 2) = Unsafe.Add(ref lutRef, (int)(phase >> s));
				phase += dPhase;
				Unsafe.Add(ref dst, k + 3) = Unsafe.Add(ref lutRef, (int)(phase >> s));
				phase += dPhase;
			}

			for (; k < end; k++)
			{
				Unsafe.Add(ref dst, k) = Unsafe.Add(ref lutRef, (int)(phase >> s));
				phase += dPhase;
			}

			i = end;
		}
	}
}
