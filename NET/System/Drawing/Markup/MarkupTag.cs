// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// A tag of the text that a function of <see cref="MarkupStyle.TagHandlers"/> shows. This is an extension of
/// System.Drawing.Managed.
/// </summary>
public sealed class MarkupTag
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupTag"/> class.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="attributes">The attributes.</param>
	/// <param name="text">The text inside.</param>
	internal MarkupTag(string name, IReadOnlyDictionary<string, string> attributes, string text)
	{
		this.Name = name;
		this.Attributes = attributes;
		this.Text = text;
	}

	/// <summary>Gets the name, in lowercase.</summary>
	public string Name { get; }

	/// <summary>
	/// Gets the attributes, whose names are compared without regard to case. One without a value has an empty string.
	/// </summary>
	public IReadOnlyDictionary<string, string> Attributes { get; }

	/// <summary>Gets the text between the tags, without the markup in it.</summary>
	public string Text { get; }
}
