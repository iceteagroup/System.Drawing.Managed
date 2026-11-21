// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The CSS properties <see cref="CssTextMeasurer"/> and <see cref="Graphics.CssTextOptions"/> lay text out with. The
/// defaults are the CSS initial values (<c>white-space: normal</c>, <c>overflow-wrap: normal</c>,
/// <c>line-height: normal</c>).
/// </summary>
/// <remarks>
/// The class is mutable and not synchronized: change an instance on one thread only. Reading the same instance from
/// several threads (a shared static instance passed to <see cref="CssTextMeasurer.Measure"/> or assigned to
/// <see cref="Graphics.CssTextOptions"/> by many graphics) is safe while nobody changes it;
/// <see cref="Graphics.CssTextOptions"/> copies the values when it is set.
/// </remarks>
public sealed class CssTextOptions
{
	/// <summary>Gets or sets the <c>white-space</c> property (default <see cref="CssWhiteSpace.Normal"/>).</summary>
	public CssWhiteSpace WhiteSpace { get; set; }

	/// <summary>Gets or sets the <c>overflow-wrap</c> property (default <see cref="CssOverflowWrap.Normal"/>).</summary>
	public CssOverflowWrap OverflowWrap { get; set; }

	/// <summary>Gets or sets the <c>line-height</c> property (default <see cref="CssLineHeight.Normal"/>).</summary>
	public CssLineHeight LineHeight { get; set; }

	/// <summary>
	/// Gets or sets the browser platform whose glyph scaling is reproduced (default <see cref="DefaultPlatform"/>).
	/// </summary>
	public CssTextPlatform Platform { get; set; } = DefaultPlatform;

	/// <summary>
	/// Gets or sets the default <see cref="Platform"/>, also used by <see cref="Graphics.TextLayoutMode"/>
	/// <see cref="TextLayoutMode.Css"/>. Its initial value is the AppContext switch
	/// <c>System.Drawing.Managed.CssTextPlatform</c> (<c>Windows</c> unless set to <c>Linux</c>). Set it at startup.
	/// </summary>
	public static CssTextPlatform DefaultPlatform { get; set; } = ReadDefaultPlatform();

	/// <summary>
	/// Gets or sets the browser engine whose text layout is reproduced (default <see cref="DefaultBrowser"/>). A server
	/// that knows the browser of each session (from its user agent) sets it per measurement.
	/// </summary>
	public CssBrowser Browser { get; set; } = DefaultBrowser;

	/// <summary>
	/// Gets or sets the default <see cref="Browser"/>, also used by <see cref="Graphics.TextLayoutMode"/>
	/// <see cref="TextLayoutMode.Css"/>. Its initial value is the AppContext switch
	/// <c>System.Drawing.Managed.CssTextBrowser</c> (<c>Chromium</c> unless set to <c>Firefox</c>). Set it at startup.
	/// </summary>
	public static CssBrowser DefaultBrowser { get; set; } = ReadDefaultBrowser();

	/// <summary>Returns a copy of these options.</summary>
	/// <returns>The copy.</returns>
	internal CssTextOptions Clone() => new()
	{
		WhiteSpace = this.WhiteSpace,
		OverflowWrap = this.OverflowWrap,
		LineHeight = this.LineHeight,
		Platform = this.Platform,
		Browser = this.Browser,
	};

	private static CssTextPlatform ReadDefaultPlatform()
	{
		object? data = AppContext.GetData("System.Drawing.Managed.CssTextPlatform");
		string? value = data as string ?? data?.ToString();
		return value is not null && value.Trim().Equals("Linux", StringComparison.OrdinalIgnoreCase) ? CssTextPlatform.Linux : CssTextPlatform.Windows;
	}

	private static CssBrowser ReadDefaultBrowser()
	{
		object? data = AppContext.GetData("System.Drawing.Managed.CssTextBrowser");
		string? value = data as string ?? data?.ToString();
		return value is not null && value.Trim().Equals("Firefox", StringComparison.OrdinalIgnoreCase) ? CssBrowser.Firefox : CssBrowser.Chromium;
	}
}
