// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// Thrown when an SVG document is not well-formed XML or has no usable root element.
/// </summary>
[Serializable]
public sealed class SvgFormatException : FormatException
{
	/// <summary>Initializes a new instance of the <see cref="SvgFormatException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The XML exception, if any.</param>
	public SvgFormatException(string message, Exception? innerException = null)
		: base(message, innerException)
	{
	}
}
