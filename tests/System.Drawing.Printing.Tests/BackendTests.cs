// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>A machine with no printers (no backend), and a fake backend registered from this assembly.</summary>
public class BackendTests
{
	[Fact]
	public void NoBackend_IsAMachineWithNoPrinters()
	{
		Assert.Null(PrintingBackend.Current);
		Assert.Equal(0, PrinterSettings.InstalledPrinters.Count);
		PrinterSettings settings = new();
		Assert.False(settings.IsValid);
		Assert.True(settings.IsDefaultPrinter);
		Assert.Equal("Default printer is not set.", settings.PrinterName);
		Assert.Equal(116, settings.PaperSizes.Count);
		Assert.Equal(PaperSourceKind.FormSource, Assert.Single(settings.PaperSources.Cast<PaperSource>()).Kind);
		Assert.Equal(4, settings.PrinterResolutions.Count);
		Assert.False(settings.IsDirectPrintingSupported(ImageFormat.Png));

		Assert.Throws<InvalidPrinterException>(() => settings.GetHdevmode());
		Assert.Throws<InvalidPrinterException>(() => settings.GetHdevnames());
		Assert.Throws<InvalidPrinterException>(() => settings.DefaultPageSettings.CopyToHdevmode(new IntPtr(1)));
		Assert.Throws<ArgumentException>(() => settings.SetHdevmode(IntPtr.Zero));
		Assert.Throws<ArgumentException>(() => settings.SetHdevnames(IntPtr.Zero));
		Assert.Throws<PlatformNotSupportedException>(() => settings.SetHdevmode(new IntPtr(1)));
		Assert.Throws<PlatformNotSupportedException>(() => settings.DefaultPageSettings.SetHdevmode(new IntPtr(1)));

		// Measurement works without a printer: hundredths of an inch at 300 dpi.
		using Graphics measure = settings.CreateMeasurementGraphics();
		Assert.Equal(GraphicsUnit.Display, measure.PageUnit);
		Assert.Equal(300F, measure.DpiX);
		using Font font = new("Arial", 72);
		Assert.InRange(measure.MeasureString("M", font).Height, 100F, 125F);
	}

	[Fact]
	public void NoBackend_StandardPrintControllerThrowsInvalidPrinterException()
	{
		using PrintDocument document = new();
		bool begun = false;
		document.BeginPrint += (_, _) => begun = true;
		InvalidPrinterException e = Assert.Throws<InvalidPrinterException>(document.Print);
		Assert.Equal("No printers are installed.", e.Message);

		// BeginPrint comes before the controller starts, as in System.Drawing.Common.
		Assert.True(begun);

		document.PrinterSettings.PrinterName = "Office";
		Assert.Equal("Settings to access printer 'Office' are not valid.", Assert.Throws<InvalidPrinterException>(document.Print).Message);
	}

	[Fact]
	public void FakeBackend_AnswersEveryCall()
	{
		FakeBackend backend = new();
		TestUtil.WithBackend(backend, () =>
		{
			Assert.Same(backend, PrintingBackend.Current);
			Assert.Equal(["Laser", "Label"], PrinterSettings.InstalledPrinters.Cast<string>());

			// Asked on every call: the backend can answer per session.
			backend.Printers = ["Laser", "Label", "Photo"];
			Assert.Equal(3, PrinterSettings.InstalledPrinters.Count);

			PrinterSettings settings = new();
			Assert.Equal("Laser", settings.PrinterName);
			Assert.True(settings.IsDefaultPrinter);
			Assert.True(settings.IsValid);
			Assert.True(settings.SupportsColor);
			Assert.True(settings.CanDuplex);
			Assert.Equal(90, settings.LandscapeAngle);
			Assert.Equal(99, settings.MaximumCopies);
			Assert.Equal(2, settings.Copies);
			Assert.Equal(Duplex.Vertical, settings.Duplex);
			Assert.Equal(["A4", "Letter"], settings.PaperSizes.Cast<PaperSize>().Select(p => p.PaperName));
			Assert.Equal(["Tray 1", "Manual"], settings.PaperSources.Cast<PaperSource>().Select(p => p.SourceName));
			Assert.Equal(600, settings.PrinterResolutions[0].X);
			Assert.Contains("OutputPort=ipp://laser", settings.ToString());

			PageSettings page = settings.DefaultPageSettings;
			Assert.Equal(PaperKind.A4, page.PaperSize.Kind);
			Assert.Equal("Manual", page.PaperSource.SourceName);
			Assert.Equal(600, page.PrinterResolution.Y);
			Assert.Equal(new RectangleF(25, 30, 777, 1109), page.PrintableArea);
			Assert.Equal(25F, page.HardMarginX);
			Assert.Equal(30F, page.HardMarginY);

			// The default printer changes: the settings follow.
			backend.DefaultPrinter = "Label";
			Assert.Equal("Label", settings.PrinterName);
			Assert.False(settings.SupportsColor);
			Assert.Equal(PaperKind.Custom, settings.DefaultPageSettings.PaperSize.Kind);
			Assert.False(settings.DefaultPageSettings.Color);

			settings.PrinterName = "Nope";
			Assert.False(settings.IsValid);
			Assert.False(settings.IsDefaultPrinter);
			Assert.Equal(0, settings.PaperSizes.Count);

			// The name of the default printer is the default printer (case-sensitive).
			settings.PrinterName = "Label";
			Assert.True(settings.IsDefaultPrinter);
			settings.PrinterName = "LABEL";
			Assert.False(settings.IsDefaultPrinter);
		});

		Assert.Null(PrintingBackend.Current);
	}

	[Fact]
	public void Preview_WithAValidPrinter_RecordsAgainstThePrinter()
	{
		// As GDI+ records a preview page against the device context of the printer: the graphics has the resolution of
		// the printer (600 dpi), and the page image is the page at the resolution of the printer's device (its printable
		// area, 800 x 1040 hundredths of an inch, is 4800 x 6240 pixels of 203 x 264 mm).
		TestUtil.WithBackend(new FakeBackend(), () =>
		{
			using PrintDocument document = new();
			Assert.True(document.PrinterSettings.IsValid);
			document.DefaultPageSettings.PaperSize = document.PrinterSettings.PaperSizes.Cast<PaperSize>().First(p => p.Kind == PaperKind.Letter);
			PreviewPrintController preview = new();
			document.PrintController = preview;
			float dpi = 0;
			document.PrintPage += (_, e) =>
			{
				dpi = e.Graphics!.DpiX;
				e.Graphics.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			};
			document.Print();

			Assert.Equal(600F, dpi);
			PreviewPageInfo page = Assert.Single(preview.GetPreviewPageInfo());
			Assert.Equal(new Size(850, 1100), page.PhysicalSize);
			Assert.Equal(4800 * 25.4F / 203, page.Image.HorizontalResolution, 2);
			Assert.Equal(6240 * 25.4F / 264, page.Image.VerticalResolution, 2);
			Assert.Equal((int)Math.Round(8.5 * 4800 * 25.4 / 203) + 1, page.Image.Width);
			Assert.Equal((int)Math.Round(11 * 6240 * 25.4 / 264) + 1, page.Image.Height);

			// Drawn at 100 dpi, the red box is 1 to 3 inches by 1 to 2 inches from the corner of the page.
			using Bitmap bitmap = new(850, 1100);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.White);
				g.DrawImage(page.Image, 0, 0, 850, 1100);
			}

			Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(101, 101).ToArgb());
			Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(298, 198).ToArgb());
			Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(98, 150).ToArgb());
			Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(302, 150).ToArgb());
		});
	}

	[Theory]
	[InlineData(null, 600F)]
	[InlineData(96F, 96F)]
	[InlineData(300F, 300F)]
	[InlineData(600F, 600F)]
	public void PreviewDpi_WithAValidPrinter_KeepsThePrinterGeometry(float? previewDpi, float expectedDpi)
	{
		// The printable area of the fake printer is 800 x 1040 hundredths of an inch (203 x 264 mm): at the resolution
		// asked for, the device is that area in pixels, and the page image the page at the resolution of the device.
		TestUtil.WithBackend(new FakeBackend(), () =>
		{
			(Image image, float dpi) = PreviewOnePage(previewDpi, letterOnLaser: true);
			using (image)
			{
				Assert.Equal(expectedDpi, dpi);
				float width = 8 * expectedDpi, height = 10.4F * expectedDpi;
				Assert.Equal(MathF.Round(width) * 25.4F / 203, image.HorizontalResolution, 1);
				Assert.Equal(MathF.Round(height) * 25.4F / 264, image.VerticalResolution, 1);
				Assert.Equal((int)Math.Round(8.5 * MathF.Round(width) * 25.4 / 203) + 1, image.Width);
				Assert.Equal((int)Math.Round(11 * MathF.Round(height) * 25.4 / 264) + 1, image.Height);
				AssertRedBox(image);
			}
		});
	}

	[Theory]
	[InlineData(null, 96F, 816, 1056)]
	[InlineData(96F, 96F, 816, 1056)]
	[InlineData(300F, 300F, 2550, 3300)]
	[InlineData(600F, 600F, 5100, 6600)]
	public void PreviewDpi_WithoutPrinter_IsThePageInWholePixels(float? previewDpi, float expectedDpi, int width, int height)
	{
		(Image image, float dpi) = PreviewOnePage(previewDpi, letterOnLaser: false);
		using (image)
		{
			Assert.Equal(expectedDpi, dpi);
			Assert.Equal((width, height), (image.Width, image.Height));
			Assert.Equal(expectedDpi, image.HorizontalResolution, 1);
			Assert.Equal(expectedDpi, image.VerticalResolution, 1);
			AssertRedBox(image);
		}
	}

	[Fact]
	public void PreviewDpi_IsValidated()
	{
		PreviewPrintController preview = new();
		Assert.Null(preview.PreviewDpi);
		Assert.Throws<ArgumentOutOfRangeException>(() => preview.PreviewDpi = 23F);
		Assert.Throws<ArgumentOutOfRangeException>(() => preview.PreviewDpi = 2401F);
		Assert.Throws<ArgumentOutOfRangeException>(() => preview.PreviewDpi = float.NaN);
		preview.PreviewDpi = 150F;
		Assert.Equal(150F, preview.PreviewDpi);
		preview.PreviewDpi = null;
		Assert.Null(preview.PreviewDpi);
	}

	private static (Image Image, float Dpi) PreviewOnePage(float? previewDpi, bool letterOnLaser)
	{
		using PrintDocument document = new();
		if (letterOnLaser)
		{
			Assert.True(document.PrinterSettings.IsValid);
			document.DefaultPageSettings.PaperSize = document.PrinterSettings.PaperSizes.Cast<PaperSize>().First(p => p.Kind == PaperKind.Letter);
		}
		else
		{
			Assert.False(document.PrinterSettings.IsValid);
		}

		PreviewPrintController preview = new() { PreviewDpi = previewDpi };
		document.PrintController = preview;
		float dpi = 0;
		document.PrintPage += (_, e) =>
		{
			dpi = e.Graphics!.DpiX;
			e.Graphics.FillRectangle(Brushes.Red, 100, 100, 200, 100);
		};
		document.Print();
		PreviewPageInfo page = Assert.Single(preview.GetPreviewPageInfo());
		Assert.Equal(new Size(850, 1100), page.PhysicalSize);
		return (page.Image, dpi);
	}

	private static void AssertRedBox(Image image)
	{
		// Drawn at 100 dpi, the red box is 1 to 3 inches by 1 to 2 inches from the corner of the page.
		using Bitmap bitmap = new(850, 1100);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.DrawImage(image, 0, 0, 850, 1100);
		}

		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(102, 102).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(297, 197).ToArgb());
		Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(97, 150).ToArgb());
		Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(303, 150).ToArgb());
	}

	[Fact]
	public void FakeBackend_InvalidPrinterName_BehavesAsSystemDrawingCommon()
	{
		// System.Drawing.Common 8 on Windows, a printer name that does not exist (tests/System.Drawing.Printing.Windows,
		// "invalid"): the settings answer defaults, the page settings throw where they need the printer, and every
		// print throws after BeginPrint and OnStartPrint, without EndPrint.
		TestUtil.WithBackend(new FakeBackend(), () =>
		{
			PrinterSettings settings = new() { PrinterName = "No Such Printer 42" };
			Assert.False(settings.IsValid);
			Assert.False(settings.IsDefaultPrinter);
			Assert.Throws<InvalidPrinterException>(() => settings.IsPlotter);
			Assert.False(settings.CanDuplex);
			Assert.False(settings.SupportsColor);
			Assert.Equal((short)1, settings.Copies);
			Assert.False(settings.Collate);
			Assert.Equal(Duplex.Simplex, settings.Duplex);
			Assert.Equal((0, 1), (settings.LandscapeAngle, settings.MaximumCopies));
			Assert.Equal((0, 0, 4), (settings.PaperSizes.Count, settings.PaperSources.Count, settings.PrinterResolutions.Count));
			Assert.Equal("[PrinterSettings No Such Printer 42 Copies=1 Collate=False Duplex=Simplex FromPage=0 LandscapeAngle=0 MaximumCopies=1 OutputPort= ToPage=0]", settings.ToString());
			Assert.Throws<InvalidPrinterException>(() => settings.CreateMeasurementGraphics());
			Assert.Throws<InvalidPrinterException>(() => settings.IsDirectPrintingSupported(ImageFormat.Jpeg));

			PageSettings page = new(settings);
			Assert.Throws<InvalidPrinterException>(() => page.Bounds);
			Assert.Throws<InvalidPrinterException>(() => page.PaperSize);
			Assert.Throws<InvalidPrinterException>(() => page.PaperSource);
			Assert.Throws<InvalidPrinterException>(() => page.PrinterResolution);
			Assert.Throws<InvalidPrinterException>(() => page.PrintableArea);
			Assert.Throws<InvalidPrinterException>(() => page.HardMarginX);
			Assert.Throws<InvalidPrinterException>(() => page.ToString());
			Assert.False(page.Landscape);
			Assert.False(page.Color);
			Assert.Equal(new Margins(100, 100, 100, 100), page.Margins);
			page.Landscape = true;
			Assert.True(page.Landscape);

			foreach (PrintController controller in new PrintController[] { new PreviewPrintController(), new PdfPrintController(new MemoryStream()), new LoggingController([]) })
			{
				List<string> log = [];
				using PrintDocument document = new() { PrinterSettings = new PrinterSettings { PrinterName = "No Such Printer 42" } };
				document.PrintController = controller;
				document.BeginPrint += (_, _) => log.Add("BeginPrint");
				document.PrintPage += (_, _) => log.Add("PrintPage");
				document.EndPrint += (_, _) => log.Add("EndPrint");
				InvalidPrinterException e = Assert.Throws<InvalidPrinterException>(document.Print);
				Assert.Equal("Settings to access printer 'No Such Printer 42' are not valid.", e.Message);
				Assert.Equal(["BeginPrint"], log);
			}
		});
	}

	[Fact]
	public void FakeBackend_StandardPrintControllerPrintsThroughTheJob()
	{
		FakeBackend backend = new();
		TestUtil.WithBackend(backend, () =>
		{
			using PrintDocument document = TestUtil.CreateDocument(2);
			document.DocumentName = "Invoice";
			document.Print();

			FakeBackend.Job job = Assert.Single(backend.Jobs);
			Assert.Equal("Invoice on Laser", job.Name);
			Assert.Equal(["start", "page", "page", "end False", "dispose"], job.Events);

			// The job's graphics has its origin at the printable area (25, 30 hundredths), as on a printer: on the
			// whole-page bitmap, the red rectangle drawn at the 1-inch margins lands at (125, 130).
			Bitmap first = job.Pages[0];
			Assert.Equal(Color.Red.ToArgb(), first.GetPixel(125 + 1, 130 + 1).ToArgb());
			Assert.Equal(Color.White.ToArgb(), first.GetPixel(125 - 2, 130 + 10).ToArgb());

			// An invalid printer still throws.
			document.PrinterSettings.PrinterName = "Nope";
			Assert.Throws<InvalidPrinterException>(document.Print);
		});
	}

	[Fact]
	public void Backend_DefaultMembersAreThoseOfAMachineWithNoPrinters()
	{
		EmptyBackend backend = new();
		TestUtil.WithBackend(backend, () =>
		{
			Assert.Equal(0, PrinterSettings.InstalledPrinters.Count);
			Assert.False(new PrinterSettings().IsValid);
			using PrintDocument document = new();
			Assert.Throws<InvalidPrinterException>(document.Print);
			Assert.Throws<InvalidPrinterException>(() => backend.StartJob(document, new PrintEventArgs()));
		});
	}

	private sealed class EmptyBackend : PrintingBackend
	{
	}

	/// <summary>A backend with two printers whose jobs draw on bitmaps with the page helper.</summary>
	private sealed class FakeBackend : PrintingBackend
	{
		public string[] Printers { get; set; } = ["Laser", "Label"];

		public string DefaultPrinter { get; set; } = "Laser";

		public List<Job> Jobs { get; } = [];

		public override IEnumerable<string> GetInstalledPrinters() => this.Printers;

		public override string? GetDefaultPrinterName() => this.DefaultPrinter;

		public override PrinterCapabilities? GetPrinterCapabilities(string printerName)
		{
			switch (printerName)
			{
				case "Laser":
					PrinterCapabilities laser = new()
					{
						CanDuplex = true,
						MaximumCopies = 99,
						DefaultCopies = 2,
						DefaultDuplex = Duplex.Vertical,
						OutputPort = "ipp://laser",
					};
					PaperSize a4 = new("A4", 827, 1169) { RawKind = (int)PaperKind.A4 };
					laser.PaperSizes.Add(a4);
					laser.PaperSizes.Add(new PaperSize("Letter", 850, 1100) { RawKind = (int)PaperKind.Letter });
					laser.PaperSources.Add(new PaperSource { SourceName = "Tray 1", RawKind = (int)PaperSourceKind.Upper });
					laser.PaperSources.Add(new PaperSource { SourceName = "Manual", RawKind = (int)PaperSourceKind.Manual });
					laser.DefaultPaperSource = laser.PaperSources[1];
					laser.PrinterResolutions.Add(new PrinterResolution { X = 600, Y = 600 });
					return laser;
				case "Label":
					PrinterCapabilities label = new() { SupportsColor = false };
					label.PaperSizes.Add(new PaperSize("Label 4x6", 400, 600));
					return label;
				default:
					return null;
			}
		}

		public override RectangleF? GetPrintableArea(PageSettings pageSettings)
		{
			Rectangle bounds = pageSettings.Bounds;
			return new RectangleF(25, 30, bounds.Width - 50, bounds.Height - 60);
		}

		public override PrintJob StartJob(PrintDocument document, PrintEventArgs e)
		{
			Job job = new(document.DocumentName + " on " + document.PrinterSettings.PrinterName);
			this.Jobs.Add(job);
			return job;
		}

		public sealed class Job : PrintJob
		{
			private Bitmap? bitmap;

			public Job(string name)
			{
				this.Name = name;
				this.Events.Add("start");
			}

			public string Name { get; }

			public List<string> Events { get; } = [];

			public List<Bitmap> Pages { get; } = [];

			public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e)
			{
				this.bitmap = PrintPageGraphics.CreatePageBitmap(e.PageSettings, 100);
				return PrintPageGraphics.FromImage(this.bitmap, document, e, false, originAtPrintableArea: true);
			}

			public override void EndPage(PrintDocument document, PrintPageEventArgs e)
			{
				e.Graphics!.Dispose();
				this.Pages.Add(this.bitmap!);
				this.Events.Add("page");
			}

			public override void EndJob(PrintDocument document, PrintEventArgs e) => this.Events.Add("end " + e.Cancel);

			protected override void Dispose(bool disposing)
			{
				this.Events.Add("dispose");
				base.Dispose(disposing);
			}
		}
	}
}
