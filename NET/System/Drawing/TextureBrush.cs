// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="TextureBrush" /> class is a <see cref="Brush" /> object that
/// uses an image to fill the interior of a shape. This class cannot be inherited.
/// </summary>
public sealed class TextureBrush : Brush
{
	private readonly RectangleF dstRect;
	private readonly TextureDescription texture;
	private Matrix3x2 transform = Matrix3x2.Identity;
	private WrapMode wrapMode;
	private InterpolationMode interpolationMode = InterpolationMode.Bilinear;

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image.
	/// </summary>
	/// <param name="bitmap">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	public TextureBrush(Image bitmap)
		: this(bitmap, new RectangleF(Point.Empty, bitmap.Size))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image
	/// and bounding rectangle.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="RectangleF" /> structure that represents the bounding rectangle for
	/// this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, RectangleF dstRect)
		: this(image, WrapMode.Tile, dstRect)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image
	/// and bounding rectangle.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="Rectangle" /> structure that represents the bounding rectangle for
	/// this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, Rectangle dstRect)
		: this(image, WrapMode.Tile, dstRect)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image and wrap mode.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="wrapMode">
	/// A <see cref="Drawing2D.WrapMode" /> enumeration that specifies how this <see cref="TextureBrush" /> object is tiled.
	/// </param>
	public TextureBrush(Image image, WrapMode wrapMode)
		: this(image, wrapMode, new RectangleF(Point.Empty, image.Size))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image, wrap mode,
	/// and bounding rectangle.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="wrapMode">
	/// A <see cref="Drawing2D.WrapMode" /> enumeration that specifies how this <see cref="TextureBrush" /> object is tiled.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="RectangleF" /> structure that represents the bounding rectangle for
	/// this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, WrapMode wrapMode, RectangleF dstRect)
		: base(BrushType.TextureFill, false)
	{
		Arguments.ThrowIfNull(image);

		this.Image = image;
		this.WrapMode = wrapMode;
		this.dstRect = dstRect;
		this.texture = CreateTexture(image, dstRect, null);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image, wrap mode,
	/// and bounding rectangle.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="wrapMode">
	/// A <see cref="Drawing2D.WrapMode" /> enumeration that specifies how this <see cref="TextureBrush" /> object is tiled.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="Rectangle" /> structure that represents the bounding rectangle for
	/// this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, WrapMode wrapMode, Rectangle dstRect)
		: this(image, wrapMode, (RectangleF)dstRect)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image, bounding
	/// rectangle, and image attributes.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="RectangleF" /> structure that represents the bounding rectangle for this <see cref="TextureBrush" /> object.
	/// </param>
	/// <param name="imageAttr">
	/// An <see cref="Imaging.ImageAttributes" /> object that contains additional information about the image used
	/// by this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, RectangleF dstRect, ImageAttributes? imageAttr)
		: base(BrushType.TextureFill, false)
	{
		Arguments.ThrowIfNull(image);

		this.Image = image;
		this.WrapMode = imageAttr?.WrapMode ?? WrapMode.Tile;
		this.ImageAttributes = imageAttr;
		this.dstRect = dstRect;
		this.texture = CreateTexture(image, dstRect, imageAttr);
	}

	private TextureBrush(TextureBrush other)
		: base(BrushType.TextureFill, false)
	{
		this.Image = (Image)other.Image.Clone();
		this.wrapMode = other.wrapMode;
		this.interpolationMode = other.interpolationMode;
		this.ImageAttributes = other.ImageAttributes;
		this.dstRect = other.dstRect;

		// The texels are shared, but each brush configures its own description (wrap mode, transform) when it paints:
		// a clone used on another thread must not change the description of the original under it.
		this.texture = new TextureDescription(other.texture);
		this.transform = other.transform;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TextureBrush"/> class that uses the specified image, bounding
	/// rectangle, and image attributes.
	/// </summary>
	/// <param name="image">
	/// The <see cref="Image" /> object with which this <see cref="TextureBrush" /> object fills interiors.
	/// </param>
	/// <param name="dstRect">
	/// A <see cref="Rectangle" /> structure that represents the bounding rectangle for
	/// this <see cref="TextureBrush" /> object.
	/// </param>
	/// <param name="imageAttr">
	/// An <see cref="Imaging.ImageAttributes" /> object that contains additional information about the image used
	/// by this <see cref="TextureBrush" /> object.
	/// </param>
	public TextureBrush(Image image, Rectangle dstRect, ImageAttributes? imageAttr)
		: this(image, (RectangleF)dstRect, imageAttr)
	{
	}

	/// <summary>
	/// Gets or sets a copy of the <see cref="Matrix" /> object that defines a local geometric transformation for the image associated with this <see cref="TextureBrush" /> object.
	/// </summary>
	/// <returns>A copy of the <see cref="Matrix" /> object that defines a geometric transformation that applies only to fills drawn by using this <see cref="TextureBrush" /> object.</returns>
	public Matrix Transform
	{
		get => new(this.transform);
		set
		{
			Arguments.ThrowIfNull(value);
			this.transform = value.MatrixElements;
		}
	}

	/// <summary>
	/// Gets or sets a <see cref="Drawing2D.WrapMode" /> enumeration that indicates the wrap mode for this <see cref="TextureBrush" /> object.
	/// </summary>
	/// <returns>A <see cref="Drawing2D.WrapMode" /> enumeration that specifies how fills drawn by using this <see cref="TextureBrush" /> object are tiled.</returns>
	/// <exception cref="InvalidEnumArgumentException">The value is not a valid <see cref="Drawing2D.WrapMode" />.</exception>
	public WrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			if (value is < WrapMode.Tile or > WrapMode.Clamp)
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(WrapMode));
			}

			this.wrapMode = value;
		}
	}

	/// <summary>
	/// Gets or sets how this <see cref="TextureBrush" /> object samples its image when a fill enlarges, rotates or
	/// otherwise transforms it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This property is an extension of System.Drawing.Managed; GDI+ has no equivalent. GDI+ always samples a
	/// texture brush bilinearly, whatever the <see cref="Graphics.InterpolationMode" /> of the graphics, and so does
	/// this brush by default.
	/// </para>
	/// <para>
	/// <see cref="Drawing2D.InterpolationMode.NearestNeighbor" /> makes every pixel of a fill take the color of
	/// the one nearest texel, so that an enlarged image keeps hard pixel edges. Every other value samples
	/// bilinearly. The property applies to fills drawn on a raster; metafile, PDF and SVG output do not record it.
	/// </para>
	/// </remarks>
	/// <returns>The interpolation mode of the brush. The default is <see cref="Drawing2D.InterpolationMode.Bilinear" />.</returns>
	/// <exception cref="InvalidEnumArgumentException">The value is not a valid <see cref="Drawing2D.InterpolationMode" />.</exception>
	public InterpolationMode InterpolationMode
	{
		get => this.interpolationMode;
		set
		{
			if (value is < InterpolationMode.Default or > InterpolationMode.HighQualityBicubic)
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(InterpolationMode));
			}

			this.interpolationMode = value;
		}
	}

	/// <summary>
	/// Gets the <see cref="Image" /> object associated with this <see cref="TextureBrush" /> object.
	/// </summary>
	/// <returns>An <see cref="Image" /> object that represents the image with which this <see cref="TextureBrush" /> object fills shapes.</returns>
	public Image Image { get; }

	internal ImageAttributes? ImageAttributes { get; set; }

	/// <summary>Gets the rectangle of the image the brush uses, in image pixels.</summary>
	internal RectangleF DestinationRectangle => this.dstRect;

	/// <summary>Gets the texels of the brush (the image part, adjusted by the image attributes).</summary>
	internal TextureDescription Texture => this.texture;

	/// <summary>
	/// Creates an exact copy of this <see cref="TextureBrush" /> object.
	/// </summary>
	/// <returns>The <see cref="TextureBrush" /> object this method creates, cast as an <see cref="object" /> object.</returns>
	public override object Clone()
		=> new TextureBrush(this);

	/// <summary>
	/// Resets the <see langword="Transform" /> property of this <see cref="TextureBrush" /> object to identity.
	/// </summary>
	public void ResetTransform()
		=> this.transform = Matrix3x2.Identity;

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> object that represents the local geometric transformation of this <see cref="TextureBrush" /> object by the specified <see cref="Matrix" /> object by prepending the specified <see cref="Matrix" /> object.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> object by which to multiply the geometric transformation.</param>
	public void MultiplyTransform(Matrix matrix)
		=> this.UpdateTransform(m => m.Multiply(matrix));

	/// <summary>
	/// Multiplies the <see cref="Matrix" /> object that represents the local geometric transformation of this <see cref="TextureBrush" /> object by the specified <see cref="Matrix" /> object in the specified order.
	/// </summary>
	/// <param name="matrix">The <see cref="Matrix" /> object by which to multiply the geometric transformation.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> enumeration that specifies the order in which to multiply the two matrices.</param>
	public void MultiplyTransform(Matrix matrix, MatrixOrder order)
		=> this.UpdateTransform(m => m.Multiply(matrix, order));

	/// <summary>
	/// Translates the local geometric transformation of this <see cref="TextureBrush" /> object by the specified dimensions. This method prepends the translation to the transformation.
	/// </summary>
	/// <param name="dx">The dimension by which to translate the transformation in the x direction.</param>
	/// <param name="dy">The dimension by which to translate the transformation in the y direction.</param>
	public void TranslateTransform(float dx, float dy)
		=> this.UpdateTransform(m => m.Translate(dx, dy));

	/// <summary>
	/// Translates the local geometric transformation of this <see cref="TextureBrush" /> object by the specified dimensions in the specified order.
	/// </summary>
	/// <param name="dx">The dimension by which to translate the transformation in the x direction.</param>
	/// <param name="dy">The dimension by which to translate the transformation in the y direction.</param>
	/// <param name="order">The order (prepend or append) in which to apply the translation.</param>
	public void TranslateTransform(float dx, float dy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Translate(dx, dy, order));

	/// <summary>
	/// Scales the local geometric transformation of this <see cref="TextureBrush" /> object by the specified amounts. This method prepends the scaling matrix to the transformation.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transformation in the x direction.</param>
	/// <param name="sy">The amount by which to scale the transformation in the y direction.</param>
	public void ScaleTransform(float sx, float sy)
		=> this.UpdateTransform(m => m.Scale(sx, sy));

	/// <summary>
	/// Scales the local geometric transformation of this <see cref="TextureBrush" /> object by the specified amounts in the specified order.
	/// </summary>
	/// <param name="sx">The amount by which to scale the transformation in the x direction.</param>
	/// <param name="sy">The amount by which to scale the transformation in the y direction.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> enumeration that specifies whether to append or prepend the scaling matrix.</param>
	public void ScaleTransform(float sx, float sy, MatrixOrder order)
		=> this.UpdateTransform(m => m.Scale(sx, sy, order));

	/// <summary>
	/// Rotates the local geometric transformation of this <see cref="TextureBrush" /> object by the specified amount. This method prepends the rotation to the transformation.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	public void RotateTransform(float angle)
		=> this.UpdateTransform(m => m.Rotate(angle));

	/// <summary>
	/// Rotates the local geometric transformation of this <see cref="TextureBrush" /> object by the specified amount in the specified order.
	/// </summary>
	/// <param name="angle">The angle of rotation.</param>
	/// <param name="order">A <see cref="MatrixOrder" /> enumeration that specifies whether to append or prepend the rotation matrix.</param>
	public void RotateTransform(float angle, MatrixOrder order)
		=> this.UpdateTransform(m => m.Rotate(angle, order));

	/// <inheritdoc/>
	internal override IPaintSource? GetPaint(Graphics graphics, in Matrix3x2 worldToDevice, float pixelOffset, out uint solidArgb)
	{
		// As in GDI+, the texture is anchored at the origin of the world space: the brush transform maps texture
		// space (one unit per texel) to world space and the drawing transform maps world space to the device.
		solidArgb = 0;
		if (!Matrix3x2.Invert(this.transform, out _))
		{
			return new SolidPaint(0);
		}

		this.texture.WrapMode = (PaintWrapMode)this.wrapMode;
		this.texture.Transform = this.transform;

		// GDI+ goldens: texture brushes are sampled bilinearly whatever the interpolation mode of the graphics
		// (NearestNeighbor included). Only the brush's own InterpolationMode, which GDI+ does not have, changes that.
		PaintInterpolationMode interpolation = this.interpolationMode == InterpolationMode.NearestNeighbor
			? PaintInterpolationMode.NearestNeighbor
			: PaintInterpolationMode.Bilinear;
		// The graphics' own paint object: it is consumed by this fill, before the graphics fills anything else.
		TexturePaint paint = graphics.ScratchTexturePaint;
		paint.Set(this.texture, worldToDevice, pixelOffset, interpolation);
		return paint;
	}

	private void UpdateTransform(Action<Matrix> update)
	{
		using Matrix matrix = new(this.transform);
		update(matrix);
		this.transform = matrix.MatrixElements;
	}

	/// <summary>
	/// Copies the texels of the brush image (GDI+ also copies the image when the brush is created), adjusted by the
	/// image attributes.
	/// </summary>
	private static TextureDescription CreateTexture(Image image, RectangleF rect, ImageAttributes? attributes)
	{
		Rectangle src = Rectangle.Intersect(
			new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height),
			new Rectangle(0, 0, image.Width, image.Height));

		if (src.Width <= 0 || src.Height <= 0)
		{
			// GDI+ fails with OutOfMemory when the rectangle is outside the image.
			throw GdiPlusStatus.OutOfMemory(null);
		}

		ColorTransform? adjuster = attributes?.GetColorAdjuster(ColorAdjustType.Brush);
		return new TextureDescription(image.Raster, src, adjuster == null ? null : new ColorAdjuster(adjuster));
	}

	/// <summary>Applies the colour adjustments of image attributes to the texels.</summary>
	private sealed class ColorAdjuster : ITextureColorAdjuster
	{
		private readonly ColorTransform transform;

		public ColorAdjuster(ColorTransform transform) => this.transform = transform;

		public void Adjust(Span<uint> argb, int width, int height) => this.transform.Apply(argb);
	}
}
