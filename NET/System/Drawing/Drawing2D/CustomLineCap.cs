// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a custom user-defined line cap.
/// </summary>
/// <remarks>
/// The cap is defined in cap space: the origin is the end point of the line and the positive y-axis points away from
/// the line along its direction; units are pen widths times <see cref="WidthScale"/>.
/// </remarks>
public class CustomLineCap : MarshalByRefObject, ICloneable, IDisposable
{
	private readonly GraphicsPath? fillPath;
	private readonly GraphicsPath? strokePath;
	private LineCap baseCap;
	private float baseInset;
	private LineJoin strokeJoin;
	private float widthScale = 1F;
	private LineCap strokeStartCap;
	private LineCap strokeEndCap;
	private CustomCapDescription? description;
	private bool isDisposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomLineCap"/> class with the specified outline and fill.
	/// </summary>
	/// <param name="fillPath">A <see cref="GraphicsPath"/> that defines the fill for the custom cap.</param>
	/// <param name="strokePath">A <see cref="GraphicsPath"/> that defines the outline of the custom cap.</param>
	public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath)
		: this(fillPath, strokePath, LineCap.Flat)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomLineCap"/> class from the specified existing
	/// <see cref="LineCap"/> enumeration with the specified outline and fill.
	/// </summary>
	/// <param name="fillPath">A <see cref="GraphicsPath"/> that defines the fill for the custom cap.</param>
	/// <param name="strokePath">A <see cref="GraphicsPath"/> that defines the outline of the custom cap.</param>
	/// <param name="baseCap">The line cap from which to create the custom cap.</param>
	public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap)
		: this(fillPath, strokePath, baseCap, 0F)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomLineCap"/> class from the specified existing
	/// <see cref="LineCap"/> enumeration with the specified outline, fill, and inset.
	/// </summary>
	/// <param name="fillPath">A <see cref="GraphicsPath"/> that defines the fill for the custom cap.</param>
	/// <param name="strokePath">A <see cref="GraphicsPath"/> that defines the outline of the custom cap.</param>
	/// <param name="baseCap">The line cap from which to create the custom cap.</param>
	/// <param name="baseInset">The distance between the cap and the line.</param>
	/// <exception cref="ArgumentException">Both paths are null, or <paramref name="baseCap"/> is not a basic cap.</exception>
	public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap, float baseInset)
	{
		if ((fillPath == null && strokePath == null) || baseCap is not (LineCap.Flat or LineCap.Square or LineCap.Round or LineCap.Triangle))
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		this.fillPath = (GraphicsPath?)fillPath?.Clone();
		this.strokePath = (GraphicsPath?)strokePath?.Clone();
		this.baseCap = baseCap;
		this.baseInset = baseInset;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomLineCap"/> class for derived caps without paths.
	/// </summary>
	private protected CustomLineCap()
	{
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="CustomLineCap"/> class.
	/// </summary>
	~CustomLineCap() => this.Dispose(false);

	/// <summary>
	/// Gets or sets the <see cref="LineCap"/> enumeration on which this <see cref="CustomLineCap"/> is based.
	/// </summary>
	public LineCap BaseCap
	{
		get => this.baseCap;
		set
		{
			if (value is not (LineCap.Flat or LineCap.Square or LineCap.Round or LineCap.Triangle))
			{
				throw new ArgumentException("Parameter is not valid.");
			}

			this.baseCap = value;
			this.Invalidate();
		}
	}

	/// <summary>
	/// Gets or sets the distance between the cap and the line.
	/// </summary>
	public float BaseInset
	{
		get => this.baseInset;
		set
		{
			this.baseInset = value;
			this.Invalidate();
		}
	}

	/// <summary>
	/// Gets or sets the <see cref="LineJoin"/> enumeration that determines how lines that compose this
	/// <see cref="CustomLineCap"/> object are joined.
	/// </summary>
	public LineJoin StrokeJoin
	{
		get => this.strokeJoin;
		set
		{
			this.strokeJoin = value;
			this.Invalidate();
		}
	}

	/// <summary>Gets the fill path of the cap (not a copy: it must not be changed), or <see langword="null"/>.</summary>
	internal GraphicsPath? FillPath => this.fillPath;

	/// <summary>Gets the outline path of the cap (not a copy: it must not be changed), or <see langword="null"/>.</summary>
	internal GraphicsPath? StrokePath => this.strokePath;

	/// <summary>Gets the caps of the start and the end of the outline (see <see cref="GetStrokeCaps"/>).</summary>
	internal (LineCap Start, LineCap End) StrokeCaps => (this.strokeStartCap, this.strokeEndCap);

	/// <summary>
	/// Gets or sets the amount by which to scale this <see cref="CustomLineCap"/> class object with respect to the
	/// width of the <see cref="Pen"/> object.
	/// </summary>
	public float WidthScale
	{
		get => this.widthScale;
		set
		{
			this.widthScale = value;
			this.Invalidate();
		}
	}

	/// <inheritdoc/>
	public object Clone() => this.CloneCore();

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Gets the caps used to start and end lines that make up this custom cap.
	/// </summary>
	/// <param name="startCap">The cap used at the start of the lines.</param>
	/// <param name="endCap">The cap used at the end of the lines.</param>
	public void GetStrokeCaps(out LineCap startCap, out LineCap endCap)
	{
		startCap = this.strokeStartCap;
		endCap = this.strokeEndCap;
	}

	/// <summary>
	/// Sets the caps used to start and end lines that make up this custom cap.
	/// </summary>
	/// <param name="startCap">The cap used at the start of the lines.</param>
	/// <param name="endCap">The cap used at the end of the lines.</param>
	public void SetStrokeCaps(LineCap startCap, LineCap endCap)
	{
		this.strokeStartCap = startCap;
		this.strokeEndCap = endCap;
		this.Invalidate();
	}

	/// <summary>Returns the engine description of the cap (cached until the cap changes).</summary>
	/// <returns>The description.</returns>
	internal CustomCapDescription GetDescription()
		=> this.description ??= this.CreateDescription();

	/// <summary>Creates the engine description of the cap.</summary>
	/// <returns>The description.</returns>
	private protected virtual CustomCapDescription CreateDescription()
	{
		PathGeometry? fill = this.fillPath?.ToGeometry();
		if (fill != null)
		{
			fill.FillRule = FillRule.NonZero;
		}

		return new CustomCapDescription
		{
			FillPath = fill,
			StrokePath = this.strokePath?.ToGeometry(),
			BaseCap = (CapStyle)this.baseCap,
			BaseInset = this.baseInset,
			WidthScale = this.widthScale,
			StrokeJoin = (JoinStyle)this.strokeJoin,
			StrokeStartCap = BasicCap(this.strokeStartCap),
			StrokeEndCap = BasicCap(this.strokeEndCap),
		};
	}

	/// <summary>Returns a copy of this cap.</summary>
	/// <returns>The copy.</returns>
	private protected virtual CustomLineCap CloneCore()
	{
		CustomLineCap copy = new(this.fillPath, this.strokePath, this.baseCap, this.baseInset);
		this.CopyTo(copy);
		return copy;
	}

	/// <summary>Copies the settings shared by all caps to <paramref name="copy"/>.</summary>
	/// <param name="copy">The copy.</param>
	private protected void CopyTo(CustomLineCap copy)
	{
		copy.baseCap = this.baseCap;
		copy.baseInset = this.baseInset;
		copy.strokeJoin = this.strokeJoin;
		copy.widthScale = this.widthScale;
		copy.strokeStartCap = this.strokeStartCap;
		copy.strokeEndCap = this.strokeEndCap;
	}

	/// <summary>Discards the cached description after a change.</summary>
	private protected void Invalidate() => this.description = null;

	/// <summary>
	/// Releases the resources used by this cap.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release managed resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (!this.isDisposed)
		{
			if (disposing)
			{
				this.fillPath?.Dispose();
				this.strokePath?.Dispose();
			}

			this.isDisposed = true;
		}
	}

	private static CapStyle BasicCap(LineCap cap)
		=> cap is LineCap.Square or LineCap.Round or LineCap.Triangle ? (CapStyle)cap : CapStyle.Flat;
}
