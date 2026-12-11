// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>Plays a Windows Metafile onto an SDM <see cref="Graphics"/>.</summary>
/// <remarks>Contract between the WMF streams: 42/wmf-player implements this file; 42/wmf calls it.</remarks>
internal static class WmfPlayer
{
	/// <summary>
	/// Plays the records of <paramref name="data"/> (starting at <see cref="WmfHeader.RecordsOffset"/>) so that
	/// <paramref name="header"/>'s <see cref="WmfHeader.Bounds"/> map onto
	/// <paramref name="destination"/> (in the graphics' current world coordinates, under its transform and clip). The
	/// graphics state is restored afterwards. Malformed records stop playback and keep what was drawn; limits
	/// (record count, object table size, nesting) are enforced.
	/// </summary>
	/// <param name="data">The metafile bytes (the placeable header and META_HEADER included).</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="sharedBudget">
	/// The report of the EMF/EMF+ playback the metafile is nested in: its records count against the record budget of
	/// that whole playback. <see langword="null"/> for a metafile that is not nested.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="graphics"/> is <c>null</c>.</exception>
	public static void Play(ReadOnlySpan<byte> data, WmfHeader header, Graphics graphics, RectangleF destination, EmfPlaybackReport? sharedBudget = null)
		=> PlayWithReport(data, header, graphics, destination, sharedBudget);

	/// <summary>Plays a metafile like <see cref="Play"/> and returns the diagnostics of the playback.</summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="sharedBudget">The report of the EMF/EMF+ playback the metafile is nested in, or <see langword="null"/>.</param>
	/// <returns>The diagnostics: records played, approximated and ignored, warnings, the stop reason and an embedded EMF.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="graphics"/> is <c>null</c>.</exception>
	internal static WmfPlaybackReport PlayWithReport(ReadOnlySpan<byte> data, WmfHeader header, Graphics graphics, RectangleF destination, EmfPlaybackReport? sharedBudget = null)
	{
		Arguments.ThrowIfNull(header);
		Arguments.ThrowIfNull(graphics);
		return WmfPlayback.Play(data, header, graphics, destination, sharedBudget);
	}

	/// <summary>
	/// Infers the frame of a non-placeable metafile in logical units: its window (the first SETWINDOWORG and
	/// SETWINDOWEXT records), or else the extent of the coordinates it draws. <see cref="Play"/> does this itself when
	/// <see cref="WmfHeader.Bounds"/> is empty; the header reader may use it to fill <see cref="WmfHeader.Bounds"/>.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="recordsOffset">The offset of the first record.</param>
	/// <returns>The frame (1000 x 1000 at the origin when nothing can be inferred).</returns>
	internal static Rectangle InferBounds(ReadOnlySpan<byte> data, int recordsOffset)
		=> WmfFrameInference.InferBounds(data, recordsOffset);

	/// <summary>
	/// Returns the EMF embedded in a WMF through META_ESCAPE_ENHANCED_METAFILE records ([MS-WMF] 2.3.6.25), without
	/// playing the metafile.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="recordsOffset">The offset of the first record.</param>
	/// <returns>The reassembled EMF, or <c>null</c> when there is none or it is incomplete.</returns>
	internal static byte[]? GetEmbeddedEmf(ReadOnlySpan<byte> data, int recordsOffset)
		=> WmfEmbeddedEmfAssembler.Extract(data, recordsOffset);
}
