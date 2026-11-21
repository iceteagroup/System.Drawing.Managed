// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// The exceptions System.Drawing.Common reports for GDI+ status codes, where they depend on its version.
/// </summary>
internal static class GdiPlusStatus
{
#if NET10_0_OR_GREATER
	/// <summary>The message of the <see cref="ExternalException"/> System.Drawing.Common 10.0 reports for OutOfMemory.</summary>
	private const string ObjectNotCreated = "An object could not be created, possibly due to a lack of memory, but most likely due to invalid input.";

	/// <summary>E_UNEXPECTED, the error code of that exception.</summary>
	private const int UnexpectedError = unchecked((int)0x8000FFFF);
#endif

	/// <summary>
	/// Returns the exception of the GDI+ status OutOfMemory, which GDI+ mostly reports for invalid input (an object it
	/// cannot create): <see cref="OutOfMemoryException"/> up to System.Drawing.Common 9.0, <see cref="ExternalException"/>
	/// (E_UNEXPECTED) from 10.0 on.
	/// </summary>
	/// <param name="message">The message of the <see cref="OutOfMemoryException"/> (up to .NET 9); <see langword="null"/>
	/// for the default one.</param>
	/// <returns>The exception to throw.</returns>
	public static Exception OutOfMemory(string? message = "Out of memory.")
#if NET10_0_OR_GREATER
		=> new ExternalException(ObjectNotCreated, UnexpectedError);
#else
		=> message is null ? new OutOfMemoryException() : new OutOfMemoryException(message);
#endif
}
