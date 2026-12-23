// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing;

/// <content>
/// What the GDI records of a recording graphics need (<see cref="Imaging.Metafiles.Recording.EmfGdiWriter"/>): the
/// glyph outlines of a string, and graphics that draw a part of the device on a raster with the same state.
/// </content>
public sealed partial class Graphics
{
	/// <summary>
	/// Lays out a string as <see cref="DrawString(string?, Font, Brush, RectangleF, StringFormat?)"/> draws it and
	/// appends the flattened outlines of its glyphs and decorations, in world coordinates, clipped to the layout
	/// rectangle as the text is.
	/// </summary>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutRectangle">The layout rectangle (an empty size: a point).</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	/// <param name="target">Receives the closed figures.</param>
	internal void BuildTextFigures(string s, Font font, RectangleF layoutRectangle, StringFormat? format, Polylines target)
	{
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		float emSize = this.GetEmSize(font);
		TextLayoutMode mode = this.TextLayoutMode;
		TextLayoutFormat layoutFormat = TextLayoutBridge.ToLayoutFormat(format, mode, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), this.cssTextOptions);
		TextLayout layout = TextLayout.Rent();
		TextGeometry geometry = TextGeometry.Rent();
		geometry.PaintColorGlyphs = false;
		try
		{
			layout.GridFitScale = this.GetGridFitScale(worldToDevice);
			layout.GridFit = this.GetGridFitMode();
			layout.FractionalAdvances = layout.GridFitScale > 0 && (this.FractionalGridFitAdvances || mode == TextLayoutMode.Css);
			layout.IndicFitScale = layout.GridFitScale > 0 && !layout.FractionalAdvances ? 0F : GetAxisAlignedScale(worldToDevice);
			layout.Run(s, TextLayoutBridge.CreateLayoutFont(font, emSize), layoutRectangle, layoutFormat);
			RectangleF? clip = null;
			bool clipX = layoutRectangle.Width > 0;
			bool clipY = layoutRectangle.Height > 0;
			if (!layoutFormat.Has(TextLayoutFlags.NoClip) && (clipX || clipY))
			{
				clip = RectangleF.FromLTRB(
					clipX ? layoutRectangle.Left : float.NegativeInfinity,
					clipY ? layoutRectangle.Top : float.NegativeInfinity,
					clipX ? layoutRectangle.Right : float.PositiveInfinity,
					clipY ? layoutRectangle.Bottom : float.PositiveInfinity);
			}

			geometry.BuildFill(layout, DeviceScale(worldToDevice), clip);
			Append(geometry.Glyphs, target);
			Append(geometry.Decorations, target);
		}
		finally
		{
			TextGeometry.Return(geometry);
			TextLayout.Return(layout);
		}

		static void Append(Polylines source, Polylines target)
		{
			for (int i = 0; i < source.FigureCount; i++)
			{
				ReadOnlySpan<PointF> figure = source.GetFigure(i);
				target.BeginFigure();
				figure.CopyTo(target.Append(figure.Length));
				target.EndFigure(true);
			}
		}
	}

	/// <summary>
	/// Makes this graphics (on a raster) draw the device pixels of <paramref name="source"/> from
	/// <paramref name="origin"/>, scaled by <paramref name="scale"/>: the world, container and page transformations, the
	/// page unit and the rendering settings of <paramref name="source"/>, and with <paramref name="useClip"/> its clip.
	/// The raster has the resolution of <paramref name="source"/>, so fonts and units convert alike.
	/// </summary>
	/// <param name="source">The graphics whose state is copied.</param>
	/// <param name="origin">The device pixel of <paramref name="source"/> at the top-left corner of the raster.</param>
	/// <param name="scale">The raster pixels per device pixel.</param>
	/// <param name="useClip">Whether the clip of <paramref name="source"/> applies.</param>
	internal void PrepareRasterOf(Graphics source, Point origin, float scale, bool useClip)
	{
		this.GraphicsType = source.GraphicsType;
		this.pageUnit = source.pageUnit;
		this.pageScale = source.pageScale;
		this.SmoothingMode = source.SmoothingMode;
		this.TextRenderingHint = source.TextRenderingHint;
		this.TextContrast = source.TextContrast;
		this.InterpolationMode = source.InterpolationMode;
		this.PixelOffsetMode = source.PixelOffsetMode;
		this.CompositingMode = source.CompositingMode;
		this.CompositingQuality = source.CompositingQuality;
		this.StrictPixelOffset = source.StrictPixelOffset;
		this.CrispRoundedRectangles = source.CrispRoundedRectangles;
		this.FractionalGridFitAdvancesOverride = source.FractionalGridFitAdvancesOverride;
		this.TextLayoutModeOverride = source.TextLayoutModeOverride;
		this.CssTextOptionsSnapshot = source.CssTextOptionsSnapshot;

		// device' = (device - origin) * scale, with device = world * worldToPage * page: the translation and the scale
		// are moved before the page scale (both scales commute).
		Vector2 page = source.GetPageScale();
		Matrix3x2 offset = Matrix3x2.CreateTranslation(-origin.X / page.X, -origin.Y / page.Y) * Matrix3x2.CreateScale(scale);
		this.ContainerTransform = Matrix3x2.Identity;
		this.TransformElementsCore = source.WorldToPage * offset;
		Point rendering = source.RenderingOrigin;
		this.RenderingOrigin = new Point((int)MathF.Round((rendering.X - origin.X) * scale), (int)MathF.Round((rendering.Y - origin.Y) * scale));
		if (useClip && !source.EffectiveClip.IsInfiniteNode)
		{
			using Region clip = source.EffectiveClip.Clone();
			clip.Transform(Matrix3x2.CreateTranslation(-origin.X, -origin.Y) * Matrix3x2.CreateScale(scale));
			this.SetDeviceClip(clip);
		}
	}
}
