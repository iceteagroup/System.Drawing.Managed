// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// The <c>System.Drawing.Managed.MaxImagePixels</c> and <c>MaxImageBytes</c> AppContext values: they lower the default
/// decoder limits, are never above the built-in ones, and ignore what is not a positive number.
/// </summary>
public class CodecLimitsConfigurationTests
{
	private const long BuiltInPixels = 1L << 28;
	private const long BuiltInBytes = 2L << 30;

	static CodecLimitsConfigurationTests()
	{
		// CodecLimits.Default reads the AppContext once. Read it before any test sets the values, so that no test of this
		// class (or one running at the same time) can fix a configured value in it.
		_ = CodecLimits.Default;
	}

	[Fact]
	public void TheSwitchNamesAreThoseDocumented()
	{
		Assert.Equal("System.Drawing.Managed.MaxImagePixels", CodecLimits.MaxImagePixelsSwitch);
		Assert.Equal("System.Drawing.Managed.MaxImageBytes", CodecLimits.MaxImageBytesSwitch);
	}

	[Fact]
	public void WithoutConfigurationTheLimitsAreTheBuiltInOnes()
	{
		CodecLimits limits = CodecLimits.Create(null, null);
		Assert.Equal(BuiltInPixels, limits.MaxPixels);
		Assert.Equal(BuiltInBytes, limits.MaxTotalBytes);
	}

	[Fact]
	public void ValuesLowerTheLimitsWhateverTheirType()
	{
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000L, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create("1000000", null).MaxPixels);
		Assert.Equal(64L << 20, CodecLimits.Create(null, "67108864").MaxTotalBytes);
		Assert.Equal(BuiltInBytes, CodecLimits.Create("1000000", null).MaxTotalBytes);
	}

	[Fact]
	public void UnsignedAndFloatingPointValuesLowerTheLimits()
	{
		// AppContext.SetData takes any object: a number of any type works, as one a configuration file would give.
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000U, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000UL, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000D, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000.9D, null).MaxPixels);
		Assert.Equal(1_000_000, CodecLimits.Create(1_000_000F, null).MaxPixels);
		Assert.Equal(64L << 20, CodecLimits.Create(null, 67_108_864D).MaxTotalBytes);
		Assert.Equal(7, CodecLimits.Create((ushort)7, null).MaxPixels);
		Assert.Equal(7, CodecLimits.Create((short)7, null).MaxPixels);
	}

	[Theory]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	[InlineData(double.NegativeInfinity)]
	[InlineData(-1D)]
	[InlineData(0.5D)]
	[InlineData(1e300)]
	[InlineData(1.8e19)]
	public void NonFiniteNegativeAndTooLargeFloatingPointValuesAreIgnored(double value)
	{
		CodecLimits limits = CodecLimits.Create(value, value);
		Assert.Equal(BuiltInPixels, limits.MaxPixels);
		Assert.Equal(BuiltInBytes, limits.MaxTotalBytes);
		limits = CodecLimits.Create((float)value, (float)value);
		Assert.Equal(BuiltInPixels, limits.MaxPixels);
		Assert.Equal(BuiltInBytes, limits.MaxTotalBytes);
	}

	[Fact]
	public void UnsignedValuesAboveTheBuiltInLimitsAreIgnored()
	{
		Assert.Equal(BuiltInPixels, CodecLimits.Create(ulong.MaxValue, ulong.MaxValue).MaxPixels);
		Assert.Equal(BuiltInPixels, CodecLimits.Create(uint.MaxValue, null).MaxPixels);
		Assert.Equal(BuiltInBytes, CodecLimits.Create(null, ulong.MaxValue).MaxTotalBytes);
		Assert.Equal(BuiltInPixels, CodecLimits.Create(0U, null).MaxPixels);
	}

	[Theory]
	[InlineData("0")]
	[InlineData("-5")]
	[InlineData("many")]
	[InlineData("")]
	[InlineData("9999999999999")]
	[InlineData("99999999999999999999999")]
	public void ValuesThatDoNotLowerTheLimitsAreIgnored(object value)
	{
		CodecLimits limits = CodecLimits.Create(value, value);
		Assert.Equal(BuiltInPixels, limits.MaxPixels);
		Assert.Equal(BuiltInBytes, limits.MaxTotalBytes);
		Assert.Equal(BuiltInPixels, CodecLimits.Create(true, new object()).MaxPixels);
	}

	[Fact]
	public void TheAppContextDataIsReadAndParsed()
	{
		try
		{
			AppContext.SetData(CodecLimits.MaxImagePixelsSwitch, 123_456L);
			AppContext.SetData(CodecLimits.MaxImageBytesSwitch, "654321");
			CodecLimits limits = CodecLimits.Create(AppContext.GetData(CodecLimits.MaxImagePixelsSwitch), AppContext.GetData(CodecLimits.MaxImageBytesSwitch));
			Assert.Equal(123_456, limits.MaxPixels);
			Assert.Equal(654_321, limits.MaxTotalBytes);

			AppContext.SetData(CodecLimits.MaxImagePixelsSwitch, 98_765D);
			AppContext.SetData(CodecLimits.MaxImageBytesSwitch, double.NaN);
			limits = CodecLimits.Create(AppContext.GetData(CodecLimits.MaxImagePixelsSwitch), AppContext.GetData(CodecLimits.MaxImageBytesSwitch));
			Assert.Equal(98_765, limits.MaxPixels);
			Assert.Equal(BuiltInBytes, limits.MaxTotalBytes);
		}
		finally
		{
			AppContext.SetData(CodecLimits.MaxImagePixelsSwitch, null);
			AppContext.SetData(CodecLimits.MaxImageBytesSwitch, null);
		}
	}

	[Fact]
	public void TheDefaultLimitsAreReadOnce()
	{
		// The static constructor read the AppContext (which holds no value in this process) before this test: values set
		// later do not change the default limits, which the decoders share.
		CodecLimits before = CodecLimits.Default;
		long pixels = before.MaxPixels;
		long bytes = before.MaxTotalBytes;
		try
		{
			AppContext.SetData(CodecLimits.MaxImagePixelsSwitch, 4242L);
			AppContext.SetData(CodecLimits.MaxImageBytesSwitch, 4242L);
			Assert.Same(before, CodecLimits.Default);
			Assert.Equal(pixels, CodecLimits.Default.MaxPixels);
			Assert.Equal(bytes, CodecLimits.Default.MaxTotalBytes);
		}
		finally
		{
			AppContext.SetData(CodecLimits.MaxImagePixelsSwitch, null);
			AppContext.SetData(CodecLimits.MaxImageBytesSwitch, null);
		}
	}

	[Fact]
	public void LoweredLimitsRefuseLargerImages()
	{
		byte[] png = PngEncoder.Encode(PixelTestHelper.Random(64, 64, PixelLayout.Format24bppRgb, 1));
		CodecLimits pixels = CodecLimits.Create(1000L, null);
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, null, pixels));
		CodecLimits bytes = CodecLimits.Create(null, 1000L);
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, null, bytes));
		Assert.Single(PngDecoder.Decode(png, null, CodecLimits.Create(64L * 64, 1L << 20)).Frames);
	}
}
