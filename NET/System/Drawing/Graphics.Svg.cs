// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the <paramref name="srcRect"/> portion of an SVG image, whose document spans the source rectangle
	/// (0, 0, Width, Height) in source pixels, into the destination parallelogram (world coordinates).
	/// </summary>
	/// <param name="svg">The SVG image.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	/// <returns>
	/// <see langword="true"/> when the image was drawn; <see langword="false"/> when the caller draws its raster
	/// instead (image attributes whose wrap mode samples outside the image).
	/// </returns>
	/// <remarks>
	/// Without attributes the document is rendered as vectors by <see cref="SvgDocument.Render"/>: the graphics state
	/// is saved, the page and container transformations are folded into the world transformation (the renderer treats
	/// the world transformation as the mapping to device pixels), the clip is intersected with the source rectangle and
	/// the state is restored. The whole image drawn into an upright rectangle is rendered into that rectangle under the
	/// world transformation, exactly as <c>SvgDocument.Render(graphics, rectangle)</c> renders it. With attributes, the
	/// source rectangle is rendered at the destination resolution and drawn like a bitmap with the attributes.
	/// </remarks>
	private bool DrawSvgImage(SvgImage svg, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? imageAttr)
	{
		SvgDocument document = svg.Document;
		if (srcRect.Width == 0 || srcRect.Height == 0)
		{
			return true;
		}

		Matrix3x2 sourceToWorld = SourceToWorld(upperLeft, upperRight, lowerLeft, srcRect);
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		Matrix3x2 sourceToDevice = sourceToWorld * worldToDevice;
		if (!IsFinite(sourceToDevice) || Math.Abs(sourceToDevice.GetDeterminant()) < 1E-6F)
		{
			return true;
		}

		int width = svg.Width;
		int height = svg.Height;
		if (imageAttr != null)
		{
			return this.DrawSvgImageWithAttributes(svg, upperLeft, upperRight, lowerLeft, srcRect, sourceToDevice, imageAttr);
		}

		bool whole = srcRect.X == 0 && srcRect.Y == 0 && srcRect.Width == width && srcRect.Height == height;
		bool upright = upperRight.Y == upperLeft.Y && lowerLeft.X == upperLeft.X && upperRight.X > upperLeft.X && lowerLeft.Y > upperLeft.Y;
		GraphicsState state = this.Save();
		try
		{
			this.PageUnit = GraphicsUnit.Pixel;
			this.PageScale = 1F;
			this.ContainerTransform = Matrix3x2.Identity;
			if (whole && upright)
			{
				this.TransformElementsCore = worldToDevice;
				document.Render(this, new RectangleF(upperLeft.X, upperLeft.Y, upperRight.X - upperLeft.X, lowerLeft.Y - upperLeft.Y), svg.RenderOptions);
			}
			else
			{
				this.TransformElementsCore = sourceToDevice;
				this.IntersectClip(Normalize(srcRect));
				document.Render(this, new RectangleF(0, 0, width, height), svg.RenderOptions);
			}
		}
		finally
		{
			this.Restore(state);
		}

		return true;
	}

	/// <summary>
	/// Draws the source rectangle of an SVG image with image attributes: the part is rendered into a raster at the
	/// destination resolution, which is drawn like a bitmap with the attributes.
	/// </summary>
	/// <returns><see langword="false"/> when the raster of the image must be drawn instead.</returns>
	private bool DrawSvgImageWithAttributes(SvgImage svg, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, Matrix3x2 sourceToDevice, ImageAttributes imageAttr)
	{
		RectangleF source = Normalize(srcRect);
		if (source.Left < 0 || source.Top < 0 || source.Right > svg.Width || source.Bottom > svg.Height)
		{
			// The wrap mode samples outside the image: draw the raster of the whole image, as for a metafile.
			return false;
		}

		double scaleX = Math.Sqrt(((double)sourceToDevice.M11 * sourceToDevice.M11) + ((double)sourceToDevice.M12 * sourceToDevice.M12));
		double scaleY = Math.Sqrt(((double)sourceToDevice.M21 * sourceToDevice.M21) + ((double)sourceToDevice.M22 * sourceToDevice.M22));
		double layerWidth = Math.Max(1, Math.Ceiling((source.Width * scaleX) - 0.001));
		double layerHeight = Math.Max(1, Math.Ceiling((source.Height * scaleY) - 0.001));
		if (!(layerWidth <= PixelBuffer.MaxDimension) || !(layerHeight <= PixelBuffer.MaxDimension)
			|| layerWidth * layerHeight > Metafile.MaxRasterPixels)
		{
			return false;
		}

		float kx = (float)(layerWidth / source.Width);
		float ky = (float)(layerHeight / source.Height);
		using Bitmap layer = new((int)layerWidth, (int)layerHeight, PixelFormat.Format32bppArgb);
		using (Graphics graphics = FromImage(layer))
		{
			svg.Document.Render(graphics, new RectangleF(-source.X * kx, -source.Y * ky, svg.Width * kx, svg.Height * ky), svg.RenderOptions);
		}

		RectangleF layerSource = new((srcRect.X - source.X) * kx, (srcRect.Y - source.Y) * ky, srcRect.Width * kx, srcRect.Height * ky);
		this.DrawImageCore(layer, upperLeft, upperRight, lowerLeft, layerSource, imageAttr);
		return true;
	}

	/// <summary>Returns the rectangle with a non-negative width and height.</summary>
	private static RectangleF Normalize(RectangleF r)
		=> RectangleF.FromLTRB(Math.Min(r.Left, r.Right), Math.Min(r.Top, r.Bottom), Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));
}
