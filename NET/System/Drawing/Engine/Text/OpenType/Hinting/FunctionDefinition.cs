// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// A function (<c>FDEF</c>) or instruction (<c>IDEF</c>) definition: the byte range of its body in the font file,
/// from the first instruction after the definition up to and including its <c>ENDF</c>.
/// </summary>
internal readonly struct FunctionDefinition
{
	/// <summary>Initializes a new instance of the <see cref="FunctionDefinition"/> struct.</summary>
	/// <param name="start">The offset of the first instruction of the body.</param>
	/// <param name="end">The offset just after the <c>ENDF</c>.</param>
	public FunctionDefinition(int start, int end)
	{
		this.Start = start;
		this.End = end;
	}

	/// <summary>Gets the offset of the first instruction of the body.</summary>
	public int Start { get; }

	/// <summary>Gets the offset just after the <c>ENDF</c> (0: not defined).</summary>
	public int End { get; }

	/// <summary>Gets a value indicating whether the definition exists.</summary>
	public bool IsDefined => this.End > 0;
}
