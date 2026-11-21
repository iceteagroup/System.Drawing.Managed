// Copyright (c) Ice Tea Group LLC.

// The printing probe: the observable behaviour of System.Drawing.Printing on a Windows machine, written as
// "key = value" lines. The same source is compiled against System.Drawing.Common (SDC, real GDI+ and the spooler) and
// against System.Drawing.Managed (SDM); the job compares the two outputs line by line.
//
// Usage: PrintingProbe.<Sdc|Sdm> <output directory>
//   writes <dir>/probe.txt, the PDFs printed to "Microsoft Print to PDF" and (SDM) <dir>/checks.txt; the exit code is
//   the number of failed checks of SDM's native backend (always 0 for SDC).
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

internal static class Probe
{
	private const string PdfPrinter = "Microsoft Print to PDF";
	private const string XpsPrinter = "Microsoft XPS Document Writer";
	private const string InvalidPrinter = "No Such Printer 42";

	private static readonly List<string> Lines = [];
	private static readonly List<string> Failures = [];
	private static string outDir = ".";

#if SDC
	private const string Library = "sdc";
#else
	private const string Library = "sdm";
#endif

	private static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "probe-" + Library);
		Directory.CreateDirectory(outDir);
		File.Delete(Path.Combine(outDir, "probe.txt"));
		if (args.Length > 1 && args[1] == "--noprinters")
		{
			// Run after the job removed every printer: the behaviour of a machine with no printers.
			Section("noprinters", NoPrinters);
			return 0;
		}

		Section("env", Environment);
		Section("sequence", Sequence);
		Section("default", DefaultPrinter);
		Section("invalid", Invalid);
		Section("identity", Identity);
		Section("caps", Capabilities);
		Section("devmode", Devmode);
		Section("geometry", Geometry);
		Section("preview", PreviewImage);
		Section("previewhdc", PreviewHdc);
		Section("tofile", PrintToFile);
		Section("logo", LogoPages);
#if SDM
		Section("native", NativeChecks);
		Section("emfgdi", EmfGdiInterop);
#endif
		Section("emptyfile", EmptyFileName);

		File.WriteAllLines(Path.Combine(outDir, "checks.txt"), Failures.Count == 0 ? ["all checks passed"] : Failures);
		Console.WriteLine($"{Lines.Count} lines; {Failures.Count} failed checks");
		foreach (string failure in Failures)
		{
			Console.WriteLine("FAIL " + failure);
		}

		return Failures.Count;
	}

	private static void Environment()
	{
		Put("library", Library);
		Put("os", RuntimeInformation.OSDescription);
		Put("installed", string.Join(" | ", PrinterSettings.InstalledPrinters.Cast<string>()));
		Put("default.name", new PrinterSettings().PrinterName);
		Put("default.isValid", new PrinterSettings().IsValid);
		Put("pdfPrinter.present", PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter));
		Put("xpsPrinter.present", PrinterSettings.InstalledPrinters.Cast<string>().Contains(XpsPrinter));
#if SDM
		Put("backend", PrintingBackend.Current?.GetType().FullName ?? "(none)");
#endif
	}

	// ---- c) A machine with no printers ----

	private static void NoPrinters()
	{
		Put("installed", string.Join(" | ", PrinterSettings.InstalledPrinters.Cast<string>()));
		PrinterSettings s = new();
		DescribePrinter("settings", s, listAll: true);
		Get("defaultPageSettings", () => s.DefaultPageSettings.ToString());
		Get("pageSettings.new", () => new PageSettings().ToString());
		Get("pageSettings.paperSize", () => new PageSettings().PaperSize.ToString());
		Get("pageSettings.landscape", () => new PageSettings().Landscape);
		Get("pageSettings.margins", () => new PageSettings().Margins.ToString());
		Get("pageSettings.bounds", () => F(new PageSettings().Bounds));
		Get("pageSettings.printableArea", () => F(new PageSettings().PrintableArea));
		Get("measurementGraphics", () => DescribeGraphics(s.CreateMeasurementGraphics()));
		Get("hdevmode", () => s.GetHdevmode() != IntPtr.Zero);
		Get("hdevnames", () => s.GetHdevnames() != IntPtr.Zero);
		Get("document.defaultPageSettings", () =>
		{
			using PrintDocument d = new();
			return d.DefaultPageSettings.ToString();
		});
		foreach ((string kind, Func<PrintController> create) in new (string, Func<PrintController>)[]
		{
			("standard", () => new StandardPrintController()),
			("preview", () => new PreviewPrintController()),
			("bare", () => new BareController()),
		})
		{
			List<string> log = [];
			using PrintDocument document = new();
			document.PrintController = new LogController(create(), log, _ => string.Empty, "noprinters");
			document.BeginPrint += (_, _) => log.Add("BeginPrint");
			document.PrintPage += (_, _) => log.Add("PrintPage");
			document.EndPrint += (_, e) => log.Add($"EndPrint(cancel={e.Cancel})");
			string outcome;
			try
			{
				document.Print();
				outcome = "returned";
			}
			catch (Exception ex)
			{
				outcome = "threw " + Describe(ex);
			}

			Put($"print.{kind}.log", string.Join(" > ", log));
			Put($"print.{kind}.outcome", outcome);
		}
	}

	// ---- a) The print sequence ----

	private static void Sequence()
	{
		string[] scenarios =
		[
			"normal", "nohandler", "cancel-begin", "cancel-query1", "cancel-query2", "cancel-page1", "cancel-page1-last",
			"cancel-onstartprint", "throw-begin", "throw-query1", "throw-page1", "throw-page2", "throw-end",
			"throw-onstartprint", "throw-onstartpage", "throw-onendpage", "throw-onendprint", "query-mutates",
			"query-replaces", "page-mutates",
		];
		foreach (string scenario in scenarios)
		{
			RunScenario(scenario, "preview", () => new PreviewPrintController());
		}

		RunScenario("normal", "standard-file", () => new StandardPrintController(), toFile: true);
		RunScenario("cancel-page1", "standard-file", () => new StandardPrintController(), toFile: true);
		RunScenario("throw-page1", "standard-file", () => new StandardPrintController(), toFile: true);
		RunScenario("normal", "bare", () => new BareController());
	}

	private static void RunScenario(string scenario, string kind, Func<PrintController> inner, bool toFile = false)
	{
		string prefix = $"{kind}.{scenario}";
		List<string> log = [];
		List<object> ids = [];
		string Id(object? o)
		{
			if (o is null)
			{
				return "null";
			}

			int i = ids.FindIndex(x => ReferenceEquals(x, o));
			if (i < 0)
			{
				ids.Add(o);
				i = ids.Count - 1;
			}

			return "#" + i;
		}

		using PrintDocument document = new() { DocumentName = "probe " + scenario };
		if (toFile)
		{
			document.PrinterSettings.PrinterName = PdfPrinter;
			document.PrinterSettings.PrintToFile = true;
			document.PrinterSettings.PrintFileName = Path.Combine(outDir, $"sequence-{scenario}.pdf");
			File.Delete(document.PrinterSettings.PrintFileName);
		}

		LogController controller = new(inner(), log, Id, scenario);
		document.PrintController = controller;
		Id(document.DefaultPageSettings);
		int page = 0, query = 0;
		PageSettings? lastQuery = null;
		document.BeginPrint += (_, e) =>
		{
			log.Add($"BeginPrint(args{Id(e)},{e.PrintAction},cancel={e.Cancel})");
			Raise(scenario, "cancel-begin", e);
			Throw(scenario, "throw-begin");
		};
		document.QueryPageSettings += (_, e) =>
		{
			query++;
			log.Add($"QueryPageSettings(ps{Id(e.PageSettings)},{e.PrintAction},cancel={e.Cancel},landscape={e.PageSettings.Landscape})");
			lastQuery = e.PageSettings;
			if ((scenario == "cancel-query1" && query == 1) || (scenario == "cancel-query2" && query == 2))
			{
				e.Cancel = true;
			}

			if (scenario == "throw-query1" && query == 1)
			{
				throw new ProbeException("query");
			}

			if (scenario == "query-mutates" && query == 1)
			{
				e.PageSettings.Landscape = true;
			}

			if (scenario == "query-replaces" && query == 1)
			{
				e.PageSettings = new PageSettings(document.PrinterSettings) { Landscape = true };
				Id(e.PageSettings);
			}
		};
		if (scenario != "nohandler")
		{
			document.PrintPage += (_, e) =>
			{
				page++;
				log.Add($"PrintPage(page={page},ps{Id(e.PageSettings)},sameAsQuery={ReferenceEquals(e.PageSettings, lastQuery)},g{Id(e.Graphics)},more={e.HasMorePages},cancel={e.Cancel},bounds={F(e.PageBounds)},margins={F(e.MarginBounds)})");
				e.Graphics?.FillRectangle(Brushes.Red, 100, 100, 200, 100);
				e.HasMorePages = page < 2;
				if (scenario.StartsWith("cancel-page1", StringComparison.Ordinal) && page == 1)
				{
					e.Cancel = true;
					e.HasMorePages = scenario == "cancel-page1";
				}

				if ((scenario == "throw-page1" && page == 1) || (scenario == "throw-page2" && page == 2))
				{
					throw new ProbeException("page");
				}

				if (scenario == "page-mutates" && page == 1)
				{
					e.PageSettings.Landscape = true;
				}
			};
		}

		document.EndPrint += (_, e) =>
		{
			log.Add($"EndPrint(args{Id(e)},{e.PrintAction},cancel={e.Cancel})");
			Throw(scenario, "throw-end");
		};

		string outcome;
		try
		{
			document.Print();
			outcome = "returned";
		}
		catch (Exception ex)
		{
			outcome = "threw " + Describe(ex);
		}

		Put(prefix + ".log", string.Join(" > ", log));
		Put(prefix + ".outcome", outcome);
		Put(prefix + ".after.defaultLandscape", document.DefaultPageSettings.Landscape);
		Put(prefix + ".after.defaultPageSettings", "ps" + Id(document.DefaultPageSettings));
		if (controller.Inner is PreviewPrintController preview)
		{
			Put(prefix + ".previewPages", preview.GetPreviewPageInfo().Length);
		}

		if (toFile)
		{
			Put(prefix + ".file", DescribePdf(document.PrinterSettings.PrintFileName));
		}
	}

	private static void Raise(string scenario, string name, PrintEventArgs e)
	{
		if (scenario == name)
		{
			e.Cancel = true;
		}
	}

	private static void Throw(string scenario, string name)
	{
		if (scenario == name)
		{
			throw new ProbeException(name);
		}
	}

	// ---- b) IsDefaultPrinter ----

	private static void DefaultPrinter()
	{
		PrinterSettings s = new();
		string name = s.PrinterName;
		Put("initial.isDefault", s.IsDefaultPrinter);
		s.PrinterName = name;
		Put("setToDefaultName.isDefault", s.IsDefaultPrinter);
		Put("setToDefaultName.name", s.PrinterName);
		s.PrinterName = name.ToUpperInvariant();
		Put("setToUpperDefaultName.isDefault", s.IsDefaultPrinter);
		Put("setToUpperDefaultName.isValid", s.IsValid);
		string other = PrinterSettings.InstalledPrinters.Cast<string>().FirstOrDefault(p => p != name) ?? InvalidPrinter;
		s.PrinterName = other;
		Put("setToOther.isDefault", s.IsDefaultPrinter);
		s.PrinterName = name;
		Put("backToDefaultName.isDefault", s.IsDefaultPrinter);
		s.PrinterName = null!;
		Put("setNull.isDefault", s.IsDefaultPrinter);
		Put("setNull.name", s.PrinterName);
		s.PrinterName = string.Empty;
		Put("setEmpty.isDefault", s.IsDefaultPrinter);
		Put("setEmpty.name", Quote(s.PrinterName));
		Put("setEmpty.isValid", s.IsValid);
		s.PrinterName = InvalidPrinter;
		Put("setInvalid.isDefault", s.IsDefaultPrinter);
		PrinterSettings clone = (PrinterSettings)new PrinterSettings { PrinterName = name }.Clone();
		Put("cloneOfSetToDefault.isDefault", clone.IsDefaultPrinter);
	}

	// ---- c) An invalid printer name ----

	private static void Invalid()
	{
		PrinterSettings s = new() { PrinterName = InvalidPrinter };
		DescribePrinter("settings", s, listAll: true);
		Get("defaultPageSettings", () => s.DefaultPageSettings.ToString());
		Get("pageSettings.new", () => new PageSettings(s).ToString());
		Get("pageSettings.bounds", () => F(new PageSettings(s).Bounds));
		Get("pageSettings.paperSize", () => new PageSettings(s).PaperSize.ToString());
		Get("pageSettings.paperSource", () => new PageSettings(s).PaperSource.ToString());
		Get("pageSettings.resolution", () => new PageSettings(s).PrinterResolution.ToString());
		Get("pageSettings.landscape", () => new PageSettings(s).Landscape);
		Get("pageSettings.color", () => new PageSettings(s).Color);
		Get("pageSettings.margins", () => new PageSettings(s).Margins.ToString());
		Get("pageSettings.clone", () => ((PageSettings)new PageSettings(s).Clone()).Margins.ToString());
		Get("pageSettings.setLandscape", () =>
		{
			PageSettings p = new(s) { Landscape = true };
			return p.Landscape;
		});
		Get("pageSettings.printableArea", () => F(new PageSettings(s).PrintableArea));
		Get("pageSettings.hardMargins", () => $"{F(new PageSettings(s).HardMarginX)},{F(new PageSettings(s).HardMarginY)}");
		Get("measurementGraphics", () => DescribeGraphics(s.CreateMeasurementGraphics()));
		Get("hdevmode", () => s.GetHdevmode() != IntPtr.Zero);
		Get("hdevnames", () => s.GetHdevnames() != IntPtr.Zero);
		Get("isDirectPrintingSupported.jpeg", () => s.IsDirectPrintingSupported(ImageFormat.Jpeg));
		foreach ((string kind, Func<PrintController> create) in new (string, Func<PrintController>)[]
		{
			("standard", () => new StandardPrintController()),
			("preview", () => new PreviewPrintController()),
			("bare", () => new BareController()),
		})
		{
			List<string> log = [];
			using PrintDocument document = new();
			document.PrinterSettings = new PrinterSettings { PrinterName = InvalidPrinter };
			document.PrintController = new LogController(create(), log, _ => string.Empty, "invalid");
			document.BeginPrint += (_, _) => log.Add("BeginPrint");
			document.PrintPage += (_, _) => log.Add("PrintPage");
			document.EndPrint += (_, e) => log.Add($"EndPrint(cancel={e.Cancel})");
			string outcome;
			try
			{
				document.Print();
				outcome = "returned";
			}
			catch (Exception ex)
			{
				outcome = "threw " + Describe(ex);
			}

			Put($"print.{kind}.log", string.Join(" > ", log));
			Put($"print.{kind}.outcome", outcome);
		}
	}

	// ---- f) DefaultPageSettings identity ----

	private static void Identity()
	{
		PrinterSettings s = new();
		Put("printerSettings.defaultPageSettings.same", ReferenceEquals(s.DefaultPageSettings, s.DefaultPageSettings));
		Put("printerSettings.defaultPageSettings.printerSettingsSame", ReferenceEquals(s.DefaultPageSettings.PrinterSettings, s));
		s.DefaultPageSettings.Landscape = true;
		Put("printerSettings.defaultPageSettings.landscapeKept", s.DefaultPageSettings.Landscape);
		s.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
		Put("printerSettings.defaultPageSettings.marginsKept", s.DefaultPageSettings.Margins.ToString());
		Put("pageSettings.new.landscapeAfterDefaultChange", new PageSettings(s).Landscape);
		s.PrinterName = PdfPrinter;
		Put("printerSettings.defaultPageSettings.landscapeAfterRename", s.DefaultPageSettings.Landscape);

		using PrintDocument document = new();
		Put("document.defaultPageSettings.same", ReferenceEquals(document.DefaultPageSettings, document.DefaultPageSettings));
		Put("document.defaultPageSettings.printerSettingsSame", ReferenceEquals(document.DefaultPageSettings.PrinterSettings, document.PrinterSettings));
		Put("document.defaultPageSettings.isPrinterDefault", ReferenceEquals(document.DefaultPageSettings, document.PrinterSettings.DefaultPageSettings));
		PageSettings before = document.DefaultPageSettings;
		PrinterSettings other = new();
		document.PrinterSettings = other;
		Put("document.setPrinterSettings.defaultPageSettingsReplaced", !ReferenceEquals(before, document.DefaultPageSettings));
		Put("document.setPrinterSettings.newPrinterSettingsSame", ReferenceEquals(document.DefaultPageSettings.PrinterSettings, other));
		PageSettings mine = new() { Landscape = true };
		document.DefaultPageSettings = mine;
		document.PrinterSettings = new PrinterSettings();
		Put("document.setPrinterSettingsAfterPageSettings.kept", ReferenceEquals(mine, document.DefaultPageSettings));
		Put("document.setPrinterSettingsAfterPageSettings.printerSettingsSame", ReferenceEquals(mine.PrinterSettings, document.PrinterSettings));
		Get("document.setNullDefaultPageSettings", () =>
		{
			document.DefaultPageSettings = null!;
			return document.DefaultPageSettings is null ? "null" : "ps landscape=" + document.DefaultPageSettings.Landscape;
		});
		Get("document.setNullPrinterSettings", () =>
		{
			document.PrinterSettings = null!;
			return document.PrinterSettings is null ? "null" : "printer " + document.PrinterSettings.PrinterName;
		});
		Get("document.printControllerDefault", () => document.PrintController.GetType().Name);
		Get("document.printControllerSame", () => ReferenceEquals(document.PrintController, document.PrintController));
	}

	// ---- The capabilities of the printers (for SDM's native backend) ----

	private static void Capabilities()
	{
		foreach (string name in new[] { PdfPrinter, XpsPrinter })
		{
			string key = name == PdfPrinter ? "pdf" : "xps";
			PrinterSettings s = new() { PrinterName = name };
			if (!s.IsValid)
			{
				Put(key, "not installed");
				continue;
			}

			DescribePrinter(key, s, listAll: true);
			Get(key + ".defaultPageSettings", () => s.DefaultPageSettings.ToString());
			foreach ((string variant, Action<PageSettings> change) in new (string, Action<PageSettings>)[]
			{
				("default", _ => { }),
				("landscape", p => p.Landscape = true),
				("a4", p => p.PaperSize = s.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.A4)),
				("a4landscape", p =>
				{
					p.PaperSize = s.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.A4);
					p.Landscape = true;
				}),
				("legal", p => p.PaperSize = s.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.Legal)),
			})
			{
				Get($"{key}.page.{variant}", () =>
				{
					PageSettings p = new(s);
					change(p);
					return $"bounds={F(p.Bounds)} printable={F(p.PrintableArea)} hard={F(p.HardMarginX)},{F(p.HardMarginY)} res={p.PrinterResolution}";
				});
			}

			Get(key + ".measurementGraphics", () => DescribeGraphics(s.CreateMeasurementGraphics()));
			Get(key + ".measurementGraphics.atMargins", () => DescribeGraphics(s.CreateMeasurementGraphics(true)));
			Get(key + ".isDirectPrintingSupported.jpeg", () => s.IsDirectPrintingSupported(ImageFormat.Jpeg));
			Get(key + ".isDirectPrintingSupported.png", () => s.IsDirectPrintingSupported(ImageFormat.Png));
		}
	}

	private static void Devmode()
	{
		PrinterSettings s = new() { PrinterName = PdfPrinter };
		if (!s.IsValid)
		{
			Put("skipped", "no " + PdfPrinter);
			return;
		}

		Get("roundTrip.printer", () =>
		{
			PrinterSettings source = new() { PrinterName = PdfPrinter, Copies = 3, Collate = true, Duplex = Duplex.Vertical };
			IntPtr h = source.GetHdevmode();
			PrinterSettings target = new() { PrinterName = PdfPrinter };
			target.SetHdevmode(h);
			GlobalFree(h);
			return $"copies={target.Copies} collate={target.Collate} duplex={target.Duplex}";
		});
		Get("roundTrip.page", () =>
		{
			PageSettings source = new(s) { Landscape = true, Color = false };
			source.PaperSize = s.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.A4);
			IntPtr h = s.GetHdevmode(source);
			PageSettings target = new(new PrinterSettings { PrinterName = PdfPrinter });
			target.SetHdevmode(h);
			GlobalFree(h);
			return $"landscape={target.Landscape} color={target.Color} paper={target.PaperSize.Kind}";
		});
		Get("copyToHdevmode", () =>
		{
			IntPtr h = s.GetHdevmode();
			PageSettings source = new(s) { Landscape = true };
			source.CopyToHdevmode(h);
			PageSettings target = new(s);
			target.SetHdevmode(h);
			GlobalFree(h);
			return $"landscape={target.Landscape}";
		});
		Get("hdevnames.roundTrip", () =>
		{
			IntPtr h = s.GetHdevnames();
			PrinterSettings target = new();
			target.SetHdevnames(h);
			GlobalFree(h);
			return $"name={target.PrinterName} isDefault={target.IsDefaultPrinter}";
		});
		Get("setHdevmode.zero", () =>
		{
			new PrinterSettings().SetHdevmode(IntPtr.Zero);
			return "ok";
		});
	}

	// ---- d) The page geometry and graphics state inside PrintPage ----

	private static void Geometry()
	{
		foreach (string variant in new[] { "default", "landscape", "originAtMargins", "a4", "margins50" })
		{
			GeometryRun("preview", variant, () => new PreviewPrintController(), false);
			GeometryRun("standard-file", variant, () => new StandardPrintController(), true);
		}

		GeometryRun("preview-antialias", "default", () => new PreviewPrintController { UseAntiAlias = true }, false);
	}

	private static void GeometryRun(string kind, string variant, Func<PrintController> create, bool toFile)
	{
		string prefix = $"{kind}.{variant}";
		using PrintDocument document = new();
		document.PrinterSettings.PrinterName = PdfPrinter;
		if (!document.PrinterSettings.IsValid)
		{
			Put(prefix, "no " + PdfPrinter);
			return;
		}

		string file = Path.Combine(outDir, $"geometry-{kind}-{variant}.pdf");
		if (toFile)
		{
			document.PrinterSettings.PrintToFile = true;
			document.PrinterSettings.PrintFileName = file;
			File.Delete(file);
		}

		switch (variant)
		{
			case "landscape":
				document.DefaultPageSettings.Landscape = true;
				break;
			case "originAtMargins":
				document.OriginAtMargins = true;
				break;
			case "a4":
				document.DefaultPageSettings.PaperSize = document.PrinterSettings.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.A4);
				break;
			case "margins50":
				document.DefaultPageSettings.Margins = new Margins(50, 60, 70, 80);
				break;
		}

		PrintController controller = create();
		document.PrintController = controller;
		document.PrintPage += (_, e) =>
		{
			Graphics g = e.Graphics!;
			Put(prefix + ".pageBounds", F(e.PageBounds));
			Put(prefix + ".marginBounds", F(e.MarginBounds));
			Put(prefix + ".pageSettings.bounds", F(e.PageSettings.Bounds));
			Put(prefix + ".printableArea", F(e.PageSettings.PrintableArea));
			Put(prefix + ".hardMargins", $"{F(e.PageSettings.HardMarginX)},{F(e.PageSettings.HardMarginY)}");
			Put(prefix + ".resolution", e.PageSettings.PrinterResolution.ToString());
			Put(prefix + ".graphics", DescribeGraphics(g, dispose: false));
			Get(prefix + ".measure.M72", () =>
			{
				using Font font = new("Arial", 72);
				return F(g.MeasureString("M", font));
			});
			Get(prefix + ".hdc", () =>
			{
				IntPtr hdc = g.GetHdc();
				try
				{
					return $"{hdc != IntPtr.Zero} dpi={GetDeviceCaps(hdc, 88)}";
				}
				finally
				{
					g.ReleaseHdc(hdc);
				}
			});

			// A reference drawing: a black frame on the margins, a red 2 x 1 inch box 1.5 inches from the origin.
			using Pen pen = new(Color.Black, 2);
			g.DrawRectangle(pen, e.MarginBounds);
			g.FillRectangle(Brushes.Red, 150, 150, 200, 100);
		};

		try
		{
			document.Print();
			Put(prefix + ".outcome", "returned");
		}
		catch (Exception ex)
		{
			Put(prefix + ".outcome", "threw " + Describe(ex));
		}

		if (toFile)
		{
			Put(prefix + ".file", DescribePdf(file));
		}

		if (controller is PreviewPrintController preview && preview.GetPreviewPageInfo() is { Length: > 0 } pages)
		{
			Put(prefix + ".previewImage", DescribeImage(pages[0].Image) + " physical=" + F(pages[0].PhysicalSize));
		}
	}

	// ---- e) The preview page image ----

	private static void PreviewImage()
	{
		foreach (string printer in new[] { PdfPrinter, "(default)" })
		{
			string key = printer == PdfPrinter ? "pdf" : "default";
			using PrintDocument document = new();
			if (printer == PdfPrinter)
			{
				document.PrinterSettings.PrinterName = PdfPrinter;
			}

			document.PrintPage += (_, e) => e.Graphics!.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			PreviewPrintController preview = new();
			document.PrintController = preview;
			try
			{
				document.Print();
			}
			catch (Exception ex)
			{
				Put(key, "threw " + Describe(ex));
				continue;
			}

			PreviewPageInfo info = preview.GetPreviewPageInfo()[0];
			Image image = info.Image;
			Put(key + ".image", DescribeImage(image));
			Put(key + ".physicalSize", F(info.PhysicalSize));
			if (image is Metafile metafile)
			{
				Get(key + ".header", () =>
				{
					MetafileHeader h = metafile.GetMetafileHeader();
					return $"type={h.Type} bounds={F(h.Bounds)} dpi={F(h.DpiX)}x{F(h.DpiY)} emfPlus={h.IsEmfPlus()} emfPlusHeaderSize={h.EmfPlusHeaderSize} logicalDpi={h.LogicalDpiX}x{h.LogicalDpiY} version={h.Version:X}";
				});
			}

			Get(key + ".rendered", () =>
			{
				// At 50 dpi: the red box spans 1 to 3 inches by 1 to 2 inches from the page corner.
				using Bitmap bitmap = new(info.PhysicalSize.Width / 2, info.PhysicalSize.Height / 2);
				using (Graphics g = Graphics.FromImage(bitmap))
				{
					g.Clear(Color.White);
					g.DrawImage(image, 0, 0, bitmap.Width, bitmap.Height);
				}

				float px = 50F, py = 50F;
				Rectangle box = Bounds(bitmap, Color.Red);
				return $"scale={F(px)}x{F(py)} redBox={F(box)} redBoxInches=({F(box.X / px)},{F(box.Y / py)},{F(box.Width / px)},{F(box.Height / py)})";
			});
		}
	}

	// ---- f) GDI drawing on the device context of a preview page (TextRenderer and GDI calls in PrintPage) ----

	private static void PreviewHdc()
	{
		using PrintDocument document = new();
		document.PrinterSettings.PrinterName = PdfPrinter;
		PreviewPrintController preview = new();
		document.PrintController = preview;
		document.PrintPage += (_, e) =>
		{
			Graphics g = e.Graphics!;
			g.FillRectangle(Brushes.Red, 100, 300, 200, 100);
			IntPtr hdc = g.GetHdc();
			try
			{
				Put("hdc.dpi", $"{GetDeviceCaps(hdc, 88)}x{GetDeviceCaps(hdc, 90)}");
				Put("hdc.patblt", PatBlt(hdc, 100, 100, 200, 100, 0x00000042));
				Put("hdc.textout", TextOutW(hdc, 100, 250, "GDI text", 8));
			}
			finally
			{
				g.ReleaseHdc(hdc);
			}

			// The graphics draws again after the device context is released.
			g.FillRectangle(Brushes.Blue, 400, 300, 100, 100);
		};
		try
		{
			document.Print();
			Put("outcome", "returned");
		}
		catch (Exception ex)
		{
			Put("outcome", "threw " + Describe(ex));
			return;
		}

		PreviewPageInfo info = preview.GetPreviewPageInfo()[0];
		Get("rendered", () =>
		{
			using Bitmap bitmap = new(info.PhysicalSize.Width / 2, info.PhysicalSize.Height / 2);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.White);
				g.DrawImage(info.Image, 0, 0, bitmap.Width, bitmap.Height);
			}

			Rectangle black = Bounds(bitmap, Color.Black), red = Bounds(bitmap, Color.Red), blue = Bounds(bitmap, Color.Blue);
			return $"blackInches=({F(black.X / 50F)},{F(black.Y / 50F)},{F(black.Width / 50F)},{F(black.Height / 50F)}) red={F(red)} blue={F(blue)}";
		});
	}

	[DllImport("gdi32.dll")]
	private static extern int GetDeviceCaps(IntPtr hdc, int index);

	[DllImport("gdi32.dll")]
	private static extern bool PatBlt(IntPtr hdc, int x, int y, int width, int height, int rop);

	[DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
	private static extern bool TextOutW(IntPtr hdc, int x, int y, string text, int length);

	// ---- Printing a two-page document to "Microsoft Print to PDF" ----

	private static void PrintToFile()
	{
		foreach (bool landscape in new[] { false, true })
		{
			string key = landscape ? "landscape" : "portrait";
			string file = Path.Combine(outDir, $"tofile-{key}.pdf");
			File.Delete(file);
			using PrintDocument document = TwoPages(file);
			document.DefaultPageSettings.Landscape = landscape;
			try
			{
				document.Print();
				Put(key + ".outcome", "returned");
			}
			catch (Exception ex)
			{
				Put(key + ".outcome", "threw " + Describe(ex));
			}

			Put(key + ".file", DescribePdf(file));
		}
	}

	// ---- A page with a logo that has an alpha channel (a PNG), on white paper and over a fill ----

	private static void LogoPages()
	{
		foreach (bool overFill in new[] { false, true })
		{
			string key = overFill ? "overFill" : "onPaper";
			string file = Path.Combine(outDir, $"logo-{key}.pdf");
			File.Delete(file);
			using Bitmap logo = new(120, 80, PixelFormat.Format32bppArgb);
			using (Graphics lg = Graphics.FromImage(logo))
			{
				lg.SmoothingMode = SmoothingMode.AntiAlias;
				using SolidBrush teal = new(Color.FromArgb(200, Color.Teal));
				lg.FillEllipse(teal, 10, 6, 100, 68);
				lg.FillRectangle(Brushes.Orange, 50, 30, 20, 20);
			}

			using PrintDocument document = new() { DocumentName = "SDM logo" };
			document.PrinterSettings.PrinterName = PdfPrinter;
			document.PrinterSettings.PrintToFile = true;
			document.PrinterSettings.PrintFileName = file;
			document.PrintController = new StandardPrintController();
			document.PrintPage += (_, e) =>
			{
				Graphics g = e.Graphics!;
				if (overFill)
				{
					g.FillRectangle(Brushes.Yellow, 140, 140, 300, 200);
				}

				g.DrawImage(logo, new Rectangle(150, 150, 240, 160));
				using Font font = new("Arial", 18);
				g.DrawString("Logo page", font, Brushes.Black, 150, 350);
			};
			try
			{
				document.Print();
				Put(key + ".outcome", "returned");
			}
			catch (Exception ex)
			{
				Put(key + ".outcome", "threw " + Describe(ex));
			}

			string description = DescribePdf(file);
			Put(key + ".file", description);
#if SDM
			long length = new FileInfo(file).Length;
			Check(overFill ? length > 20_000 : length < 60_000, $"logo {key}: {(overFill ? "a raster page" : "a vector page")}: {description}");
#endif
		}
	}

	private static void EmptyFileName()
	{
		// Last: with no file name the PDF printer may wait for a save dialog that never comes.
		Get("outcome", () =>
		{
			PrintDocument document = TwoPages(string.Empty);
			Task print = Task.Run(document.Print);
			return print.Wait(TimeSpan.FromSeconds(20))
				? (print.Exception is { } ex ? "threw " + Describe(ex.InnerException!) : "returned")
				: "still running after 20 s (a save dialog?)";
		});
	}

	private static PrintDocument TwoPages(string file)
	{
		PrintDocument document = new() { DocumentName = "SDM two pages" };
		document.PrinterSettings.PrinterName = PdfPrinter;
		document.PrinterSettings.PrintToFile = true;
		document.PrinterSettings.PrintFileName = file;
		document.PrintController = new StandardPrintController();
		int page = 0;
		document.PrintPage += (_, e) =>
		{
			page++;
			Graphics g = e.Graphics!;
			g.FillRectangle(page == 1 ? Brushes.Red : Brushes.Blue, 150, 150, 200, 100);
			using Font font = new("Arial", 24);
			g.DrawString("Page " + page, font, Brushes.Black, e.MarginBounds.Location);
			e.HasMorePages = page < 2;
		};
		return document;
	}

#if SDM
	// ---- SDM: the checks of the native Windows backend ----

	private static void NativeChecks()
	{
		Check(OperatingSystem.IsWindows(), "not Windows");
		Check(PrintingBackend.Current is not null, "no default backend on Windows");
		Check(PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter), PdfPrinter + " is not listed");
		string file = Path.Combine(outDir, "native-two-pages.pdf");
		File.Delete(file);
		using PrintDocument document = TwoPages(file);
		document.Print();
		string description = DescribePdf(file);
		Put("twoPages", description);
		Check(description.Contains("pages=2", StringComparison.Ordinal), "two-page PDF: " + description);
		Check(Regex.IsMatch(description, @"mediaBox=0(\.0*)? 0(\.0*)? 612(\.0*)? 792(\.0*)?$"), "Letter page size: " + description);
		Check(new FileInfo(file).Length < 150_000, "vector pages (a small PDF): " + description);

		file = Path.Combine(outDir, "native-a4-landscape.pdf");
		File.Delete(file);
		using PrintDocument a4 = TwoPages(file);
		a4.DefaultPageSettings.PaperSize = a4.PrinterSettings.PaperSizes.Cast<PaperSize>().First(z => z.Kind == PaperKind.A4);
		a4.DefaultPageSettings.Landscape = true;
		a4.Print();
		description = DescribePdf(file);
		Put("a4Landscape", description);
		Check(description.Contains("pages=2", StringComparison.Ordinal), "A4 landscape: " + description);
		Check(Regex.IsMatch(description, @"mediaBox=0(\.0*)? 0(\.0*)? 84[12](\.\d+)? 59[45](\.\d+)?$"), "A4 landscape page size: " + description);

		// A page with transparency is rasterized (the raster fallback of the vector pages), the next one is vectors.
		file = Path.Combine(outDir, "native-translucent.pdf");
		File.Delete(file);
		using (PrintDocument translucent = TwoPages(file))
		{
			bool first = true;
			translucent.PrintPage += (_, e) =>
			{
				if (first)
				{
					using SolidBrush brush = new(Color.FromArgb(128, Color.Green));
					e.Graphics!.FillEllipse(brush, 200, 200, 300, 200);
				}

				first = false;
			};
			translucent.Print();
		}

		description = DescribePdf(file);
		Put("translucent", description);
		Check(description.Contains("pages=2", StringComparison.Ordinal) && new FileInfo(file).Length > 20_000, "a translucent page is a raster page: " + description);

		// The preview records against the printer, as GDI+: the page image at the printer resolution, a graphics of
		// 600 dpi, and a device context that GDI can draw on.
		using PrintDocument previewed = new();
		previewed.PrinterSettings.PrinterName = PdfPrinter;
		PreviewPrintController preview = new();
		previewed.PrintController = preview;
		float graphicsDpi = 0;
		bool hdc = false;
		previewed.PrintPage += (_, e) =>
		{
			graphicsDpi = e.Graphics!.DpiX;
			IntPtr h = e.Graphics.GetHdc();
			hdc = h != IntPtr.Zero && PatBlt(h, 10, 10, 50, 50, 0x00000042);
			e.Graphics.ReleaseHdc(h);
		};
		previewed.Print();
		Image page = preview.GetPreviewPageInfo()[0].Image;
		Put("preview", $"{DescribeImage(page)} graphicsDpi={F(graphicsDpi)} hdc={hdc}");
		Check(page.Width == 5099 && page.Height == 6610, "preview page size (GDI+ 5099 x 6610): " + DescribeImage(page));
		Check(Math.Abs(page.HorizontalResolution - 599.722F) < 0.01F && Math.Abs(page.VerticalResolution - 600.86F) < 0.01F, "preview page resolution (GDI+ 599.722 x 600.86): " + DescribeImage(page));
		Check(graphicsDpi == 600F, "preview graphics resolution (GDI+ 600): " + graphicsDpi);
		Check(hdc, "GDI drawing on the device context of a preview page");
	}

	// ---- SDM: the GDI records of EmfOnly and EmfPlusDual recordings, played by GDI ----

	private static void EmfGdiInterop()
	{
		foreach (EmfType type in new[] { EmfType.EmfOnly, EmfType.EmfPlusDual })
		{
			string key = type.ToString();
			const int Width = 400, Height = 300;
			string file = Path.Combine(outDir, $"sdm-{key}.emf");
			using (FileStream stream = File.Create(file))
			{
				using Metafile metafile = new(stream, IntPtr.Zero, new Rectangle(0, 0, Width, Height), MetafileFrameUnit.Pixel, type);
				using Graphics g = Graphics.FromImage(metafile);
				DrawInterop(g);
			}

			byte[] bytes = File.ReadAllBytes(file);
			Put(key + ".bytes", bytes.Length);
			using Bitmap gdi = PlayWithGdi(bytes, Width, Height);
			using Bitmap sdm = new(Width, Height);
			using (Graphics g = Graphics.FromImage(sdm))
			using (Metafile loaded = new(file))
			{
				g.Clear(Color.White);
				g.DrawImage(loaded, 0, 0, Width, Height);
			}

			gdi.Save(Path.Combine(outDir, $"sdm-{key}-gdi.png"), ImageFormat.Png);
			sdm.Save(Path.Combine(outDir, $"sdm-{key}-sdm.png"), ImageFormat.Png);
			int different = 0;
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					Color a = gdi.GetPixel(x, y), b = sdm.GetPixel(x, y);
					if (Math.Abs(a.R - b.R) > 48 || Math.Abs(a.G - b.G) > 48 || Math.Abs(a.B - b.B) > 48)
					{
						different++;
					}
				}
			}

			Rectangle red = Bounds(gdi, Color.Red);
			Put(key + ".gdiVsSdm", $"different={different} of {Width * Height} red={F(red)}");
			Check(Math.Abs(red.X - 20) <= 1 && Math.Abs(red.Y - 20) <= 1 && Math.Abs(red.Width - 120) <= 2 && Math.Abs(red.Height - 60) <= 2, $"{key}: the red rectangle played by GDI is at 20,20,120,60: {F(red)}");
			Check(different < Width * Height / 20, $"{key}: GDI plays SDM's EMF like SDM ({different} pixels differ)");
		}
	}

	private static void DrawInterop(Graphics g)
	{
		g.FillRectangle(Brushes.Red, 20, 20, 120, 60);
		using (Pen pen = new(Color.Navy, 5) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round })
		{
			g.DrawEllipse(pen, 160, 20, 200, 120);
		}

		using (HatchBrush hatch = new(HatchStyle.Cross, Color.DarkGreen, Color.White))
		{
			g.FillPie(hatch, 20, 100, 160, 160, 30, 270);
		}

		using (LinearGradientBrush gradient = new(new Point(200, 160), new Point(380, 160), Color.Gold, Color.Purple))
		{
			g.FillRectangle(gradient, 200, 160, 180, 60);
		}

		using Font font = new("Arial", 20);
		g.DrawString("GDI text", font, Brushes.Black, 200, 230);
		g.RotateTransform(10);
		g.DrawLine(Pens.Black, 20, 280, 380, 280);
	}

	private static Bitmap PlayWithGdi(byte[] emf, int width, int height)
	{
		IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
		BITMAPINFOHEADER info = new() { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
		IntPtr dib = CreateDIBSection(dc, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);
		IntPtr old = SelectObject(dc, dib);
		try
		{
			PatBlt(dc, 0, 0, width, height, 0x00FF0062); // WHITENESS
			IntPtr hemf = SetEnhMetaFileBits((uint)emf.Length, emf);
			RECT rect = new() { Right = width, Bottom = height };
			Put("playEnhMetaFile", PlayEnhMetaFile(dc, hemf, ref rect));
			DeleteEnhMetaFile(hemf);
			GdiFlush();
			Bitmap result = new(width, height, PixelFormat.Format32bppArgb);
			BitmapData data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			int[] row = new int[width];
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(bits + (y * width * 4), row, 0, width);
				for (int x = 0; x < width; x++)
				{
					row[x] |= unchecked((int)0xFF000000);
				}

				Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), width);
			}

			result.UnlockBits(data);
			return result;
		}
		finally
		{
			SelectObject(dc, old);
			DeleteObject(dib);
			DeleteDC(dc);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BITMAPINFOHEADER
	{
		public int Size;
		public int Width;
		public int Height;
		public short Planes;
		public short BitCount;
		public int Compression;
		public int SizeImage;
		public int XPelsPerMeter;
		public int YPelsPerMeter;
		public int ClrUsed;
		public int ClrImportant;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);

	[DllImport("gdi32.dll")]
	private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(IntPtr obj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(IntPtr hdc);

	[DllImport("gdi32.dll")]
	private static extern IntPtr SetEnhMetaFileBits(uint size, byte[] data);

	[DllImport("gdi32.dll")]
	private static extern bool PlayEnhMetaFile(IntPtr hdc, IntPtr hemf, ref RECT rect);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteEnhMetaFile(IntPtr hemf);

	[DllImport("gdi32.dll")]
	private static extern bool GdiFlush();

	private static void Check(bool condition, string message)
	{
		if (!condition)
		{
			Failures.Add(message);
		}
	}
#endif

	// ---- Helpers ----

	private static void DescribePrinter(string key, PrinterSettings s, bool listAll)
	{
		Get(key + ".name", () => Quote(s.PrinterName));
		Get(key + ".isValid", () => s.IsValid);
		Get(key + ".isDefault", () => s.IsDefaultPrinter);
		Get(key + ".isPlotter", () => s.IsPlotter);
		Get(key + ".canDuplex", () => s.CanDuplex);
		Get(key + ".supportsColor", () => s.SupportsColor);
		Get(key + ".copies", () => s.Copies);
		Get(key + ".collate", () => s.Collate);
		Get(key + ".duplex", () => s.Duplex);
		Get(key + ".landscapeAngle", () => s.LandscapeAngle);
		Get(key + ".maximumCopies", () => s.MaximumCopies);
		Get(key + ".fromToMinMax", () => $"{s.FromPage},{s.ToPage},{s.MinimumPage},{s.MaximumPage}");
		Get(key + ".printRange", () => s.PrintRange);
		Get(key + ".toString", () => s.ToString());
		Get(key + ".paperSizes.count", () => s.PaperSizes.Count);
		Get(key + ".paperSources.count", () => s.PaperSources.Count);
		Get(key + ".printerResolutions.count", () => s.PrinterResolutions.Count);
		if (listAll)
		{
			Get(key + ".paperSizes", () => string.Join(" | ", s.PaperSizes.Cast<PaperSize>().Select(p => $"{p.Kind}/{p.RawKind}/{p.PaperName}/{p.Width}x{p.Height}")));
			Get(key + ".paperSources", () => string.Join(" | ", s.PaperSources.Cast<PaperSource>().Select(p => $"{p.Kind}/{p.RawKind}/{p.SourceName}")));
			Get(key + ".printerResolutions", () => string.Join(" | ", s.PrinterResolutions.Cast<PrinterResolution>().Select(p => p.ToString())));
		}
	}

	private static string DescribeGraphics(Graphics g, bool dispose = true)
	{
		try
		{
			float[] m = g.Transform.Elements;
			return $"unit={g.PageUnit} scale={F(g.PageScale)} dpi={F(g.DpiX)}x{F(g.DpiY)} transform=[{string.Join(",", m.Select(x => F(x)))}] visibleClip={F(g.VisibleClipBounds)} clip={F(g.ClipBounds)} smoothing={g.SmoothingMode} text={g.TextRenderingHint} pixelOffset={g.PixelOffsetMode} interpolation={g.InterpolationMode} compositing={g.CompositingMode}/{g.CompositingQuality} renderingOrigin={g.RenderingOrigin.X},{g.RenderingOrigin.Y}";
		}
		finally
		{
			if (dispose)
			{
				g.Dispose();
			}
		}
	}

	private static string DescribeImage(Image image)
		=> $"type={image.GetType().Name} size={image.Width}x{image.Height} dpi={F(image.HorizontalResolution)}x{F(image.VerticalResolution)} physical={F(image.PhysicalDimension)} format={image.PixelFormat} raw={RawFormatName(image.RawFormat)}";

	private static string RawFormatName(ImageFormat format)
		=> format.Guid == ImageFormat.Emf.Guid ? "Emf" : format.Guid == ImageFormat.MemoryBmp.Guid ? "MemoryBmp" : format.Guid == ImageFormat.Wmf.Guid ? "Wmf" : format.Guid == ImageFormat.Png.Guid ? "Png" : format.Guid.ToString();

	private static string DescribePdf(string file)
	{
		// The spooler writes the file after EndDoc: wait for it to appear and stop growing.
		long last = -1;
		for (int i = 0; i < 120; i++)
		{
			long length = File.Exists(file) ? new FileInfo(file).Length : -1;
			if (length > 0 && length == last && IsComplete(file))
			{
				break;
			}

			last = length;
			Thread.Sleep(250);
		}

		if (!File.Exists(file))
		{
			return "missing";
		}

		string text;
		try
		{
			text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
		}
		catch (IOException ex)
		{
			return "unreadable: " + ex.Message;
		}

		int pages = Regex.Matches(text, @"/Type\s*/Page(?![s\w])").Count;
		string[] boxes = Regex.Matches(text, @"/MediaBox\s*\[\s*([^\]]*)\]").Select(m => Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ")).Distinct().ToArray();
		string version = text.Length > 8 ? text[..8] : text;
		return $"bytes={text.Length} version={version.Trim()} pages={pages} mediaBox={string.Join(";", boxes)}";
	}

	private static bool IsComplete(string file)
	{
		try
		{
			using FileStream s = new(file, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (s.Length < 6)
			{
				return false;
			}

			s.Seek(-Math.Min(64, s.Length), SeekOrigin.End);
			byte[] tail = new byte[64];
			int n = s.Read(tail, 0, tail.Length);
			return Encoding.ASCII.GetString(tail, 0, n).Contains("%%EOF", StringComparison.Ordinal);
		}
		catch (IOException)
		{
			return false;
		}
	}

	private static Rectangle Bounds(Bitmap bitmap, Color color)
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				if (Math.Abs(c.R - color.R) < 40 && Math.Abs(c.G - color.G) < 40 && Math.Abs(c.B - color.B) < 40)
				{
					minX = Math.Min(minX, x);
					minY = Math.Min(minY, y);
					maxX = Math.Max(maxX, x);
					maxY = Math.Max(maxY, y);
				}
			}
		}

		return maxX < 0 ? Rectangle.Empty : new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
	}

	private static void Section(string name, Action action)
	{
		string saved = currentSection;
		currentSection = name;
		try
		{
			action();
		}
		catch (Exception ex)
		{
			Put("section.threw", Describe(ex));
		}
		finally
		{
			currentSection = saved;
		}
	}

	private static string currentSection = string.Empty;

	private static void Put(string key, object? value)
	{
		string line = $"{currentSection}.{key} = {Format(value)}";
		Lines.Add(line);
		Console.WriteLine(line);
		File.AppendAllLines(Path.Combine(outDir, "probe.txt"), [line]);
	}

	private static void Get(string key, Func<object?> value)
	{
		object? result;
		try
		{
			result = value();
		}
		catch (Exception ex)
		{
			result = "threw " + Describe(ex);
		}

		Put(key, result);
	}

	private static string Format(object? value) => value switch
	{
		null => "null",
		bool b => b ? "true" : "false",
		float f => F(f),
		_ => value.ToString() ?? "null",
	};

	private static string Describe(Exception ex)
	{
		string type = ex.GetType().FullName ?? ex.GetType().Name;
		string message = ex.Message.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
		return ex.InnerException is null ? $"{type}: {message}" : $"{type}: {message} (inner {Describe(ex.InnerException)})";
	}

	private static string Quote(string s) => "\"" + s + "\"";

	private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	private static string F(RectangleF r) => $"{F(r.X)},{F(r.Y)},{F(r.Width)},{F(r.Height)}";

	private static string F(Rectangle r) => $"{r.X},{r.Y},{r.Width},{r.Height}";

	private static string F(SizeF s) => $"{F(s.Width)}x{F(s.Height)}";

	private static string F(Size s) => $"{s.Width}x{s.Height}";

	[DllImport("kernel32.dll")]
	private static extern IntPtr GlobalFree(IntPtr handle);

	private sealed class ProbeException(string where) : Exception("probe " + where);

	private sealed class BareController : PrintController
	{
	}

	/// <summary>A controller that logs the calls and delegates to another one.</summary>
	private sealed class LogController(PrintController inner, List<string> log, Func<object?, string> id, string scenario) : PrintController
	{
		public PrintController Inner => inner;

		public override bool IsPreview => inner.IsPreview;

		public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
		{
			log.Add($"OnStartPrint(args{id(e)},{e.PrintAction},cancel={e.Cancel})");
			inner.OnStartPrint(document, e);
			if (scenario == "cancel-onstartprint")
			{
				e.Cancel = true;
			}

			if (scenario == "throw-onstartprint")
			{
				throw new ProbeException("onstartprint");
			}
		}

		public override Graphics? OnStartPage(PrintDocument document, PrintPageEventArgs e)
		{
			Graphics? g = inner.OnStartPage(document, e);
			log.Add($"OnStartPage(ps{id(e.PageSettings)},g{id(g)},eg={(e.Graphics is null ? "null" : "set")})");
			if (scenario == "throw-onstartpage")
			{
				throw new ProbeException("onstartpage");
			}

			return g;
		}

		public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
		{
			log.Add($"OnEndPage(g{id(e.Graphics)},more={e.HasMorePages},cancel={e.Cancel})");
			inner.OnEndPage(document, e);
			if (scenario == "throw-onendpage")
			{
				throw new ProbeException("onendpage");
			}
		}

		public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
		{
			log.Add($"OnEndPrint(args{id(e)},cancel={e.Cancel})");
			inner.OnEndPrint(document, e);
			if (scenario == "throw-onendprint")
			{
				throw new ProbeException("onendprint");
			}
		}
	}
}
