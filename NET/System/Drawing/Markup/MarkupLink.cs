// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>A link of a <see cref="MarkupDocument"/>. This is an extension of System.Drawing.Managed.</summary>
/// <remarks>
/// A document does not open its links. An application that did not write the text must check the address before it does.
/// </remarks>
public sealed class MarkupLink
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupLink"/> class.
	/// </summary>
	/// <param name="url">The address.</param>
	/// <param name="title">The title, or null.</param>
	internal MarkupLink(string url, string? title)
	{
		this.Url = url;
		this.Title = title;
	}

	/// <summary>Gets the address, as the text has it.</summary>
	public string Url { get; }

	/// <summary>Gets the title, or <see langword="null"/>: what a tool tip shows.</summary>
	public string? Title { get; }

	/// <summary>Gets where the text of the link starts in the text of the document.</summary>
	public int Start { get; internal set; }

	/// <summary>Gets the length of the text of the link.</summary>
	public int Length { get; internal set; }

	/// <summary>Gets or sets a value indicating whether <see cref="Start"/> is set, while the positions are.</summary>
	internal bool IsPlaced { get; set; }
}
