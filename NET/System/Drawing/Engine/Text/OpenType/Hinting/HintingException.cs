// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// A TrueType program failed (invalid instruction or operand, exceeded limit). Never escapes the hinting code: the
/// glyph is then drawn unhinted.
/// </summary>
internal sealed class HintingException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="HintingException"/> class.</summary>
	public HintingException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HintingException"/> class.</summary>
	/// <param name="message">The reason.</param>
	public HintingException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HintingException"/> class.</summary>
	/// <param name="message">The reason.</param>
	/// <param name="innerException">The cause.</param>
	public HintingException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
