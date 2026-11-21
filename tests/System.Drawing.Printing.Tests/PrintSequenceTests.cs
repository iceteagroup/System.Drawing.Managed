// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>
/// A print controller defined outside System.Drawing.Managed, using only the public surface of
/// System.Drawing.Common's PrintController: it logs the calls and gives each page a bitmap graphics.
/// </summary>
public sealed class LoggingController : PrintController
{
	private Bitmap? bitmap;

	public LoggingController(List<string> log, bool preview = false)
	{
		this.Log = log;
		this.Preview = preview;
	}

	public List<string> Log { get; }

	public bool Preview { get; }

	public List<Rectangle> PageBounds { get; } = [];

	public List<int> PageColors { get; } = [];

	public override bool IsPreview => this.Preview;

	public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
	{
		this.Log.Add("OnStartPrint:" + e.PrintAction);
		base.OnStartPrint(document, e);
	}

	public override Graphics? OnStartPage(PrintDocument document, PrintPageEventArgs e)
	{
		this.Log.Add("OnStartPage");
		Assert.Null(e.Graphics);
		this.PageBounds.Add(e.PageBounds);
		this.bitmap = PrintPageGraphics.CreatePageBitmap(e.PageSettings, 50);
		return PrintPageGraphics.FromImage(this.bitmap, document, e, false);
	}

	public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
	{
		this.Log.Add("OnEndPage");
		e.Graphics!.Dispose();
		this.PageColors.Add(this.bitmap!.GetPixel(this.bitmap.Width / 2, this.bitmap.Height / 2).ToArgb());
		this.bitmap.Dispose();
	}

	public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
	{
		this.Log.Add("OnEndPrint:" + e.Cancel);
		base.OnEndPrint(document, e);
	}
}

/// <summary>The print sequence of <see cref="PrintDocument.Print"/>, driven through a controller of this assembly.</summary>
public class PrintSequenceTests
{
	[Fact]
	public void TestAssembly_IsNotAFriendOfSystemDrawingManaged()
	{
		string me = typeof(PrintSequenceTests).Assembly.GetName().Name!;
		IEnumerable<string> friends = typeof(PrintDocument).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Select(a => a.AssemblyName);
		Assert.DoesNotContain(friends, f => f.StartsWith(me, StringComparison.OrdinalIgnoreCase));
		Assert.Null(typeof(PrintSequenceTests).Assembly.GetName().GetPublicKey() is { Length: > 0 } ? "signed" : null);
	}

	[Fact]
	public void PrintController_HasExactlyThePublicSurfaceOfSystemDrawingCommon()
	{
		// Every virtual member is public (or the protected constructor): a subclass in another assembly can override all.
		const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		MethodInfo[] virtuals = typeof(PrintController).GetMethods(All).Where(m => m.IsVirtual).ToArray();
		Assert.All(virtuals, m => Assert.True(m.IsPublic, m.Name));
		Assert.Equal(
			new[] { "OnEndPage", "OnEndPrint", "OnStartPage", "OnStartPrint", "get_IsPreview" },
			virtuals.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal));
		Assert.DoesNotContain(typeof(PrintController).GetMethods(All), m => m.IsAbstract);
		ConstructorInfo constructor = Assert.Single(typeof(PrintController).GetConstructors(All));
		Assert.True(constructor.IsFamily);
	}

	// The sequences below are those of System.Drawing.Common 8.0 on Windows, measured with a logging controller
	// (tests/System.Drawing.Printing.Windows, "sequence" section): BeginPrint comes before OnStartPrint; one
	// QueryPageSettingsEventArgs (PrintAction PrintToFile, the default) serves every page; EndPrint does not see the
	// cancel of a page, OnEndPrint does; a PrintPage handler that throws skips OnEndPage.

	[Fact]
	public void Print_RunsTheSequenceOfSystemDrawingCommon()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		int pages = 0;
		document.BeginPrint += (_, e) => log.Add("BeginPrint:" + e.PrintAction);
		document.QueryPageSettings += (_, e) => log.Add("QueryPageSettings:" + e.PrintAction);
		document.PrintPage += (_, e) =>
		{
			Assert.NotNull(e.Graphics);
			log.Add("PrintPage");
			e.HasMorePages = ++pages < 3;
		};
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();

		string[] page = ["QueryPageSettings:PrintToFile", "OnStartPage", "PrintPage", "OnEndPage"];
		Assert.Equal(
			["BeginPrint:PrintToPrinter", "OnStartPrint:PrintToPrinter", .. page, .. page, .. page, "EndPrint:False", "OnEndPrint:False"],
			log);
	}

	[Fact]
	public void PrintAction_FollowsThePreviewFlagAndPrintToFile()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log, preview: true);
		document.PrinterSettings.PrintToFile = true;
		document.Print();
		Assert.Equal("OnStartPrint:PrintToPreview", log[0]);

		log.Clear();
		document.PrintController = new LoggingController(log);
		document.Print();
		Assert.Equal("OnStartPrint:PrintToFile", log[0]);
	}

	[Fact]
	public void CancelInPrintPage_StopsThePrint_OnlyOnEndPrintSeesTheCancel()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		int pages = 0;
		document.PrintPage += (_, e) =>
		{
			e.HasMorePages = true;
			e.Cancel = ++pages == 2;
		};
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();
		Assert.Equal(2, pages);
		Assert.Equal(["OnStartPrint:PrintToPrinter", "OnStartPage", "OnEndPage", "OnStartPage", "OnEndPage", "EndPrint:False", "OnEndPrint:True"], log);
	}

	[Fact]
	public void CancelInBeginPrint_StartsNoController()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		document.BeginPrint += (_, e) => e.Cancel = true;
		document.PrintPage += (_, _) => log.Add("PrintPage");
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();
		Assert.Equal(["EndPrint:True"], log);
	}

	[Fact]
	public void CancelInQueryPageSettings_PrintsNoPage()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		document.QueryPageSettings += (_, e) => e.Cancel = true;
		document.PrintPage += (_, _) => log.Add("PrintPage");
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();
		Assert.Equal(["OnStartPrint:PrintToPrinter", "EndPrint:False", "OnEndPrint:True"], log);
	}

	[Fact]
	public void CancelInOnStartPrint_PrintsNoPage()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new CancelingController(log);
		document.PrintPage += (_, _) => log.Add("PrintPage");
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		document.Print();
		Assert.Equal(["OnStartPrint:PrintToPrinter", "EndPrint:True", "OnEndPrint:True"], log);
	}

	[Fact]
	public void HandlerException_SkipsOnEndPage_EndsThePrintThenPropagates()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		document.PrintPage += (_, _) => throw new InvalidOperationException("boom");
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		Assert.Equal("boom", Assert.Throws<InvalidOperationException>(document.Print).Message);
		Assert.Equal(["OnStartPrint:PrintToPrinter", "OnStartPage", "EndPrint:False", "OnEndPrint:True"], log);
	}

	[Fact]
	public void ExceptionBeforeThePages_EndsNothing()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		document.BeginPrint += (_, _) => throw new InvalidOperationException("begin");
		document.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		Assert.Equal("begin", Assert.Throws<InvalidOperationException>(document.Print).Message);
		Assert.Empty(log);

		using PrintDocument second = new();
		second.PrintController = new ThrowingController(log);
		second.EndPrint += (_, e) => log.Add("EndPrint:" + e.Cancel);
		Assert.Throws<InvalidOperationException>(second.Print);
		Assert.Equal(["OnStartPrint:PrintToPrinter"], log);
	}

	[Fact]
	public void EndPrintException_StillEndsTheController()
	{
		List<string> log = [];
		using PrintDocument document = new();
		document.PrintController = new LoggingController(log);
		document.EndPrint += (_, _) => throw new InvalidOperationException("end");
		Assert.Equal("end", Assert.Throws<InvalidOperationException>(document.Print).Message);
		Assert.Equal(["OnStartPrint:PrintToPrinter", "OnStartPage", "OnEndPage", "OnEndPrint:False"], log);
	}

	[Fact]
	public void QueryPageSettings_OneArgumentsAndOneCopyForThePrint()
	{
		using PrintDocument document = new();
		document.PrintController = new LoggingController([]);
		List<QueryPageSettingsEventArgs> queries = [];
		List<bool> landscape = [];
		int pages = 0;
		document.QueryPageSettings += (_, e) =>
		{
			queries.Add(e);
			landscape.Add(e.PageSettings.Landscape);
			Assert.Equal(PrintAction.PrintToFile, e.PrintAction);
			Assert.NotSame(document.DefaultPageSettings, e.PageSettings);
		};
		document.PrintPage += (_, e) =>
		{
			Assert.Same(queries[^1].PageSettings, e.PageSettings);

			// A change made on a page stays for the next pages, not in the default page settings.
			e.PageSettings.Landscape = true;
			e.HasMorePages = ++pages < 3;
		};
		document.Print();
		Assert.Equal(3, queries.Count);
		Assert.All(queries, q => Assert.Same(queries[0], q));
		Assert.Equal([false, true, true], landscape);
		Assert.False(document.DefaultPageSettings.Landscape);
	}

	[Fact]
	public void BaseController_GivesANullGraphics()
	{
		using PrintDocument document = new();
		document.PrintController = new BareController();
		Graphics? seen = Graphics.FromImage(new Bitmap(1, 1));
		document.PrintPage += (_, e) => seen = e.Graphics;
		document.Print();
		Assert.Null(seen);
	}

	[Fact]
	public void QueryPageSettings_ChangesThePageMidDocument_WithAFreshCopyPerPage()
	{
		List<string> log = [];
		using PrintDocument document = new();
		LoggingController controller = new(log);
		document.PrintController = controller;
		int page = 0;
		List<PageSettings> seen = [];
		document.QueryPageSettings += (_, e) =>
		{
			Assert.NotSame(document.DefaultPageSettings, e.PageSettings);

			// The settings of the query stay from page to page: start each page from the defaults.
			e.PageSettings = (PageSettings)document.DefaultPageSettings.Clone();
			if (page == 1)
			{
				e.PageSettings.PaperSize = new PrinterSettings().PaperSizes.Cast<PaperSize>().Single(p => p.Kind == PaperKind.A4);
			}
			else if (page == 2)
			{
				e.PageSettings.Landscape = true;
				e.PageSettings.Margins = new Margins(50, 50, 50, 50);
			}
		};
		document.PrintPage += (_, e) =>
		{
			seen.Add(e.PageSettings);
			if (page == 2)
			{
				Assert.Equal(new Rectangle(50, 50, 1000, 750), e.MarginBounds);
			}
			else
			{
				Assert.Equal(new Rectangle(100, 100, e.PageBounds.Width - 200, e.PageBounds.Height - 200), e.MarginBounds);
			}

			e.Graphics!.FillRectangle(Brushes.Red, e.PageBounds);
			e.HasMorePages = ++page < 4;
		};
		document.Print();

		Assert.Equal(
			[new Rectangle(0, 0, 850, 1100), new Rectangle(0, 0, 827, 1169), new Rectangle(0, 0, 1100, 850), new Rectangle(0, 0, 850, 1100)],
			controller.PageBounds);
		Assert.Equal(4, seen.Distinct().Count());
		Assert.All(controller.PageColors, c => Assert.Equal(Color.Red.ToArgb(), c));
		Assert.Equal(PaperKind.Letter, document.DefaultPageSettings.PaperSize.Kind);
		Assert.False(document.DefaultPageSettings.Landscape);
	}

	[Fact]
	public void PageGraphics_IsInHundredthsOfAnInch_WithTheOriginAtTheCornerOrTheMargins()
	{
		foreach (bool atMargins in new[] { false, true })
		{
			using PrintDocument document = new() { OriginAtMargins = atMargins };
			document.PrintController = new BitmapController(dpi: 200, (g, e) =>
			{
				Assert.Equal(GraphicsUnit.Display, g.PageUnit);
				Assert.Equal(200F, g.DpiX);
				RectangleF visible = g.VisibleClipBounds;
				Assert.Equal(atMargins ? new RectangleF(-100, -100, 850, 1100) : new RectangleF(0, 0, 850, 1100), visible);
				g.FillRectangle(Brushes.Blue, 0, 0, 50, 25);
			});
			Bitmap? page = null;
			((BitmapController)document.PrintController).PageDone = b => page = (Bitmap)b.Clone();
			document.Print();

			// 50 x 25 hundredths at 200 dpi: 100 x 50 pixels, at the corner or at the 1-inch margins (200 pixels).
			int o = atMargins ? 200 : 0;
			Assert.Equal((1700, 2200), (page!.Width, page.Height));
			Assert.Equal(Color.Blue.ToArgb(), page.GetPixel(o, o).ToArgb());
			Assert.Equal(Color.Blue.ToArgb(), page.GetPixel(o + 99, o + 49).ToArgb());
			Assert.Equal(Color.White.ToArgb(), page.GetPixel(o + 100, o + 10).ToArgb());
			Assert.Equal(Color.White.ToArgb(), page.GetPixel(o + 10, o + 50).ToArgb());
			page.Dispose();
		}
	}

	[Fact]
	public void PageGraphics_MeasuresTextInHundredthsOfAnInch()
	{
		SizeF? measured = null;
		using PrintDocument document = new();
		document.PrintController = new BitmapController(dpi: 300, (g, _) =>
		{
			using Font font = new("Arial", 72);
			measured = g.MeasureString("M", font);
		});
		document.Print();

		// A 72-point font is one inch: its line height is a little over 100 hundredths, whatever the resolution.
		Assert.InRange(measured!.Value.Height, 100F, 125F);
	}

	private sealed class BareController : PrintController
	{
	}

	private sealed class CancelingController(List<string> log) : PrintController
	{
		public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
		{
			log.Add("OnStartPrint:" + e.PrintAction);
			e.Cancel = true;
		}

		public override void OnEndPrint(PrintDocument document, PrintEventArgs e) => log.Add("OnEndPrint:" + e.Cancel);
	}

	private sealed class ThrowingController(List<string> log) : PrintController
	{
		public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
		{
			log.Add("OnStartPrint:" + e.PrintAction);
			throw new InvalidOperationException("start");
		}

		public override void OnEndPrint(PrintDocument document, PrintEventArgs e) => log.Add("OnEndPrint:" + e.Cancel);
	}

	/// <summary>A controller of this assembly that draws pages on bitmaps with the public page helper.</summary>
	private sealed class BitmapController(float dpi, Action<Graphics, PrintPageEventArgs> check) : PrintController
	{
		private Bitmap? bitmap;

		public Action<Bitmap>? PageDone { get; set; }

		public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
		{
			this.bitmap = PrintPageGraphics.CreatePageBitmap(e.PageSettings, dpi);
			Graphics g = PrintPageGraphics.FromImage(this.bitmap, document, e, false);
			return g;
		}

		public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
		{
			check(e.Graphics!, e);
			e.Graphics!.Dispose();
			this.PageDone?.Invoke(this.bitmap!);
			this.bitmap!.Dispose();
		}
	}
}
