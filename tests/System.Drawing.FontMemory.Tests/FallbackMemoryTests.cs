// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.FontMemory.Tests;

/// <summary>
/// The fonts a process loads, and how, on a host with many fonts (WinForms-NT on Linux with 566 fonts used over 500
/// MB per process): a font directory with a large CJK collection and a symbol font, set before the first text.
/// </summary>
/// <remarks>
/// Symbols (arrows, geometric shapes, check marks) took the fallback chain to the CJK collections, whose cmaps map them
/// too, and every loaded file was read whole into private memory. A symbol must now come from the symbol font, and a
/// CJK collection that draws Han text is mapped, not copied.
/// </remarks>
[Collection(InstalledFontsCollection.Name)]
public sealed class FallbackMemoryTests
{
	internal const string Symbols = "▲ 119.4% ↑ → ✓";
	private const string Han = "日本語 中文";

	private readonly InstalledFontsCollection.Fonts fonts;
	private readonly ITestOutputHelper output;

	public FallbackMemoryTests(InstalledFontsCollection.Fonts fonts, ITestOutputHelper output)
	{
		this.fonts = fonts;
		this.output = output;
	}

	[Fact]
	public void SymbolsDoNotLoadTheCjkCollectionAndCjkIsMapped()
	{
		if (this.fonts.Missing is { } missing)
		{
			this.output.WriteLine("Skipped: " + missing);
			return;
		}

		this.output.WriteLine($"Fonts: {Path.GetFileName(this.fonts.Cjk)} ({this.fonts.CjkSize / 1048576.0:F1} MB), {Path.GetFileName(this.fonts.Symbols)}");
		using Bitmap bitmap = new(400, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new("Segoe UI", 10);
		g.DrawString("Revenue 440.6K Orders 270", font, Brushes.Black, 0, 0);

		long before = Managed();
		g.DrawString(Symbols, font, Brushes.Black, 0, 0);
		long symbolsCost = Managed() - before;
		this.output.WriteLine($"\"{Symbols}\": {symbolsCost / 1048576.0:F1} MB managed");
		Assert.True(Faces(this.fonts.Symbols).Any(f => f.Handle.IsLoaded), "the symbol font draws the symbols");
		Assert.All(Faces(this.fonts.Cjk), f => Assert.False(f.Handle.IsLoaded, "the CJK collection was loaded for symbols"));

		before = Managed();
		g.DrawString(Han, font, Brushes.Black, 0, 0);
		long hanCost = Managed() - before;
		this.output.WriteLine($"\"{Han}\": {hanCost / 1048576.0:F1} MB managed");
		FontFaceInfo loaded = Assert.Single(Faces(this.fonts.Cjk).Where(f => f.Handle.IsLoaded).Take(1));
		Assert.True(loaded.Handle.Load().Data.IsMapped, "the CJK collection is mapped, not read into memory");

		// A whole-file copy costs at least the file size; the mapped face parses a few tables.
		long size = this.fonts.CjkSize;
		Assert.True(hanCost < Math.Min(8L << 20, size / 2), $"Han text cost {hanCost} bytes of managed memory for a {size}-byte file");
	}

	private static long Managed()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		return GC.GetTotalMemory(true);
	}

	private static IEnumerable<FontFaceInfo> Faces(string path) => InstalledFonts.Index.Faces.Where(f => f.Path == path);
}
