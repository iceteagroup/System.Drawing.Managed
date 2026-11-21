// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>The kind of line break opportunity before a position.</summary>
internal enum LineBreakKind : byte
{
	/// <summary>No break is allowed here.</summary>
	None,

	/// <summary>A break is allowed here.</summary>
	Allowed,

	/// <summary>A break is required here (after a hard line break, and at the end of the text).</summary>
	Mandatory,
}
