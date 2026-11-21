// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Receives the coverage of a rasterized shape, scanline by scanline. Coverage is 0 (outside) to 255 (inside).
/// </summary>
/// <remarks>
/// Calls arrive in increasing <c>y</c>; within a row in increasing <c>x</c>, never overlapping, and never with zero
/// coverage (pixels that are not reported are uncovered). Implement it on a struct and pass it by reference to
/// <see cref="Rasterizer"/> so the calls are not virtual.
/// </remarks>
internal interface ICoverageSink
{
	/// <summary>Reports pixels with individual coverage values.</summary>
	/// <param name="y">The row.</param>
	/// <param name="x">The first pixel.</param>
	/// <param name="coverage">The coverage of pixels x, x + 1, ... (any may be partial; the first and last are not 0).</param>
	void Span(int y, int x, ReadOnlySpan<byte> coverage);

	/// <summary>Reports a run of pixels with the same coverage.</summary>
	/// <param name="y">The row.</param>
	/// <param name="x">The first pixel.</param>
	/// <param name="length">The number of pixels (positive).</param>
	/// <param name="coverage">The coverage of every pixel of the run (non-zero; 255 for interiors).</param>
	void Run(int y, int x, int length, byte coverage);
}
