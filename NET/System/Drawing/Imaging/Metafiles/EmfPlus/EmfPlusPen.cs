// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>A pen object ([MS-EMFPLUS] 2.2.1.7 EmfPlusPen): an SDM pen and the unit of its width.</summary>
internal sealed class EmfPlusPen : IDisposable
{
	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlusPen"/> class.
	/// </summary>
	/// <param name="pen">The pen, with its width in <paramref name="unit"/>.</param>
	/// <param name="unit">The unit of the width.</param>
	public EmfPlusPen(Pen pen, GraphicsUnit unit)
	{
		this.Pen = pen;
		this.Width = pen.Width;
		this.Unit = unit;
	}

	/// <summary>Gets the pen; its width is set to world units before each use.</summary>
	public Pen Pen { get; }

	/// <summary>Gets the width in <see cref="Unit"/>.</summary>
	public float Width { get; }

	/// <summary>Gets the unit of the width.</summary>
	public GraphicsUnit Unit { get; }

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Pen.Dispose();
	}
}

/// <summary>A font object ([MS-EMFPLUS] 2.2.1.5 EmfPlusFont).</summary>
internal sealed class EmfPlusFont : IDisposable
{
	private Font? cached;
	private float cachedSize;
	private FontTextRecord cachedSettings;

	/// <summary>Gets the family.</summary>
	public required FontFamily Family { get; init; }

	/// <summary>Gets the em size in <see cref="Unit"/>.</summary>
	public float EmSize { get; init; }

	/// <summary>Gets the unit of the size.</summary>
	public GraphicsUnit Unit { get; init; }

	/// <summary>Gets the style.</summary>
	public FontStyle Style { get; init; }

	/// <summary>Returns a font of the family with an em size in world units, cached per size.</summary>
	/// <param name="emSize">The em size in world units.</param>
	/// <param name="settings">The weight, letter spacing and line height, or the default value for none.</param>
	/// <returns>The font, owned by this object.</returns>
	public Font GetFont(float emSize, FontTextRecord settings = default)
	{
		emSize = MathCompat.Clamp(emSize, 0.01f, 1e6f);
		if (this.cached is null || this.cachedSize != emSize || this.cachedSettings != settings)
		{
			this.cached?.Dispose();
			this.cached = settings.CreateFont(this.Family, emSize, this.Style);
			this.cachedSize = emSize;
			this.cachedSettings = settings;
		}

		return this.cached;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		this.cached?.Dispose();
		this.cached = null;
	}
}
