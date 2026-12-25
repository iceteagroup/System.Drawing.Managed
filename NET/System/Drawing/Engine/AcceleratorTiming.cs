// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;

namespace System.Drawing.Engine;

/// <summary>
/// The time measurement of an operation that a <see cref="PixelAccelerator"/> could do, whether it did or the CPU: the
/// accelerator compares both. The default value measures nothing.
/// </summary>
/// <param name="Owner">The accelerator to tell, or <see langword="null"/>.</param>
/// <param name="Start">The timestamp (<see cref="Stopwatch"/>) of the start.</param>
/// <param name="Slot">What the accelerator files the time under.</param>
/// <param name="Expected">The time the accelerator expected, in milliseconds.</param>
internal readonly record struct AcceleratorTiming(PixelAccelerator? Owner, long Start, int Slot, double Expected)
{
	/// <summary>Ends the measurement: the pixels are finished.</summary>
	public void Stop() => this.Owner?.Record(this, (Stopwatch.GetTimestamp() - this.Start) * 1000.0 / Stopwatch.Frequency);
}
