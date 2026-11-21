// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>The result of stroking a path: a polygon to fill with the non-zero rule, and for hairline pens the
/// device-space polylines to draw one pixel wide.</summary>
internal sealed class StrokeResult
{
	internal StrokeResult(Polygon polygon, Polylines? hairlines)
	{
		this.Polygon = polygon;
		this.Hairlines = hairlines;
	}

	/// <summary>Gets the outline to fill (non-zero), in device space. For hairline pens it holds only anchor and
	/// custom caps.</summary>
	public Polygon Polygon { get; }

	/// <summary>Gets the hairlines (device space, drawn one pixel wide), or null when the pen is not a hairline.</summary>
	public Polylines? Hairlines { get; }

	/// <summary>Gets a value indicating whether the pen was drawn as a hairline.</summary>
	public bool IsHairline => this.Hairlines != null;

	/// <summary>Gets a value indicating whether nothing is drawn.</summary>
	public bool IsEmpty => this.Polygon.Contours.Count == 0 && (this.Hairlines == null || this.Hairlines.FigureCount == 0);
}
