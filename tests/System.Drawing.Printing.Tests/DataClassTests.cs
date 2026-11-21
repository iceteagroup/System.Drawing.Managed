// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>Defaults, validation, Clone and ToString of the data classes (no backend: a machine with no printers).</summary>
public class DataClassTests
{
	[Fact]
	public void Margins_DefaultsValidationEqualityCloneToString()
	{
		Margins m = new();
		Assert.Equal((100, 100, 100, 100), (m.Left, m.Right, m.Top, m.Bottom));
		Assert.Equal("[Margins Left=100 Right=100 Top=100 Bottom=100]", m.ToString());

		Margins n = new(1, 2, 3, 4);
		Assert.Equal((1, 2, 3, 4), (n.Left, n.Right, n.Top, n.Bottom));
		Assert.Throws<ArgumentException>(() => new Margins(-1, 0, 0, 0));
		Assert.Throws<ArgumentException>(() => new Margins(0, -1, 0, 0));
		Assert.Throws<ArgumentException>(() => new Margins(0, 0, -1, 0));
		Assert.Throws<ArgumentException>(() => new Margins(0, 0, 0, -1));
		Assert.Throws<ArgumentException>(() => n.Left = -1);
		Assert.Throws<ArgumentException>(() => n.Right = -1);
		Assert.Throws<ArgumentException>(() => n.Top = -1);
		Assert.Throws<ArgumentException>(() => n.Bottom = -1);
		Assert.Equal((1, 2, 3, 4), (n.Left, n.Right, n.Top, n.Bottom));

		Margins clone = (Margins)n.Clone();
		Assert.NotSame(n, clone);
		Assert.Equal(n, clone);
		Assert.True(n == clone);
		Assert.Equal(n.GetHashCode(), clone.GetHashCode());
		clone.Bottom = 5;
		Assert.Equal(4, n.Bottom);
		Assert.True(n != clone);
		Assert.False(n.Equals(null));
		Assert.True((Margins?)null == null);
		Assert.False(n == null);
	}

	[Fact]
	public void MarginsConverter_RoundTripsStringsAndInstanceDescriptors()
	{
		MarginsConverter converter = new();
		Assert.IsType<MarginsConverter>(TypeDescriptor.GetConverter(typeof(Margins)));
		Assert.True(converter.CanConvertFrom(null, typeof(string)));
		Assert.True(converter.CanConvertTo(null, typeof(string)));
		Assert.True(converter.CanConvertTo(null, typeof(InstanceDescriptor)));
		Assert.True(converter.GetCreateInstanceSupported(null));

		Margins m = new(10, 20, 30, 40);
		foreach (CultureInfo culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("de-DE"), new CultureInfo("en-US") })
		{
			string text = (string)converter.ConvertTo(null, culture, m, typeof(string))!;
			string separator = culture.TextInfo.ListSeparator;
			Assert.Equal($"10{separator} 20{separator} 30{separator} 40", text);
			Assert.Equal(m, converter.ConvertFrom(null, culture, text));
		}

		Assert.Equal(m, converter.ConvertFrom(null, CultureInfo.InvariantCulture, "10,20,30,40"));
		Assert.Null(converter.ConvertFrom(null, CultureInfo.InvariantCulture, "  "));
		Assert.Throws<ArgumentException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, "1,2,3"));
		Assert.ThrowsAny<Exception>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, "1,2,x,4"));
		Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(null, CultureInfo.InvariantCulture, 42));
		Assert.Throws<ArgumentNullException>(() => converter.ConvertTo(null, null, m, null!));
		Assert.Throws<NotSupportedException>(() => converter.ConvertTo(null, null, m, typeof(int)));

		InstanceDescriptor descriptor = (InstanceDescriptor)converter.ConvertTo(null, null, m, typeof(InstanceDescriptor))!;
		Assert.Equal(m, descriptor.Invoke());

		Assert.Equal(m, converter.CreateInstance(null, new Dictionary<string, object> { ["Left"] = 10, ["Right"] = 20, ["Top"] = 30, ["Bottom"] = 40 }));
		Assert.Throws<ArgumentNullException>(() => converter.CreateInstance(null, null!));
		Assert.Throws<ArgumentException>(() => converter.CreateInstance(null, new Dictionary<string, object> { ["Left"] = 10 }));
		Assert.Equal(4, converter.GetProperties(m)!.Count);
	}

	[Fact]
	public void PaperSize_CustomAndStandardKinds()
	{
		PaperSize empty = new();
		Assert.Equal(PaperKind.Custom, empty.Kind);
		Assert.Equal(0, empty.RawKind);
		Assert.Equal(string.Empty, empty.PaperName);
		Assert.Equal((0, 0), (empty.Width, empty.Height));

		PaperSize custom = new("Card", 400, 600);
		Assert.Equal("[PaperSize Card Kind=Custom Height=600 Width=400]", custom.ToString());
		custom.Width = 410;
		custom.Height = 610;
		custom.PaperName = "Card 2";
		Assert.Equal((410, 610, "Card 2"), (custom.Width, custom.Height, custom.PaperName));

		custom.RawKind = (int)PaperKind.A4;
		Assert.Equal(PaperKind.A4, custom.Kind);
		Assert.Throws<ArgumentException>(() => custom.Width = 1);
		Assert.Throws<ArgumentException>(() => custom.Height = 1);
		Assert.Throws<ArgumentException>(() => custom.PaperName = "x");

		// Raw kinds that are not PaperKind values (driver papers, the gaps 48 and 49) are Custom.
		foreach (int raw in new[] { 48, 49, 119, 256, 1000, -1 })
		{
			custom.RawKind = raw;
			Assert.Equal(PaperKind.Custom, custom.Kind);
			Assert.Equal(raw, custom.RawKind);
		}
	}

	[Fact]
	public void PaperSource_And_PrinterResolution()
	{
		PaperSource source = new();
		Assert.Equal(PaperSourceKind.Custom, source.Kind);
		Assert.Equal(257, source.RawKind);
		Assert.Equal(string.Empty, source.SourceName);
		source.RawKind = (int)PaperSourceKind.Upper;
		source.SourceName = "Tray 1";
		Assert.Equal(PaperSourceKind.Upper, source.Kind);
		Assert.Equal("[PaperSource Tray 1 Kind=Upper]", source.ToString());
		source.RawKind = 300;
		Assert.Equal(PaperSourceKind.Custom, source.Kind);

		PrinterResolution resolution = new();
		Assert.Equal(PrinterResolutionKind.Custom, resolution.Kind);
		Assert.Equal((0, 0), (resolution.X, resolution.Y));
		resolution.X = 600;
		resolution.Y = 300;
		Assert.Equal("[PrinterResolution X=600 Y=300]", resolution.ToString());
		resolution.Kind = PrinterResolutionKind.Draft;
		Assert.Equal("[PrinterResolution Draft]", resolution.ToString());
		Assert.Throws<InvalidEnumArgumentException>(() => resolution.Kind = (PrinterResolutionKind)1);
		Assert.Throws<InvalidEnumArgumentException>(() => resolution.Kind = (PrinterResolutionKind)(-5));
		Assert.Equal(PrinterResolutionKind.Draft, resolution.Kind);
	}

	[Fact]
	public void PrinterSettings_DefaultsValidationCloneToString()
	{
		PrinterSettings s = new();
		Assert.Equal(1, s.Copies);
		Assert.False(s.Collate);

		// The defaults of System.Drawing.Common 8 on Windows with no printer (and with an invalid one): Simplex, and the
		// name "Default printer is not set." (tests/System.Drawing.Printing.Windows, "noprinters" and "invalid").
		Assert.Equal(Duplex.Simplex, s.Duplex);
		Assert.Equal((0, 0, 0, 9999), (s.FromPage, s.ToPage, s.MinimumPage, s.MaximumPage));
		Assert.Equal(PrintRange.AllPages, s.PrintRange);
		Assert.False(s.PrintToFile);
		Assert.Equal(string.Empty, s.PrintFileName);
		Assert.Equal("Default printer is not set.", s.PrinterName);
		Assert.True(s.IsDefaultPrinter);
		Assert.False(s.IsValid);
		Assert.False(s.CanDuplex);
		Assert.False(s.SupportsColor);
		Assert.False(s.IsPlotter);
		Assert.Equal(0, s.LandscapeAngle);
		Assert.Equal(1, s.MaximumCopies);
		Assert.Equal("[PrinterSettings Default printer is not set. Copies=1 Collate=False Duplex=Simplex FromPage=0 LandscapeAngle=0 MaximumCopies=1 OutputPort= ToPage=0]", s.ToString());

		Assert.Throws<ArgumentException>(() => s.Copies = -1);
		Assert.Throws<ArgumentException>(() => s.FromPage = -1);
		Assert.Throws<ArgumentException>(() => s.ToPage = -1);
		Assert.Throws<ArgumentException>(() => s.MinimumPage = -1);
		Assert.Throws<ArgumentException>(() => s.MaximumPage = -1);
		Assert.Throws<InvalidEnumArgumentException>(() => s.Duplex = (Duplex)0);
		Assert.Throws<InvalidEnumArgumentException>(() => s.Duplex = (Duplex)4);
		Assert.Throws<InvalidEnumArgumentException>(() => s.PrintRange = (PrintRange)3);

		s.Copies = 3;
		s.Collate = true;
		s.Duplex = Duplex.Vertical;
		s.FromPage = 2;
		s.ToPage = 5;
		s.PrintRange = PrintRange.SomePages;
		s.PrintToFile = true;
		s.PrintFileName = null!;
		Assert.Equal(string.Empty, s.PrintFileName);
		s.PrintFileName = "out.prn";
		s.PrinterName = "Office";
		Assert.False(s.IsDefaultPrinter);
		Assert.False(s.IsValid);
		Assert.Equal("[PrinterSettings Office Copies=3 Collate=True Duplex=Vertical FromPage=2 LandscapeAngle=0 MaximumCopies=1 OutputPort= ToPage=5]", s.ToString());

		PrinterSettings clone = (PrinterSettings)s.Clone();
		Assert.NotSame(s, clone);
		Assert.Equal(s.ToString(), clone.ToString());
		Assert.Equal((PrintRange.SomePages, true, "out.prn"), (clone.PrintRange, clone.PrintToFile, clone.PrintFileName));
		clone.Copies = 7;
		clone.PrinterName = null!;
		Assert.Equal(3, s.Copies);
		Assert.Equal("Office", s.PrinterName);
		Assert.True(clone.IsDefaultPrinter);

		// DefaultPageSettings is the same instance on every call (System.Drawing.Common 8 on Windows, "identity"): a
		// change stays, also after a rename, but a new PageSettings for the printer does not see it. A clone has its own.
		Assert.Same(s.DefaultPageSettings, s.DefaultPageSettings);
		Assert.Same(s, s.DefaultPageSettings.PrinterSettings);
		s.DefaultPageSettings.Landscape = true;
		Assert.True(s.DefaultPageSettings.Landscape);
		Assert.False(new PageSettings(s).Landscape);
		s.PrinterName = "Other";
		Assert.True(s.DefaultPageSettings.Landscape);
		PrinterSettings copy = (PrinterSettings)s.Clone();
		Assert.NotSame(s.DefaultPageSettings, copy.DefaultPageSettings);
		Assert.Same(copy, copy.DefaultPageSettings.PrinterSettings);
		Assert.True(copy.DefaultPageSettings.Landscape);
	}

	[Fact]
	public void PrinterSettings_Collections()
	{
		PrinterSettings.StringCollection strings = new(["a", "b"]);
		Assert.Equal(2, strings.Count);
		Assert.Equal(2, strings.Add("c"));
		Assert.Equal("c", strings[2]);
		string[] copy = new string[4];
		strings.CopyTo(copy, 1);
		Assert.Equal(new string?[] { null, "a", "b", "c" }, copy);
		object[] objects = new object[3];
		((System.Collections.ICollection)strings).CopyTo(objects, 0);
		Assert.Equal(new object[] { "a", "b", "c" }, objects);
		Assert.Equal(new[] { "a", "b", "c" }, strings.Cast<string>());
		Assert.False(((System.Collections.ICollection)strings).IsSynchronized);
		Assert.Same(strings, ((System.Collections.ICollection)strings).SyncRoot);
#if NET9_0_OR_GREATER
		Assert.Equal(new[] { "a", "b", "c" }, ((IEnumerable<string>)strings).ToArray());
#else
		Assert.False(strings is IEnumerable<string>);
#endif
		Assert.Throws<ArgumentNullException>(() => new PrinterSettings.StringCollection(null!));

		PrinterSettings.PaperSizeCollection sizes = new([new PaperSize("x", 1, 2)]);
		Assert.Equal(1, sizes.Add(new PaperSize("y", 3, 4)));
		Assert.Equal("y", sizes[1].PaperName);
		PrinterSettings.PaperSourceCollection sources = new([]);
		Assert.Equal(0, sources.Add(new PaperSource()));
		Assert.Single(sources.Cast<PaperSource>());
		PrinterSettings.PrinterResolutionCollection resolutions = new([new PrinterResolution()]);
		PrinterResolution[] array = new PrinterResolution[1];
		resolutions.CopyTo(array, 0);
		Assert.Same(resolutions[0], array[0]);
	}

	[Fact]
	public void PageSettings_DefaultsOfAMachineWithNoPrinters()
	{
		PageSettings p = new();
		Assert.Equal(PaperKind.Letter, p.PaperSize.Kind);
		Assert.Equal((850, 1100), (p.PaperSize.Width, p.PaperSize.Height));
		Assert.Equal(new Rectangle(0, 0, 850, 1100), p.Bounds);
		Assert.False(p.Landscape);
		Assert.True(p.Color);
		Assert.Equal(new Margins(), p.Margins);
		Assert.Equal(PaperSourceKind.FormSource, p.PaperSource.Kind);
		Assert.Equal(PrinterResolutionKind.High, p.PrinterResolution.Kind);
		Assert.Equal(new RectangleF(0, 0, 850, 1100), p.PrintableArea);
		Assert.Equal(0F, p.HardMarginX);
		Assert.Equal(0F, p.HardMarginY);
		Assert.NotNull(p.PrinterSettings);
		Assert.Equal(
			"[PageSettings: Color=True, Landscape=False, Margins=[Margins Left=100 Right=100 Top=100 Bottom=100], PaperSize=[PaperSize Letter Kind=Letter Height=1100 Width=850], PaperSource=[PaperSource Automatically Select Kind=FormSource], PrinterResolution=[PrinterResolution High]]",
			p.ToString());

		p.Landscape = true;
		Assert.Equal(new Rectangle(0, 0, 1100, 850), p.Bounds);
		Assert.Equal(new RectangleF(0, 0, 1100, 850), p.PrintableArea);

		p.Margins = null!;
		Assert.Equal(new Margins(), p.Margins);
		p.PrinterSettings = null!;
		Assert.NotNull(p.PrinterSettings);
	}

	[Fact]
	public void PageSettings_CloneIsIndependent()
	{
		PrinterSettings printer = new();
		PageSettings p = new(printer)
		{
			Landscape = true,
			Color = false,
			Margins = new Margins(1, 2, 3, 4),
			PaperSize = new PaperSize("Card", 400, 600),
			PaperSource = new PaperSource { SourceName = "Tray", RawKind = 2 },
			PrinterResolution = new PrinterResolution { X = 600, Y = 600 },
		};

		PageSettings clone = (PageSettings)p.Clone();
		Assert.Same(printer, clone.PrinterSettings);
		Assert.Equal(p.ToString(), clone.ToString());
		Assert.NotSame(p.Margins, clone.Margins);
		Assert.NotSame(p.PaperSize, clone.PaperSize);
		clone.Margins.Left = 50;
		clone.PaperSize.Width = 500;
		clone.Landscape = false;
		clone.PrinterResolution.X = 300;
		Assert.Equal(1, p.Margins.Left);
		Assert.Equal(400, p.PaperSize.Width);
		Assert.True(p.Landscape);
		Assert.Equal(600, p.PrinterResolution.X);
		Assert.Equal(new Rectangle(0, 0, 600, 400), p.Bounds);
		Assert.Equal(new Rectangle(0, 0, 500, 600), clone.Bounds);
	}

	[Fact]
	public void EventArgs_And_Exception()
	{
		PrintEventArgs e = new();
		Assert.Equal(PrintAction.PrintToFile, e.PrintAction);
		Assert.False(e.Cancel);

		PageSettings page = new();
		QueryPageSettingsEventArgs q = new(page);
		Assert.Same(page, q.PageSettings);
		q.PageSettings = null!;
		Assert.NotNull(q.PageSettings);

		PrintPageEventArgs pe = new(null, new Rectangle(1, 2, 3, 4), new Rectangle(0, 0, 10, 20), page);
		Assert.Null(pe.Graphics);
		Assert.Equal(new Rectangle(1, 2, 3, 4), pe.MarginBounds);
		Assert.Equal(new Rectangle(0, 0, 10, 20), pe.PageBounds);
		Assert.Same(page, pe.PageSettings);
		Assert.False(pe.HasMorePages);
		Assert.False(pe.Cancel);

		PreviewPageInfo info = new(new Bitmap(1, 1), new Size(850, 1100));
		Assert.Equal(new Size(850, 1100), info.PhysicalSize);

		Assert.Equal("No printers are installed.", new InvalidPrinterException(new PrinterSettings()).Message);
		Assert.Equal("Settings to access printer 'Office' are not valid.", new InvalidPrinterException(new PrinterSettings { PrinterName = "Office" }).Message);
	}

	[Fact]
	public void PrintDocument_Defaults()
	{
		using PrintDocument document = new();
		Assert.Equal("document", document.DocumentName);
		Assert.Equal("[PrintDocument document]", document.ToString());
		Assert.False(document.OriginAtMargins);
		Assert.IsType<StandardPrintController>(document.PrintController);
		Assert.Same(document.PrintController, document.PrintController);
		Assert.Same(document.PrinterSettings, document.DefaultPageSettings.PrinterSettings);

		PreviewPrintController preview = new();
		document.PrintController = preview;
		Assert.Same(preview, document.PrintController);
		document.PrintController = null!;
		Assert.IsType<StandardPrintController>(document.PrintController);

		// Until the page settings are set, a new printer brings its own page settings.
		PrinterSettings printer = new();
		document.PrinterSettings = printer;
		Assert.Same(printer, document.DefaultPageSettings.PrinterSettings);
		PageSettings page = new();
		document.DefaultPageSettings = page;
		document.PrinterSettings = new PrinterSettings();
		Assert.Same(page, document.DefaultPageSettings);

		document.DocumentName = null!;
		Assert.Equal(string.Empty, document.DocumentName);
	}
}
