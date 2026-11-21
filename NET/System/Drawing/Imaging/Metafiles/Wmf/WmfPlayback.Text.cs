// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <content>
/// TEXTOUT and EXTTEXTOUT ([MS-WMF] 2.3.3.20, 2.3.3.5) with the text alignment modes (2.1.2.3 TextAlignmentMode),
/// the ExtTextOut options (2.1.2.2 ExtTextOutOptions), the logical font rules (2.2.1.2) and font substitution.
/// </content>
internal sealed partial class WmfPlayback
{
	private const int TaUpdateCP = 0x0001;
	private const int TaRight = 0x0002;
	private const int TaCenter = 0x0006;
	private const int TaBottom = 0x0008;
	private const int TaBaseline = 0x0018;
	private const int EtoOpaque = 0x0002;
	private const int EtoClipped = 0x0004;
	private const int EtoGlyphIndex = 0x0010;
	private const int EtoPdy = 0x2000;

	private StringFormat? typographicFormat;

	private StringFormat TypographicFormat => this.typographicFormat ??= CreateTypographicFormat();

	private WmfRecordStatus TextOut(in WmfRecord r)
	{
		int length = r.I16(0);
		if (length < 0)
		{
			throw new WmfFormatException("Negative string length.");
		}

		int words = (length + 1) / 2;
		ReadOnlySpan<byte> text = r.Slice(2, length);
		return this.DrawText(new Vector2(r.I16(2 + words), r.I16(1 + words)), text, 0, null, null, false);
	}

	private WmfRecordStatus ExtTextOut(in WmfRecord r)
	{
		Vector2 origin = new(r.I16(1), r.I16(0));
		int length = r.I16(2);
		int options = r.U16(3);
		if (length < 0)
		{
			throw new WmfFormatException("Negative string length.");
		}

		int offset = 8;
		RectangleF? rect = null;
		if ((options & (EtoOpaque | EtoClipped)) != 0)
		{
			rect = Ltrb(r.I16(4), r.I16(5), r.I16(6), r.I16(7));
			offset = 16;
		}

		ReadOnlySpan<byte> text = r.Slice(offset, length);
		int dxOffset = offset + ((length + 1) & ~1);
		int available = (r.Parameters.Length - dxOffset) / 2;
		int[]? dx = null;
		bool pairs = false;
		if (length > 0 && available >= length)
		{
			pairs = (options & EtoPdy) != 0 && available >= length * 2;
			dx = new int[pairs ? length * 2 : length];
			for (int i = 0; i < dx.Length; i++)
			{
				dx[i] = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(dxOffset + (i * 2), 2));
			}
		}

		return this.DrawText(origin, text, options, rect, dx, pairs);
	}

	private WmfRecordStatus DrawText(Vector2 origin, ReadOnlySpan<byte> bytes, int options, RectangleF? rect, int[]? dx, bool dxPairs)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		if (rect is RectangleF opaqueRect && (options & EtoOpaque) != 0)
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

		if (bytes.Length > WmfLimits.MaxTextLength)
		{
			bytes = bytes[..WmfLimits.MaxTextLength];
		}

		// Decode the bytes, keeping for each character the sum of the Dx values of its bytes (DBCS characters have
		// one Dx value per byte).
		List<char> chars = new(bytes.Length);
		List<float>? charDx = dx is null ? null : new List<float>(bytes.Length);
		List<float>? charDy = dxPairs ? new List<float>(bytes.Length) : null;
		this.DecodeText(logicalFont, bytes, dx, dxPairs, chars, charDx, charDy);
		string text = new(chars.ToArray());

		// Geometry in frame space, where GDI text is upright.
		Matrix3x2 logicalToFrame = this.LogicalToFrame();
		float scaleX = new Vector2(logicalToFrame.M11, logicalToFrame.M12).Length();
		float scaleY = new Vector2(logicalToFrame.M21, logicalToFrame.M22).Length();
		bool updateCP = (this.dc.TextAlign & TaUpdateCP) != 0;
		Vector2 reference = Vector2.Transform(updateCP ? this.dc.Position : origin, logicalToFrame);

		FontFamily family = logicalFont.Family;
		FontStyle style = logicalFont.Style;
		float emHeight = family.GetEmHeight(style);
		float cellAscent = family.GetCellAscent(style), cellDescent = family.GetCellDescent(style);
		float em = logicalFont.Height < 0 ? -logicalFont.Height * scaleY
			: logicalFont.Height > 0 ? logicalFont.Height * scaleY * emHeight / MathF.Max(cellAscent + cellDescent, 1)
			: this.unitsPerInch * 12f / 72f;
		em = MathCompat.Clamp(em, 0.01f, 1e6f);
		Font font = logicalFont.GetFont(em);
		float ascent = em * cellAscent / emHeight, descent = em * cellDescent / emHeight;

		// Horizontal stretch for a non-zero logical width (the average character width).
		float stretch = 1;
		if (logicalFont.Width != 0)
		{
			float natural = this.graphics.MeasureString("abcdefghijklmnopqrstuvwxyz", font, PointF.Empty, this.TypographicFormat).Width / 26;
			if (natural > 0)
			{
				stretch = MathCompat.Clamp(Math.Abs(logicalFont.Width) * scaleX / natural, 0.01f, 100f);
			}
		}

		// Advances in frame units (unstretched layout units).
		float[]? advances = null;
		float width;
		int breakExtra = this.dc.BreakCount > 0 ? this.dc.BreakExtra : 0;
		if (charDx is not null)
		{
			advances = new float[chars.Count];
			for (int i = 0; i < advances.Length; i++)
			{
				advances[i] = charDx[i] * scaleX / stretch;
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
					// The extra space is spread over the break characters; the remainder goes to the first ones.
					int count = this.dc.BreakCount;
					extra += (breakExtra / count) + (breaks++ < Math.Abs(breakExtra % count) ? Math.Sign(breakExtra) : 0);
				}

				advances[i] = w + (extra * scaleX / stretch);
			}
		}

		if (advances is not null)
		{
			width = 0;
			foreach (float a in advances)
			{
				width += a;
			}
		}
		else
		{
			width = this.graphics.MeasureString(text, font, PointF.Empty, this.TypographicFormat).Width;
		}

		int horizontal = this.dc.TextAlign & TaCenter;
		float x0 = horizontal == TaCenter ? -width / 2 : horizontal == TaRight ? -width : 0;
		float baseline = (this.dc.TextAlign & TaBaseline) switch
		{
			TaBaseline => 0,
			TaBottom => -descent,
			_ => ascent,
		};

		// ETO_CLIPPED: clip to the rectangle (logical coordinates, under the logical transform).
		bool clipped = rect is not null && (options & EtoClipped) != 0;
		if (clipped)
		{
			this.graphics.IntersectClip(rect!.Value);
		}

		try
		{
			Matrix3x2 local = Matrix3x2.CreateScale(stretch, 1)
				* Matrix3x2.CreateRotation(-logicalFont.Escapement / 10f * MathF.PI / 180f)
				* Matrix3x2.CreateTranslation(reference)
				* this.frameToDevice;
			this.graphics.TransformElementsCore = local;
			float top = baseline - ascent;
			if (this.dc.BkMode == WmfDeviceContext.Opaque && (options & EtoOpaque) == 0)
			{
				using SolidBrush background = new(this.Resolve(this.dc.BkColor));
				this.graphics.FillRectangle(background, x0, top, width, ascent + descent);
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
						y -= charDy[i] * scaleY;
					}
				}
			}
		}
		finally
		{
			this.graphics.TransformElementsCore = this.logicalToDevice;
			if (clipped)
			{
				this.ApplyClip();
			}
		}

		if (updateCP)
		{
			// The current position moves along the text: to its end for TA_LEFT, to its start for TA_RIGHT.
			float logicalWidth = width * stretch / MathF.Max(scaleX, 1e-6f) * MathF.Sign(logicalToFrame.M11 == 0 ? 1 : logicalToFrame.M11);
			float move = horizontal == TaCenter ? 0 : horizontal == TaRight ? -logicalWidth : logicalWidth;
			this.dc.Position += new Vector2(move, 0);
		}

		return WmfRecordStatus.Played;
	}

	private void DecodeText(WmfFont font, ReadOnlySpan<byte> bytes, int[]? dx, bool dxPairs, List<char> chars, List<float>? charDx, List<float>? charDy)
	{
		int step = dxPairs ? 2 : 1;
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
