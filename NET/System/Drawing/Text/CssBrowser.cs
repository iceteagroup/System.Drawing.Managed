// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The browser engine whose text layout the CSS layout reproduces (see <see cref="CssTextOptions.Browser"/>). The
/// platform (<see cref="CssTextPlatform"/>) is chosen separately.
/// </summary>
public enum CssBrowser
{
	/// <summary>Chromium (Chrome, Edge and other Blink browsers), the default.</summary>
	Chromium = 0,

	/// <summary>Firefox (Gecko).</summary>
	Firefox = 1,
}
