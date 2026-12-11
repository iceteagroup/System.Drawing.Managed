// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Emf;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>Plays an enhanced metafile (EMF, EMF+ only or EMF+ dual) onto an SDM <see cref="Graphics"/>.</summary>
internal static class EmfPlayer
{
	/// <summary>
	/// Plays the records of <paramref name="data"/> (starting at <see cref="EmfHeader.RecordsOffset"/>) so that the
	/// frame of <paramref name="header"/> maps onto <paramref name="destination"/> (in the graphics' current world
	/// coordinates, under its transform and clip). The graphics state is restored afterwards. Malformed records stop
	/// playback and keep what was drawn; limits (records, objects, nesting) are enforced.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in (0 for a metafile drawn directly).</param>
	/// <param name="parentReport">The report of the playback this metafile is nested in, whose record budget it shares, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="graphics"/> is <c>null</c>.</exception>
	public static void Play(ReadOnlySpan<byte> data, EmfHeader header, Graphics graphics, RectangleF destination, int nestingDepth = 0, EmfPlaybackReport? parentReport = null)
		=> PlayWithReport(data, header, graphics, destination, nestingDepth, parentReport);

	/// <summary>Plays a metafile like <see cref="Play"/> and returns the diagnostics of the playback.</summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">The header.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="destination">The destination of the frame.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in.</param>
	/// <param name="parentReport">The report of the playback this metafile is nested in, whose record budget it shares, or <see langword="null"/>.</param>
	/// <returns>The diagnostics: records played, approximated and ignored, warnings and the stop reason.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="graphics"/> is <c>null</c>.</exception>
	internal static EmfPlaybackReport PlayWithReport(ReadOnlySpan<byte> data, EmfHeader header, Graphics graphics, RectangleF destination, int nestingDepth = 0, EmfPlaybackReport? parentReport = null)
	{
		Arguments.ThrowIfNull(header);
		Arguments.ThrowIfNull(graphics);
		return EmfPlayback.Play(data, header, graphics, destination, nestingDepth, parentReport);
	}
}
