// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>Diagnostics of one EMF/EMF+ playback, for tests and tools.</summary>
internal sealed class EmfPlaybackReport
{
	private readonly Dictionary<(bool Plus, uint Type, WmfRecordStatus Status), int> counts = new();

	/// <summary>Gets or sets the number of EMF records read (EMR_EOF included).</summary>
	public int RecordCount { get; internal set; }

	/// <summary>Gets or sets the number of EMF+ records read.</summary>
	public int PlusRecordCount { get; internal set; }

	/// <summary>Gets or sets the reason playback stopped early, or <c>null</c> when it reached the end.</summary>
	public string? StopReason { get; internal set; }

	/// <summary>Gets the warnings (approximations and ignored features), one per distinct message.</summary>
	public List<string> Warnings { get; } = new();

	/// <summary>Returns how many EMF records of a type were handled with a status.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	/// <returns>The count.</returns>
	public int Count(EmfRecordType type, WmfRecordStatus status) => this.counts.GetValueOrDefault((false, (uint)type, status));

	/// <summary>Returns how many EMF+ records of a type were handled with a status.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	/// <returns>The count.</returns>
	public int Count(EmfPlusRecordKind type, WmfRecordStatus status) => this.counts.GetValueOrDefault((true, (uint)type, status));

	/// <summary>Counts an EMF record.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	internal void Add(EmfRecordType type, WmfRecordStatus status)
		=> this.counts[(false, (uint)type, status)] = this.counts.GetValueOrDefault((false, (uint)type, status)) + 1;

	/// <summary>Counts an EMF+ record.</summary>
	/// <param name="type">The record type.</param>
	/// <param name="status">The status.</param>
	internal void Add(EmfPlusRecordKind type, WmfRecordStatus status)
		=> this.counts[(true, (uint)type, status)] = this.counts.GetValueOrDefault((true, (uint)type, status)) + 1;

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
		IEnumerable<string> parts = this.counts.OrderBy(c => c.Key.Plus).ThenBy(c => c.Key.Type)
			.Select(c => $"{(c.Key.Plus ? ((EmfPlusRecordKind)c.Key.Type).ToString() + "+" : ((EmfRecordType)c.Key.Type).ToString())}{(c.Key.Status == WmfRecordStatus.Played ? string.Empty : "(" + c.Key.Status + ")")}x{c.Value}");
		return $"{this.RecordCount} EMF + {this.PlusRecordCount} EMF+ records: {string.Join(", ", parts)}{(this.StopReason is null ? string.Empty : "; stopped: " + this.StopReason)}";
	}
}
