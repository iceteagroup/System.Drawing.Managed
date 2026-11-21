// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies the size of a piece of paper.
/// </summary>
/// <remarks>
/// Only a <see cref="PaperKind.Custom"/> size can be changed: the setters of <see cref="Width"/>,
/// <see cref="Height"/> and <see cref="PaperName"/> throw <see cref="ArgumentException"/> for a standard kind.
/// </remarks>
public class PaperSize
{
	private int rawKind;
	private string name;
	private int width;
	private int height;

	/// <summary>
	/// Initializes a new instance of the <see cref="PaperSize"/> class: a <see cref="PaperKind.Custom"/> size with
	/// an empty name and no width or height.
	/// </summary>
	public PaperSize()
		: this(PaperKind.Custom, string.Empty, 0, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PaperSize"/> class: a <see cref="PaperKind.Custom"/> size.
	/// </summary>
	/// <param name="name">The name of the paper.</param>
	/// <param name="width">The width of the paper, in hundredths of an inch.</param>
	/// <param name="height">The height of the paper, in hundredths of an inch.</param>
	public PaperSize(string name, int width, int height)
		: this(PaperKind.Custom, name, width, height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PaperSize"/> class of any kind (standard sizes and backends).
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="name">The name.</param>
	/// <param name="width">The width, in hundredths of an inch.</param>
	/// <param name="height">The height, in hundredths of an inch.</param>
	internal PaperSize(PaperKind kind, string? name, int width, int height)
	{
		this.rawKind = (int)kind;
		this.name = name ?? string.Empty;
		this.width = width;
		this.height = height;
	}

	/// <summary>
	/// Gets or sets the height of the paper, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The <see cref="Kind"/> property is not <see cref="PaperKind.Custom"/>.</exception>
	public int Height
	{
		get => this.height;
		set
		{
			this.ThrowIfNotCustom(nameof(this.Height));
			this.height = value;
		}
	}

	/// <summary>
	/// Gets the type of paper.
	/// </summary>
	/// <remarks>
	/// A <see cref="RawKind"/> that is not a <see cref="PaperKind"/> value (a driver-defined paper) is
	/// <see cref="PaperKind.Custom"/>.
	/// </remarks>
	public PaperKind Kind
		=> this.rawKind is >= 0 and <= (int)PaperKind.PrcEnvelopeNumber10Rotated and not (48 or 49)
			? (PaperKind)this.rawKind
			: PaperKind.Custom;

	/// <summary>
	/// Gets or sets the name of the type of paper.
	/// </summary>
	/// <exception cref="ArgumentException">The <see cref="Kind"/> property is not <see cref="PaperKind.Custom"/>.</exception>
	public string PaperName
	{
		get => this.name;
		set
		{
			this.ThrowIfNotCustom(nameof(this.PaperName));
			this.name = value ?? string.Empty;
		}
	}

	/// <summary>
	/// Gets or sets an integer representing one of the <see cref="PaperKind"/> values or a custom value.
	/// </summary>
	public int RawKind
	{
		get => this.rawKind;
		set => this.rawKind = value;
	}

	/// <summary>
	/// Gets or sets the width of the paper, in hundredths of an inch.
	/// </summary>
	/// <exception cref="ArgumentException">The <see cref="Kind"/> property is not <see cref="PaperKind.Custom"/>.</exception>
	public int Width
	{
		get => this.width;
		set
		{
			this.ThrowIfNotCustom(nameof(this.Width));
			this.width = value;
		}
	}

	/// <summary>
	/// Provides information about the <see cref="PaperSize"/> in string form.
	/// </summary>
	/// <returns>A string of the form <c>[PaperSize A4 Kind=A4 Height=1169 Width=827]</c>.</returns>
	public override string ToString()
		=> string.Format(
			CultureInfo.InvariantCulture,
			"[PaperSize {0} Kind={1} Height={2} Width={3}]",
			this.name,
			this.Kind,
			this.height,
			this.width);

	/// <summary>Returns a copy of this paper size.</summary>
	/// <returns>The copy.</returns>
	internal PaperSize Clone() => (PaperSize)this.MemberwiseClone();

	private void ThrowIfNotCustom(string property)
	{
		if (this.Kind != PaperKind.Custom)
		{
			throw new ArgumentException($"{property} can only be set when Kind is PaperKind.Custom.", "value");
		}
	}
}
