// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.IO.Compression;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// The zlib stream of the net48 build (<see cref="ZlibCoreStream"/>, Polyfills/), against .NET's own
/// <see cref="ZLibStream"/> (zlib): the same data, the same errors, the same tolerance of short trailers.
/// </summary>
public class ZlibCoreStreamTests
{
	private static readonly int[] BufferSizes = { 1, 7, 4096, 1 << 20 };

	private static byte[] Data(int length, int seed, int noisy)
	{
		var random = new Random(seed);
		byte[] data = new byte[length];
		random.NextBytes(data.AsSpan(0, Math.Min(noisy, length)));
		for (int i = noisy; i < length; i++)
		{
			// Repeats at many distances (long matches, overlapping copies) and some literals.
			data[i] = (i % 97) < 5 ? (byte)random.Next(256) : data[i - 1 - (i % 300 % (i - noisy + 1))];
		}

		return data;
	}

	private static byte[] FrameworkCompress(byte[] data, CompressionLevel level)
	{
		using MemoryStream output = new();
		using (ZLibStream z = new(output, level, leaveOpen: true))
		{
			z.Write(data, 0, data.Length);
		}

		return output.ToArray();
	}

	private static byte[] CoreCompress(byte[] data, CompressionLevel level)
	{
		using MemoryStream output = new();
		using (ZlibCoreStream z = new(output, level, leaveOpen: true))
		{
			z.Write(data, 0, data.Length);
		}

		return output.ToArray();
	}

	private static (byte[] Data, Exception? Error) ReadAll(Stream z, int bufferSize)
	{
		using MemoryStream output = new();
		byte[] buffer = new byte[bufferSize];
		try
		{
			int n;
			while ((n = z.Read(buffer, 0, buffer.Length)) > 0)
			{
				output.Write(buffer, 0, n);
			}

			return (output.ToArray(), null);
		}
		catch (Exception e) when (e is IOException or InvalidDataException)
		{
			return (output.ToArray(), e);
		}
	}

	private static (byte[] Data, Exception? Error) Framework(byte[] file, int bufferSize = 1 << 16)
	{
		using ZLibStream z = new(new MemoryStream(file), CompressionMode.Decompress);
		return ReadAll(z, bufferSize);
	}

	private static (byte[] Data, Exception? Error) Core(byte[] file, int bufferSize = 1 << 16)
	{
		using ZlibCoreStream z = new(new MemoryStream(file), CompressionMode.Decompress);
		return ReadAll(z, bufferSize);
	}

	/// <summary>Asserts the same outcome: the same bytes, or an error of the same kind (data or I/O) from both.</summary>
	private static void AssertSame(byte[] file, string what)
	{
		(byte[] expected, Exception? expectedError) = Framework(file);
		(byte[] actual, Exception? actualError) = Core(file);
		if (expectedError is null)
		{
			Assert.True(actualError is null, $"{what}: {actualError?.GetType().Name} {actualError?.Message}");
			Assert.True(expected.AsSpan().SequenceEqual(actual), $"{what}: {actual.Length} bytes vs {expected.Length}");
		}
		else
		{
			Assert.True(actualError is not null, $"{what}: no error, the framework threw {expectedError.GetType().Name}");
			Assert.Equal(expectedError is InvalidDataException, actualError is InvalidDataException);
		}
	}

	private static byte[] WithHeader(byte[] file, int cmf, int flg)
	{
		// The flags with a valid check (FCHECK) for the CMF byte.
		flg &= 0xE0;
		flg += (31 - (((cmf << 8) | flg) % 31)) % 31;
		byte[] copy = (byte[])file.Clone();
		copy[0] = (byte)cmf;
		copy[1] = (byte)flg;
		return copy;
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(1, 1)]
	[InlineData(100, 100)]
	[InlineData(70_000, 3000)]
	[InlineData(300_000, 300_000)]
	[InlineData(1_500_000, 20_000)]
	public void DecompressesWhatTheFrameworkCompresses(int length, int noisy)
	{
		byte[] data = Data(length, length, noisy);
		foreach (CompressionLevel level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize })
		{
			byte[] file = FrameworkCompress(data, level);
			foreach (int size in BufferSizes)
			{
				if (size == 1 && length > 100_000)
				{
					continue;
				}

				(byte[] result, Exception? error) = Core(file, size);
				Assert.Null(error);
				Assert.True(data.AsSpan().SequenceEqual(result), $"{level}, buffer {size}");
			}
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(5)]
	[InlineData(200_000)]
	public void TheFrameworkDecompressesWhatItCompresses(int length)
	{
		byte[] data = Data(length, 3, 1000);
		foreach (CompressionLevel level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal })
		{
			byte[] file = CoreCompress(data, level);
			byte[] framework = FrameworkCompress(data, level);
			if (length == 0)
			{
				// An empty write makes a complete empty stream on .NET 8 (header, empty block, Adler-32 1); .NET 10 writes
				// nothing. The core follows .NET 8, so its header is compared with itself there.
				framework = framework.Length == 0 ? file : framework;
			}

			// The header of .NET's stream, and its Adler-32 trailer (big-endian) of the data.
			Assert.Equal(framework[0], file[0]);
			Assert.Equal(framework[1], file[1]);
			Assert.True(framework.AsSpan(framework.Length - 4).SequenceEqual(file.AsSpan(file.Length - 4)), $"{level} trailer");
			uint adler = Adler32.Compute(data);
			Assert.Equal(adler, (uint)((file[^4] << 24) | (file[^3] << 16) | (file[^2] << 8) | file[^1]));

			(byte[] result, Exception? error) = Framework(file);
			Assert.Null(error);
			Assert.True(data.AsSpan().SequenceEqual(result), level.ToString());
		}
	}

	[Fact]
	public void ACompressorNothingWasWrittenToStaysEmpty()
	{
		using MemoryStream output = new();
		using (new ZlibCoreStream(output, CompressionLevel.Optimal, leaveOpen: true))
		{
		}

		using MemoryStream framework = new();
		using (new ZLibStream(framework, CompressionLevel.Optimal, leaveOpen: true))
		{
		}

		Assert.Equal(framework.Length, output.Length);
		Assert.Equal(0, output.Length);
	}

	[Fact]
	public void AMismatchedChecksumThrows()
	{
		byte[] file = FrameworkCompress(Data(50_000, 9, 2000), CompressionLevel.Optimal);
		for (int i = 1; i <= 4; i++)
		{
			byte[] corrupt = (byte[])file.Clone();
			corrupt[^i] ^= 0x10;
			AssertSame(corrupt, $"trailer byte -{i}");
			foreach (int size in BufferSizes)
			{
				using ZlibCoreStream z = new(new MemoryStream(corrupt), CompressionMode.Decompress);
				(_, Exception? error) = ReadAll(z, size);
				Assert.IsType<InvalidDataException>(error);

				// Every read after the error throws too.
				Assert.Throws<InvalidDataException>(() => z.Read(new byte[16], 0, 16));
			}
		}
	}

	[Fact]
	public void AShortTrailerIsNotChecked()
	{
		// zlib checks the trailer only when its four bytes are there: a stream cut in it decodes completely, whatever
		// the bytes that remain; bytes after a complete trailer are ignored.
		byte[] data = Data(20_000, 4, 500);
		byte[] file = FrameworkCompress(data, CompressionLevel.Optimal);
		for (int cut = 1; cut <= 3; cut++)
		{
			byte[] shortened = file.AsSpan(0, file.Length - cut).ToArray();
			AssertSame(shortened, $"cut {cut}");
			shortened[^1] ^= 0xFF;
			AssertSame(shortened, $"cut {cut}, corrupt");
			Assert.True(data.AsSpan().SequenceEqual(Core(shortened).Data));
		}

		AssertSame(file.AsSpan(0, file.Length - 4).ToArray(), "no trailer");
		AssertSame([.. file, 1, 2, 3], "trailing bytes");
		AssertSame([.. file, .. file], "two streams");
	}

	[Fact]
	public void TruncatedStreamsReturnWhatDecodes()
	{
		foreach (CompressionLevel level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal })
		{
			byte[] file = FrameworkCompress(Data(40_000, 5, 3000), level);
			for (int length = 0; length < file.Length; length += length < 64 ? 1 : 97)
			{
				AssertSame(file.AsSpan(0, length).ToArray(), $"{level}, {length} of {file.Length} bytes");
			}
		}
	}

	[Fact]
	public void TheHeaderIsCheckedAsZlibDoes()
	{
		byte[] file = FrameworkCompress(Data(5000, 6, 100), CompressionLevel.Optimal);
		AssertSame(file, "valid");

		byte[] check = (byte[])file.Clone();
		check[1] ^= 1;
		AssertSame(check, "FCHECK");
		Assert.IsType<InvalidDataException>(Core(check).Error);

		AssertSame(WithHeader(file, 0x77, file[1]), "CM 7");
		AssertSame(WithHeader(file, 0x7F, file[1]), "CM 15");
		AssertSame(WithHeader(file, 0x88, file[1]), "CINFO 8");
		AssertSame(WithHeader(file, 0x68, file[1]), "CINFO 6");
		AssertSame(WithHeader(file, 0x08, file[1]), "CINFO 0");

		// A preset dictionary: an I/O error in .NET (ZLibException), not a data error.
		byte[] dictionary = WithHeader(file, 0x78, file[1] | 0x20);
		AssertSame(dictionary, "FDICT");
		Assert.IsAssignableFrom<IOException>(Core(dictionary).Error);

		AssertSame([], "empty");
		AssertSame([0x78], "one byte");
		AssertSame([0x78, 0x9C], "header only");
	}

	[Fact]
	public void CorruptDeflateDataFailsLikeZlib()
	{
		AssertSame([0x78, 0x9C, 0x07, 0, 0, 0, 0, 0], "block type 3");
		AssertSame([0x78, 0x01, 0x01, 5, 0, 0, 0, 1, 2, 3, 4, 5], "stored length check");
		AssertSame([0x78, 0x01, 0x01, 5, 0, 0xFA, 0xFF, 1, 2, 3, 4, 5], "stored, no trailer");

		// Random damage anywhere in streams of every block type: the same bytes, or an error from both.
		var random = new Random(77);
		foreach (CompressionLevel level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal })
		{
			byte[] file = FrameworkCompress(Data(30_000, 7, 2000), level);
			for (int n = 0; n < 400; n++)
			{
				byte[] corrupt = (byte[])file.Clone();
				int changes = random.Next(1, 4);
				for (int k = 0; k < changes; k++)
				{
					corrupt[random.Next(2, corrupt.Length)] ^= (byte)(1 << random.Next(8));
				}

				AssertSame(corrupt, $"{level} #{n}");
			}
		}
	}
}
