// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// Serializes SDM objects into the EMF+ object formats ([MS-EMFPLUS] 2.2.1): brushes, pens, paths, regions, images,
/// fonts, string formats, image attributes and custom line caps. It is the mirror of
/// <see cref="EmfPlus.EmfPlusObjectReader"/>.
/// </summary>
internal static class EmfPlusObjectWriter
{
	/// <summary>The EmfPlusGraphicsVersion of the objects and of the header: metafile signature 0xDBC01, version 2.</summary>
	public const uint GraphicsVersion = 0xDBC01002;

	/// <summary>
	/// The PathPointFlags bit that marks a path filled with the winding (non-zero) rule. [MS-EMFPLUS] 2.2.1.6 defines no
	/// fill mode for a path object: SDM uses the bit of the W flag of EmfPlusFillClosedCurve (0x2000).
	/// GDI+ parity: unverified (how GDI+ stores the fill mode of a path object).
	/// </summary>
	public const uint WindingPathFlag = 0x2000;

	/// <summary>The value of an object ID that refers to no object (no image attributes for a DrawImage record).</summary>
	public const uint NoObject = 0xFFFFFFFF;

	/// <summary>The maximum nesting depth of a region tree that is written as a tree (the reader's limit is 64).</summary>
	private const int MaxRegionDepth = 48;

	/// <summary>Writes an EmfPlusBrush object ([MS-EMFPLUS] 2.2.1.1).</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="brush">The brush.</param>
	public static void WriteBrush(EmfPlusBuffer b, Brush brush)
	{
		b.U32(GraphicsVersion);
		switch (brush)
		{
			case SolidBrush solid:
				b.U32(0);
				b.Argb(solid.Color);
				break;
			case HatchBrush hatch:
				b.U32(1);
				b.I32((int)hatch.HatchStyle);
				b.Argb(hatch.ForegroundColor);
				b.Argb(hatch.BackgroundColor);
				break;
			case TextureBrush texture:
				b.U32(2);
				WriteTextureBrushData(b, texture);
				break;
			case PathGradientBrush path:
				b.U32(3);
				WritePathGradientBrushData(b, path);
				break;
			case LinearGradientBrush linear:
				b.U32(4);
				WriteLinearGradientBrushData(b, linear);
				break;
			default:
				// An unknown brush type: a transparent solid colour. SDM's only other brush, the SVG renderer's engine shader,
				// never reaches a recording: the renderer gives a recording graphics GDI+ brushes (SvgPaintServer.CreateRecordingBrush).
				b.U32(0);
				b.Argb(Color.Transparent);
				break;
		}
	}

	/// <summary>Writes an EmfPlusPen object ([MS-EMFPLUS] 2.2.1.7) with its width in world units.</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="pen">The pen.</param>
	public static void WritePen(EmfPlusBuffer b, Pen pen)
	{
		b.U32(GraphicsVersion);
		b.U32(0); // Type: 0
		int flagsAt = b.Length;
		b.U32(0);
		b.U32((uint)GraphicsUnit.World);
		b.F32(pen.Width);
		uint flags = 0;

		Matrix3x2 transform = pen.TransformElements;
		if (!transform.IsIdentity)
		{
			flags |= 0x0001;
			b.Matrix(transform);
		}

		CustomLineCap? customStart = pen.CustomStartCapOrNull, customEnd = pen.CustomEndCapOrNull;
		if (pen.StartCap != LineCap.Flat)
		{
			flags |= 0x0002;
			b.I32((int)pen.StartCap);
		}

		if (pen.EndCap != LineCap.Flat)
		{
			flags |= 0x0004;
			b.I32((int)pen.EndCap);
		}

		if (pen.LineJoin != LineJoin.Miter)
		{
			flags |= 0x0008;
			b.I32((int)pen.LineJoin);
		}

		if (pen.MiterLimit != 10F)
		{
			flags |= 0x0010;
			b.F32(pen.MiterLimit);
		}

		float[] dashes = pen.DashPatternOrEmpty;
		if (pen.DashStyle != DashStyle.Solid)
		{
			flags |= 0x0020;
			b.I32((int)pen.DashStyle);
			flags |= 0x0040;
			b.I32((int)pen.DashCap);
			flags |= 0x0080;
			b.F32(pen.DashOffset);
			if (pen.DashStyle == DashStyle.Custom && dashes.Length > 0)
			{
				flags |= 0x0100;
				b.I32(dashes.Length);
				foreach (float d in dashes)
				{
					b.F32(d);
				}
			}
		}

		if (pen.Alignment != PenAlignment.Center)
		{
			flags |= 0x0200;
			b.I32((int)pen.Alignment);
		}

		float[] compound = pen.CompoundArrayOrEmpty;
		if (compound.Length >= 2)
		{
			flags |= 0x0400;
			b.I32(compound.Length);
			foreach (float c in compound)
			{
				b.F32(c);
			}
		}

		if (customStart is not null)
		{
			flags |= 0x0800;
			WriteSizePrefixed(b, customStart, WriteCustomLineCap);
		}

		if (customEnd is not null)
		{
			flags |= 0x1000;
			WriteSizePrefixed(b, customEnd, WriteCustomLineCap);
		}

		b.PatchU32(flagsAt, flags);
		WriteBrush(b, pen.StrokeBrush);
	}

	/// <summary>Writes an EmfPlusCustomLineCap object ([MS-EMFPLUS] 2.2.1.2).</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="cap">The cap.</param>
	public static void WriteCustomLineCap(EmfPlusBuffer b, CustomLineCap cap)
	{
		b.U32(GraphicsVersion);
		cap.GetStrokeCaps(out LineCap strokeStart, out LineCap strokeEnd);
		if (cap is AdjustableArrowCap arrow)
		{
			// EmfPlusCustomLineCapArrowData (2.2.2.12).
			b.I32(1);
			b.F32(arrow.Width);
			b.F32(arrow.Height);
			b.F32(arrow.MiddleInset);
			b.U32(arrow.Filled ? 1u : 0u);
			b.I32((int)strokeStart);
			b.I32((int)strokeEnd);
			b.I32((int)arrow.StrokeJoin);
			b.F32(10F);
			b.F32(arrow.WidthScale);
			b.PointF(default);
			b.PointF(default);
			return;
		}

		// EmfPlusCustomLineCapData (2.2.2.13): flags (1 fill path, 2 line path), then the optional paths.
		b.I32(0);
		GraphicsPath? fill = cap.FillPath, line = cap.StrokePath;
		b.U32((fill is null ? 0u : 1u) | (line is null ? 0u : 2u));
		b.I32((int)cap.BaseCap);
		b.F32(cap.BaseInset);
		b.I32((int)strokeStart);
		b.I32((int)strokeEnd);
		b.I32((int)cap.StrokeJoin);
		b.F32(10F);
		b.F32(cap.WidthScale);
		b.PointF(default);
		b.PointF(default);
		if (fill is not null)
		{
			WriteSizePrefixed(b, fill, WritePath);
		}

		if (line is not null)
		{
			WriteSizePrefixed(b, line, WritePath);
		}
	}

	/// <summary>Writes an EmfPlusPath object ([MS-EMFPLUS] 2.2.1.6) with float points.</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="path">The path.</param>
	public static void WritePath(EmfPlusBuffer b, GraphicsPath path)
	{
		PathGeometry geometry = path.ToGeometry();
		WritePath(b, geometry.Points, geometry.Types, geometry.FillRule == FillRule.NonZero);
	}

	/// <summary>Writes an EmfPlusPath object ([MS-EMFPLUS] 2.2.1.6) with float points.</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="points">The points.</param>
	/// <param name="types">The point types (PathPointType values).</param>
	/// <param name="winding">Whether the path is filled with the winding rule (<see cref="WindingPathFlag"/>).</param>
	public static void WritePath(EmfPlusBuffer b, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		b.U32(GraphicsVersion);
		b.I32(points.Length);
		b.U32(winding ? WindingPathFlag : 0);
		foreach (PointF p in points)
		{
			b.PointF(p);
		}

		b.Bytes(types);
		b.Align4();
	}

	/// <summary>Writes an EmfPlusRegion object ([MS-EMFPLUS] 2.2.1.8).</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="region">The region.</param>
	public static void WriteRegion(EmfPlusBuffer b, Region region)
	{
		RegionNode node = region.Node;
		if (Depth(node) > MaxRegionDepth)
		{
			// Too deep for the readers: the union of the scans of the region (in its own coordinates, 1/16 pixel).
			node = FlattenRegion(region);
		}

		b.U32(GraphicsVersion);
		b.U32((uint)(node.CountNodes() - 1));
		WriteRegionNode(b, node);
	}

	/// <summary>Writes an EmfPlusImage object ([MS-EMFPLUS] 2.2.1.4): a PNG-compressed bitmap or a metafile.</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="image">The image.</param>
	public static void WriteImage(EmfPlusBuffer b, Image image)
	{
		b.U32(GraphicsVersion);
		if (image is Metafile metafile)
		{
			// EmfPlusMetafile (2.2.2.27): Type (MetafileDataType), MetafileDataSize, MetafileData.
			MetafileHeader header = metafile.GetMetafileHeader();
			b.U32(2);
			b.U32(header.Type switch
			{
				MetafileType.Wmf => 1u,
				MetafileType.WmfPlaceable => 2u,
				MetafileType.Emf => 3u,
				MetafileType.EmfPlusOnly => 4u,
				_ => 5u,
			});
			ReadOnlySpan<byte> data = metafile.Data;
			b.I32(data.Length);
			b.Bytes(data);
			b.Align4();
			return;
		}

		using MemoryStream png = new();
		image.Save(png, ImageFormat.Png);
		WriteCompressedBitmap(b, image.Width, image.Height, image.PixelFormat, png.GetBuffer().AsSpan(0, (int)png.Length));
	}

	/// <summary>Writes an EmfPlusFont object ([MS-EMFPLUS] 2.2.1.3).</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="font">The font.</param>
	public static void WriteFont(EmfPlusBuffer b, Font font)
	{
		string name = font.FontFamily.CanonicalName;
		if (name.Length > 255)
		{
			name = name[..255];
		}

		b.U32(GraphicsVersion);
		b.F32(font.Size);
		b.U32((uint)font.Unit);
		b.I32((int)font.Style);
		b.U32(0);
		b.I32(name.Length);
		b.Utf16(name);
		b.Align4();
	}

	/// <summary>Writes an EmfPlusStringFormat object ([MS-EMFPLUS] 2.2.1.9).</summary>
	/// <param name="b">The buffer.</param>
	/// <param name="format">The format.</param>
	public static void WriteStringFormat(EmfPlusBuffer b, StringFormat format)
	{
		float[] tabs = format.TabStops;
		CharacterRange[] ranges = format.MeasurableCharacterRanges;

		// GDI+ default margins (1/6 em) and tracking (1.03); the typographic format has none (2.2.1.9).
		bool typographic = format.IsTypographic;
		b.U32(GraphicsVersion);
		b.U32((uint)format.FormatFlags);
		b.I32(format.Language);
		b.I32((int)format.Alignment);
		b.I32((int)format.LineAlignment);
		b.I32((int)format.DigitSubstitutionMethod);
		b.I32(format.DigitSubstitutionLanguage);
		b.F32(format.FirstTabOffset);
		b.I32((int)format.HotkeyPrefix);
		b.F32(typographic ? 0F : 1F / 6F);
		b.F32(typographic ? 0F : 1F / 6F);
		b.F32(typographic ? 1F : 1.03F);
		b.I32((int)format.Trimming);
		b.I32(tabs.Length);
		b.I32(ranges.Length);
		foreach (float tab in tabs)
		{
			b.F32(tab);
		}

		foreach (CharacterRange range in ranges)
		{
			b.I32(range.First);
			b.I32(range.Length);
		}
	}

	/// <summary>
	/// Writes an EmfPlusImageAttributes object ([MS-EMFPLUS] 2.2.1.5): the wrap mode and the clamp colour. The format
	/// has no colour adjustments (colour matrix, gamma, remap tables, ...): the recorder applies them to the image.
	/// </summary>
	/// <param name="b">The buffer.</param>
	/// <param name="attributes">The attributes.</param>
	public static void WriteImageAttributes(EmfPlusBuffer b, ImageAttributes attributes)
	{
		b.U32(GraphicsVersion);
		b.U32(0);
		b.I32((int)attributes.WrapMode);
		b.Argb(attributes.WrapColor);
		b.I32(0);
		b.U32(0);
	}

	/// <summary>Writes an EmfPlusBitmap of type compressed: the PNG bytes of the image.</summary>
	private static void WriteCompressedBitmap(EmfPlusBuffer b, int width, int height, PixelFormat format, ReadOnlySpan<byte> png)
	{
		b.U32(1); // Type: Bitmap
		b.I32(width);
		b.I32(height);
		b.I32(0); // Stride: not used by a compressed bitmap
		b.I32((int)format);
		b.U32(1); // BitmapDataType: Compressed
		b.Bytes(png);
		b.Align4();
	}

	private static void WriteTextureBrushData(EmfPlusBuffer b, TextureBrush brush)
	{
		using Matrix transform = brush.Transform;
		Matrix3x2 m = transform.MatrixElements;
		b.U32(m.IsIdentity ? 0u : 0x02u);
		b.I32((int)brush.WrapMode);
		if (!m.IsIdentity)
		{
			b.Matrix(m);
		}

		// The EMF+ texture brush uses the whole image: write the part of the image the brush uses, with the colour
		// adjustments of its image attributes applied, unless it is the whole image unchanged.
		Image image = brush.Image;
		RectangleF rect = brush.DestinationRectangle;
		bool whole = brush.ImageAttributes is null && image is not Metafile && image is not Svg.SvgImage
			&& (int)rect.X == 0 && (int)rect.Y == 0 && (int)rect.Width >= image.Width && (int)rect.Height >= image.Height;
		if (whole)
		{
			WriteImage(b, image);
			return;
		}

		TextureDescription texture = brush.Texture;
		PixelBuffer pixels = new(texture.Width, texture.Height, PixelLayout.Format32bppPArgb);
		for (int y = 0; y < texture.Height; y++)
		{
			MemoryMarshal.AsBytes(texture.Texels.AsSpan(y * texture.Width, texture.Width)).CopyTo(pixels.Row(y));
		}

		using Bitmap bitmap = new(pixels);
		WriteImage(b, bitmap);
	}

	private static void WriteLinearGradientBrushData(EmfPlusBuffer b, LinearGradientBrush brush)
	{
		using Matrix transform = brush.Transform;
		Matrix3x2 m = transform.MatrixElements;
		ColorBlend? colors = brush.InterpolationColors;
		Blend? blend = brush.Blend;
		bool hasColors = IsValidBlend(colors?.Positions, colors?.Colors?.Length ?? 0);
		bool hasBlend = !hasColors && IsValidBlend(blend?.Positions, blend?.Factors?.Length ?? 0) && !IsDefaultBlend(blend!);
		uint flags = (m.IsIdentity ? 0u : 0x02u) | (hasColors ? 0x04u : 0u) | (hasBlend ? 0x08u : 0u) | (brush.GammaCorrection ? 0x80u : 0u);
		Color[] linear = brush.LinearColors;
		Color start = linear.Length > 0 ? linear[0] : Color.Empty, end = linear.Length > 1 ? linear[1] : start;
		b.U32(flags);
		b.I32((int)brush.WrapMode);
		b.RectF(brush.Rectangle);
		b.Argb(start);
		b.Argb(end);
		b.Argb(start);
		b.Argb(end);
		if (!m.IsIdentity)
		{
			b.Matrix(m);
		}

		if (hasColors)
		{
			WriteBlendColors(b, colors!);
		}
		else if (hasBlend)
		{
			WriteBlendFactors(b, blend!);
		}
	}

	private static void WritePathGradientBrushData(EmfPlusBuffer b, PathGradientBrush brush)
	{
		using Matrix transform = brush.Transform;
		Matrix3x2 m = transform.MatrixElements;
		ColorBlend? colors = brush.InterpolationColors;
		Blend? blend = brush.Blend;
		bool hasColors = IsValidBlend(colors?.Positions, colors?.Colors?.Length ?? 0);
		bool hasBlend = !hasColors && IsValidBlend(blend?.Positions, blend?.Factors?.Length ?? 0);
		GraphicsPath? path = brush.SourcePath;
		PointF focus = brush.FocusScales;
		bool hasFocus = focus != PointF.Empty;
		uint flags = (path is null ? 0u : 0x01u) | (m.IsIdentity ? 0u : 0x02u) | (hasColors ? 0x04u : 0u) | (hasBlend ? 0x08u : 0u) | (hasFocus ? 0x40u : 0u);
		Color[] surround = brush.SurroundColors;
		b.U32(flags);
		b.I32((int)brush.WrapMode);
		b.Argb(brush.CenterColor);
		b.PointF(brush.CenterPoint);
		b.I32(surround.Length);
		foreach (Color c in surround)
		{
			b.Argb(c);
		}

		if (path is not null)
		{
			WriteSizePrefixed(b, path, WritePath);
		}
		else
		{
			PointF[] points = brush.BoundaryPoints;
			b.I32(points.Length);
			foreach (PointF p in points)
			{
				b.PointF(p);
			}
		}

		if (!m.IsIdentity)
		{
			b.Matrix(m);
		}

		if (hasColors)
		{
			WriteBlendColors(b, colors!);
		}
		else if (hasBlend)
		{
			WriteBlendFactors(b, blend!);
		}

		if (hasFocus)
		{
			b.I32(2);
			b.F32(focus.X);
			b.F32(focus.Y);
		}
	}

	private static void WriteBlendColors(EmfPlusBuffer b, ColorBlend blend)
	{
		b.I32(blend.Positions.Length);
		foreach (float p in blend.Positions)
		{
			b.F32(p);
		}

		foreach (Color c in blend.Colors)
		{
			b.Argb(c);
		}
	}

	private static void WriteBlendFactors(EmfPlusBuffer b, Blend blend)
	{
		b.I32(blend.Positions.Length);
		foreach (float p in blend.Positions)
		{
			b.F32(p);
		}

		foreach (float f in blend.Factors)
		{
			b.F32(f);
		}
	}

	/// <summary>Returns whether a blend can be written: at least two positions from 0 to 1 and as many values.</summary>
	private static bool IsValidBlend(float[]? positions, int values)
		=> positions is { Length: >= 2 } && values == positions.Length && positions[0] == 0F && positions[^1] == 1F;

	private static bool IsDefaultBlend(Blend blend)
		=> blend.Positions.Length == 2 && blend.Factors[0] == 0F && blend.Factors[1] == 1F;

	private static void WriteRegionNode(EmfPlusBuffer b, RegionNode node)
	{
		b.U32(node.Type);
		switch (node)
		{
			case RectRegionNode rect:
				b.RectF(rect.Rect);
				break;
			case PathRegionNode path:
			{
				int sizeAt = b.Length;
				b.U32(0);
				WritePath(b, path.Path.Points, path.Path.Types, path.Path.FillRule == FillRule.NonZero);
				b.PatchU32(sizeAt, (uint)(b.Length - sizeAt - 4));
				break;
			}

			case CombineRegionNode combine:
				WriteRegionNode(b, combine.Left);
				WriteRegionNode(b, combine.Right);
				break;
		}
	}

	private static int Depth(RegionNode node)
		=> node is CombineRegionNode combine ? 1 + Math.Max(Depth(combine.Left), Depth(combine.Right)) : 0;

	/// <summary>Returns a balanced union of the rectangles of the scans of a region (for trees too deep to write).</summary>
	private static RegionNode FlattenRegion(Region region)
	{
		using Matrix scale = new(16, 0, 0, 16, 0, 0);
		RectangleF[] rects = region.GetRegionScans(scale);
		if (rects.Length == 0)
		{
			return EmptyRegionNode.Instance;
		}

		RegionNode[] nodes = new RegionNode[rects.Length];
		for (int i = 0; i < rects.Length; i++)
		{
			RectangleF r = rects[i];
			nodes[i] = new RectRegionNode(new RectangleF(r.X / 16, r.Y / 16, r.Width / 16, r.Height / 16));
		}

		return Balance(nodes, 0, nodes.Length);

		static RegionNode Balance(RegionNode[] nodes, int start, int count)
			=> count == 1
				? nodes[start]
				: new CombineRegionNode(Engine.Raster.CombineMode.Union, Balance(nodes, start, count / 2), Balance(nodes, start + (count / 2), count - (count / 2)));
	}

	/// <summary>Writes a 32-bit size, then an object, then patches the size.</summary>
	private static void WriteSizePrefixed<T>(EmfPlusBuffer b, T value, Action<EmfPlusBuffer, T> write)
	{
		int sizeAt = b.Length;
		b.U32(0);
		write(b, value);
		b.PatchU32(sizeAt, (uint)(b.Length - sizeAt - 4));
	}
}
