// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using BenchmarkDotNet.Attributes;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Text through Graphics: DrawString of a paragraph, MeasureString, and a rendering-hint comparison.</summary>
[MemoryDiagnoser]
public class TextBenchmarks
{
	private const string Paragraph =
		"The quick brown fox jumps over the lazy dog. Pack my box with five dozen liquor jugs. "
		+ "Sphinx of black quartz, judge my vow. How vexingly quick daft zebras jump! "
		+ "Waltz, bad nymph, for quick jigs vex. Glib jocks quiz nymph to vex dwarf.";

	private Bitmap bitmap = null!;
	private Graphics graphics = null!;
	private Font font = null!;
	private SolidBrush brush = null!;
	private StringFormat format = null!;

	[Params(TextRenderingHint.AntiAliasGridFit, TextRenderingHint.SingleBitPerPixelGridFit)]
	public TextRenderingHint Hint { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		this.bitmap = new Bitmap(800, 600, PixelFormat.Format32bppPArgb);
		this.graphics = Graphics.FromImage(this.bitmap);
		this.graphics.Clear(Color.White);
		this.graphics.TextRenderingHint = this.Hint;
		this.font = new Font(FontFamily.GenericSansSerif, 14f);
		this.brush = new SolidBrush(Color.Black);
		this.format = new StringFormat();
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		this.graphics.Dispose();
		this.bitmap.Dispose();
		this.font.Dispose();
		this.brush.Dispose();
		this.format.Dispose();
	}

	[Benchmark]
	public void DrawParagraphWrapped() => this.graphics.DrawString(Paragraph, this.font, this.brush, new RectangleF(10, 10, 780, 580));

	[Benchmark]
	public void DrawShortLine() => this.graphics.DrawString("Hello, world", this.font, this.brush, 10, 10);

	[Benchmark]
	public void DrawManyLines100()
	{
		for (int i = 0; i < 100; i++)
		{
			this.graphics.DrawString("Line of text number " + i, this.font, this.brush, 10, 5 + (i % 30 * 19));
		}
	}

	[Benchmark]
	public SizeF MeasureParagraph() => this.graphics.MeasureString(Paragraph, this.font, 780, this.format);

	[Benchmark]
	public Region[] MeasureCharacterRanges()
	{
		this.format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, 9), new CharacterRange(10, 20), new CharacterRange(40, 15) });
		return this.graphics.MeasureCharacterRanges(Paragraph, this.font, new RectangleF(0, 0, 780, 580), this.format);
	}

	[Benchmark]
	public void DrawParagraphAsPath()
	{
		using var path = new GraphicsPath();
		path.AddString(Paragraph, this.font.FontFamily, (int)FontStyle.Regular, 20f, new RectangleF(10, 10, 780, 580), this.format);
		this.graphics.FillPath(this.brush, path);
	}
}
