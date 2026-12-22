// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;

namespace System.Drawing.Markup;

/// <summary>
/// The look of a <see cref="MarkupDocument"/>: its colors, a style sheet of the application, and what the application
/// supplies (images and objects). This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// A document uses the style when it is created, and again in <see cref="MarkupDocument.Restyle"/>: later changes of a
/// property do not change it. The colors are where a control sets those of its theme.
/// </remarks>
public sealed class MarkupStyle
{
	private string? styleSheet;
	private CssStyleSheet? parsedStyleSheet;

	/// <summary>Gets or sets the color of the text. The default is black.</summary>
	public Color ForeColor { get; set; } = Color.FromArgb(0, 0, 0);

	/// <summary>Gets or sets the color of links.</summary>
	public Color LinkColor { get; set; } = Color.FromArgb(37, 99, 235);

	/// <summary>Gets or sets the color of the text of Markdown quotes.</summary>
	public Color MutedColor { get; set; } = Color.FromArgb(75, 85, 99);

	/// <summary>Gets or sets the background color of Markdown code and of the headers of Markdown tables.</summary>
	public Color CodeBackColor { get; set; } = Color.FromArgb(243, 244, 246);

	/// <summary>Gets or sets the color of Markdown rules, of the borders of its tables and code, and of the bar of its quotes.</summary>
	public Color BorderColor { get; set; } = Color.FromArgb(209, 213, 219);

	/// <summary>Gets or sets the color of the check marks of task lists (<c>accent-color</c> in a style sheet).</summary>
	public Color AccentColor { get; set; } = Color.FromArgb(37, 99, 235);

	/// <summary>Gets or sets the background color of the selected text.</summary>
	public Color SelectionColor { get; set; } = Color.FromArgb(173, 214, 255);

	/// <summary>
	/// Gets or sets the font family of code, or <see langword="null"/> (the default) for the one browsers use for
	/// <c>monospace</c> on this system: Consolas on Windows, Menlo on macOS, and what fontconfig prefers on Linux. Where
	/// none of them is installed it is <see cref="FontFamily.GenericMonospace"/>.
	/// </summary>
	public FontFamily? MonospaceFontFamily { get; set; }

	/// <summary>
	/// Gets or sets a style sheet for the document, or <see langword="null"/>: its rules come after the default ones and
	/// before those of the document itself.
	/// </summary>
	/// <remarks>
	/// Markdown gives the elements HTML does: <c>h1</c> to <c>h6</c>, <c>p</c>, <c>ul</c>, <c>ol</c>, <c>li</c>,
	/// <c>blockquote</c>, <c>pre</c>, <c>code</c>, <c>table</c>, <c>a</c>, <c>img</c>, <c>strong</c>, <c>em</c>,
	/// <c>del</c> and <c>hr</c>, in a <c>body</c>.
	/// </remarks>
	public string? StyleSheet
	{
		get => this.styleSheet;
		set
		{
			this.styleSheet = value;
			this.parsedStyleSheet = null;
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether the direction of the document is right to left. Markdown blocks take the
	/// direction of their text whatever the value; HTML elements can set theirs (<c>dir</c>).
	/// </summary>
	public bool RightToLeft { get; set; }

	/// <summary>
	/// Gets the names of the fenced Markdown blocks (<c>```name</c>) the application shows itself: the document leaves
	/// room for each one as a <see cref="MarkupObject"/> instead of drawing its text.
	/// </summary>
	public ICollection<string> ObjectNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets or sets the function that returns the image of a source (the <c>src</c> of an <c>img</c>, or the address of
	/// a Markdown image), or <see langword="null"/> when there is none, or none yet.
	/// </summary>
	/// <remarks>
	/// A document never loads anything by itself, neither from the network nor from the disk: without this function,
	/// images show their alternative text. An application that loads images in the background returns
	/// <see langword="null"/> and calls <see cref="MarkupDocument.SetImage"/> when it has one. The sources come from the
	/// text: an application that did not write it must check them before it opens them. The images are not disposed.
	/// </remarks>
	public Func<string, Image?>? ImageResolver { get; set; }

	/// <summary>Gets the parsed <see cref="StyleSheet"/>.</summary>
	internal CssStyleSheet ParsedStyleSheet => this.parsedStyleSheet ??= CssParser.ParseStyleSheet(this.styleSheet);
}
