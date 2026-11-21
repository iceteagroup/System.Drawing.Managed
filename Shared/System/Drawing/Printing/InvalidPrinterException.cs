// Copyright (c) Ice Tea Group LLC.

using System.Runtime.Serialization;

namespace System.Drawing.Printing;

/// <summary>
/// Represents the exception that is thrown when you try to access a printer using printer settings that are not valid.
/// </summary>
[Serializable]
public class InvalidPrinterException : SystemException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="InvalidPrinterException"/> class.
	/// </summary>
	/// <param name="settings">A <see cref="PrinterSettings"/> that specifies the settings for a printer.</param>
	public InvalidPrinterException(PrinterSettings settings)
		: base(GenerateMessage(settings))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InvalidPrinterException"/> class with serialized data.
	/// </summary>
	/// <param name="info">The <see cref="SerializationInfo"/> that holds the serialized object data about the exception
	/// being thrown.</param>
	/// <param name="context">The <see cref="StreamingContext"/> that contains contextual information about the source or
	/// destination.</param>
#if NET8_0_OR_GREATER
	[Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
#endif
	protected InvalidPrinterException(SerializationInfo info, StreamingContext context)
		: base(info, context)
	{
	}

	/// <summary>
	/// Sets the <see cref="SerializationInfo"/> with information about the exception.
	/// </summary>
	/// <param name="info">The <see cref="SerializationInfo"/> that holds the serialized object data about the exception
	/// being thrown.</param>
	/// <param name="context">The <see cref="StreamingContext"/> that contains contextual information about the source or
	/// destination.</param>
	/// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
#if NET8_0_OR_GREATER
	[Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
#endif
	public override void GetObjectData(SerializationInfo info, StreamingContext context)
	{
		if (info is null)
		{
			throw new ArgumentNullException(nameof(info));
		}

		base.GetObjectData(info, context);
	}

	private static string GenerateMessage(PrinterSettings? settings)
	{
		// Settings for the default printer when there is none: System.Drawing.Common's message of a machine with no
		// printers.
		string? name = settings?.ExplicitPrinterName ?? (settings is null ? null : PrintingBackend.Current?.GetDefaultPrinterName());
		return name is null
			? "No printers are installed."
			: $"Settings to access printer '{name}' are not valid.";
	}
}
