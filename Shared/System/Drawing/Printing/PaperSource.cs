// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies the paper tray from which the printer gets paper.
/// </summary>
public class PaperSource
{
	private string name;
	private int rawKind;

	/// <summary>
	/// Initializes a new instance of the <see cref="PaperSource"/> class: a <see cref="PaperSourceKind.Custom"/>
	/// source with an empty name.
	/// </summary>
	public PaperSource()
		: this(PaperSourceKind.Custom, string.Empty)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PaperSource"/> class.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="name">The name.</param>
	internal PaperSource(PaperSourceKind kind, string? name)
	{
		this.rawKind = (int)kind;
		this.name = name ?? string.Empty;
	}

	/// <summary>
	/// Gets the paper source.
	/// </summary>
	/// <remarks>
	/// A <see cref="RawKind"/> of 257 (the first driver-defined bin) or more is <see cref="PaperSourceKind.Custom"/>.
	/// </remarks>
	public PaperSourceKind Kind
		=> this.rawKind >= (int)PaperSourceKind.Custom ? PaperSourceKind.Custom : (PaperSourceKind)this.rawKind;

	/// <summary>
	/// Gets or sets the integer representing one of the <see cref="PaperSourceKind"/> values or a custom value.
	/// </summary>
	public int RawKind
	{
		get => this.rawKind;
		set => this.rawKind = value;
	}

	/// <summary>
	/// Gets or sets the name of the paper source.
	/// </summary>
	public string SourceName
	{
		get => this.name;
		set => this.name = value ?? string.Empty;
	}

	/// <summary>
	/// Provides information about the <see cref="PaperSource"/> in string form.
	/// </summary>
	/// <returns>A string of the form <c>[PaperSource Automatically Select Kind=FormSource]</c>.</returns>
	public override string ToString()
		=> string.Format(CultureInfo.InvariantCulture, "[PaperSource {0} Kind={1}]", this.name, this.Kind);

	/// <summary>Returns a copy of this paper source.</summary>
	/// <returns>The copy.</returns>
	internal PaperSource Clone() => (PaperSource)this.MemberwiseClone();
}
