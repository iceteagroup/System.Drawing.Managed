// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>A logical pen of EMR_CREATEPEN ([MS-EMF] 2.2.19 LogPen) or EMR_EXTCREATEPEN (2.2.20 LogPenEx).</summary>
internal sealed class EmfPen : WmfObject
{
	/// <summary>PS_GEOMETRIC.</summary>
	public const int Geometric = 0x00010000;

	/// <summary>The default pen of a device context (BLACK_PEN).</summary>
	public static readonly EmfPen Default = new() { Style = 0, Width = 0, Color = 0 };

	/// <summary>Gets the PenStyle value, with the type, end cap and join flags.</summary>
	public int Style { get; init; }

	/// <summary>Gets the line style (PS_SOLID ... PS_ALTERNATE).</summary>
	public int LineStyle => this.Style & 0x0F;

	/// <summary>Gets a value indicating whether the pen is geometric (its width is in logical units).</summary>
	public bool IsGeometric => (this.Style & 0x000F0000) == Geometric || (this.IsLogPen && this.Width > 1);

	/// <summary>Gets a value indicating whether the pen comes from EMR_CREATEPEN (a LogPen).</summary>
	public bool IsLogPen { get; init; }

	/// <summary>Gets the width in logical units (geometric pens) or pixels (cosmetic pens).</summary>
	public float Width { get; init; }

	/// <summary>Gets the COLORREF.</summary>
	public uint Color { get; init; }

	/// <summary>Gets the brush style of a geometric pen (BS_SOLID, BS_HATCHED, BS_PATTERN, BS_DIBPATTERN...).</summary>
	public int BrushStyle { get; init; }

	/// <summary>Gets the hatch style of a hatched geometric pen.</summary>
	public int Hatch { get; init; }

	/// <summary>Gets the pattern of a pattern geometric pen, or <c>null</c>.</summary>
	public WmfRaster? Pattern { get; init; }

	/// <summary>Gets the dash and gap lengths of PS_USERSTYLE, or <c>null</c>.</summary>
	public float[]? UserStyle { get; init; }
}
