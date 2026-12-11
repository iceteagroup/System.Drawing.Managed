// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Paint;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Classes derived from this abstract base class define objects used to fill the
/// interiors of graphical shapes such as rectangles, ellipses, pies, polygons, and paths.
/// </summary>
public abstract class Brush : MarshalByRefObject, ICloneable, IDisposable
{
	// The handle of SetNativeBrush (kept, not used).
	private IntPtr nativeBrush;

	/// <summary>
	/// Initializes a new instance of the <see cref="Brush"/> class.
	/// </summary>
	protected Brush()
		: this(BrushType.SolidColor, false)
	{
	}

	private protected Brush(BrushType brushType, bool immutable)
	{
		this.BrushType = brushType;
		this.Immutable = immutable;

		// A brush holds no resource a finalizer would have to release (the finalizer only exists for compatibility
		// with the System.Drawing.Common API). A brush that is never disposed must not wait in the finalizer queue
		// and survive a garbage collection for it.
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="Brush"/> class.
	/// </summary>
	~Brush() => this.Dispose(false);

	internal bool Immutable { get; private set; }

	internal BrushType BrushType { get; set; }

	internal bool IsDisposed { get; set; }

	/// <inheritdoc/>
	public abstract object Clone();

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Returns the engine paint source of this brush for one drawing call, or <see langword="null"/> for a solid colour
	/// (returned in <paramref name="solidArgb"/>, so solid fills allocate nothing).
	/// </summary>
	/// <param name="graphics">The graphics that draws (rendering origin, interpolation mode).</param>
	/// <param name="worldToDevice">The transformation from world to device coordinates.</param>
	/// <param name="pixelOffset">The pixel centre offset of the drawing (0 or 0.5).</param>
	/// <param name="solidArgb">The straight ARGB colour when the brush is a solid colour.</param>
	/// <returns>The paint source, or <see langword="null"/>.</returns>
	internal abstract IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb);

	/// <summary>Converts GDI+ blend factors to the engine form.</summary>
	/// <param name="blend">The blend.</param>
	/// <returns>The engine blend, or <see langword="null"/>.</returns>
	private protected static GradientBlend? ToGradientBlend(Blend? blend)
	{
		if (blend?.Factors == null || blend.Positions == null || blend.Factors.Length < 2 || blend.Factors.Length != blend.Positions.Length)
		{
			return null;
		}

		try
		{
			return new GradientBlend(blend.Factors, blend.Positions);
		}
		catch (ArgumentException)
		{
			// GDI+ validates the blend when it is set; a blend changed afterwards through its arrays is ignored.
			return null;
		}
	}

	/// <summary>Converts a GDI+ colour blend to the engine form.</summary>
	/// <param name="colors">The colour blend.</param>
	/// <returns>The engine colour blend, or <see langword="null"/>.</returns>
	private protected static GradientColorBlend? ToGradientColorBlend(ColorBlend? colors)
	{
		if (colors?.Colors == null || colors.Positions == null || colors.Colors.Length < 2 || colors.Colors.Length != colors.Positions.Length)
		{
			return null;
		}

		uint[] argb = new uint[colors.Colors.Length];
		for (int i = 0; i < argb.Length; i++)
		{
			argb[i] = (uint)colors.Colors[i].ToArgb();
		}

		try
		{
			return new GradientColorBlend(argb, colors.Positions);
		}
		catch (ArgumentException)
		{
			return null;
		}
	}

	private protected void CheckImmutable()
	{
		if (!this.Immutable)
		{
			return;
		}

		throw GdiPlusStatus.ImmutableObject("Brush");
	}

	/// <summary>
	/// Sets the native GDI+ brush of a brush that wraps one (System.Drawing.Common compatibility).
	/// </summary>
	/// <param name="brush">The handle of the native brush.</param>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para><para>SDM draws with its own engine: the handle is kept but not used.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	protected internal void SetNativeBrush(IntPtr brush) => this.nativeBrush = brush;

	/// <summary>Releases the resources of this <see cref="Brush"/>.</summary>
	/// <param name="disposing"><see langword="true"/> from <see cref="Dispose()"/>, <see langword="false"/> from the finalizer.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (this.IsDisposed)
		{
			return;
		}

		if (!disposing)
		{
			// The finalizer of a stock brush must not throw.
			this.Immutable = false;
		}
		else if (this.Immutable)
		{
			// GDI+ (System.Drawing.Common) refuses to dispose a stock brush.
			throw GdiPlusStatus.ImmutableObject("Brush");
		}

		this.IsDisposed = true;
	}
}
