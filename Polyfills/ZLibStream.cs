// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.IO.Compression;

/// <summary>
/// The zlib stream (RFC 1950) of .NET 6 and later for .NET Framework, with the behaviour of .NET's: the header and
/// the Adler-32 trailer are checked when decompressing and written when compressing. The implementation is
/// <see cref="ZlibCoreStream"/>, which the tests also run on .NET against the framework's own stream.
/// </summary>
internal sealed class ZLibStream : ZlibCoreStream
{
	/// <summary>Initializes a new instance of the <see cref="ZLibStream"/> class.</summary>
	/// <param name="stream">The underlying stream.</param>
	/// <param name="mode">Whether to compress or decompress.</param>
	/// <param name="leaveOpen">Whether disposing this stream leaves <paramref name="stream"/> open.</param>
	public ZLibStream(Stream stream, CompressionMode mode, bool leaveOpen = false)
		: base(stream, mode, leaveOpen)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ZLibStream"/> class that compresses.</summary>
	/// <param name="stream">The underlying stream.</param>
	/// <param name="level">The compression level.</param>
	/// <param name="leaveOpen">Whether disposing this stream leaves <paramref name="stream"/> open.</param>
	public ZLibStream(Stream stream, CompressionLevel level, bool leaveOpen = false)
		: base(stream, level, leaveOpen)
	{
	}
}
