// Copyright (c) Ice Tea Group LLC.

#nullable disable

using System;

namespace System.Drawing.Pdf.Engine
{
	/// <summary>
	/// The exception thrown when a PDF document cannot be read.
	/// </summary>
	/// <remarks>
	/// Most structural problems in a PDF file are repaired silently. This exception is only
	/// thrown when the data is not a PDF document, or when it is encrypted and the password is wrong.
	/// </remarks>
	internal class PdfException : Exception
	{
		/// <summary>
		/// Initializes a new instance of <see cref="PdfException"/>.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		public PdfException(string message) : base(message) { }

		/// <summary>
		/// Initializes a new instance of <see cref="PdfException"/>.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		/// <param name="innerException">The exception that caused this exception.</param>
		public PdfException(string message, Exception innerException) : base(message, innerException) { }
	}

	/// <summary>
	/// The exception thrown when a PDF document is encrypted and the supplied password is wrong or missing.
	/// </summary>
	internal class PdfPasswordException : PdfException
	{
		/// <summary>
		/// Initializes a new instance of <see cref="PdfPasswordException"/>.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		public PdfPasswordException(string message) : base(message) { }
	}
}
