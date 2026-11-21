// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// An immutable glyph outline: verbs and points, in font units with y up (TrueType and CFF convention) unless it was
/// created scaled by <see cref="GlyphOutlineCache"/>. Replays into any <see cref="IPathSink"/> through a transform.
/// </summary>
internal sealed class GlyphOutline
{
	/// <summary>The empty outline (spaces, missing or broken glyphs).</summary>
	public static readonly GlyphOutline Empty = new([], [], RectangleF.Empty, RectangleF.Empty);

	private readonly OutlineVerb[] verbs;
	private readonly PointF[] points;

	internal GlyphOutline(OutlineVerb[] verbs, PointF[] points, RectangleF controlBounds, RectangleF bounds, float hintedAdvance = float.NaN, byte dropout = 0)
	{
		this.verbs = verbs;
		this.points = points;
		this.ControlBounds = controlBounds;
		this.Bounds = bounds;
		this.HintedAdvance = hintedAdvance;
		this.Dropout = dropout;
	}

	/// <summary>
	/// Gets the dropout control a hinted outline asks for when it is scan converted aliased (TrueType
	/// <c>SCANCTRL</c>/<c>SCANTYPE</c>): 0 none, 1 simple, 2 smart.
	/// </summary>
	public byte Dropout { get; }

	/// <summary>
	/// Gets the advance width in pixels of a glyph outline created for a grid-fitted size (the hinted advance, or the
	/// rounded scaled advance when the glyph could not be hinted); NaN for other outlines.
	/// </summary>
	public float HintedAdvance { get; }

	/// <summary>Gets the verbs.</summary>
	public ReadOnlySpan<OutlineVerb> Verbs => this.verbs;

	/// <summary>Gets the points (one per MoveTo/LineTo, two per QuadraticTo, three per CubicTo).</summary>
	public ReadOnlySpan<PointF> Points => this.points;

	/// <summary>Gets a value indicating whether the outline has no figures.</summary>
	public bool IsEmpty => this.verbs.Length == 0;

	/// <summary>Gets the bounds of all on- and off-curve points (what the TrueType glyph header stores).</summary>
	public RectangleF ControlBounds { get; }

	/// <summary>Gets the exact bounds of the curves (curve extrema included).</summary>
	public RectangleF Bounds { get; }

	/// <summary>Gets an estimate of the memory held by this outline, in bytes.</summary>
	public int EstimatedSize => 64 + this.verbs.Length + (this.points.Length * 8);

	/// <summary>Replays the outline into <paramref name="sink"/> unchanged.</summary>
	public void Replay(IPathSink sink) => this.Replay(sink, Matrix3x2.Identity);

	/// <summary>Replays the outline into <paramref name="sink"/>, transforming every point.</summary>
	public void Replay(IPathSink sink, Matrix3x2 transform)
	{
		Arguments.ThrowIfNull(sink);
		bool identity = transform.IsIdentity;
		PointF T(PointF p) => identity ? p : new PointF(
			(p.X * transform.M11) + (p.Y * transform.M21) + transform.M31,
			(p.X * transform.M12) + (p.Y * transform.M22) + transform.M32);

		int pi = 0;
		foreach (OutlineVerb verb in this.verbs)
		{
			switch (verb)
			{
				case OutlineVerb.MoveTo:
					sink.MoveTo(T(this.points[pi++]));
					break;
				case OutlineVerb.LineTo:
					sink.LineTo(T(this.points[pi++]));
					break;
				case OutlineVerb.QuadraticTo:
					sink.QuadraticTo(T(this.points[pi]), T(this.points[pi + 1]));
					pi += 2;
					break;
				case OutlineVerb.CubicTo:
					sink.CubicTo(T(this.points[pi]), T(this.points[pi + 1]), T(this.points[pi + 2]));
					pi += 3;
					break;
				default:
					sink.Close();
					break;
			}
		}
	}

	/// <summary>Returns this outline (sharing its data) with <see cref="HintedAdvance"/> set.</summary>
	/// <param name="advance">The advance width in pixels.</param>
	/// <param name="dropout">The dropout control (see <see cref="Dropout"/>).</param>
	/// <returns>The outline.</returns>
	public GlyphOutline WithHintedAdvance(float advance, byte dropout = 0) => new(this.verbs, this.points, this.ControlBounds, this.Bounds, advance, dropout);

	/// <summary>Returns a copy of this outline with every point transformed.</summary>
	public GlyphOutline Transform(Matrix3x2 transform)
	{
		var builder = new GlyphOutlineBuilder();
		this.Replay(builder, transform);
		return builder.ToOutline();
	}
}
