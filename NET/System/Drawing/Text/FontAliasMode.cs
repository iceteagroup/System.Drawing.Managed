// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// Specifies when a family alias of <see cref="FontRegistry.AddAlias"/> applies (an extension of
/// System.Drawing.Managed).
/// </summary>
public enum FontAliasMode
{
	/// <summary>
	/// The substitute is used only when the aliased family is not installed or registered (the default).
	/// </summary>
	WhenMissing = 0,

	/// <summary>
	/// The substitute is used even when the aliased family is installed.
	/// </summary>
	Always = 1,
}
