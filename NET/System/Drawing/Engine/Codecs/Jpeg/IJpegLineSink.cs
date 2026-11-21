// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Receives the MCU lines of a sequential scan as they start (see <see cref="JpegScanDecoder.DecodeScan"/>).</summary>
internal interface IJpegLineSink
{
	/// <summary>Called before the first block of MCU line <paramref name="line"/> is written; lines only increase.</summary>
	/// <param name="line">The MCU line (block row for a single-component scan).</param>
	void StartLine(int line);
}
