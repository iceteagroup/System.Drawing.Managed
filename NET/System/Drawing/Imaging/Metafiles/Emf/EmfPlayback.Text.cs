// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;
using System.Text;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <content>
/// EMR_EXTTEXTOUTA/W, EMR_POLYTEXTOUTA/W and EMR_SMALLTEXTOUT ([MS-EMF] 2.3.5.8, 2.3.5.9, 2.3.5.32, 2.3.5.33, 2.2.5
/// EmrText) with the text alignment modes, the ExtTextOut options, the logical font rules (2.2.13 LogFont) and font
/// substitution.
/// </content>
internal sealed partial class EmfPlayback
{
	private const int TaUpdateCP = 0x0001;
	private const int TaRight = 0x0002;
	private const int TaCenter = 0x0006;
	private const int TaBottom = 0x0008;
	private const int TaBaseline = 0x0018;
	private const int EtoOpaque = 0x0002;
	private const int EtoClipped = 0x0004;
	private const int EtoGlyphIndex = 0x0010;
	private const int EtoNoRect = 0x0100;
	private const int EtoSmallChars = 0x0200;
	private const int EtoPdy = 0x2000;

	private StringFormat? typographicFormat;

	private StringFormat TypographicFormat => this.typographicFormat ??= CreateTypographicFormat();

	private WmfRecordStatus ExtTextOut(in EmfRecord r, int offset, bool wide, uint graphicsMode)
	{
		// EmrText: Reference, Chars, offString, Options, Rectangle (unless ETO_NO_RECT), offDx.
		Vector2 reference = r.PointL(offset);
		uint chars = r.U32(offset + 8);
		uint offString = r.U32(offset + 12);
		int options = (int)r.U32(offset + 16);
		RectangleF? rect = null;
		int dxField = offset + 20;
		if ((options & EtoNoRect) == 0)
		{
			RectangleF box = Ltrb(r.RectL(offset + 20));
			if (box.Width > 0 && box.Height > 0)
			{
				rect = box;
			}

			dxField += 16;
		}

		uint offDx = r.U32(dxField);
		if (chars > EmfLimits.MaxTextLength * 4)
		{
			throw new EmfFormatException("String too long.");
		}

		ReadOnlySpan<byte> bytes = chars == 0 ? default : r.Range(offString, chars * (wide ? 2u : 1u));
		bool pairs = (options & EtoPdy) != 0;
		int[]? dx = null;
		if (chars > 0 && offDx != 0 && offDx < (uint)r.Length)
		{
			uint count = chars * (pairs ? 2u : 1u);
			if (offDx + ((long)count * 4) <= r.Length)
			{
				dx = new int[count];
				for (int i = 0; i < dx.Length; i++)
				{
					dx[i] = r.I32((int)offDx + (i * 4));
				}
			}
		}

		return this.DrawText(reference, bytes, wide, options, rect, dx, pairs);
	}

	private WmfRecordStatus PolyTextOut(in EmfRecord r, bool wide)
	{
		// Bounds, iGraphicsMode, exScale, eyScale, cStrings, aEmrText[cStrings] (40 bytes each, with the rectangle).
		uint count = r.U32(36);
		if (count > EmfLimits.MaxTextLength || 40 + ((long)count * 40) > r.Length)
		{
			throw new EmfFormatException("Invalid string count.");
		}

		WmfRecordStatus status = WmfRecordStatus.Played;
		for (int i = 0; i < count; i++)
		{
			WmfRecordStatus s = this.ExtTextOut(r, 40 + (i * 40), wide, r.U32(24));
			if (s != WmfRecordStatus.Played)
			{
				status = s;
			}
		}

		return status;
	}

	private WmfRecordStatus SmallTextOut(in EmfRecord r)
	{
		// x, y, cChars, fuOptions, iGraphicsMode, exScale, eyScale, Bounds (unless ETO_NO_RECT), text.
		Vector2 reference = r.PointL(8);
		uint chars = r.U32(16);
		int options = (int)r.U32(20);
		int offset = 36;
		RectangleF? rect = null;
		if ((options & EtoNoRect) == 0)
		{
			rect = Ltrb(r.RectL(36));
			offset += 16;
		}

		bool wide = (options & EtoSmallChars) == 0;
		if (chars > EmfLimits.MaxTextLength * 4)
		{
			throw new EmfFormatException("String too long.");
		}

		ReadOnlySpan<byte> bytes = r.Slice(offset, chars * (wide ? 2 : 1));
		return this.DrawText(reference, bytes, wide, options, rect, null, false);
	}

	private WmfRecordStatus DrawText(Vector2 origin, ReadOnlySpan<byte> bytes, bool wide, int options, RectangleF? rect, int[]? dx, bool dxPairs)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		if (rect is RectangleF opaqueRect && (options & EtoOpaque) != 0 && !this.pathOpen)
		{
			using SolidBrush background = new(this.Resolve(this.dc.BkColor));
			this.graphics.FillRectangle(background, opaqueRect);
		}

		if (bytes.Length == 0)
		{
			return WmfRecordStatus.Played;
		}

		if ((options & EtoGlyphIndex) != 0)
		{
			this.report.Warn("ExtTextOut with ETO_GLYPH_INDEX (glyph indexes of the recording font) is not supported.");
			return WmfRecordStatus.Ignored;
		}

		WmfFont logicalFont = this.dc.Font;
		this.fonts.Resolve(logicalFont);
		if (logicalFont.Family is null)
		{
			this.report.Warn($"Font '{logicalFont.Face}' is a symbol font that is not installed; its text is not drawn.");
			return WmfRecordStatus.Approximated;
		}

		// Decode the characters, keeping for each the sum of the Dx values of its code units or bytes.
		List<char> chars = new(bytes.Length);
		List<float>? charDx = dx is null ? null : new List<float>(bytes.Length);
		List<float>? charDy = dxPairs && dx is not null ? new List<float>(bytes.Length) : null;
		DecodeText(logicalFont, bytes, wide, dx, dxPairs, chars, charDx, charDy);
		if (chars.Count > EmfLimits.MaxTextLength)
		{
			chars.RemoveRange(EmfLimits.MaxTextLength, chars.Count - EmfLimits.MaxTextLength);
			charDx?.RemoveRange(EmfLimits.MaxTextLength, charDx.Count - EmfLimits.MaxTextLength);
			charDy?.RemoveRange(EmfLimits.MaxTextLength, charDy.Count - EmfLimits.MaxTextLength);
		}

		string text = new(chars.ToArray());

		// Glyph space: the baseline along the escapement, glyphs upright on the device (y down in glyph space).
		float flip = this.logicalToRef.GetDeterminant() < 0 ? -1 : 1;
		float e = logicalFont.Escapement / 10f * MathF.PI / 180f;
		Vector2 ex = new(MathF.Cos(e), -flip * MathF.Sin(e));
		Vector2 ey = new(MathF.Sin(e), flip * MathF.Cos(e));
		float lx = Vector2.TransformNormal(ex, this.logicalToTarget).Length();
		float ly = Vector2.TransformNormal(ey, this.logicalToTarget).Length();
		if (lx <= 0 || ly <= 0 || !MathCompat.IsFinite(lx) || !MathCompat.IsFinite(ly))
		{
			return WmfRecordStatus.Played;
		}

		FontFamily family = logicalFont.Family;
		FontStyle style = logicalFont.Style;
		float emHeight = family.GetEmHeight(style);
		float cellAscent = family.GetCellAscent(style), cellDescent = family.GetCellDescent(style);
		float refScaleY = Vector2.TransformNormal(ey, this.logicalToRef).Length();
		float em = logicalFont.Height < 0 ? -logicalFont.Height
			: logicalFont.Height > 0 ? logicalFont.Height * emHeight / MathF.Max(cellAscent + cellDescent, 1)
			: this.header.DpiY * 12f / 72f / MathF.Max(refScaleY, 1e-6f);
		em = MathCompat.Clamp(em, 0.01f, 1e6f);
		Font font = logicalFont.GetFont(em);
		float ascent = em * cellAscent / emHeight, descent = em * cellDescent / emHeight;

		// The horizontal stretch: natural glyphs on the device for a zero width, else the average character width.
		float stretch = ly / lx;
		if (logicalFont.Width != 0)
		{
			float natural = this.graphics.MeasureString("abcdefghijklmnopqrstuvwxyz", font, PointF.Empty, this.TypographicFormat).Width / 26;
			if (natural > 0)
			{
				stretch = Math.Abs(logicalFont.Width) / natural;
			}
		}

		stretch = MathCompat.Clamp(stretch, 0.001f, 1000f);

		// Advances in glyph space (logical units along the baseline divided by the stretch).
		float[]? advances = null;
		int breakExtra = this.dc.BreakCount > 0 ? this.dc.BreakExtra : 0;
		if (charDx is not null)
		{
			advances = new float[chars.Count];
			for (int i = 0; i < advances.Length; i++)
			{
				advances[i] = charDx[i] / stretch;
			}
		}
		else if (this.dc.CharExtra != 0 || breakExtra != 0)
		{
			advances = new float[chars.Count];
			Dictionary<char, float> measured = new();
			int breaks = 0;
			for (int i = 0; i < advances.Length; i++)
			{
				char c = chars[i];
				if (!measured.TryGetValue(c, out float w))
				{
					w = this.graphics.MeasureString(c.ToString(), font, PointF.Empty, this.TypographicFormat).Width;
					measured[c] = w;
				}

				float extra = this.dc.CharExtra;
				if (c == ' ' && breakExtra != 0)
				{
					int count = this.dc.BreakCount;
					extra += (breakExtra / count) + (breaks++ < Math.Abs(breakExtra % count) ? Math.Sign(breakExtra) : 0);
				}

				advances[i] = w + (extra / stretch);
			}
		}

		float width = 0;
		if (advances is not null)
		{
			foreach (float a in advances)
			{
				width += a;
			}
		}
		else
		{
			width = this.graphics.MeasureString(text, font, PointF.Empty, this.TypographicFormat).Width;
		}

		bool updateCP = (this.dc.TextAlign & TaUpdateCP) != 0;
		Vector2 reference = updateCP ? this.dc.Position : origin;
		int horizontal = this.dc.TextAlign & TaCenter;
		float x0 = horizontal == TaCenter ? -width / 2 : horizontal == TaRight ? -width : 0;
		float baseline = (this.dc.TextAlign & TaBaseline) switch
		{
			TaBaseline => 0,
			TaBottom => -descent,
			_ => ascent,
		};
		float top = baseline - ascent;
		Matrix3x2 glyphToLogical = new(ex.X * stretch, ex.Y * stretch, ey.X, ey.Y, reference.X, reference.Y);

		if (this.pathOpen && this.path is not null)
		{
			this.AddTextToPath(text, chars, advances, charDy, family, style, em, x0, top, glyphToLogical);
		}
		else
		{
			this.RenderText(text, chars, advances, charDy, font, x0, top, width, ascent + descent, options, rect, glyphToLogical);
		}

		if (updateCP)
		{
			// The current position moves along the text: to its end for TA_LEFT, to its start for TA_RIGHT.
			float move = horizontal == TaCenter ? 0 : horizontal == TaRight ? -width : width;
			this.dc.Position += ex * move * stretch;
		}

		return WmfRecordStatus.Played;
	}

	private void RenderText(string text, List<char> chars, float[]? advances, List<float>? charDy, Font font, float x0, float top, float width, float height, int options, RectangleF? rect, Matrix3x2 glyphToLogical)
	{
		// ETO_CLIPPED: clip to the rectangle (logical coordinates, under the logical transform).
		bool clipped = rect is not null && (options & EtoClipped) != 0;
		if (clipped)
		{
			this.graphics.IntersectClip(rect!.Value);
		}

		try
		{
			this.graphics.TransformElementsCore = glyphToLogical * this.logicalToTarget;
			if (this.dc.BkMode == EmfDeviceContext.Opaque && (options & EtoOpaque) == 0)
			{
				using SolidBrush background = new(this.Resolve(this.dc.BkColor));
				this.graphics.FillRectangle(background, x0, top, width, height);
			}

			using SolidBrush brush = new(this.Resolve(this.dc.TextColor));
			if (advances is null)
			{
				this.graphics.DrawString(text, font, brush, x0, top, this.TypographicFormat);
			}
			else
			{
				float x = x0, y = top;
				for (int i = 0; i < chars.Count; i++)
				{
					if (!char.IsWhiteSpace(chars[i]))
					{
						this.graphics.DrawString(chars[i].ToString(), font, brush, x, y, this.TypographicFormat);
					}

					x += advances[i];
					if (charDy is not null)
					{
						y -= charDy[i];
					}
				}
			}
		}
		finally
		{
			this.graphics.TransformElementsCore = this.logicalToTarget;
			if (clipped)
			{
				this.ApplyClip();
			}
		}
	}

	private void AddTextToPath(string text, List<char> chars, float[]? advances, List<float>? charDy, FontFamily family, FontStyle style, float em, float x0, float top, Matrix3x2 glyphToLogical)
	{
		using GraphicsPath glyphs = new(FillMode.Winding);
		if (advances is null)
		{
			glyphs.AddString(text, family, (int)style, em, new PointF(x0, top), this.TypographicFormat);
		}
		else
		{
			float x = x0, y = top;
			for (int i = 0; i < chars.Count; i++)
			{
				if (!char.IsWhiteSpace(chars[i]))
				{
					glyphs.AddString(chars[i].ToString(), family, (int)style, em, new PointF(x, y), this.TypographicFormat);
				}

				x += advances[i];
				if (charDy is not null)
				{
					y -= charDy[i];
				}
			}
		}

		using (Matrix m = new(glyphToLogical))
		{
			glyphs.Transform(m);
		}

		this.Emit(glyphs, fill: false, stroke: false);
	}

	private static void DecodeText(WmfFont font, ReadOnlySpan<byte> bytes, bool wide, int[]? dx, bool dxPairs, List<char> chars, List<float>? charDx, List<float>? charDy)
	{
		int step = dxPairs ? 2 : 1;
		if (wide)
		{
			int count = bytes.Length / 2;
			for (int i = 0; i < count; i++)
			{
				char c = (char)BinaryPrimitives.ReadUInt16LittleEndian(bytes[(i * 2)..]);
				if (font.SymbolKind == WmfSymbolKind.Symbol && (c < 0x100 || c is >= '' and <= ''))
				{
					char mapped = WmfFonts.MapSymbol((byte)c);
					c = mapped == '\0' ? ' ' : mapped;
				}
				else if (font.SymbolKind == WmfSymbolKind.Dingbats && c < 0x100)
				{
					c = (char)(0xF000 + c);
				}

				chars.Add(c);
				charDx?.Add(dx![i * step]);
				charDy?.Add(dx![(i * 2) + 1]);
			}

			return;
		}

		if (font.SymbolKind != WmfSymbolKind.None)
		{
			for (int i = 0; i < bytes.Length; i++)
			{
				char c = font.SymbolKind == WmfSymbolKind.Symbol ? WmfFonts.MapSymbol(bytes[i]) : (char)(0xF000 + bytes[i]);
				chars.Add(c == '\0' ? ' ' : c);
				charDx?.Add(dx![i * step]);
				charDy?.Add(dx![(i * 2) + 1]);
			}

			return;
		}

		Encoding encoding = WmfFonts.GetEncoding(font.CharSet);
		if (dx is null)
		{
			chars.AddRange(encoding.GetString(bytes));
			return;
		}

		// DBCS characters have one Dx value per byte.
		Decoder decoder = encoding.GetDecoder();
		Span<char> buffer = stackalloc char[4];
		float accumulatedX = 0, accumulatedY = 0;
		for (int i = 0; i < bytes.Length; i++)
		{
			accumulatedX += dx[i * step];
			accumulatedY += dxPairs ? dx[(i * 2) + 1] : 0;
			int n = decoder.GetChars(bytes.Slice(i, 1), buffer, i == bytes.Length - 1);
			for (int k = 0; k < n; k++)
			{
				chars.Add(buffer[k]);
				charDx!.Add(k == n - 1 ? accumulatedX : 0);
				charDy?.Add(k == n - 1 ? accumulatedY : 0);
			}

			if (n > 0)
			{
				accumulatedX = accumulatedY = 0;
			}
		}
	}

	private static StringFormat CreateTypographicFormat()
	{
		StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
		format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
		return format;
	}
}
