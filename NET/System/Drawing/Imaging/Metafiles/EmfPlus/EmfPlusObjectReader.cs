// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>
/// Reads the serialized objects of EmfPlusObject records ([MS-EMFPLUS] 2.2.1) into SDM objects: brushes, pens, paths,
/// regions, images, fonts, string formats, image attributes and custom line caps.
/// </summary>
internal sealed class EmfPlusObjectReader
{
	private readonly EmfPlusPlayback playback;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlusObjectReader"/> class.
	/// </summary>
	/// <param name="playback">The playback (font substitution, nesting depth, warnings).</param>
	public EmfPlusObjectReader(EmfPlusPlayback playback) => this.playback = playback;

	/// <summary>Reads an object of a type ([MS-EMFPLUS] 2.1.1.22 ObjectType).</summary>
	/// <param name="type">The object type.</param>
	/// <param name="data">The object data.</param>
	/// <returns>The object, or <c>null</c> for an unsupported type.</returns>
	public object? Read(int type, ReadOnlySpan<byte> data)
	{
		EmfPlusReader reader = new(data);
		return type switch
		{
			1 => this.ReadBrush(ref reader),
			2 => this.ReadPen(ref reader),
			3 => ReadPath(ref reader),
			4 => ReadRegion(ref reader),
			5 => this.ReadImage(ref reader),
			6 => this.ReadFont(ref reader),
			7 => ReadStringFormat(ref reader),
			8 => ReadImageAttributes(ref reader),
			9 => ReadCustomLineCap(ref reader),
			_ => null,
		};
	}

	/// <summary>Reads an EmfPlusBrush ([MS-EMFPLUS] 2.2.1.1).</summary>
	private Brush ReadBrush(ref EmfPlusReader r)
	{
		r.U32(); // Version
		uint type = r.U32();
		switch (type)
		{
			case 0:
				return new SolidBrush(r.Argb());
			case 1:
			{
				int style = r.I32();
				Color fore = r.Argb(), back = r.Argb();
				return new HatchBrush(style is >= 0 and <= 52 ? (HatchStyle)style : HatchStyle.Horizontal, fore, back);
			}

			case 2:
				return this.ReadTextureBrush(ref r);
			case 3:
				return ReadPathGradientBrush(ref r);
			case 4:
				return ReadLinearGradientBrush(ref r);
			default:
				throw new EmfFormatException("Unknown brush type.");
		}
	}

	private Brush ReadTextureBrush(ref EmfPlusReader r)
	{
		uint flags = r.U32();
		WrapMode wrap = ToWrapMode(r.I32());
		Matrix3x2? transform = (flags & 0x02) != 0 ? r.Matrix() : null;
		Image? image = r.Remaining > 0 ? this.ReadImage(ref r) : null;
		if (image is null)
		{
			return new SolidBrush(Color.Transparent);
		}

		// The SDM texture brush keeps a reference to its image: the playback disposes the image at its end.
		this.playback.Own(image);
		TextureBrush brush = new(image, wrap);
		if (transform is Matrix3x2 m && IsUsable(m))
		{
			using Matrix matrix = new(m);
			brush.Transform = matrix;
		}

		return brush;
	}

	private static Brush ReadLinearGradientBrush(ref EmfPlusReader r)
	{
		uint flags = r.U32();
		WrapMode wrap = ToWrapMode(r.I32());
		RectangleF rect = r.RectF();
		Color start = r.Argb(), end = r.Argb();
		r.U32();
		r.U32();
		if (!(rect.Width > 0 && rect.Height > 0))
		{
			return new SolidBrush(start);
		}

		LinearGradientBrush brush = new(rect, start, end, LinearGradientMode.Horizontal) { WrapMode = wrap };
		try
		{
			if ((flags & 0x02) != 0)
			{
				Matrix3x2 m = r.Matrix();
				if (IsUsable(m))
				{
					using Matrix matrix = new(m);
					brush.MultiplyTransform(matrix, MatrixOrder.Append);
				}
			}

			if ((flags & 0x04) != 0)
			{
				if (ReadBlendColors(ref r) is ColorBlend colors)
				{
					brush.InterpolationColors = colors;
				}
			}
			else if ((flags & 0x18) != 0)
			{
				if (ReadBlendFactors(ref r) is Blend blend)
				{
					brush.Blend = blend;
				}
			}

			brush.GammaCorrection = (flags & 0x80) != 0;
			return brush;
		}
		catch
		{
			brush.Dispose();
			throw;
		}
	}

	private static Brush ReadPathGradientBrush(ref EmfPlusReader r)
	{
		uint flags = r.U32();
		WrapMode wrap = ToWrapMode(r.I32());
		Color center = r.Argb();
		PointF centerPoint = r.PointF();
		int surroundCount = r.Count(4, EmfLimits.MaxPoints);
		Color[] surround = new Color[surroundCount];
		for (int i = 0; i < surroundCount; i++)
		{
			surround[i] = r.Argb();
		}

		PathGradientBrush brush;
		if ((flags & 0x01) != 0)
		{
			int size = r.I32();
			if (size < 0 || size > r.Remaining)
			{
				throw new EmfFormatException("Invalid boundary path size.");
			}

			EmfPlusReader pathReader = new(r.Take(size));
			using GraphicsPath path = ReadPath(ref pathReader);
			if (path.PointCount < 2)
			{
				return new SolidBrush(center);
			}

			brush = new PathGradientBrush(path);
		}
		else
		{
			int count = r.Count(8, EmfLimits.MaxPoints);
			PointF[] points = r.Points(count, false, false);
			if (count < 2)
			{
				return new SolidBrush(center);
			}

			brush = new PathGradientBrush(points);
		}

		try
		{
			brush.WrapMode = wrap;
			brush.CenterColor = center;
			brush.CenterPoint = centerPoint;
			if (surround.Length > 0)
			{
				brush.SurroundColors = surround;
			}

			if ((flags & 0x02) != 0)
			{
				Matrix3x2 m = r.Matrix();
				if (IsUsable(m))
				{
					using Matrix matrix = new(m);
					brush.MultiplyTransform(matrix, MatrixOrder.Append);
				}
			}

			if ((flags & 0x04) != 0)
			{
				if (ReadBlendColors(ref r) is ColorBlend colors)
				{
					brush.InterpolationColors = colors;
				}
			}
			else if ((flags & 0x08) != 0)
			{
				if (ReadBlendFactors(ref r) is Blend blend)
				{
					brush.Blend = blend;
				}
			}

			if ((flags & 0x40) != 0 && r.Remaining >= 12)
			{
				r.U32(); // FocusScaleCount (2)
				float fx = r.F32(), fy = r.F32();
				brush.FocusScales = new PointF(MathCompat.Clamp(fx, 0, 1), MathCompat.Clamp(fy, 0, 1));
			}

			return brush;
		}
		catch
		{
			brush.Dispose();
			throw;
		}
	}

	private static ColorBlend? ReadBlendColors(ref EmfPlusReader r)
	{
		int count = r.Count(8, EmfLimits.MaxPatternEntries);
		float[] positions = new float[count];
		Color[] colors = new Color[count];
		for (int i = 0; i < count; i++)
		{
			positions[i] = r.F32();
		}

		for (int i = 0; i < count; i++)
		{
			colors[i] = r.Argb();
		}

		if (count < 2 || positions[0] != 0 || positions[^1] != 1)
		{
			return null;
		}

		return new ColorBlend(count) { Positions = positions, Colors = colors };
	}

	private static Blend? ReadBlendFactors(ref EmfPlusReader r)
	{
		int count = r.Count(8, EmfLimits.MaxPatternEntries);
		float[] positions = new float[count];
		float[] factors = new float[count];
		for (int i = 0; i < count; i++)
		{
			positions[i] = r.F32();
		}

		for (int i = 0; i < count; i++)
		{
			factors[i] = MathCompat.Clamp(r.F32(), 0, 1);
		}

		if (count < 2 || positions[0] != 0 || positions[^1] != 1)
		{
			return null;
		}

		return new Blend(count) { Positions = positions, Factors = factors };
	}

	/// <summary>Reads an EmfPlusPen ([MS-EMFPLUS] 2.2.1.7).</summary>
	private EmfPlusPen ReadPen(ref EmfPlusReader r)
	{
		r.U32(); // Version
		r.U32(); // Type
		uint flags = r.U32();
		GraphicsUnit unit = ToUnit(r.U32());
		float width = MathF.Abs(r.F32());
		Matrix3x2? transform = null;
		LineCap? startCap = null, endCap = null;
		LineJoin join = LineJoin.Miter;
		float miter = 10;
		DashStyle dashStyle = DashStyle.Solid;
		DashCap dashCap = DashCap.Flat;
		float dashOffset = 0;
		float[]? dashes = null, compound = null;
		PenAlignment alignment = PenAlignment.Center;
		CustomLineCap? customStart = null, customEnd = null;
		try
		{
			if ((flags & 0x0001) != 0)
			{
				transform = r.Matrix();
			}

			if ((flags & 0x0002) != 0)
			{
				startCap = ToLineCap(r.I32());
			}

			if ((flags & 0x0004) != 0)
			{
				endCap = ToLineCap(r.I32());
			}

			if ((flags & 0x0008) != 0)
			{
				uint j = r.U32();
				join = j <= 3 ? (LineJoin)j : LineJoin.Miter;
			}

			if ((flags & 0x0010) != 0)
			{
				miter = MathCompat.Clamp(r.F32(), 1, 1e5f);
			}

			if ((flags & 0x0020) != 0)
			{
				int style = r.I32();
				dashStyle = style is >= 0 and <= 5 ? (DashStyle)style : DashStyle.Solid;
			}

			if ((flags & 0x0040) != 0)
			{
				int cap = r.I32();
				dashCap = cap switch { 2 => DashCap.Round, 3 => DashCap.Triangle, _ => DashCap.Flat };
			}

			if ((flags & 0x0080) != 0)
			{
				dashOffset = r.F32();
			}

			if ((flags & 0x0100) != 0)
			{
				int count = r.Count(4, EmfLimits.MaxPatternEntries);
				dashes = new float[count];
				for (int i = 0; i < count; i++)
				{
					dashes[i] = MathF.Max(r.F32(), 1e-3f);
				}
			}

			if ((flags & 0x0200) != 0)
			{
				int value = r.I32();
				alignment = value is >= 0 and <= 4 ? (PenAlignment)value : PenAlignment.Center;
			}

			if ((flags & 0x0400) != 0)
			{
				int count = r.Count(4, EmfLimits.MaxPatternEntries);
				compound = new float[count];
				for (int i = 0; i < count; i++)
				{
					compound[i] = r.F32();
				}
			}

			if ((flags & 0x0800) != 0)
			{
				customStart = ReadEmbeddedCap(ref r);
			}

			if ((flags & 0x1000) != 0)
			{
				customEnd = ReadEmbeddedCap(ref r);
			}

			using Brush brush = this.ReadBrush(ref r);
			Pen pen = new(brush, width)
			{
				LineJoin = join,
				MiterLimit = miter,
				Alignment = alignment,
			};

			if (startCap is LineCap s)
			{
				pen.StartCap = s;
			}

			if (endCap is LineCap e)
			{
				pen.EndCap = e;
			}

			if (dashes is not null && dashes.Length > 0)
			{
				pen.DashPattern = dashes;
			}
			else if (dashStyle != DashStyle.Custom)
			{
				pen.DashStyle = dashStyle;
			}

			if (pen.DashStyle != DashStyle.Solid)
			{
				pen.DashCap = dashCap;
				pen.DashOffset = dashOffset;
			}

			if (transform is Matrix3x2 m && IsUsable(m))
			{
				using Matrix matrix = new(m);
				pen.Transform = matrix;
			}

			if (compound is not null)
			{
				try
				{
					pen.CompoundArray = compound;
				}
				catch (ArgumentException)
				{
					this.playback.Warn("An invalid compound array is ignored.");
				}
			}

			// The custom caps (the pen keeps copies) replace the line caps.
			if (customStart is not null)
			{
				pen.CustomStartCap = customStart;
			}

			if (customEnd is not null)
			{
				pen.CustomEndCap = customEnd;
			}

			return new EmfPlusPen(pen, unit);
		}
		finally
		{
			customStart?.Dispose();
			customEnd?.Dispose();
		}
	}

	private static CustomLineCap ReadEmbeddedCap(ref EmfPlusReader r)
	{
		int size = r.I32();
		if (size < 0 || size > r.Remaining)
		{
			throw new EmfFormatException("Invalid custom cap size.");
		}

		EmfPlusReader capReader = new(r.Take(size));
		return ReadCustomLineCap(ref capReader);
	}

	/// <summary>Reads an EmfPlusCustomLineCap ([MS-EMFPLUS] 2.2.1.2): an adjustable arrow cap or a cap of paths.</summary>
	private static CustomLineCap ReadCustomLineCap(ref EmfPlusReader r)
	{
		r.U32(); // Version
		int type = r.I32();
		if (type == 1)
		{
			// EmfPlusCustomLineCapArrowData: Width, Height, MiddleInset, FillState, LineStartCap, LineEndCap,
			// LineJoin, LineMiterLimit, WidthScale, FillHotSpot, LineHotSpot.
			float width = MathCompat.Clamp(r.F32(), 0, 1000), height = MathCompat.Clamp(r.F32(), 0, 1000), inset = MathCompat.Clamp(r.F32(), -1000, 1000);
			bool fill = r.U32() != 0;
			LineCap start = ToBaseCap(r.I32()), end = ToBaseCap(r.I32());
			LineJoin join = ToLineJoin(r.U32());
			r.F32(); // LineMiterLimit
			float scale = MathCompat.Clamp(r.F32(), 0, 1000);
			AdjustableArrowCap arrow = new(width, height, fill) { MiddleInset = inset, WidthScale = scale, StrokeJoin = join };
			arrow.SetStrokeCaps(start, end);
			return arrow;
		}

		// EmfPlusCustomLineCapData: CustomLineCapDataFlags, BaseCap, BaseInset, StrokeStartCap, StrokeEndCap,
		// StrokeJoin, StrokeMiterLimit, WidthScale, FillHotSpot, LineHotSpot, then the fill and/or line path.
		uint flags = r.U32();
		LineCap baseCap = ToBaseCap(r.I32());
		float baseInset = MathCompat.Clamp(r.F32(), -1000, 1000);
		LineCap strokeStart = ToBaseCap(r.I32()), strokeEnd = ToBaseCap(r.I32());
		LineJoin strokeJoin = ToLineJoin(r.U32());
		r.F32(); // StrokeMiterLimit
		float widthScale = MathCompat.Clamp(r.F32(), 0, 1000);
		r.Skip(16);
		using GraphicsPath? fillPath = (flags & 1) != 0 ? ReadLengthPrefixedPath(ref r) : null;
		using GraphicsPath? linePath = (flags & 2) != 0 ? ReadLengthPrefixedPath(ref r) : null;
		if (fillPath is null && linePath is null)
		{
			throw new EmfFormatException("A custom line cap without paths.");
		}

		CustomLineCap cap = new(fillPath, linePath, baseCap, baseInset) { WidthScale = widthScale, StrokeJoin = strokeJoin };
		cap.SetStrokeCaps(strokeStart, strokeEnd);
		return cap;
	}

	private static LineCap ToBaseCap(int value) => value is >= 0 and <= 3 ? (LineCap)value : LineCap.Flat;

	private static LineJoin ToLineJoin(uint value) => value <= 3 ? (LineJoin)value : LineJoin.Miter;

	private static GraphicsPath ReadLengthPrefixedPath(ref EmfPlusReader r)
	{
		int size = r.I32();
		if (size < 0 || size > r.Remaining)
		{
			throw new EmfFormatException("Invalid path size.");
		}

		EmfPlusReader pathReader = new(r.Take(size));
		return ReadPath(ref pathReader);
	}

	/// <summary>Reads an EmfPlusPath ([MS-EMFPLUS] 2.2.1.6).</summary>
	public static GraphicsPath ReadPath(ref EmfPlusReader r)
	{
		r.U32(); // Version
		int count = r.Count(1, EmfLimits.MaxPoints);
		uint flags = r.U32();
		bool compressed = (flags & 0x4000) != 0, rle = (flags & 0x1000) != 0, relative = (flags & 0x0800) != 0;
		PointF[] points = r.Points(count, compressed, relative);
		byte[] types = new byte[count];
		if (rle)
		{
			int i = 0;
			while (i < count)
			{
				int run = r.U8() & 0x3F;
				byte t = r.U8();
				for (int k = 0; k < run && i < count; k++)
				{
					types[i++] = t;
				}

				if (run == 0)
				{
					throw new EmfFormatException("Empty run of path point types.");
				}
			}
		}
		else
		{
			r.Take(count).CopyTo(types);
		}

		// Normalize the types so that SDM accepts them: the first point of a figure starts it, beziers come in threes.
		for (int i = 0; i < count; i++)
		{
			int kind = types[i] & 0x07;
			if (kind is not (0 or 1 or 3))
			{
				types[i] = (byte)((types[i] & 0xF8) | 1);
			}
		}

		if (count > 0)
		{
			types[0] = (byte)(types[0] & 0xF8);
		}

		try
		{
			// The winding fill mode, which [MS-EMFPLUS] does not define for a path object (see EmfPlusObjectWriter).
			FillMode fillMode = (flags & 0x2000) != 0 ? FillMode.Winding : FillMode.Alternate;
			return count == 0 ? new GraphicsPath(fillMode) : new GraphicsPath(points, types, fillMode);
		}
		catch (ArgumentException)
		{
			GraphicsPath fallback = new();
			if (count >= 2)
			{
				fallback.AddLines(points);
			}

			return fallback;
		}
	}

	/// <summary>Reads an EmfPlusRegion ([MS-EMFPLUS] 2.2.1.8): a tree of region nodes.</summary>
	public static Region ReadRegion(ref EmfPlusReader r)
	{
		r.U32(); // Version
		uint nodes = r.U32();
		if (nodes > EmfLimits.MaxRegionRectangles)
		{
			throw new EmfFormatException("Too many region nodes.");
		}

		int budget = EmfLimits.MaxRegionRectangles;
		return ReadRegionNode(ref r, 0, ref budget);
	}

	private static Region ReadRegionNode(ref EmfPlusReader r, int depth, ref int budget)
	{
		if (depth > EmfLimits.MaxRegionDepth || --budget < 0)
		{
			throw new EmfFormatException("Region too complex.");
		}

		uint type = r.U32();
		switch (type)
		{
			case 0x10000000:
			{
				RectangleF rect = r.RectF();
				return new Region(rect);
			}

			case 0x10000001:
			{
				using GraphicsPath path = ReadLengthPrefixedPath(ref r);
				return new Region(path);
			}

			case 0x10000002:
			{
				Region empty = new();
				empty.MakeEmpty();
				return empty;
			}

			case 0x10000003:
				return new Region();
			case >= 1 and <= 5:
			{
				Region left = ReadRegionNode(ref r, depth + 1, ref budget);
				try
				{
					using Region right = ReadRegionNode(ref r, depth + 1, ref budget);
					switch (type)
					{
						case 1:
							left.Intersect(right);
							break;
						case 2:
							left.Union(right);
							break;
						case 3:
							left.Xor(right);
							break;
						case 4:
							left.Exclude(right);
							break;
						default:
							left.Complement(right);
							break;
					}

					return left;
				}
				catch
				{
					left.Dispose();
					throw;
				}
			}

			default:
				throw new EmfFormatException("Unknown region node type.");
		}
	}

	/// <summary>Reads an EmfPlusImage ([MS-EMFPLUS] 2.2.1.4): a bitmap or a metafile.</summary>
	private Image? ReadImage(ref EmfPlusReader r)
	{
		r.U32(); // Version
		uint type = r.U32();
		if (type == 1)
		{
			return this.ReadBitmap(ref r);
		}

		if (type == 2)
		{
			// EmfPlusMetafile: Type, MetafileDataSize, MetafileData.
			r.U32();
			int size = r.Count(1, int.MaxValue);
			byte[] bytes = r.Take(size).ToArray();
			int depth = this.playback.NestingDepth + 1;
			if (depth > EmfLimits.MaxNestingDepth)
			{
				this.playback.Warn("Metafiles nested too deeply are not drawn.");
				return null;
			}

			try
			{
				return new Metafile(bytes, depth) { ParentReport = this.playback.Report };
			}
			catch (ArgumentException)
			{
				this.playback.Warn("A nested metafile could not be read.");
				return null;
			}
		}

		this.playback.Warn("An image object of an unknown type is not drawn.");
		return null;
	}

	private Bitmap? ReadBitmap(ref EmfPlusReader r)
	{
		// EmfPlusBitmap: Width, Height, Stride, PixelFormat, Type (0 pixels, 1 compressed), BitmapData.
		int width = r.I32(), height = r.I32(), stride = r.I32();
		uint format = r.U32();
		uint type = r.U32();
		if (type == 1)
		{
			byte[] bytes = r.Rest().ToArray();
			try
			{
				Bitmap bitmap = new(new MemoryStream(bytes, false));
				if ((long)bitmap.Width * bitmap.Height > EmfLimits.MaxBitmapPixels)
				{
					bitmap.Dispose();
					return null;
				}

				return bitmap;
			}
			catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException or InvalidOperationException)
			{
				this.playback.Warn("A compressed image could not be decoded.");
				return null;
			}
		}

		if (width <= 0 || height <= 0 || (long)width * height > EmfLimits.MaxBitmapPixels || stride <= 0)
		{
			throw new EmfFormatException("Invalid bitmap.");
		}

		Color[]? palette = null;
		if ((format & 0x00010000) != 0)
		{
			// EmfPlusPalette: PaletteStyleFlags, PaletteCount, PaletteEntries.
			r.U32();
			int count = r.Count(4, 256);
			palette = new Color[count];
			for (int i = 0; i < count; i++)
			{
				palette[i] = r.Argb();
			}
		}

		int bits = (int)((format >> 8) & 0xFF);
		if (bits is not (1 or 4 or 8 or 16 or 24 or 32 or 48 or 64) || (long)stride * height > r.Remaining || stride < (((long)width * bits) + 7) / 8)
		{
			throw new EmfFormatException("Invalid bitmap data.");
		}

		ReadOnlySpan<byte> data = r.Take(stride * height);
		int[] pixels = new int[width * height];
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = data.Slice(y * stride, stride);
			for (int x = 0; x < width; x++)
			{
				pixels[(y * width) + x] = ReadPixel(row, x, format, bits, palette);
			}
		}

		return WmfRaster.CreateBitmap(width, height, pixels);
	}

	private static int ReadPixel(ReadOnlySpan<byte> row, int x, uint format, int bits, Color[]? palette)
	{
		switch (bits)
		{
			case 1:
			case 4:
			case 8:
			{
				int perByte = 8 / bits;
				int index = (row[x / perByte] >> (8 - (bits * ((x % perByte) + 1)))) & ((1 << bits) - 1);
				return palette is not null && index < palette.Length ? palette[index].ToArgb() : unchecked((int)0xFF000000);
			}

			case 16:
			{
				int v = row[x * 2] | (row[(x * 2) + 1] << 8);
				switch (format & 0xFF)
				{
					case 0x04: // 16bppGrayScale
					{
						int g = v >> 8;
						return unchecked((int)0xFF000000) | (g << 16) | (g << 8) | g;
					}

					case 0x06: // 16bppRgb565
						return unchecked((int)0xFF000000) | (Expand((v >> 11) & 0x1F, 5) << 16) | (Expand((v >> 5) & 0x3F, 6) << 8) | Expand(v & 0x1F, 5);
					default: // 16bppRgb555, 16bppArgb1555
					{
						int a = (format & 0xFF) == 0x07 && (v & 0x8000) == 0 ? 0 : 0xFF;
						return (a << 24) | (Expand((v >> 10) & 0x1F, 5) << 16) | (Expand((v >> 5) & 0x1F, 5) << 8) | Expand(v & 0x1F, 5);
					}
				}
			}

			case 24:
				return unchecked((int)0xFF000000) | (row[(x * 3) + 2] << 16) | (row[(x * 3) + 1] << 8) | row[x * 3];
			case 32:
			{
				int o = x * 4;
				int b = row[o], g = row[o + 1], red = row[o + 2], a = row[o + 3];
				uint f = format & 0xFF;
				if (f == 0x09)
				{
					a = 255;
				}
				else if (f == 0x0B && a > 0 && a < 255)
				{
					red = Math.Min(255, ((red * 255) + (a / 2)) / a);
					g = Math.Min(255, ((g * 255) + (a / 2)) / a);
					b = Math.Min(255, ((b * 255) + (a / 2)) / a);
				}

				return (a << 24) | (red << 16) | (g << 8) | b;
			}

			case 48:
			{
				int o = x * 6;
				return unchecked((int)0xFF000000) | (row[o + 5] << 16) | (row[o + 3] << 8) | row[o + 1];
			}

			default:
			{
				int o = x * 8;
				int a = row[o + 7];
				return (a << 24) | (row[o + 5] << 16) | (row[o + 3] << 8) | row[o + 1];
			}
		}

		static int Expand(int v, int bits) => (v << (8 - bits)) | (v >> ((2 * bits) - 8));
	}

	/// <summary>Reads an EmfPlusFont ([MS-EMFPLUS] 2.2.1.5).</summary>
	private EmfPlusFont ReadFont(ref EmfPlusReader r)
	{
		r.U32(); // Version
		float size = MathF.Abs(r.F32());
		GraphicsUnit unit = ToUnit(r.U32());
		int style = r.I32();
		r.U32(); // Reserved
		int length = r.Count(2, 256);
		string name = r.String(length).TrimEnd('\0');
		return new EmfPlusFont
		{
			Family = this.playback.Fonts.Substitute(name, 0),
			EmSize = size,
			Unit = unit,
			Style = (FontStyle)(style & 0x0F),
		};
	}

	/// <summary>Reads an EmfPlusStringFormat ([MS-EMFPLUS] 2.2.1.9).</summary>
	private static StringFormat ReadStringFormat(ref EmfPlusReader r)
	{
		r.U32(); // Version
		uint flags = r.U32();
		r.U32(); // Language
		uint alignment = r.U32(), lineAlignment = r.U32();
		uint digitSubstitution = r.U32();
		int digitLanguage = r.I32();
		float firstTab = r.F32();
		int hotkey = r.I32();
		float leading = r.F32(), trailing = r.F32(), tracking = r.F32();
		uint trimming = r.U32();
		int tabCount = r.I32();
		int rangeCount = r.I32();
		StringFormat format = new((StringFormatFlags)(flags & 0x7FFF))
		{
			Alignment = alignment <= 2 ? (StringAlignment)alignment : StringAlignment.Near,
			LineAlignment = lineAlignment <= 2 ? (StringAlignment)lineAlignment : StringAlignment.Near,
			Trimming = trimming <= 5 ? (StringTrimming)trimming : StringTrimming.None,
			HotkeyPrefix = hotkey is >= 0 and <= 2 ? (System.Drawing.Text.HotkeyPrefix)hotkey : System.Drawing.Text.HotkeyPrefix.None,
		};

		// The typographic layout (GenericTypographic) has no margins and no tracking ([MS-EMFPLUS] 2.2.1.9).
		if (leading == 0 && trailing == 0 && tracking == 1)
		{
			format.MakeTypographic();
		}

		if (digitSubstitution <= 4)
		{
			format.SetDigitSubstitution(digitLanguage, (StringDigitSubstitute)digitSubstitution);
		}

		// EmfPlusStringFormatData: the tab stops, then the character ranges.
		if (tabCount > 0 && tabCount <= EmfLimits.MaxPatternEntries && (long)tabCount * 4 <= r.Remaining)
		{
			float[] tabs = new float[tabCount];
			for (int i = 0; i < tabCount; i++)
			{
				tabs[i] = r.F32();
			}

			if (firstTab >= 0)
			{
				format.SetTabStops(firstTab, tabs);
			}

			if (rangeCount > 0 && rangeCount <= 32 && (long)rangeCount * 8 <= r.Remaining)
			{
				CharacterRange[] ranges = new CharacterRange[rangeCount];
				for (int i = 0; i < rangeCount; i++)
				{
					ranges[i] = new CharacterRange(r.I32(), r.I32());
				}

				format.SetMeasurableCharacterRanges(ranges);
			}
		}

		return format;
	}

	/// <summary>Reads an EmfPlusImageAttributes ([MS-EMFPLUS] 2.2.1.5).</summary>
	private static ImageAttributes ReadImageAttributes(ref EmfPlusReader r)
	{
		r.U32(); // Version
		r.U32(); // Reserved1
		WrapMode wrap = ToWrapMode(r.I32());
		Color clamp = r.Argb();
		bool objectClamp = r.I32() == 1;
		ImageAttributes attributes = new();
		attributes.SetWrapMode(wrap, clamp, objectClamp);
		return attributes;
	}

	/// <summary>Converts a GraphicsUnit value of a record.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The unit (pixel for unknown values).</returns>
	public static GraphicsUnit ToUnit(uint value) => value <= 6 ? (GraphicsUnit)value : GraphicsUnit.Pixel;

	private static WrapMode ToWrapMode(int value) => value is >= 0 and <= 4 ? (WrapMode)value : WrapMode.Tile;

	private static LineCap ToLineCap(int value) => value switch
	{
		0 or 1 or 2 or 3 or 0x10 or 0x11 or 0x12 or 0x13 or 0x14 => (LineCap)value,
		_ => LineCap.Flat,
	};

	private static bool IsUsable(Matrix3x2 m)
		=> MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
			&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32) && MathF.Abs(m.GetDeterminant()) > 1e-20f;
}
