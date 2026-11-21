// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Represents the resolution supported by a printer.
/// </summary>
public class PrinterResolution
{
	private PrinterResolutionKind kind;

	/// <summary>
	/// Initializes a new instance of the <see cref="PrinterResolution"/> class: a
	/// <see cref="PrinterResolutionKind.Custom"/> resolution of 0 x 0.
	/// </summary>
	public PrinterResolution()
		=> this.kind = PrinterResolutionKind.Custom;

	/// <summary>
	/// Initializes a new instance of the <see cref="PrinterResolution"/> class.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="x">The horizontal resolution, or the kind value for a quality level.</param>
	/// <param name="y">The vertical resolution.</param>
	internal PrinterResolution(PrinterResolutionKind kind, int x, int y)
	{
		this.kind = kind;
		this.X = x;
		this.Y = y;
	}

	/// <summary>
	/// Gets or sets the printer resolution.
	/// </summary>
	/// <exception cref="InvalidEnumArgumentException">The value assigned is not a member of the
	/// <see cref="PrinterResolutionKind"/> enumeration.</exception>
	public PrinterResolutionKind Kind
	{
		get => this.kind;
		set
		{
			if (value is < PrinterResolutionKind.High or > PrinterResolutionKind.Custom)
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(PrinterResolutionKind));
			}

			this.kind = value;
		}
	}

	/// <summary>
	/// Gets or sets the horizontal printer resolution, in dots per inch.
	/// </summary>
	/// <value>
	/// The horizontal resolution in dots per inch if <see cref="Kind"/> is <see cref="PrinterResolutionKind.Custom"/>;
	/// otherwise, a quality value (the <see cref="PrinterResolutionKind"/> value).
	/// </value>
	public int X { get; set; }

	/// <summary>
	/// Gets or sets the vertical printer resolution, in dots per inch.
	/// </summary>
	public int Y { get; set; }

	/// <summary>
	/// Returns a string that describes this <see cref="PrinterResolution"/>.
	/// </summary>
	/// <returns>
	/// <c>[PrinterResolution X=600 Y=600]</c> for a <see cref="PrinterResolutionKind.Custom"/> resolution, otherwise
	/// the kind, for example <c>[PrinterResolution High]</c>.
	/// </returns>
	public override string ToString()
		=> this.kind != PrinterResolutionKind.Custom
			? "[PrinterResolution " + this.kind.ToString() + "]"
			: string.Format(CultureInfo.InvariantCulture, "[PrinterResolution X={0} Y={1}]", this.X, this.Y);

	/// <summary>Returns a copy of this resolution.</summary>
	/// <returns>The copy.</returns>
	internal PrinterResolution Clone() => (PrinterResolution)this.MemberwiseClone();
}
