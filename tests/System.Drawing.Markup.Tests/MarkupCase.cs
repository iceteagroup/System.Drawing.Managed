// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Markup;
using System.Drawing.Svg.Dom;
using System.Drawing.Text;
using System.Net;
using System.Text;

namespace System.Drawing.Markup.Tests;

/// <summary>A text of <c>Cases/</c> at a width; the widths are in the name of the file.</summary>
internal sealed record MarkupCase(string Name, string Path, int Width)
{
	private static readonly PrivateFontCollection Fonts = LoadFonts();

	public static string Directory { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "Cases");

	public bool IsMarkdown => this.Path.EndsWith(".md", StringComparison.Ordinal);

	public string Reference => System.IO.Path.Combine(Directory, $"{this.Name}-{this.Width}.png");

	public static Font Font { get; } = new("Liberation Sans", 14, GraphicsUnit.Pixel);

	public static MarkupStyle Style { get; } = new()
	{
		MonospaceFontFamily = Fonts.Families.First(f => f.Name == "Cmp Mono"),
		ImageResolver = source => File.Exists(System.IO.Path.Combine(Directory, source)) ? Image.FromFile(System.IO.Path.Combine(Directory, source)) : null,
	};

	public static IEnumerable<MarkupCase> All()
	{
		foreach (string path in System.IO.Directory.GetFiles(Directory).Where(p => p.Contains('@')).Order(StringComparer.Ordinal))
		{
			string[] parts = System.IO.Path.GetFileNameWithoutExtension(path).Split('@');
			foreach (string width in parts[1].Split(','))
			{
				yield return new MarkupCase(parts[0], path, int.Parse(width));
			}
		}
	}

	public MarkupDocument Create()
	{
		string text = File.ReadAllText(this.Path);
		return this.IsMarkdown ? MarkupDocument.FromMarkdown(text, Font, Style) : MarkupDocument.FromHtml(text, Font, Style);
	}

	/// <summary>Records the drawing in a metafile of its size.</summary>
	public Metafile Record()
	{
		MarkupDocument document = this.Create();
		var stream = new MemoryStream();
		var bounds = new Rectangle(0, 0, this.Width, Math.Max(1, (int)MathF.Round(document.Layout(this.Width).Height)));
		using (var recording = new Metafile(stream, IntPtr.Zero, bounds, MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		{
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			document.Draw(g, PointF.Empty);
		}

		stream.Position = 0;
		return new Metafile(stream);
	}

	public Bitmap Draw()
	{
		MarkupDocument document = this.Create();
		SizeF size = document.Layout(this.Width);
		var bitmap = new Bitmap(this.Width, Math.Max(1, (int)MathF.Round(size.Height)));
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		document.Draw(g, PointF.Empty);
		return bitmap;
	}

	/// <summary>The page a browser shows the case with (<c>Cases/make-references.js</c>).</summary>
	public string ToHtml()
	{
		string text = File.ReadAllText(this.Path);
		string styles = "body { margin: 0; font: 14px 'Liberation Sans' } code, kbd, samp, tt, pre { font-family: 'Cmp Mono'; font-size: inherit } h1 { font-size: 2em; margin: .67em 0 }";
		if (this.IsMarkdown)
		{
			styles += StyleSheets.MarkdownSource
				.Replace("-sdm-border", ColorTranslator.ToHtml(Style.BorderColor))
				.Replace("-sdm-code", ColorTranslator.ToHtml(Style.CodeBackColor))
				.Replace("-sdm-muted", ColorTranslator.ToHtml(Style.MutedColor));
			SvgElement body = MarkupTree.Create("body");
			foreach (MarkdownBlock block in MarkdownParser.Parse(text))
			{
				MarkupTree.AddBlock(block, body, null);
			}

			text = Write(body).Replace("align=\"start\"", "style=\"text-align: start\"");
		}

		return $"<!DOCTYPE html><style>{styles} a[href] {{ color: {ColorTranslator.ToHtml(Style.LinkColor)} }}</style>{text}";
	}

	/// <summary>Writes the elements of a tree as HTML.</summary>
	public static string Write(SvgElement element)
	{
		var html = new StringBuilder();
		void Add(SvgElement parent)
		{
			foreach (SvgNode node in parent.Children)
			{
				if (node is SvgTextNode text)
				{
					html.Append(WebUtility.HtmlEncode(text.Text));
				}
				else if (node is SvgElement child)
				{
					html.Append('<').Append(child.LocalName);
					foreach (KeyValuePair<string, string> attribute in child.Attributes)
					{
						html.Append(' ').Append(attribute.Key).Append("=\"").Append(WebUtility.HtmlEncode(attribute.Value)).Append('"');
					}

					html.Append('>');
					if (child.LocalName is not ("br" or "hr" or "img"))
					{
						Add(child);
						html.Append("</").Append(child.LocalName).Append('>');
					}
				}
			}
		}

		Add(element);
		return html.ToString();
	}

	public override string ToString() => $"{this.Name} at {this.Width}";

	private static PrivateFontCollection LoadFonts()
	{
		var fonts = new PrivateFontCollection();
		string directory = System.IO.Path.Combine(AppContext.BaseDirectory, "Fonts");
		fonts.AddFontFile(System.IO.Path.Combine(directory, "mono-r.ttf"));
		fonts.AddFontFile(System.IO.Path.Combine(directory, "mono-b.ttf"));
		return fonts;
	}
}
