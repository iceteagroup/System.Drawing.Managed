// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Provides data for the <see cref="PrintDocument.QueryPageSettings"/> event.
/// </summary>
public class QueryPageSettingsEventArgs : PrintEventArgs
{
	private PageSettings pageSettings;

	/// <summary>
	/// Initializes a new instance of the <see cref="QueryPageSettingsEventArgs"/> class.
	/// </summary>
	/// <param name="pageSettings">The page settings for the page to be printed.</param>
	public QueryPageSettingsEventArgs(PageSettings pageSettings)
		=> this.pageSettings = pageSettings;

	/// <summary>
	/// Initializes a new instance of the <see cref="QueryPageSettingsEventArgs"/> class for a print operation.
	/// </summary>
	/// <param name="pageSettings">The page settings for the page to be printed.</param>
	/// <param name="action">The print operation.</param>
	internal QueryPageSettingsEventArgs(PageSettings pageSettings, PrintAction action)
		: base(action)
		=> this.pageSettings = pageSettings;

	/// <summary>
	/// Gets or sets the page settings for the page to be printed.
	/// </summary>
	/// <remarks>
	/// <see cref="PrintDocument.Print"/> raises the event with the same arguments for every page: the page settings
	/// are one copy of <see cref="PrintDocument.DefaultPageSettings"/> for the whole print, so a change made for a page
	/// stays for the next pages (but not in <see cref="PrintDocument.DefaultPageSettings"/>), and a replacement stays
	/// too. <see cref="PrintEventArgs.PrintAction"/> is <see cref="PrintAction.PrintToFile"/> (the default value), as
	/// in System.Drawing.Common.
	/// </remarks>
	public PageSettings PageSettings
	{
		get => this.pageSettings;
		set => this.pageSettings = value ?? new PageSettings();
	}
}
