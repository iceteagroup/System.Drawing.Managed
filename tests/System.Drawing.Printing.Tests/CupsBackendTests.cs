// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Printing.Tests;

/// <summary>
/// The CUPS backend (Linux and macOS) against a real scheduler with a cups-pdf queue. The tests return early (and
/// pass) when libcups or the queue is missing, unless SDM_CUPS_TEST_QUEUE names the queue: then they are mandatory
/// (the Linux job of the Windows CI repository installs cups and cups-pdf and sets it).
/// </summary>
/// <remarks>
/// Local set-up: <c>apt-get install cups cups-pdf</c>, start <c>cupsd</c>, then
/// <c>lpadmin -p PDF -E -v cups-pdf:/ -P /usr/share/ppd/cups-pdf/CUPS-PDF_opt.ppd</c> and <c>lpadmin -d PDF</c>.
/// cups-pdf writes to <c>$HOME/PDF</c> of the job's user (SDM_CUPS_PDF_DIR overrides it).
/// </remarks>
public class CupsBackendTests(ITestOutputHelper output)
{
	private static readonly string? RequiredQueue = Environment.GetEnvironmentVariable("SDM_CUPS_TEST_QUEUE");

	[Fact]
	public void NativeBackend_IsCupsWhenLibcupsLoads()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		PrintingBackend? backend = PrintingBackend.CreateNative();
		if (backend is null)
		{
			Assert.Null(RequiredQueue);
			output.WriteLine("libcups is not installed: no native backend.");
			return;
		}

		Assert.Equal("CupsPrintingBackend", backend.GetType().Name);

		// The switch of this test project keeps the default backend off.
		Assert.False(AppContext.TryGetSwitch(PrintingBackend.NativeBackendSwitch, out bool enabled) && enabled);
		Assert.Null(PrintingBackend.Current);
	}

	[Fact]
	public void Queue_ListsThePrinterAndItsCapabilities()
	{
		if (GetQueue() is not (string queue, PrintingBackend backend))
		{
			return;
		}

		TestUtil.WithBackend(backend, () =>
		{
			Assert.Contains(queue, PrinterSettings.InstalledPrinters.Cast<string>());
			PrinterSettings settings = new() { PrinterName = queue };
			Assert.True(settings.IsValid);
			Assert.StartsWith("[PrinterSettings " + queue + " ", settings.ToString(), StringComparison.Ordinal);
			PaperSize[] sizes = [.. settings.PaperSizes.Cast<PaperSize>()];
			output.WriteLine(string.Join(" | ", sizes.Select(s => $"{s.Kind}/{s.RawKind}/{s.PaperName}/{s.Width}x{s.Height}")));
			output.WriteLine(string.Join(" | ", settings.PaperSources.Cast<PaperSource>().Select(s => s.ToString())));
			output.WriteLine(string.Join(" | ", settings.PrinterResolutions.Cast<PrinterResolution>().Select(s => s.ToString())));
			output.WriteLine($"color={settings.SupportsColor} duplex={settings.CanDuplex} copies={settings.MaximumCopies} default={settings.DefaultPageSettings}");

			PaperSize letter = Assert.Single(sizes, s => s.Kind == PaperKind.Letter);
			Assert.Equal((850, 1100), (letter.Width, letter.Height));
			PaperSize a4 = Assert.Single(sizes, s => s.Kind == PaperKind.A4);
			Assert.Equal((827, 1169), (a4.Width, a4.Height));
			Assert.Equal(PrinterResolutionKind.High, settings.PrinterResolutions[0].Kind);
			Assert.Equal(4, settings.PrinterResolutions.Cast<PrinterResolution>().Count(r => r.Kind != PrinterResolutionKind.Custom));

			// The printable area is inside the page, in portrait whatever the orientation (System.Drawing.Common).
			PageSettings page = new(settings) { PaperSize = a4 };
			RectangleF area = page.PrintableArea;
			output.WriteLine($"A4 printable area {area}");
			Assert.InRange(area.X, 0F, 100F);
			Assert.InRange(area.Right, 700F, 827.5F);
			Assert.InRange(area.Bottom, 1000F, 1169.5F);
			page.Landscape = true;
			Assert.Equal(area, page.PrintableArea);
		});
	}

	[Fact]
	public void PrintToFile_WritesThePdfOfTheJob()
	{
		if (GetQueue() is not (string queue, PrintingBackend backend))
		{
			return;
		}

		string file = Path.Combine(Path.GetTempPath(), $"sdm-cups-{Guid.NewGuid():N}.pdf");
		try
		{
			TestUtil.WithBackend(backend, () =>
			{
				using PrintDocument document = TestUtil.CreateDocument(2);
				document.PrinterSettings.PrinterName = queue;
				document.PrinterSettings.PrintToFile = true;
				document.PrinterSettings.PrintFileName = file;
				document.DefaultPageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = 100, Y = 100 };
				document.Print();
			});

			PdfReader pdf = new(File.ReadAllBytes(file));
			Assert.Equal(2, pdf.Pages.Count);
			Assert.All(pdf.Pages, p => Assert.Equal((612D, 792D), (p.Width, p.Height)));
			Assert.Equal((850, 1100), (pdf.Pages[0].ImageWidth, pdf.Pages[0].ImageHeight));

			// The red rectangle at the 1-inch margins, moved by the hard margins of the page (origin at the printable
			// area, as on a printer).
			RectangleF area = WithArea(backend, queue);
			byte[] rgb = pdf.Pages[0].DecodeSamples();
			int x = (int)Math.Round((100 + area.X) + 5), y = (int)Math.Round((100 + area.Y) + 5);
			int i = ((y * 850) + x) * 3;
			Assert.Equal((255, 0, 0), (rgb[i], rgb[i + 1], rgb[i + 2]));
		}
		finally
		{
			File.Delete(file);
		}
	}

	[Fact]
	public void Print_SendsOnePdfJob_ToTheQueue()
	{
		if (GetQueue() is not (string queue, PrintingBackend backend))
		{
			return;
		}

		string directory = Environment.GetEnvironmentVariable("SDM_CUPS_PDF_DIR")
			?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "PDF");
		DateTime start = DateTime.UtcNow.AddSeconds(-1);
		string title = "sdm-cups-" + Guid.NewGuid().ToString("N")[..8];
		TestUtil.WithBackend(backend, () =>
		{
			using PrintDocument document = TestUtil.CreateDocument(2);
			document.DocumentName = title;
			document.PrinterSettings.PrinterName = queue;
			document.PrinterSettings.Copies = 1;
			document.DefaultPageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = 150, Y = 150 };
			document.Print();
		});

		// cups-pdf writes the job to a file named after the title.
		string? found = null;
		Stopwatch wait = Stopwatch.StartNew();
		while (found is null && wait.Elapsed < TimeSpan.FromSeconds(60))
		{
			if (Directory.Exists(directory))
			{
				found = Directory.GetFiles(directory, "*.pdf")
					.Where(f => File.GetLastWriteTimeUtc(f) >= start && Path.GetFileName(f).Contains(title, StringComparison.Ordinal))
					.FirstOrDefault();
			}

			if (found is null)
			{
				Thread.Sleep(250);
			}
		}

		Assert.True(found is not null, $"no output of job '{title}' in {directory}");
		byte[] data = WaitComplete(found!);
		string text = Encoding.Latin1.GetString(data);
		output.WriteLine($"{found}: {data.Length} bytes");
		Assert.Equal(2, Regex.Matches(text, @"/Type\s*/Page(?![s\w])").Count);
		Match box = Regex.Match(text, @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)");
		Assert.True(box.Success, "no media box");
		Assert.InRange(double.Parse(box.Groups[1].Value, Globalization.CultureInfo.InvariantCulture), 610, 614);
		Assert.InRange(double.Parse(box.Groups[2].Value, Globalization.CultureInfo.InvariantCulture), 790, 794);

		// Spot-check the pixels when poppler is installed: the red rectangle of page 1.
		string? pdftoppm = new[] { "/usr/bin/pdftoppm", "/usr/local/bin/pdftoppm", "/opt/homebrew/bin/pdftoppm" }.FirstOrDefault(File.Exists);
		if (pdftoppm is not null)
		{
			string prefix = Path.Combine(Path.GetTempPath(), title);
			using (Process? render = Process.Start(new ProcessStartInfo(pdftoppm, ["-r", "50", "-f", "1", "-l", "1", "-png", found!, prefix]) { UseShellExecute = false }))
			{
				render!.WaitForExit(60000);
			}

			string png = Directory.GetFiles(Path.GetTempPath(), title + "*.png").Single();
			try
			{
				using Bitmap page = new(png);
				Assert.Equal((425, 550), (page.Width, page.Height));
				RectangleF area = WithArea(backend, queue);
				Color red = page.GetPixel((int)((100 + area.X + 50) / 2), (int)((100 + area.Y + 25) / 2));
				Assert.True(red.R > 200 && red.G < 60 && red.B < 60, $"pixel {red}");
			}
			finally
			{
				File.Delete(png);
			}
		}
	}

	private static RectangleF WithArea(PrintingBackend backend, string queue)
	{
		RectangleF area = default;
		TestUtil.WithBackend(backend, () => area = new PageSettings(new PrinterSettings { PrinterName = queue }).PrintableArea);
		return area;
	}

	private static byte[] WaitComplete(string file)
	{
		for (int i = 0; i < 120; i++)
		{
			try
			{
				byte[] data = File.ReadAllBytes(file);
				if (Encoding.Latin1.GetString(data, Math.Max(0, data.Length - 64), Math.Min(64, data.Length)).Contains("%%EOF", StringComparison.Ordinal))
				{
					return data;
				}
			}
			catch (IOException)
			{
			}

			Thread.Sleep(250);
		}

		return File.ReadAllBytes(file);
	}

	/// <summary>Returns the test queue and the CUPS backend, or <see langword="null"/> to skip.</summary>
	/// <returns>The queue and backend.</returns>
	private (string Queue, PrintingBackend Backend)? GetQueue()
	{
		if (OperatingSystem.IsWindows())
		{
			return null;
		}

		PrintingBackend? backend = PrintingBackend.CreateNative();
		string queue = RequiredQueue ?? "PDF";
		if (backend is null || !backend.GetInstalledPrinters().Contains(queue))
		{
			Assert.True(RequiredQueue is null, $"SDM_CUPS_TEST_QUEUE={RequiredQueue} but CUPS has no such queue");
			output.WriteLine($"No CUPS queue '{queue}': skipped.");
			return null;
		}

		return (queue, backend);
	}
}
