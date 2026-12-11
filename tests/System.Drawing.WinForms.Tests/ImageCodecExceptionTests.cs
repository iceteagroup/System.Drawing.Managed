// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// What a decoder throws for malformed data reaches the caller as the exception GDI+ reports for an invalid image
/// (<see cref="OutOfMemoryException"/>, <see cref="ExternalException"/> from .NET 10), also when a check missed it.
/// </summary>
public class ImageCodecExceptionTests
{
	public static TheoryData<Exception> Malformed() => new()
	{
		new InvalidDataException(),
		new NotSupportedException(),
		new EndOfStreamException(),
		new OverflowException(),
		new ArgumentOutOfRangeException(),
		new IndexOutOfRangeException(),
		new NullReferenceException(),
		new InvalidCastException(),
		new DivideByZeroException(),
	};

	/// <summary>A PNG file (a signature the decoder is chosen by); the test decoder throws before it is read.</summary>
	private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

	/// <summary>
	/// Runs <paramref name="action"/> with a decoder that throws <paramref name="thrown"/> for every file, as a decoder
	/// does for malformed data it did not check for.
	/// </summary>
	private static void WithThrowingDecoder(Exception thrown, Action action)
	{
		ImageCodecs.TestDecoder = _ => throw thrown;
		try
		{
			action();
		}
		finally
		{
			ImageCodecs.TestDecoder = null;
		}
	}

	[Theory]
	[MemberData(nameof(Malformed))]
	public void MalformedDataExceptionsAreMapped(Exception thrown)
	{
		// The real mapping path: the loaders report the exception GDI+ reports for an invalid image, with the decoder's
		// exception as the cause.
		WithThrowingDecoder(thrown, () =>
		{
			ArgumentException fromStream = Assert.ThrowsAny<ArgumentException>(() => Image.FromStream(new MemoryStream(PngBytes)));
			Assert.Same(thrown, fromStream.InnerException ?? fromStream);
			Assert.ThrowsAny<ArgumentException>(() => new Bitmap(new MemoryStream(PngBytes)));
		});

		string path = Path.GetTempFileName();
		try
		{
			File.WriteAllBytes(path, PngBytes);
			WithThrowingDecoder(thrown, () => Assert.Throws<StatusOutOfMemoryException>(() => Image.FromFile(path)));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[MemberData(nameof(Malformed))]
	public void TheMappingPredicateAcceptsMalformedDataExceptions(Exception thrown) => Assert.True(ImageCodecs.IsMalformedData(thrown));

	[Fact]
	public void AFailedAllocationIsNotReportedAsInvalidData()
	{
		Assert.False(ImageCodecs.IsMalformedData(new OutOfMemoryException()));
		Assert.False(ImageCodecs.IsMalformedData(new InvalidOperationException()));

		// And through the loaders: the exception reaches the caller unchanged.
		OutOfMemoryException outOfMemory = new();
		WithThrowingDecoder(outOfMemory, () => Assert.Same(outOfMemory, Assert.Throws<OutOfMemoryException>(() => Image.FromStream(new MemoryStream(PngBytes)))));
		InvalidOperationException invalid = new();
		WithThrowingDecoder(invalid, () => Assert.Same(invalid, Assert.Throws<InvalidOperationException>(() => Image.FromStream(new MemoryStream(PngBytes)))));
	}

	[Fact]
	public void RandomDataBehindEverySignatureOnlyThrowsTheDocumentedException()
	{
		byte[][] signatures =
		[
			[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
			[0xFF, 0xD8, 0xFF, 0xE0],
			"GIF89a"u8.ToArray(),
			"BM"u8.ToArray(),
			[0, 0, 1, 0, 1, 0],
			[0x49, 0x49, 0x2A, 0],
			[0x4D, 0x4D, 0, 0x2A],
			"RIFF\0\0\0\0WEBPVP8 "u8.ToArray(),
			[0, 0, 0, 0x1C, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'a', (byte)'v', (byte)'i', (byte)'f'],
		];
		var random = new Random(4711);
		foreach (byte[] signature in signatures)
		{
			for (int i = 0; i < 40; i++)
			{
				byte[] data = new byte[signature.Length + random.Next(16, 400)];
				random.NextBytes(data);
				signature.CopyTo(data, 0);
				try
				{
					using Image image = Image.FromStream(new MemoryStream(data));
				}
				catch (Exception e) when (e is ArgumentException or OutOfMemoryException or ExternalException)
				{
					// The documented exceptions for an image that is not valid (FromStream: ArgumentException).
				}
			}
		}
	}
}
