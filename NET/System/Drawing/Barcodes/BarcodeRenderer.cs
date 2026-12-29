// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// Draws the modules, the text and the logo of a <see cref="Barcode"/>.
/// </summary>
internal static class BarcodeRenderer
{
	/// <summary>The height of the text under the bars, in modules, and the least one in pixels, to keep it legible.</summary>
	private const int TextHeight = 10;

	private const int MinTextPixels = 14;

	/// <summary>How far the guard bars of EAN and UPC reach into the text.</summary>
	private const int GuardHeight = 5;

	/// <summary>The height of the bars above and below an ITF-14.</summary>
	private const int BearerHeight = 5;

	/// <summary>Returns the size of a code with its quiet zone and text, in modules.</summary>
	/// <param name="code">The code.</param>
	/// <param name="style">How it is drawn.</param>
	/// <param name="pixels">The size of a module in pixels, or 0 when it is not known.</param>
	/// <returns>The size.</returns>
	public static Size GetSize(Barcode code, BarcodeStyle style, float pixels)
	{
		(int left, int right, int vertical) = GetQuietZone(code, style);
		int height = code.Rows;
		if (code.IsLinear)
		{
			height = style.BarHeight ?? code.Format switch
			{
				BarcodeFormat.Ean13 or BarcodeFormat.UpcA or BarcodeFormat.UpcE => 69,
				BarcodeFormat.Ean8 => 55,
				_ => 50,
			};
			height += GetTextHeight(code, style, pixels) + (code.Format == BarcodeFormat.Itf14 ? 2 * BearerHeight : 0);
		}

		return new Size(code.Columns + left + right, height + (2 * vertical));
	}

	/// <summary>Draws a code.</summary>
	/// <param name="code">The code.</param>
	/// <param name="symbol">Its modules.</param>
	/// <param name="graphics">The graphics.</param>
	/// <param name="bounds">The rectangle to fit it into.</param>
	/// <param name="style">How it is drawn.</param>
	public static void Draw(Barcode code, BarcodeSymbol symbol, Graphics graphics, RectangleF bounds, BarcodeStyle style)
	{
		if (style.ModuleShape is < BarcodeModuleShape.Square or > BarcodeModuleShape.Dot)
		{
			throw new ArgumentOutOfRangeException(nameof(style), style.ModuleShape, "This is not a shape of modules.");
		}

		RectangleF logo = RectangleF.Empty;
		bool[] dark = symbol.Dark;
		if (style.Logo is not null)
		{
			dark = HideModules(symbol, style.Logo, style.LogoSize, out logo);
		}

		GraphicsState state = graphics.Save();
		try
		{
			Matrix3x2 toDevice = graphics.GetWorldToDevice();
			(int left, int right, int vertical) = GetQuietZone(code, style);
			Size size = GetSize(code, style, 0);
			float module = code.IsLinear ? bounds.Width / size.Width : Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
			float x = bounds.X + ((bounds.Width - (module * size.Width)) / 2);
			float y = bounds.Y;
			float height = bounds.Height;
			if (!code.IsLinear)
			{
				height = module * size.Height;
				y += (bounds.Height - height) / 2;
			}

			// Whole device pixels for a module, and a start on a pixel. A recorded drawing has no pixels yet.
			bool aligned = false;
			float pixels = 0;
			float scale = toDevice.M12 == 0 && toDevice.M21 == 0 ? Math.Abs(toDevice.M11) : toDevice.M11 == 0 && toDevice.M22 == 0 ? Math.Abs(toDevice.M12) : 0;
			float across = toDevice.M12 == 0 ? Math.Abs(toDevice.M22) : Math.Abs(toDevice.M21);
			if (graphics.Recorder is null && scale > 0 && Math.Abs(scale - across) <= scale * 1e-4F && (module * scale) + 1e-3F >= 1)
			{
				aligned = true;
				pixels = (float)Math.Floor((module * scale) + 1e-3F);
				float fitted = pixels / scale;
				Matrix3x2.Invert(toDevice, out Matrix3x2 toWorld);
				x += (module - fitted) * size.Width / 2;
				y += code.IsLinear ? 0 : (module - fitted) * size.Height / 2;
				height = code.IsLinear ? (float)Math.Floor((height * scale) + 1e-3F) / scale : fitted * size.Height;
				Vector2 origin = Vector2.Transform(new Vector2(x, y), toDevice);
				origin = Vector2.Transform(new Vector2((float)Math.Round(origin.X), (float)Math.Round(origin.Y)), toWorld);
				(x, y, module) = (origin.X, origin.Y, fitted);
			}

			// From here on a unit is a module.
			graphics.TranslateTransform(x, y);
			graphics.ScaleTransform(module, module);
			graphics.PixelOffsetMode = PixelOffsetMode.Half;
			graphics.SmoothingMode = aligned && (code.IsLinear || style.ModuleShape == BarcodeModuleShape.Square) ? SmoothingMode.None : SmoothingMode.AntiAlias;
			float rows = height / module;
			int text = GetTextHeight(code, style, pixels);
			if (code.IsLinear && rows <= text + (code.Format == BarcodeFormat.Itf14 ? 2 * BearerHeight : 0))
			{
				throw new ArgumentException("The rectangle is not high enough for the bars and the text of the barcode.", nameof(bounds));
			}

			if (style.BackColor.A > 0)
			{
				using SolidBrush background = new(style.BackColor);
				graphics.FillRectangle(background, 0, 0, size.Width, rows);
			}

			using SolidBrush brush = new(style.ForeColor);
			using GraphicsPath path = new(FillMode.Winding);
			if (code.IsLinear)
			{
				float bottom = rows - vertical - text;
				float top = vertical;
				if (code.Format == BarcodeFormat.Itf14)
				{
					path.AddRectangle(new RectangleF(left, top, code.Columns, BearerHeight));
					path.AddRectangle(new RectangleF(left, bottom - BearerHeight, code.Columns, BearerHeight));
				}

				AddBars(path, code, left, top, bottom, text > 0);
				graphics.FillPath(brush, path);
				if (text > 0)
				{
					DrawText(graphics, brush, code, style, left, bottom, text);
				}

				return;
			}

			if (style.ModuleShape == BarcodeModuleShape.Square)
			{
				AddSquares(path, dark, symbol.Columns, symbol.Rows, left, vertical);
			}
			else
			{
				AddShapes(path, code, dark, style.ModuleShape, left, vertical);
			}

			graphics.FillPath(brush, path);
			if (style.Logo is not null)
			{
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				logo.Offset(left, vertical);
				graphics.DrawImage(style.Logo, logo);
			}
		}
		finally
		{
			graphics.Restore(state);
		}
	}

	/// <summary>Returns the height of the text in modules, or 0. The digits of EAN and UPC have to stay between their bars.</summary>
	private static int GetTextHeight(Barcode code, BarcodeStyle style, float pixels)
	{
		if (!code.IsLinear || !style.ShowText)
		{
			return 0;
		}

		bool digits = code.Format is BarcodeFormat.Ean13 or BarcodeFormat.Ean8 or BarcodeFormat.UpcA or BarcodeFormat.UpcE;
		return digits || pixels <= 0 ? TextHeight : Math.Max(TextHeight, (int)Math.Ceiling(MinTextPixels / pixels));
	}

	private static (int Left, int Right, int Vertical) GetQuietZone(Barcode code, BarcodeStyle style)
	{
		if (style.QuietZone is int modules)
		{
			return (modules, modules, code.IsLinear ? 0 : modules);
		}

		return code.Format switch
		{
			BarcodeFormat.QrCode or BarcodeFormat.Gs1QrCode => (4, 4, 4),
			BarcodeFormat.DataMatrix or BarcodeFormat.Gs1DataMatrix => (2, 2, 2),
			BarcodeFormat.Ean13 => (11, 7, 0),
			BarcodeFormat.Ean8 => (7, 7, 0),
			BarcodeFormat.UpcA => (9, 9, 0),
			BarcodeFormat.UpcE => (9, 7, 0),
			_ => (10, 10, 0),
		};
	}

	private static void AddBars(GraphicsPath path, Barcode code, float left, float top, float bottom, bool text)
	{
		for (int column = 0; column < code.Columns; column++)
		{
			if (!code[column, 0])
			{
				continue;
			}

			int start = column;
			while (column < code.Columns && code[column, 0])
			{
				column++;
			}

			float end = bottom + (text && IsGuard(code, start) ? GuardHeight : 0);
			path.AddRectangle(new RectangleF(left + start, top, column - start, end - top));
		}
	}

	/// <summary>Returns a value indicating whether a bar of an EAN or UPC reaches down between the digits.</summary>
	private static bool IsGuard(Barcode code, int column) => code.Format switch
	{
		BarcodeFormat.Ean13 => column is < 3 or >= 92 or (>= 45 and < 50),
		BarcodeFormat.UpcA => column is < 10 or >= 85 or (>= 45 and < 50),
		BarcodeFormat.Ean8 => column is < 3 or >= 64 or (>= 31 and < 36),
		BarcodeFormat.UpcE => column is < 3 or >= 45,
		_ => false,
	};

	private static void DrawText(Graphics graphics, Brush brush, Barcode code, BarcodeStyle style, float left, float top, int height)
	{
		using FontFamily? system = style.FontFamily is null ? FontFamily.GenericSansSerif : null;
		FontFamily family = style.FontFamily ?? system!;
		FontStyle fontStyle = family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Italic;
		using StringFormat format = new(StringFormat.GenericTypographic)
		{
			Alignment = StringAlignment.Center,
			FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
			Trimming = StringTrimming.None,
		};
		string text = code.Text;
		switch (code.Format)
		{
			case BarcodeFormat.Ean13:
				DrawDigits(text, 0, 1, -8);
				DrawDigits(text, 1, 6, 3);
				DrawDigits(text, 7, 6, 50);
				break;

			case BarcodeFormat.Ean8:
				DrawDigits(text, 0, 4, 3);
				DrawDigits(text, 4, 4, 36);
				break;

			case BarcodeFormat.UpcA:
				DrawDigits(text, 0, 1, -8);
				DrawDigits(text, 1, 5, 10);
				DrawDigits(text, 6, 5, 50);
				DrawDigits(text, 11, 1, 96);
				break;

			case BarcodeFormat.UpcE:
				DrawDigits(text, 0, 1, -8);
				DrawDigits(text, 1, 6, 3);
				DrawDigits(text, 7, 1, 51);
				break;

			default:
				// Control characters have no picture.
				char[] shown = text.ToCharArray();
				for (int i = 0; i < shown.Length; i++)
				{
					shown[i] = shown[i] is < ' ' or '\u007F' ? ' ' : shown[i];
				}

				text = new string(shown);
				float size = height * 0.9F;
				using (Font measured = new(family, size, fontStyle, GraphicsUnit.World))
				{
					float width = graphics.MeasureString(text, measured, new SizeF(float.MaxValue, float.MaxValue), format).Width;
					size = width > code.Columns ? size * code.Columns / width : size;
				}

				DrawLine(text, size, left + (code.Columns / 2F));
				break;
		}

		void DrawDigits(string digits, int start, int count, int column)
		{
			for (int i = 0; i < count; i++)
			{
				DrawLine(digits.Substring(start + i, 1), height, left + column + (i * 7) + 3.5F);
			}
		}

		void DrawLine(string line, float size, float center)
		{
			// The top of the capitals lies a module below the bars.
			using Font font = new(family, size, fontStyle, GraphicsUnit.World);
			float unit = size / family.GetEmHeight(fontStyle);
			float ascent = family.GetCellAscent(fontStyle) * unit;
			float baseline = top + (height * 0.1F) + (size * 0.75F);
			graphics.DrawString(line, font, brush, new PointF(center, baseline - ascent), format);
		}
	}

	/// <summary>Adds the dark modules as rectangles, as few as a simple search finds: runs, and equal runs below them.</summary>
	private static void AddSquares(GraphicsPath path, bool[] dark, int columns, int rows, int left, int top)
	{
		bool[] done = new bool[dark.Length];
		for (int row = 0; row < rows; row++)
		{
			for (int column = 0; column < columns; column++)
			{
				int module = (row * columns) + column;
				if (!dark[module] || done[module])
				{
					continue;
				}

				int width = 1;
				while (column + width < columns && dark[module + width] && !done[module + width])
				{
					width++;
				}

				int height = 1;
				while (row + height < rows && IsFree(module + (height * columns), width))
				{
					height++;
				}

				for (int y = 0; y < height; y++)
				{
					for (int x = 0; x < width; x++)
					{
						done[module + (y * columns) + x] = true;
					}
				}

				path.AddRectangle(new Rectangle(left + column, top + row, width, height));
			}
		}

		bool IsFree(int start, int width)
		{
			for (int i = start; i < start + width; i++)
			{
				if (!dark[i] || done[i])
				{
					return false;
				}
			}

			return true;
		}
	}

	private static void AddShapes(GraphicsPath path, Barcode code, bool[] dark, BarcodeModuleShape shape, int left, int top)
	{
		int columns = code.Columns;
		int rows = code.Rows;
		bool IsDark(int column, int row) => column >= 0 && row >= 0 && column < columns && row < rows && dark[(row * columns) + column];

		for (int row = 0; row < rows; row++)
		{
			for (int column = 0; column < columns; column++)
			{
				if (!dark[(row * columns) + column])
				{
					continue;
				}

				float x = left + column;
				float y = top + row;
				if (shape == BarcodeModuleShape.Dot)
				{
					if (IsFinder(code, column, row))
					{
						path.AddRectangle(new RectangleF(x, y, 1, 1));
					}
					else
					{
						path.AddEllipse(x + 0.04F, y + 0.04F, 0.92F, 0.92F);
					}

					continue;
				}

				bool up = IsDark(column, row - 1), down = IsDark(column, row + 1), before = IsDark(column - 1, row), after = IsDark(column + 1, row);
				path.StartFigure();
				AddCorner(up || before, x, y, 0, 0, 180);
				AddCorner(up || after, x + 1, y, -1, 0, 270);
				AddCorner(down || after, x + 1, y + 1, -1, -1, 0);
				AddCorner(down || before, x, y + 1, 0, -1, 90);
				path.CloseFigure();
			}
		}

		void AddCorner(bool sharp, float x, float y, int boxX, int boxY, int angle)
		{
			if (sharp)
			{
				path.AddLine(x, y, x, y);
			}
			else
			{
				path.AddArc(x + (boxX * 0.9F), y + (boxY * 0.9F), 0.9F, 0.9F, angle, 90);
			}
		}
	}

	/// <summary>Returns a value indicating whether a module is of a finder pattern, or of the solid edges of a Data Matrix.</summary>
	private static bool IsFinder(Barcode code, int column, int row)
	{
		if (code.ErrorCorrection is null)
		{
			return column == 0 || row == code.Rows - 1;
		}

		bool top = row < 7;
		return (column < 7 && (top || row >= code.Rows - 7)) || (top && column >= code.Columns - 7);
	}

	private static RectangleF GetLogoPlace(BarcodeSymbol symbol, Image logo, float part)
	{
		if (symbol.Level is null)
		{
			throw new ArgumentException("Only a QR Code can have a logo.", nameof(logo));
		}

		float side = symbol.Columns * part;
		float longer = Math.Max(logo.Width, logo.Height);
		float width = side * logo.Width / longer;
		float height = side * logo.Height / longer;
		return new RectangleF((symbol.Columns - width) / 2, (symbol.Rows - height) / 2, width, height);
	}

	/// <summary>Takes the modules under the logo away, with half a module around it, when the code stays readable.</summary>
	private static bool[] HideModules(BarcodeSymbol symbol, Image logo, float? size, out RectangleF place)
	{
		for (int percent = 25; percent >= 5; percent--)
		{
			place = GetLogoPlace(symbol, logo, size ?? (percent / 100F));
			if (TryHideModules(symbol, place) is bool[] dark)
			{
				return dark;
			}

			if (size is not null)
			{
				break;
			}
		}

		throw new InvalidOperationException("The logo hides too much of the QR Code to read it safely: set BarcodeOptions.ErrorCorrection to High, or make BarcodeStyle.LogoSize smaller.");
	}

	private static bool[]? TryHideModules(BarcodeSymbol symbol, RectangleF logo)
	{
		bool[] dark = (bool[])symbol.Dark.Clone();
		bool[] damaged = new bool[symbol.BlockOfCodeword!.Length];
		logo.Inflate(0.5F, 0.5F);
		for (int row = (int)Math.Floor(logo.Top); row < logo.Bottom; row++)
		{
			for (int column = (int)Math.Floor(logo.Left); column < logo.Right; column++)
			{
				int module = (row * symbol.Columns) + column;
				dark[module] = false;
				if (symbol.CodewordOfModule![module] is int codeword and >= 0)
				{
					damaged[codeword] = true;
				}
			}
		}

		// Half as many codewords as there are for the error correction of a block can be wrong. A third of that stays free.
		int[] errors = new int[damaged.Length];
		for (int i = 0; i < damaged.Length; i++)
		{
			int block = symbol.BlockOfCodeword[i];
			errors[block] += damaged[i] ? 1 : 0;
			if (errors[block] * 3 > symbol.CorrectionOfBlock)
			{
				return null;
			}
		}

		return dark;
	}
}
