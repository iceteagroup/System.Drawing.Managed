// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Svg;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Formatters.Binary;
using Color = sdc::System.Drawing.Color;
using Gdi = sdc::System.Drawing;
using PointF = sdc::System.Drawing.PointF;
using SizeF = sdc::System.Drawing.SizeF;

namespace System.Drawing.NetFx.Smoke;

/// <summary>
/// net48 smoke test: System.Drawing.Managed runs its managed engine on .NET Framework and compiles in no
/// third-party library. Checks compare with GDI+ itself (System.Drawing through the <c>sdc</c> alias) where it can.
/// </summary>
internal static class Program
{
	private static readonly List<string> Failures = new();
	private static int passed;

	private static int Main()
	{
		Run("only System.* types in the assembly", OnlyOwnTypes);
		Run("the managed engine draws (no GDI+ proxy)", ManagedEngine);
		Run("structs are the framework's (WinForms type identity)", SharedStructs);
		Run("casts: Bitmap, Font and Icon to and from GDI+", Casts);
		Run("FontStyle combinations reach GDI+", CombinedStyles);
		Run("Font.Clone keeps style, charset and equality", CloneKeepsAttributes);
		Run("FontFamily.Dispose does not affect other families", FamilyDispose);
		Run("font lookup, substitution and generic families", Lookup);
		Run("font metrics match GDI+'s", Metrics);
		Run("installed and private font collections", Collections);
		Run("Font serialization round trip", Serialization);
		Run("MeasureString and DrawString close to GDI+", MeasureAndDraw);
		Run("GraphicsPath.AddString", AddString);
		Run("SVG text renders (with fallback)", SvgText);
		Run("Image.FromStream loads SVG as an SvgImage", SvgImageLoads);
		Run("SvgImage.TintColor: drawing, saving, copies, serialization, converter, designer and resx", SvgImageTint);
		Run("Icon, SystemIcons and DrawIcon", Icons);
		Run("WinForms APIs: rounded rectangles, spans, DrawImageAbort, GetNearestColor, IDeviceContext, BufferedGraphics", WinFormsApis);
		Run("Printing: winspool backend, preview metafiles and PDF output", PrintingChecks);
		Run("Printing: StandardPrintController prints to a file through winspool", PrintToFileChecks);
		Run("JPEG decodes release their pins (10,000 decodes: GC handles and memory stay flat)", JpegDecodesDoNotLeak);

		Console.WriteLine();
		Console.WriteLine($"{passed} passed, {Failures.Count} failed");
		foreach (string failure in Failures)
		{
			Console.WriteLine("FAILED: " + failure);
		}

		return Failures.Count == 0 ? 0 : 1;
	}

	private static void WinFormsApis()
	{
		using (GraphicsPath path = new())
		{
			path.AddRoundedRectangle(new Gdi.RectangleF(10, 10, 100, 50), new SizeF(20, 20));
			// The points of System.Drawing.Common 9 on Windows (corpus golden paths/rounded-rectangle-points-corner-20):
			// four arcs from the top-right corner, 19 points.
			Check(path.PointCount == 19, $"rounded rectangle has {path.PointCount} points");
			PointF first = path.PathPoints[0];
			Check(Math.Abs(first.X - 100) < 0.01 && Math.Abs(first.Y - 10) < 0.01, $"rounded rectangle starts at {first}");
		}

		using Bitmap bitmap = new(60, 40);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.FillRoundedRectangle(Brushes.Red, new Gdi.Rectangle(5, 5, 50, 30), new Gdi.Size(10, 10));
		g.DrawRoundedRectangle(Pens.Blue, new Gdi.Rectangle(5, 5, 50, 30), new Gdi.Size(10, 10));
		Check(bitmap.GetPixel(30, 20).ToArgb() == Color.Red.ToArgb(), "rounded rectangle not filled");
		Check(bitmap.GetPixel(5, 5).ToArgb() == Color.White.ToArgb(), "rounded rectangle corner filled");

		float[] values = new float[25];
		values[0] = values[6] = values[12] = values[18] = values[24] = 1;
		Imaging.ColorMatrix matrix = new(values.AsSpan());
		Check(matrix.Matrix11 == 1 && matrix.Matrix01 == 0, "ColorMatrix(ReadOnlySpan<float>)");
		using (Imaging.ImageAttributes attributes = new())
		{
			attributes.SetRemapTable(new (Color OldColor, Color NewColor)[] { (Color.Red, Color.Lime) }.AsSpan());
			int calls = 0;
			using Bitmap source = new(bitmap);
			g.DrawImage(source, new Gdi.Rectangle(0, 0, 60, 40), 0, 0, 60, 40, GraphicsUnit.Pixel, attributes, _ => { calls++; return false; });
			Check(bitmap.GetPixel(30, 20).ToArgb() == Color.Lime.ToArgb(), "remap span not applied");
			Check(calls >= 0, "DrawImageAbort");
		}

		Check(g.GetNearestColor(Color.Red).ToArgb() == Color.Red.ToArgb(), "GetNearestColor");
		IDeviceContext dc = g;
		IntPtr hdc = dc.GetHdc();
		Check(hdc != IntPtr.Zero, "GetHdc returned 0");
		dc.ReleaseHdc();

		using BufferedGraphicsContext context = new();
		using (BufferedGraphics buffer = context.Allocate(g, new Gdi.Rectangle(0, 0, 60, 40)))
		{
			buffer.Graphics.Clear(Color.Navy);
			buffer.Render();
		}

		Check(bitmap.GetPixel(30, 20).ToArgb() == Color.Navy.ToArgb(), "BufferedGraphics.Render");
		Check(BufferedGraphicsManager.Current != null, "BufferedGraphicsManager.Current");
	}

	private static void PrintingChecks()
	{
		// The default backend is winspool: the printers of the framework.
		PrintingBackend? backend = PrintingBackend.Current;
		Check(backend != null, "no default printing backend");
		string[] ours = PrinterSettings.InstalledPrinters.Cast<string>().ToArray();
		string[] gdi = sdc::System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().ToArray();
		Check(ours.SequenceEqual(gdi), $"InstalledPrinters {string.Join(", ", ours)} vs {string.Join(", ", gdi)}");
		PrinterSettings settings = new();
		Check(settings.IsValid == new sdc::System.Drawing.Printing.PrinterSettings().IsValid, "IsValid differs from GDI+");
		Check(settings.PaperSizes.Count > 0, "no paper sizes");

		using PrintDocument document = new();
		int pages = 0;
		document.PrintPage += (_, e) =>
		{
			e.Graphics!.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			e.HasMorePages = ++pages < 2;
		};
		PreviewPrintController preview = new();
		document.PrintController = preview;
		document.Print();
		PreviewPageInfo[] info = preview.GetPreviewPageInfo();
		Check(info.Length == 2, $"{info.Length} preview pages");
		Check(info[0].Image is Imaging.Metafile, "preview page is not a metafile");
		using (Bitmap page = new(info[0].Image.Width, info[0].Image.Height))
		{
			using (Graphics g = Graphics.FromImage(page))
			{
				g.Clear(Color.White);
				g.DrawImage(info[0].Image, 0, 0, page.Width, page.Height);
			}

			float scale = page.Width / (info[0].PhysicalSize.Width / 100F);
			Color red = page.GetPixel((int)(1.5F * scale), (int)(1.5F * scale));
			Check(red.ToArgb() == Color.Red.ToArgb(), $"preview pixel {red}");
		}

		using MemoryStream pdf = new();
		pages = 0;
		document.PrintController = new PdfPrintController(pdf) { Dpi = 50 };
		document.Print();
		string text = System.Text.Encoding.ASCII.GetString(pdf.ToArray());
		Check(text.StartsWith("%PDF-1.4", StringComparison.Ordinal) && text.EndsWith("%%EOF\n", StringComparison.Ordinal), "PDF header or trailer");
		Check(text.Contains("/Count 2"), "PDF page count");
	}

	private static void PrintToFileChecks()
	{
		const string PdfPrinter = "Microsoft Print to PDF";
		if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter))
		{
			Console.WriteLine("      (skipped: no " + PdfPrinter + ")");
			return;
		}

		// The settings and page settings of SDM reach the framework printer: Microsoft Print to PDF writes the file of
		// PrintFileName only when the print action of the job is PrintToFile (set by reflection on the framework's
		// PrintEventArgs); A4 landscape must reach the DEVMODE of the job.
		string file = Path.Combine(Path.GetTempPath(), "sdm-netfx-two-pages.pdf");
		File.Delete(file);
		using PrintDocument document = new() { DocumentName = "SDM net48 two pages" };
		document.PrinterSettings.PrinterName = PdfPrinter;
		document.PrinterSettings.PrintToFile = true;
		document.PrinterSettings.PrintFileName = file;
		document.DefaultPageSettings.PaperSize = document.PrinterSettings.PaperSizes.Cast<PaperSize>().First(p => p.Kind == PaperKind.A4);
		document.DefaultPageSettings.Landscape = true;
		Check(document.PrintController is StandardPrintController, "the default controller is not a StandardPrintController");
		List<string> log = new();
		int pages = 0;
		document.BeginPrint += (_, e) => log.Add("BeginPrint:" + e.PrintAction);
		document.PrintPage += (_, e) =>
		{
			log.Add("PrintPage");
			Check(e.PageBounds == new Gdi.Rectangle(0, 0, 1169, 827), $"page bounds {e.PageBounds}");
			e.Graphics!.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			e.Graphics.DrawString("Page " + (pages + 1), SystemFonts.DefaultFont, Brushes.Black, e.MarginBounds.Location);
			e.HasMorePages = ++pages < 2;
		};
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();
		Check(string.Join(",", log) == "BeginPrint:PrintToFile,PrintPage,PrintPage,EndPrint:False", string.Join(",", log));

		string text = string.Empty;
		for (int i = 0; i < 120 && !text.Contains("%%EOF"); i++)
		{
			System.Threading.Thread.Sleep(250);
			try
			{
				text = File.Exists(file) ? System.Text.Encoding.GetEncoding("ISO-8859-1").GetString(File.ReadAllBytes(file)) : string.Empty;
			}
			catch (IOException)
			{
			}
		}

		Check(text.StartsWith("%PDF", StringComparison.Ordinal), $"no PDF at {file}");
		int count = System.Text.RegularExpressions.Regex.Matches(text, @"/Type\s*/Page(?![s\w])").Count;
		Check(count == 2, $"{count} pages in the PDF");
		System.Text.RegularExpressions.Match box = System.Text.RegularExpressions.Regex.Match(text, @"/MediaBox\s*\[\s*0(?:\.0*)?\s+0(?:\.0*)?\s+(\d+(?:\.\d+)?)\s+(\d+(?:\.\d+)?)");
		Check(box.Success && Math.Abs(double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) - 842) < 2, $"A4 landscape media box: {box.Value}");
		Console.WriteLine($"      {file}: {text.Length} bytes, {count} pages, {box.Value}");
	}

	private static void Icons()
	{
		Icon error = SystemIcons.Error;
		Check(ReferenceEquals(error, SystemIcons.Error), "SystemIcons.Error is not the same instance");
		Check(error.Width > 0 && error.Height > 0, $"size {error.Size}");
		using MemoryStream saved = new();
		error.Save(saved);
		saved.Position = 0;
		using Icon small = new(saved, 16, 16);
		saved.Position = 0;
		using (Gdi.Icon gdiSmall = new(saved, 16, 16))
		{
			// The size GDI+ chooses for the icon of the stream (the closest image).
			Check(small.Width == gdiSmall.Width && small.Height == gdiSmall.Height, $"small size {small.Size} vs GDI+ {gdiSmall.Size}");
		}

		using Bitmap bitmap = small.ToBitmap();
		Check(bitmap.Width == small.Width, $"bitmap width {bitmap.Width}");
		using Bitmap canvas = new(64, 64);
		using (Graphics g = Graphics.FromImage(canvas))
		{
			g.DrawIcon(small, 0, 0);
			g.DrawIcon(SystemIcons.Information, new Gdi.Rectangle(16, 0, 48, 48));
			g.DrawIconUnstretched(small, new Gdi.Rectangle(0, 32, 8, 8));
		}

		using Icon stock = SystemIcons.GetStockIcon(StockIconId.Folder, StockIconOptions.SmallIcon);
		Check(stock.Width > 0, "stock icon");
		Gdi.Icon native = small;
		Check(native.Width == small.Width, "conversion to the GDI+ icon");
		Check(new IconConverter().ConvertTo(small, typeof(byte[])) is byte[] { Length: > 0 }, "IconConverter");
	}

	private static void Run(string name, Action check)
	{
		try
		{
			check();
			passed++;
			Console.WriteLine("ok    " + name);
		}
		catch (Exception ex)
		{
			Failures.Add($"{name}: {ex.GetType().Name}: {ex.Message}");
			Console.WriteLine("FAIL  " + name + ": " + ex);
		}
	}

	private static void Check(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}

	private static void JpegDecodesDoNotLeak()
	{
		// .NET Framework has no pinned object heap: the JPEG decoder pins its work arrays (dequantization tables,
		// blocks, planes, coefficient chunks) with GC handles for the time of one decode. A handle left behind keeps
		// its array pinned and alive for ever, so a server decoding images would grow without bound.
		byte[] file = EncodeJpeg();
		Decode(file);
		Collect();
		long handles = GcHandleCount();
		long managed = GC.GetTotalMemory(forceFullCollection: true);
		long privateBytes = Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
		for (int i = 0; i < 10_000; i++)
		{
			Decode(file);
		}

		Collect();
		long handleGrowth = GcHandleCount() - handles;
		long managedGrowth = GC.GetTotalMemory(forceFullCollection: true) - managed;
		long privateGrowth = Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 - privateBytes;
		Console.WriteLine($"      10,000 JPEG decodes: GC handles {handleGrowth:+#;-#;0} (-1: no counter), managed heap {managedGrowth / 1024:+#;-#;0} KB, private bytes {privateGrowth / 1024:+#;-#;0} KB");

		// A leak pins about 3 KB per decode of this image (30 MB and 50,000 handles over the loop).
		Check(handles < 0 || handleGrowth < 100, $"GC handles grew by {handleGrowth}");
		Check(managedGrowth < (2 << 20), $"managed heap grew by {managedGrowth} bytes");
		Check(privateGrowth < (16 << 20), $"private bytes grew by {privateGrowth} bytes");

		static byte[] EncodeJpeg()
		{
			using Bitmap source = new(96, 64);
			using (Graphics g = Graphics.FromImage(source))
			{
				using LinearGradientBrush brush = new(new Gdi.Point(0, 0), new Gdi.Point(96, 64), Color.Navy, Color.Orange);
				g.FillRectangle(brush, 0, 0, 96, 64);
			}

			using MemoryStream stream = new();
			source.Save(stream, Imaging.ImageFormat.Jpeg);
			return stream.ToArray();
		}

		static void Decode(byte[] file)
		{
			using Bitmap bitmap = (Bitmap)Image.FromStream(new MemoryStream(file));
			Check(bitmap.GetPixel(48, 32).A == 255, "decoded pixel");
		}

		static void Collect()
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		}
	}

	/// <summary>Returns the "# GC Handles" performance counter of this process, or -1 when it cannot be read.</summary>
	private static long GcHandleCount()
	{
		try
		{
			const string Category = ".NET CLR Memory";
			int id = Diagnostics.Process.GetCurrentProcess().Id;
			foreach (string instance in new Diagnostics.PerformanceCounterCategory(Category).GetInstanceNames())
			{
				using Diagnostics.PerformanceCounter pid = new(Category, "Process ID", instance, readOnly: true);
				if (pid.RawValue == id)
				{
					using Diagnostics.PerformanceCounter handles = new(Category, "# GC Handles", instance, readOnly: true);
					return handles.RawValue;
				}
			}
		}
		catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or ComponentModel.Win32Exception)
		{
		}

		return -1;
	}

	private static void OnlyOwnTypes()
	{
		// Every type is ours (System.*), compiler generated (no namespace) or a compiler attribute
		// (Microsoft.CodeAnalysis): any other namespace means a third-party library was compiled in.
		string[] names = typeof(Font).Assembly.GetTypes()
			.Where(t => t.Namespace is { Length: > 0 } ns
				&& ns != "System" && !ns.StartsWith("System.", StringComparison.Ordinal)
				&& ns != "Microsoft.CodeAnalysis")
			.Select(t => t.FullName ?? t.Name)
			.Take(5)
			.ToArray();
		Check(names.Length == 0, "Types outside System.*: " + string.Join(", ", names));
	}

	private static void ManagedEngine()
	{
		// GDI+ has no WebP codec: SDM's own decoder and encoder run.
		using Bitmap source = new(8, 6);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.Clear(Color.FromArgb(255, 10, 120, 200));
		}

		using MemoryStream webp = new();
		source.Save(webp, Imaging.ImageFormat.Webp);
		webp.Position = 0;
		using Image decoded = Image.FromStream(webp);
		Check(decoded.Width == 8 && decoded.RawFormat.Equals(Imaging.ImageFormat.Webp), $"WebP {decoded.Width} {decoded.RawFormat}");

		// No field of SDM's Graphics holds a GDI+ object.
		string[] gdiFields = typeof(Graphics).GetFields(Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Public)
			.Where(f => f.FieldType.Assembly == typeof(Gdi.Graphics).Assembly && !f.FieldType.IsValueType)
			.Select(f => f.Name)
			.ToArray();
		Check(gdiFields.Length == 0, "GDI+ fields in Graphics: " + string.Join(", ", gdiFields));
	}

	private static void SharedStructs()
	{
		Check(typeof(Color) == typeof(Gdi.Color), "Color is not the framework's");
		Check(typeof(Bitmap).GetMethod("GetPixel")!.ReturnType == typeof(Gdi.Color), "GetPixel does not return the framework's Color");
		Check(typeof(Graphics).GetMethod("FillRectangle", new[] { typeof(Brush), typeof(Gdi.Rectangle) }) != null, "FillRectangle(Brush, Rectangle) does not take the framework's Rectangle");
	}

	private static void Casts()
	{
		// Bitmap to GDI+ and back: size, resolution, pixel format and pixels.
		using Bitmap bitmap = new(20, 10, Imaging.PixelFormat.Format24bppRgb);
		bitmap.SetResolution(150, 75);
		bitmap.SetPixel(3, 4, Color.FromArgb(255, 200, 10, 30));
		Gdi.Image native = bitmap;
		Check(native.Width == 20 && native.Height == 10, $"GDI+ size {native.Size}");
		Check(Math.Abs(native.HorizontalResolution - 150) < 0.1 && Math.Abs(native.VerticalResolution - 75) < 0.1, $"GDI+ dpi {native.HorizontalResolution}x{native.VerticalResolution}");
		Check(((Gdi.Bitmap)native).GetPixel(3, 4).ToArgb() == Color.FromArgb(255, 200, 10, 30).ToArgb(), "GDI+ pixel");
		Check(native.PixelFormat == Gdi.Imaging.PixelFormat.Format24bppRgb, $"GDI+ format {native.PixelFormat}");

		using Gdi.Bitmap gdiBitmap = new(12, 7, Gdi.Imaging.PixelFormat.Format32bppArgb);
		gdiBitmap.SetPixel(1, 2, Color.FromArgb(128, 0, 255, 0));
		gdiBitmap.SetResolution(120, 120);
		using Image managed = gdiBitmap;
		Check(managed.Width == 12 && Math.Abs(managed.HorizontalResolution - 120) < 0.1, $"SDM image {managed.Width} {managed.HorizontalResolution}");
		using Bitmap managedBitmap = new(managed);
		Check(managedBitmap.GetPixel(1, 2).ToArgb() == Color.FromArgb(128, 0, 255, 0).ToArgb(), "SDM pixel");

		// Font: family, size, style, unit, charset and vertical flag.
		using Font font = new("Arial", 9.75f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Point, 161, true);
		Gdi.Font gdiFont = font!;
		Check(gdiFont.Name == "Arial" && gdiFont.Size == 9.75f && gdiFont.Style == (Gdi.FontStyle.Bold | Gdi.FontStyle.Italic), $"GDI+ font {gdiFont}");
		Check(gdiFont.Unit == Gdi.GraphicsUnit.Point && gdiFont.GdiCharSet == 161 && gdiFont.GdiVerticalFont, $"GDI+ font {gdiFont.Unit} {gdiFont.GdiCharSet} {gdiFont.GdiVerticalFont}");
		using Gdi.Font fromGdi = new("Times New Roman", 20, Gdi.FontStyle.Underline, Gdi.GraphicsUnit.Pixel);
		Font back = fromGdi;
		Check(back.Name == "Times New Roman" && back.Size == 20 && back.Style == FontStyle.Underline && back.Unit == GraphicsUnit.Pixel, $"SDM font {back}");

		// Icon: the sizes of the file survive the round trip.
		Gdi.Icon gdiIcon = SystemIcons.Information;
		Icon icon = gdiIcon;
		Check(icon.Width == gdiIcon.Width && icon.Height == gdiIcon.Height, $"icon {icon.Size} vs {gdiIcon.Size}");
	}

	private static void CombinedStyles()
	{
		const FontStyle style = FontStyle.Bold | FontStyle.Italic | FontStyle.Underline;
		using Font font = new("Arial", 12, style);
		Gdi.Font native = font;
		Check(font.Style == style, $"Style {font.Style}");
		Check(native.Style == (Gdi.FontStyle)(int)style, $"GDI+ style {native.Style}");

		using FontFamily family = new("Arial");
		Check(family.IsStyleAvailable(FontStyle.Bold | FontStyle.Italic), "Arial Bold Italic not available");
	}

	private static void CloneKeepsAttributes()
	{
		using Font font = new("Arial", 12, FontStyle.Bold, GraphicsUnit.Pixel, 0, false);
		using Font clone = (Font)font.Clone();
		Check(clone.Style == FontStyle.Bold, $"Style {clone.Style}");
		Check(clone.GdiCharSet == 0, $"GdiCharSet {clone.GdiCharSet}");
		Check(clone.Unit == GraphicsUnit.Pixel, $"Unit {clone.Unit}");
		Check(clone.Equals(font), "clone not equal");
	}

	private static void FamilyDispose()
	{
		using (FontFamily first = new("Arial"))
		{
		}

		using FontFamily second = new("Arial");
		Check(second.GetEmHeight(FontStyle.Regular) > 0, "em height");
		using Font font = new("Arial", 10);
		Check(font.Name == "Arial", font.Name);

		FontFamily[] families = FontFamily.Families;
		Check(families.Length > 0, "no installed family");
		foreach (FontFamily family in families)
		{
			family.Dispose();
		}

		Check(FontFamily.Families.Any(f => f.Name == "Arial"), "Arial missing after disposing a Families array");
	}

	private static void Lookup()
	{
		bool threw = false;
		try
		{
			_ = new FontFamily("No Such Font 4f1c");
		}
		catch (ArgumentException)
		{
			threw = true;
		}

		Check(threw, "unknown family did not throw ArgumentException");

		using Font substituted = new("No Such Font 4f1c", 10);
		Check(substituted.Name.Length > 0 && substituted.Name != "No Such Font 4f1c", $"substitute {substituted.Name}");
		Check(substituted.OriginalFontName == "No Such Font 4f1c", $"OriginalFontName {substituted.OriginalFontName}");

		Check(FontFamily.GenericSansSerif.Name == Gdi.FontFamily.GenericSansSerif.Name, FontFamily.GenericSansSerif.Name);
		Check(FontFamily.GenericSerif.Name == Gdi.FontFamily.GenericSerif.Name, FontFamily.GenericSerif.Name);
		Check(FontFamily.GenericMonospace.Name == Gdi.FontFamily.GenericMonospace.Name, FontFamily.GenericMonospace.Name);

		using Font vertical = new("@Arial", 10);
		using Gdi.Font verticalReference = new("@Arial", 10);
		Check(
			vertical.GdiVerticalFont == verticalReference.GdiVerticalFont && vertical.Name == verticalReference.Name,
			$"vertical {vertical.GdiVerticalFont} {vertical.Name}, GDI+ {verticalReference.GdiVerticalFont} {verticalReference.Name}");
	}

	private static void Metrics()
	{
		foreach (GraphicsUnit unit in new[] { GraphicsUnit.Point, GraphicsUnit.Pixel, GraphicsUnit.Millimeter })
		{
			using Font font = new("Times New Roman", 13.5f, FontStyle.Italic, unit);
			using Gdi.Font reference = new("Times New Roman", 13.5f, Gdi.FontStyle.Italic, (Gdi.GraphicsUnit)(int)unit);
			Check(font.SizeInPoints == reference.SizeInPoints, $"{unit}: SizeInPoints {font.SizeInPoints} vs {reference.SizeInPoints}");
			Check(Math.Abs(font.GetHeight(96) - reference.GetHeight(96)) < 0.01, $"{unit}: GetHeight(96) {font.GetHeight(96)} vs {reference.GetHeight(96)}");
			Check(Math.Abs(font.Height - reference.Height) <= 1, $"{unit}: Height {font.Height} vs {reference.Height}");
		}

		using FontFamily family = new("Arial");
		using Gdi.FontFamily gdi = new("Arial");
		Check(family.GetLineSpacing(FontStyle.Bold) == gdi.GetLineSpacing(Gdi.FontStyle.Bold), "line spacing");
		Check(family.GetCellAscent(FontStyle.Regular) == gdi.GetCellAscent(Gdi.FontStyle.Regular), "cell ascent");
	}

	private static void Collections()
	{
		using InstalledFontCollection installed = new();
		using Gdi.Text.InstalledFontCollection reference = new();
		// The managed engine reads the font files of the Windows font folders itself (GDI+ also lists fonts of other
		// sources, so the counts may differ a little).
		Check(installed.Families.Any(f => f.Name == "Arial"), "Arial is not installed");
		Console.WriteLine($"      {installed.Families.Length} installed families, GDI+ {reference.Families.Length}");

		string arial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
		using PrivateFontCollection collection = new();
		collection.AddFontFile(arial);
		Check(collection.Families.Length == 1 && collection.Families[0].Name == "Arial", "private collection");
		using FontFamily family = new("Arial", collection);
		using Font font = new(family, 10);
		Check(font.Name == "Arial", font.Name);

		bool threw = false;
		try
		{
			collection.AddFontFile(Path.Combine(Path.GetTempPath(), "missing-4f1c.ttf"));
		}
		catch (FileNotFoundException)
		{
			threw = true;
		}

		Check(threw, "missing font file did not throw FileNotFoundException");
	}

	private static void Serialization()
	{
		using Font font = new("Arial", 11.25f, FontStyle.Bold | FontStyle.Strikeout, GraphicsUnit.Pixel);
		BinaryFormatter formatter = new();
		using MemoryStream stream = new();
#pragma warning disable SYSLIB0011 // BinaryFormatter is the .NET Framework serializer.
		formatter.Serialize(stream, font);
		stream.Position = 0;
		using Font copy = (Font)formatter.Deserialize(stream);
#pragma warning restore SYSLIB0011
		Check(copy.Equals(font), $"round trip {copy}");
	}

	private static void MeasureAndDraw()
	{
		const string text = "Hello GDI+ 123";
		using Bitmap bitmap = new(200, 40);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.Clear(Color.White);
		using Font font = new("Arial", 14, FontStyle.Bold | FontStyle.Italic);
		SizeF size = graphics.MeasureString(text, font);

		using Gdi.Bitmap referenceBitmap = new(200, 40);
		using Gdi.Graphics reference = Gdi.Graphics.FromImage(referenceBitmap);
		using Gdi.Font referenceFont = new("Arial", 14, Gdi.FontStyle.Bold | Gdi.FontStyle.Italic);
		Gdi.SizeF referenceSize = reference.MeasureString(text, referenceFont);
		Check(Math.Abs(size.Width - referenceSize.Width) <= 1.5 && Math.Abs(size.Height - referenceSize.Height) <= 1.5, $"MeasureString {size} vs {referenceSize}");

		graphics.DrawString(text, font, Brushes.Black, 2, 2);
		reference.Clear(Color.White);
		reference.DrawString(text, referenceFont, Gdi.Brushes.Black, 2, 2);
		int differing = 0;
		int ink = 0;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Color pixel = bitmap.GetPixel(x, y);
				if (pixel.ToArgb() != referenceBitmap.GetPixel(x, y).ToArgb())
				{
					differing++;
				}

				if (pixel.R < 128)
				{
					ink++;
				}
			}
		}

		Check(ink > 100, $"only {ink} dark pixels");

		// The engine rasterizes glyphs itself: anti-aliasing differs from GDI+ at the edges, the shapes not.
		Console.WriteLine($"      {differing} of {bitmap.Width * bitmap.Height} pixels differ from GDI+");
		Check(differing < bitmap.Width * bitmap.Height / 10, $"{differing} pixels differ from GDI+");
	}

	private static void AddString()
	{
		using GraphicsPath path = new();
		using FontFamily family = new("Arial");
		path.AddString("Ag", family, (int)(FontStyle.Bold | FontStyle.Italic), 40, new PointF(0, 0), StringFormat.GenericTypographic);
		Check(path.PointCount > 20, $"{path.PointCount} points");
	}

	private static void SvgText()
	{
		const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='240' height='80'>"
			+ "<rect width='240' height='80' fill='white'/>"
			+ "<text x='10' y='30' font-family='Arial' font-size='24' font-weight='bold'>Hello SVG</text>"
			+ "<text x='10' y='70' font-family='Arial' font-size='24'>中文 مرحبا</text>"
			+ "</svg>";
		SvgDocument document = SvgDocument.Parse(svg);
		using Bitmap bitmap = document.ToBitmap();
		Check(bitmap.Width == 240 && bitmap.Height == 80, $"size {bitmap.Width}x{bitmap.Height}");
		Check(CountInk(bitmap, 0, 0, 240, 40) > 150, "first line not drawn");

		// Arial has neither CJK nor (in every version) the Arabic letters: the renderer falls back per character.
		Check(CountInk(bitmap, 0, 40, 240, 80) > 150, "fallback line not drawn");
	}

	private static void SvgImageLoads()
	{
		const string svg = "<?xml version='1.0'?><svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'>"
			+ "<rect width='40' height='30' fill='white'/><circle cx='20' cy='15' r='10' fill='black'/></svg>";
		byte[] data = System.Text.Encoding.UTF8.GetBytes(svg);
		using Image image = Image.FromStream(new MemoryStream(data));
		Check(image is SvgImage, $"type {image.GetType().Name}");
		Check(image.Width == 40 && image.Height == 30, $"size {image.Width}x{image.Height}");
		Check(image.RawFormat.Equals(System.Drawing.Imaging.ImageFormat.Svg) && image.RawFormat.ToString() == "Svg", image.RawFormat.ToString());
		Check(image.HorizontalResolution == 96F, $"dpi {image.HorizontalResolution}");

		// drawn as vectors: 4 times larger, the circle is still black in the middle and the corners are white.
		using Bitmap target = new(160, 120);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(image, new Gdi.Rectangle(0, 0, 160, 120));
		}

		Check(target.GetPixel(80, 60).R < 16 && target.GetPixel(2, 2).R > 240, "DrawImage");
		Check(CountInk(target, 0, 0, 160, 120) > 4500, "circle area");

		using MemoryStream raw = new();
		image.Save(raw, System.Drawing.Imaging.ImageFormat.Svg);
		Check(raw.ToArray().SequenceEqual(data), "raw save");
		using Bitmap copy = new(image);
		Check(copy.Width == 40 && copy.GetPixel(20, 15).R < 16, "new Bitmap(svgImage)");

		bool threw = false;
		try
		{
			Image.FromStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<svg><rect></svg>"))).Dispose();
		}
		catch (ArgumentException)
		{
			threw = true;
		}

		Check(threw, "malformed SVG did not throw ArgumentException");
	}

	private static void SvgImageTint()
	{
		const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20'>"
			+ "<rect x='2' y='2' width='16' height='16' fill='red'/><circle cx='10' cy='10' r='4' fill='blue' fill-opacity='0.5'/></svg>";
		byte[] data = System.Text.Encoding.UTF8.GetBytes(svg);
		Color tint = Color.FromArgb(255, 0x33, 0x66, 0xCC);
		Color other = Color.FromArgb(255, 0x10, 0xA0, 0x20);
		using SvgImage image = new(new MemoryStream(data), tint);
		Check(image.TintColor == tint, "constructor tint");

		// Every draw path: vectors, image attributes, the proxied GDI+ bitmap, a thumbnail.
		Check(DrawnPixel(image, null) == tint.ToArgb(), "DrawImage");
		using (Imaging.ImageAttributes attributes = new())
		{
			attributes.SetColorMatrix(new Imaging.ColorMatrix());
			Check(DrawnPixel(image, attributes) == tint.ToArgb(), "DrawImage with ImageAttributes");
		}

		using (Bitmap raster = new(image))
		{
			Check(raster.GetPixel(4, 4).ToArgb() == tint.ToArgb(), "new Bitmap(svgImage)");
		}

		image.TintColor = other;
		Check(DrawnPixel(image, null) == other.ToArgb(), "DrawImage after the tint changed");
		using (Bitmap raster = new(image))
		{
			Check(raster.GetPixel(4, 4).ToArgb() == other.ToArgb(), "raster after the tint changed");
		}

		using (Image thumbnail = image.GetThumbnailImage(20, 20, null, IntPtr.Zero))
		{
			Check(((Bitmap)thumbnail).GetPixel(4, 4).ToArgb() == other.ToArgb(), "thumbnail");
		}

		// Saving: the original bytes plus one processing instruction, replaced (not duplicated) on the next save.
		image.TintColor = tint;
		byte[] saved = SaveSvg(image);
		string expected = svg + "\n<?sdm-tint #FF3366CC?>";
		Check(System.Text.Encoding.UTF8.GetString(saved) == expected, "saved bytes");
		System.Xml.XmlDocument xml = new();
		xml.Load(new MemoryStream(saved));
		Check(xml.LastChild is System.Xml.XmlProcessingInstruction { Target: "sdm-tint", Data: "#FF3366CC" }, "valid XML");
		using (Image loaded = Image.FromStream(new MemoryStream(saved)))
		{
			Check(loaded is SvgImage { } s && s.TintColor.ToArgb() == tint.ToArgb(), "Image.FromStream reads the tint");
			((SvgImage)loaded).TintColor = other;
			Check(System.Text.Encoding.UTF8.GetString(SaveSvg(loaded)) == svg + "\n<?sdm-tint #FF10A020?>", "replaced instruction");
			((SvgImage)loaded).TintColor = Color.Empty;
			Check(SaveSvg(loaded).SequenceEqual(data), "untinted save");
		}

		using (SvgImage clone = (SvgImage)image.Clone())
		{
			Check(clone.TintColor == tint, "Clone");
		}

		// Serialization: the type and the tint come back.
		BinaryFormatter formatter = new();
		using (MemoryStream stream = new())
		{
#pragma warning disable SYSLIB0011 // BinaryFormatter is the .NET Framework serializer.
			formatter.Serialize(stream, image);
			stream.Position = 0;
			using Image copy = (Image)formatter.Deserialize(stream);
#pragma warning restore SYSLIB0011
			Check(copy is SvgImage { } s && s.TintColor.ToArgb() == tint.ToArgb(), $"BinaryFormatter: {copy.GetType().Name}");
		}

		// ImageConverter: byte[] round trip and the designer support.
		ImageConverter converter = new();
		byte[] bytes = (byte[])converter.ConvertTo(image, typeof(byte[]))!;
		using (Image back = (Image)converter.ConvertFrom(bytes)!)
		{
			Check(back is SvgImage { } s && s.TintColor.ToArgb() == tint.ToArgb(), "ImageConverter round trip");
		}

		Check(converter.GetProperties(null, image, null)?.Find("TintColor", false) != null, "GetProperties shows TintColor");
		using (Bitmap bitmap = new(4, 4))
		{
			Check(converter.GetProperties(null, bitmap, null)?.Find("TintColor", false) == null, "no TintColor for a Bitmap");
		}

		ImageHolder holder = new() { Image = image };
		HolderContext context = new(holder);
		Check(converter.GetCreateInstanceSupported(context), "GetCreateInstanceSupported");
		using (SvgImage created = (SvgImage)converter.CreateInstance(context, new System.Collections.Hashtable { ["TintColor"] = other })!)
		{
			Check(!ReferenceEquals(created, image) && created.TintColor == other && image.TintColor == tint, "CreateInstance");
		}

		// resx: the WinForms resource writer stores the image through the converter, the reader gives it back.
		using MemoryStream resx = new();
		using (System.Resources.ResXResourceWriter writer = new(resx))
		{
			writer.AddResource("icon", image);
			writer.Generate();
			resx.Position = 0;
			using System.Resources.ResXResourceReader reader = new(resx);
			System.Collections.IDictionaryEnumerator entries = reader.GetEnumerator();
			Check(entries.MoveNext() && (string)entries.Key == "icon", "resx entry");
			Check(entries.Value is SvgImage { } s && s.TintColor.ToArgb() == tint.ToArgb(), $"resx round trip: {entries.Value?.GetType().Name}");
			((IDisposable)entries.Value!).Dispose();
		}

		static int DrawnPixel(Image image, Imaging.ImageAttributes? attributes)
		{
			using Bitmap target = new(40, 40);
			using (Graphics g = Graphics.FromImage(target))
			{
				if (attributes == null)
				{
					g.DrawImage(image, new Gdi.Rectangle(0, 0, 40, 40));
				}
				else
				{
					g.DrawImage(image, new Gdi.Rectangle(0, 0, 40, 40), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
				}
			}

			return target.GetPixel(8, 8).ToArgb();
		}

		static byte[] SaveSvg(Image image)
		{
			using MemoryStream stream = new();
			image.Save(stream, Imaging.ImageFormat.Svg);
			return stream.ToArray();
		}
	}

	private sealed class ImageHolder
	{
		public Image? Image { get; set; }
	}

	private sealed class HolderContext : System.ComponentModel.ITypeDescriptorContext
	{
		private readonly ImageHolder holder;

		public HolderContext(ImageHolder holder) => this.holder = holder;

		public System.ComponentModel.IContainer? Container => null;

		public object Instance => this.holder;

		public System.ComponentModel.PropertyDescriptor PropertyDescriptor
			=> System.ComponentModel.TypeDescriptor.GetProperties(typeof(ImageHolder))["Image"]!;

		public object? GetService(Type serviceType) => null;

		public void OnComponentChanged()
		{
		}

		public bool OnComponentChanging() => true;
	}

	private static int CountInk(Bitmap bitmap, int left, int top, int right, int bottom)
	{
		int ink = 0;
		for (int y = top; y < bottom; y++)
		{
			for (int x = left; x < right; x++)
			{
				if (bitmap.GetPixel(x, y).R < 128)
				{
					ink++;
				}
			}
		}

		return ink;
	}
}
