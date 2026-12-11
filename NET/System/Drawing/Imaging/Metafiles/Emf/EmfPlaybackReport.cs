// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>Diagnostics of one EMF/EMF+ playback, for tests and tools.</summary>
internal sealed class EmfPlaybackReport
{
	private readonly Dictionary<(bool Plus, uint Type, WmfRecordStatus Status), int> counts = new();
	private readonly EmfPlaybackReport root;
	private int treeRecords;
	private int treePlusRecords;

	/// <summary>Initializes a new instance of the <see cref="EmfPlaybackReport"/> class.</summary>
	public EmfPlaybackReport()
		: this(null)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlaybackReport"/> class for the playback of a metafile nested in
	/// another one: the record budget (<see cref="EmfLimits.MaxRecords"/>, <see cref="EmfLimits.MaxPlusRecords"/>) is
	/// shared with <paramref name="parent"/> and everything nested in the same playback, so that nesting multiplies
	/// neither the work nor the limit.
	/// </summary>
	/// <param name="parent">The report of the playback the metafile is nested in, or <see langword="null"/>.</param>
	internal EmfPlaybackReport(EmfPlaybackReport? parent)
	{
		this.root = parent?.root ?? this;
	}

	/// <summary>Gets or sets the number of EMF records read (EMR_EOF included).</summary>
	public int RecordCount { get; internal set; }

	/// <summary>Gets or sets the number of EMF+ records read.</summary>
	public int PlusRecordCount { get; internal set; }

	/// <summary>Gets or sets the reason playback stopped early, or <c>null</c> when it reached the end.</summary>
	public string? StopReason { get; internal set; }

	/// <summary>Gets the warnings (approximations and ignored features), one per distinct message.</summary>
	public List<string> Warnings { get; } = new();

	/// <summary>Gets the number of EMF records read by the whole playback tree (this playback and every metafile nested in the same one).</summary>
	internal int TreeRecordCount => this.root.treeRecords;

	/// <summary>Gets a value indicating whether the EMF record budget of the whole playback tree is used up.</summary>
	internal bool RecordBudgetExhausted => this.root.treeRecords >= EmfLimits.MaxRecords;

	/// <summary>Gets a value indicating whether the EMF+ record budget of the whole playback tree is used up.</summary>
	internal bool PlusRecordBudgetExhausted => this.root.treePlusRecords >= EmfLimits.MaxPlusRecords;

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

	/// <summary>Counts one EMF record read, against this playback and the shared budget.</summary>
	internal void CountRecord()
	{
		this.RecordCount++;
		this.root.treeRecords++;
	}

	/// <summary>
	/// Counts one record of a WMF nested in this playback (an EMF+ image object) against the shared record budget,
	/// without counting it as a record of this playback.
	/// </summary>
	internal void CountNestedWmfRecord() => this.root.treeRecords++;

	/// <summary>Counts one EMF+ record read, against this playback and the shared budget.</summary>
	internal void CountPlusRecord()
	{
		this.PlusRecordCount++;
		this.root.treePlusRecords++;
	}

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
