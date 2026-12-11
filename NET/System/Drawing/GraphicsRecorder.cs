// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// What a <see cref="Graphics"/> that does not rasterize hands its calls to: the <see cref="Imaging.Metafiles.Recording.MetafileRecorder"/>
/// of a graphics that records a metafile, or the <see cref="Pdf.Writing.PdfPageRecorder"/> of a graphics that draws a PDF page.
/// </summary>
/// <remarks>
/// Every drawing method of the graphics checks its recorder once and hands the call over instead of rasterizing it. The
/// state methods are called when the state changes (a metafile writes a record for each); a recorder that reads the
/// state of the graphics at each drawing call (PDF) ignores them.
/// </remarks>
internal abstract class GraphicsRecorder
{
	/// <summary>
	/// Gets a value indicating whether metafiles and SVG images drawn without image attributes are played through the
	/// graphics (their drawing calls reach this recorder) rather than handed to <see cref="DrawImage"/>.
	/// </summary>
	public virtual bool PlaysVectorImages => false;

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetSmoothingMode(SmoothingMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetTextRenderingHint(TextRenderingHint hint)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetTextContrast(int contrast)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetInterpolationMode(InterpolationMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetPixelOffsetMode(PixelOffsetMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetCompositingMode(CompositingMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetCompositingQuality(CompositingQuality quality)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetRenderingOrigin(Point origin)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetPageTransform(GraphicsUnit unit, float scale)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void Comment(ReadOnlySpan<byte> data)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void ResetWorldTransform()
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetWorldTransform(Matrix3x2 matrix)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void MultiplyWorldTransform(Matrix3x2 matrix, MatrixOrder order)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void TranslateWorldTransform(float dx, float dy, MatrixOrder order)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void ScaleWorldTransform(float sx, float sy, MatrixOrder order)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void RotateWorldTransform(float angle, MatrixOrder order)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void Save(object token)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void Restore(object token)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void BeginContainer(object token, (RectangleF Dst, RectangleF Src, GraphicsUnit Unit)? mapping)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void ResetClip()
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetClipRect(RectangleF rect, CombineMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetClipPath(GraphicsPath path, CombineMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetClipRegion(Region region, CombineMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void SetDeviceClip(Graphics g, Region deviceRegion, CombineMode mode)
	{
	}

	/// <summary>Records a change of the state of the graphics (no-op by default).</summary>
	public virtual void OffsetClip(float dx, float dy)
	{
	}

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void Clear(Graphics g, Color color);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void FillRects(Graphics g, Brush brush, ReadOnlySpan<RectangleF> rects);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawRects(Graphics g, Pen pen, ReadOnlySpan<RectangleF> rects);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void FillPolygon(Graphics g, Brush brush, ReadOnlySpan<PointF> points, bool winding);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawLines(Graphics g, Pen pen, ReadOnlySpan<PointF> points, bool closed);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void Ellipse(Graphics g, EmfPlusRecordKind kind, Brush? brush, Pen? pen, RectangleF rect, float startAngle, float sweepAngle);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawBeziers(Graphics g, Pen pen, ReadOnlySpan<PointF> points);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawCurve(Graphics g, Pen pen, ReadOnlySpan<PointF> points, int offset, int segments, float tension, GraphicsPath path);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void ClosedCurve(Graphics g, Brush? brush, Pen? pen, ReadOnlySpan<PointF> points, float tension, bool winding, GraphicsPath path);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void FillPath(Graphics g, Brush brush, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawPath(Graphics g, Pen pen, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void FillRegion(Graphics g, Brush brush, Region region);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawString(Graphics g, string text, Font font, Brush brush, RectangleF layout, StringFormat? format);

	/// <summary>Records the drawing call of the same name.</summary>
	public abstract void DrawImage(Graphics g, Image image, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? attributes);
}
