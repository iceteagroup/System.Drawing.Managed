// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// The marking of compatibility members: members that exist so that applications compiled against
/// System.Drawing.Common bind to SDM, but that work fully only on Windows (window, device context and GDI handles).
/// </summary>
/// <remarks>
/// They are <see cref="ObsoleteAttribute">obsolete</see> with the diagnostic <see cref="DiagnosticId"/>, a compile-time
/// warning only (compiled applications bind as before), and their documentation starts its remarks with
/// "Compatibility member.".
/// </remarks>
internal static class Compatibility
{
	/// <summary>The diagnostic of the compatibility members.</summary>
	internal const string DiagnosticId = "SDM0002";

	/// <summary>The message of the compatibility members.</summary>
	internal const string HandleMessage = "Binary compatibility with System.Drawing.Common: window, device context and GDI handles "
		+ "are real only on Windows; elsewhere this member measures, throws PlatformNotSupportedException or returns a "
		+ "handle that only SDM understands (see its remarks).";
}
