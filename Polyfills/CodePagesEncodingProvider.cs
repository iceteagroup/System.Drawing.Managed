// Copyright (c) Ice Tea Group LLC.

namespace System.Text;

/// <summary>
/// The code page provider of .NET for .NET Framework, where every Windows code page is built in: it returns
/// <see cref="Encoding.GetEncoding(int)"/>.
/// </summary>
internal sealed class CodePagesEncodingProvider : EncodingProvider
{
	private CodePagesEncodingProvider()
	{
	}

	/// <summary>Gets the provider.</summary>
	public static CodePagesEncodingProvider Instance { get; } = new();

	/// <inheritdoc/>
	public override Encoding? GetEncoding(int codepage)
	{
		try
		{
			return Encoding.GetEncoding(codepage);
		}
		catch (Exception e) when (e is ArgumentException or NotSupportedException)
		{
			return null;
		}
	}

	/// <inheritdoc/>
	public override Encoding? GetEncoding(int codepage, EncoderFallback encoderFallback, DecoderFallback decoderFallback)
	{
		try
		{
			return Encoding.GetEncoding(codepage, encoderFallback, decoderFallback);
		}
		catch (Exception e) when (e is ArgumentException or NotSupportedException)
		{
			return null;
		}
	}

	/// <inheritdoc/>
	public override Encoding? GetEncoding(string name)
	{
		try
		{
			return Encoding.GetEncoding(name);
		}
		catch (Exception e) when (e is ArgumentException or NotSupportedException)
		{
			return null;
		}
	}
}
