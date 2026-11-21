// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Represents the method that will handle the <see cref="PrintDocument.BeginPrint"/> or
/// <see cref="PrintDocument.EndPrint"/> event of a <see cref="PrintDocument"/>.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="PrintEventArgs"/> that contains the event data.</param>
public delegate void PrintEventHandler(object sender, PrintEventArgs e);

/// <summary>
/// Represents the method that will handle the <see cref="PrintDocument.PrintPage"/> event of a
/// <see cref="PrintDocument"/>.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains the event data.</param>
public delegate void PrintPageEventHandler(object sender, PrintPageEventArgs e);

/// <summary>
/// Represents the method that handles the <see cref="PrintDocument.QueryPageSettings"/> event of a
/// <see cref="PrintDocument"/>.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="QueryPageSettingsEventArgs"/> that contains the event data.</param>
public delegate void QueryPageSettingsEventHandler(object sender, QueryPageSettingsEventArgs e);
