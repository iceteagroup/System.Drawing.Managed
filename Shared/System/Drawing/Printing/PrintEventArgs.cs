// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;

namespace System.Drawing.Printing;

/// <summary>
/// Provides data for the <see cref="PrintDocument.BeginPrint"/> and <see cref="PrintDocument.EndPrint"/> events.
/// </summary>
public class PrintEventArgs : CancelEventArgs
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PrintEventArgs"/> class.
	/// </summary>
	public PrintEventArgs()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PrintEventArgs"/> class for a print operation.
	/// </summary>
	/// <param name="action">The print operation.</param>
	internal PrintEventArgs(PrintAction action)
		=> this.PrintAction = action;

	/// <summary>
	/// Gets the type of the print operation: <see cref="PrintAction.PrintToPreview"/> when the controller of the
	/// document is a preview controller, <see cref="PrintAction.PrintToFile"/> when
	/// <see cref="PrinterSettings.PrintToFile"/> is set, otherwise <see cref="PrintAction.PrintToPrinter"/>.
	/// </summary>
	/// <remarks>An instance created with the public constructor returns <see cref="PrintAction.PrintToFile"/>.</remarks>
	public PrintAction PrintAction { get; }
}
