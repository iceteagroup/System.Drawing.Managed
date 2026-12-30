// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Text;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents the internal data of a graphics container. This class is used when saving the state of
/// a <see cref="Graphics"/> object using the <see cref="Graphics.BeginContainer()"/> and
/// <see cref="Graphics.EndContainer(GraphicsContainer)"/> methods.
/// This class cannot be inherited.
/// </summary>
public sealed class GraphicsContainer : MarshalByRefObject
{
	// Fields to store the state of the Graphics object
	private readonly System.Numerics.Matrix3x2 transform;
	private readonly Region clip;
	private readonly Region? containerClip;
	private readonly System.Numerics.Matrix3x2 containerTransform;
	private readonly SmoothingMode smoothingMode;
	private readonly CompositingMode compositingMode;
	private readonly CompositingQuality compositingQuality;
	private readonly InterpolationMode interpolationMode;
	private readonly PixelOffsetMode pixelOffsetMode;
	private readonly bool strictPixelOffset;
	private readonly bool crispRoundedRectangles;
	private readonly bool additiveBlending;
	private readonly float blurRadius;
	private readonly bool? fractionalGridFitAdvances;
	private readonly TextSubpixelOrder textSubpixelOrder;
	private readonly float textGamma;
	private readonly float textEnhancedContrast;
	private readonly Text.TextLayoutMode? textLayoutMode;
	private readonly CssTextOptions? cssTextOptions;
	private readonly ImagePixelConvention imagePixelConvention;
	private readonly bool useBoxFilter;
	private readonly Point renderingOrigin;
	private readonly int textContrast;
	private readonly float pageScale;
	private readonly GraphicsUnit pageUnit;
	private readonly TextRenderingHint textRenderingHint;
	private readonly GraphicsType graphicsType;

	// Constructor to capture the current state of the Graphics object
	internal GraphicsContainer(Graphics graphics)
	{
		this.transform = graphics.TransformElements;

		// Capture the current clipping region in device coordinates (a copy)
		this.clip = graphics.GetDeviceClip();
		this.containerClip = graphics.GetContainerClip();
		this.containerTransform = graphics.ContainerTransform;

		// Store rendering settings
		this.smoothingMode = graphics.SmoothingMode;
		this.compositingMode = graphics.CompositingMode;
		this.compositingQuality = graphics.CompositingQuality;
		this.interpolationMode = graphics.InterpolationMode;
		this.pixelOffsetMode = graphics.PixelOffsetMode;
		this.strictPixelOffset = graphics.StrictPixelOffset;
		this.crispRoundedRectangles = graphics.CrispRoundedRectangles;
		this.additiveBlending = graphics.AdditiveBlending;
		this.blurRadius = graphics.BlurRadius;
		this.fractionalGridFitAdvances = graphics.FractionalGridFitAdvancesOverride;
		this.textSubpixelOrder = graphics.TextSubpixelOrder;
		this.textGamma = graphics.TextGamma;
		this.textEnhancedContrast = graphics.TextEnhancedContrast;
		this.textLayoutMode = graphics.TextLayoutModeOverride;
		this.cssTextOptions = graphics.CssTextOptionsSnapshot;
		this.imagePixelConvention = graphics.ImagePixelConvention;
		this.useBoxFilter = graphics.UseBoxFilter;
		this.renderingOrigin = graphics.RenderingOrigin;
		this.textContrast = graphics.TextContrast;
		this.pageScale = graphics.PageScale;
		this.pageUnit = graphics.PageUnit;
		this.textRenderingHint = graphics.TextRenderingHint;
		this.graphicsType = graphics.GraphicsType;
	}

	/// <summary>
	/// Gets the translation of the world transformation saved by this snapshot (the transformation of the level that
	/// was current when the container or the state was saved), for <see cref="Graphics.GetContextInfo(out PointF)"/>.
	/// </summary>
	internal PointF TransformOffset => new(this.transform.M31, this.transform.M32);

	// Method to restore the state to a Graphics object
	internal void Restore(Graphics graphics)
	{
		// Restore the transformation matrix
		graphics.RestoreTransform(this.transform);

		// Restore the clipping region (in device coordinates, independent of the transformation)
		// (the graphics takes the regions over: a snapshot is restored once, then it has left the stack of states)
		graphics.RestoreDeviceClip(this.clip);
		graphics.SetContainerClip(this.containerClip);
		graphics.ContainerTransform = this.containerTransform;

		// Restore rendering settings
		graphics.SmoothingMode = this.smoothingMode;
		graphics.CompositingMode = this.compositingMode;
		graphics.CompositingQuality = this.compositingQuality;
		graphics.InterpolationMode = this.interpolationMode;
		graphics.PixelOffsetMode = this.pixelOffsetMode;
		graphics.StrictPixelOffset = this.strictPixelOffset;
		graphics.CrispRoundedRectangles = this.crispRoundedRectangles;
		graphics.AdditiveBlending = this.additiveBlending;
		graphics.BlurRadius = this.blurRadius;
		graphics.FractionalGridFitAdvancesOverride = this.fractionalGridFitAdvances;
		graphics.TextSubpixelOrder = this.textSubpixelOrder;
		graphics.TextGamma = this.textGamma;
		graphics.TextEnhancedContrast = this.textEnhancedContrast;
		graphics.TextLayoutModeOverride = this.textLayoutMode;
		graphics.CssTextOptionsSnapshot = this.cssTextOptions;
		graphics.ImagePixelConvention = this.imagePixelConvention;
		graphics.UseBoxFilter = this.useBoxFilter;
		graphics.RenderingOrigin = this.renderingOrigin;
		graphics.TextContrast = this.textContrast;
		graphics.PageScale = this.pageScale;
		graphics.PageUnit = this.pageUnit;
		graphics.TextRenderingHint = this.textRenderingHint;
		graphics.GraphicsType = this.graphicsType;
	}
}
