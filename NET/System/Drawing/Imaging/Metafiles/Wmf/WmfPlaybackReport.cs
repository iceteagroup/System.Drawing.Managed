// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>How the player handled a record.</summary>
internal enum WmfRecordStatus
{
	/// <summary>Played as specified.</summary>
	Played,

	/// <summary>Played with a documented approximation.</summary>
	Approximated,

	/// <summary>Not played (unsupported, printer-only or a no-op), playback continued.</summary>
	Ignored,
}

/// <summary>Diagnostics of one playback, for tests and tools.</summary>
internal sealed class WmfPlaybackReport
{
	private readonly Dictionary<(WmfRecordType Type, WmfRecordStatus Status), int> counts = new();

	/// <summary>Gets or sets the number of records read (EOF included).</summary>
	public int RecordCount { get; internal set; }

	/// <summary>Gets or sets the reason playback stopped early, or <c>null</c> when it reached the end.</summary>
	public string? StopReason { get; internal set; }

	/// <summary>Gets the warnings (approximations and ignored features), one per distinct message.</summary>
	public List<string> Warnings { get; } = new();

	/// <summary>
	/// Gets or sets the EMF embedded through META_ESCAPE_ENHANCED_METAFILE records ([MS-WMF] 2.3.6.25), reassembled, or
	/// <c>null</c>. The WMF player plays the WMF records; <see cref="Metafile"/> plays a valid embedded EMF instead, as GDI+ does.
	/// </summary>
	public byte[]? EmbeddedEmf { get; internal set; }

	/// <summary>Gets the per record type and status counts.</summary>
	public IReadOnlyDictionary<(WmfRecordType Type, WmfRecordStatus Status), int> Counts => this.counts;

	/// <summary>Returns how many records of a type were handled with a status.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	/// <returns>The count.</returns>
	public int Count(WmfRecordType type, WmfRecordStatus status) => this.counts.GetValueOrDefault((type, status));

	/// <summary>Counts a record.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	internal void Add(WmfRecordType type, WmfRecordStatus status)
		=> this.counts[(type, status)] = this.counts.GetValueOrDefault((type, status)) + 1;

	/// <summary>Adds a warning once.</summary>
	/// <param name="message">The warning.</param>
	internal void Warn(string message)
	{
		if (this.Warnings.Count < 100 && !this.Warnings.Contains(message))
		{
			this.Warnings.Add(message);
		}
	}

	/// <inheritdoc/>
	public override string ToString()
	{
		IEnumerable<string> parts = this.counts.OrderBy(c => c.Key.Type.ToString(), StringComparer.Ordinal)
			.Select(c => $"{c.Key.Type}{(c.Key.Status == WmfRecordStatus.Played ? string.Empty : "(" + c.Key.Status + ")")}x{c.Value}");
		return $"{this.RecordCount} records: {string.Join(", ", parts)}{(this.StopReason is null ? string.Empty : "; stopped: " + this.StopReason)}";
	}
}
