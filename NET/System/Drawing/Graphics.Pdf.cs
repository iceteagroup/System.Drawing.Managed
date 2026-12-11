// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Pdf;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the <paramref name="srcRect"/> portion of the active page of a PDF image, whose page spans the source
	/// rectangle (0, 0, Width, Height) in source pixels, into the destination parallelogram (world coordinates): the
	/// visible part of the source rectangle is rendered at the destination resolution and drawn like a bitmap.
	/// </summary>
	/// <param name="pdf">The PDF image.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	/// <returns>
	/// <see langword="true"/> when the image was drawn; <see langword="false"/> when the caller draws its raster
	/// instead (a source rectangle outside the page, or a rendering too large).
	/// </returns>
	private bool DrawPdfImage(PdfImage pdf, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? imageAttr)
	{
		if (srcRect.Width == 0 || srcRect.Height == 0)
		{
			return true;
		}

		RectangleF source = Normalize(srcRect);
		if (source.Left < 0 || source.Top < 0 || source.Right > pdf.Width || source.Bottom > pdf.Height)
		{
			return false;
		}

		Matrix3x2 sourceToWorld = SourceToWorld(upperLeft, upperRight, lowerLeft, srcRect);
		Matrix3x2 sourceToDevice = sourceToWorld * this.GetWorldToDevice();
		if (!IsFinite(sourceToDevice) || Math.Abs(sourceToDevice.GetDeterminant()) < 1E-6F || !Matrix3x2.Invert(sourceToWorld, out Matrix3x2 worldToSource))
		{
			return true;
		}

		// Recording a PDF page: the page is copied as a form XObject (text, fonts and transparency as they are).
		if (this.recorder is Pdf.Writing.PdfPageRecorder pdfPage && imageAttr == null)
		{
			pdfPage.DrawPdfPage(this, pdf, sourceToWorld, source);
			return true;
		}

		// Recording a metafile: the page is played as vectors.
		if (this.recorder != null && imageAttr == null)
		{
			float deviceScale = (float)Math.Sqrt(Math.Abs(sourceToDevice.GetDeterminant()));
			PdfVectorPlayer.Play(this, pdf, sourceToWorld, source, Math.Max(2F, Math.Min(8F, 2F * deviceScale)));
			return true;
		}

		// Only the part of the source that can be visible is rendered (a page drawn zoomed in renders its visible part).
		RectangleF visible = this.VisibleClipBounds;
		RectangleF region = RectangleF.Intersect(source, TransformBounds(visible, worldToSource));
		region = RectangleF.FromLTRB((float)Math.Floor(region.Left), (float)Math.Floor(region.Top), (float)Math.Ceiling(region.Right), (float)Math.Ceiling(region.Bottom));
		region.Intersect(source);
		if (region.Width <= 0 || region.Height <= 0)
		{
			return true;
		}

		double scaleX = Math.Sqrt(((double)sourceToDevice.M11 * sourceToDevice.M11) + ((double)sourceToDevice.M12 * sourceToDevice.M12));
		double scaleY = Math.Sqrt(((double)sourceToDevice.M21 * sourceToDevice.M21) + ((double)sourceToDevice.M22 * sourceToDevice.M22));
		double scale = Math.Max(scaleX, scaleY);
		double pixels = region.Width * scale * region.Height * scale;
		if (pixels > Metafile.MaxRasterPixels)
		{
			scale *= Math.Sqrt(Metafile.MaxRasterPixels / pixels);
		}

		PixelBuffer? raster = pdf.Render(pdf.PageIndex, region, scale);
		if (raster == null)
		{
			return false;
		}

		using Bitmap layer = new(raster);
		float kx = raster.Width / region.Width;
		float ky = raster.Height / region.Height;
		RectangleF layerSource = new((srcRect.X - region.X) * kx, (srcRect.Y - region.Y) * ky, srcRect.Width * kx, srcRect.Height * ky);
		this.DrawImageCore(layer, upperLeft, upperRight, lowerLeft, layerSource, imageAttr);
		return true;
	}

	/// <summary>Returns the bounds of a rectangle transformed by a matrix.</summary>
	private static RectangleF TransformBounds(RectangleF r, Matrix3x2 m)
	{
		Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), m), b = Vector2.Transform(new Vector2(r.Right, r.Top), m);
		Vector2 c = Vector2.Transform(new Vector2(r.Left, r.Bottom), m), d = Vector2.Transform(new Vector2(r.Right, r.Bottom), m);
		return RectangleF.FromLTRB(
			Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)),
			Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)),
			Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)),
			Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)));
	}
}
