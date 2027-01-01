// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// Room a <see cref="MarkupDocument"/> leaves for something the application shows itself, such as a control: a fenced
/// Markdown block whose name is in <see cref="MarkupStyle.ObjectNames"/>, an HTML <c>object</c> element with a
/// <c>name</c>, or a tag whose handler returned <see cref="MarkupTagContent.FromObject"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// The application sets the <see cref="Size"/> and lays the document out, which sets the <see cref="Bounds"/>. When text
/// is added to the document, an object that was already there stays the same instance, with its new <see cref="Text"/>.
/// </remarks>
public sealed class MarkupObject
{
	private SizeF size;

	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupObject"/> class.
	/// </summary>
	/// <param name="name">The name.</param>
	internal MarkupObject(string name)
	{
		this.Name = name;
	}

	/// <summary>Gets the name.</summary>
	public string Name { get; }

	/// <summary>Gets what follows the name of the fenced block, or the <c>title</c> of the element or tag.</summary>
	public string Info { get; internal set; } = string.Empty;

	/// <summary>Gets the text of the fenced block, of the element or of the tag.</summary>
	public string Text { get; internal set; } = string.Empty;

	/// <summary>Gets a value indicating whether the end of the fenced block was read: false while its text is still arriving.</summary>
	public bool IsComplete { get; internal set; } = true;

	/// <summary>
	/// Gets or sets the size, in the units of <see cref="MarkupDocument.Layout"/>. With a width of 0 the object is as
	/// wide as the text around it. The <c>width</c> and <c>height</c> of the element are its first value.
	/// </summary>
	public SizeF Size
	{
		get => this.size;
		set
		{
			if (this.size != value)
			{
				this.size = value;
				this.Changed = true;
			}
		}
	}

	/// <summary>Gets the place of the object in the document, set by <see cref="MarkupDocument.Layout"/>.</summary>
	public RectangleF Bounds { get; internal set; }

	/// <summary>Gets or sets an object with data of the application.</summary>
	public object? Tag { get; set; }

	/// <summary>Gets or sets the size in CSS pixels, set before the layout.</summary>
	internal SizeF LayoutSize { get; set; }

	/// <summary>Gets or sets the scale <see cref="LayoutSize"/> was computed with.</summary>
	internal float LayoutScale { get; set; }

	/// <summary>Gets or sets a value indicating whether the size changed since the last layout.</summary>
	internal bool Changed { get; set; }
}
