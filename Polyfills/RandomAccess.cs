// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;

namespace System.IO;

/// <summary>
/// Positional reads of .NET's <c>RandomAccess</c> for .NET Framework, through the <see cref="FileStream"/> that opened
/// the handle (<see cref="OpenRead"/>): the stream lives as long as its handle and serializes the reads.
/// </summary>
internal static class RandomAccess
{
	private static readonly ConditionalWeakTable<SafeFileHandle, FileStream> Streams = new();

	/// <summary>Opens a file for reading, shared for reading, with random access (<c>File.OpenHandle</c>).</summary>
	/// <param name="path">The path.</param>
	/// <returns>The handle; disposing it closes the file.</returns>
	public static SafeFileHandle OpenRead(string path)
	{
		FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
		SafeFileHandle handle = stream.SafeFileHandle;
		Streams.Add(handle, stream);
		return handle;
	}

	/// <summary>Returns the length of a file opened by <see cref="OpenRead"/>.</summary>
	/// <param name="handle">The handle.</param>
	/// <returns>The length in bytes.</returns>
	public static long GetLength(SafeFileHandle handle) => StreamOf(handle).Length;

	/// <summary>Reads bytes at an offset of a file opened by <see cref="OpenRead"/>.</summary>
	/// <param name="handle">The handle.</param>
	/// <param name="buffer">The destination.</param>
	/// <param name="fileOffset">The offset in the file.</param>
	/// <returns>The number of bytes read, 0 at the end of the file.</returns>
	public static int Read(SafeFileHandle handle, Span<byte> buffer, long fileOffset)
	{
		FileStream stream = StreamOf(handle);
		lock (stream)
		{
			stream.Position = fileOffset;
			return System.Drawing.Extensions.Read(stream, buffer);
		}
	}

	private static FileStream StreamOf(SafeFileHandle handle)
	{
		if (handle.IsClosed)
		{
			throw new ObjectDisposedException(nameof(handle));
		}

		return Streams.TryGetValue(handle, out FileStream? stream) ? stream : throw new ArgumentException("The handle was not opened by RandomAccess.OpenRead.", nameof(handle));
	}
}
