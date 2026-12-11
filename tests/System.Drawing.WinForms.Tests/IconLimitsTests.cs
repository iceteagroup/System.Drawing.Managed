// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>The decoder limits of <see cref="Icon"/> follow the ones an application configures for all images.</summary>
public class IconLimitsTests
{
	[Fact]
	public void IconLimitsAreAtMostTheConfiguredOnes()
	{
		CodecLimits normal = Icon.CreateLimits(CodecLimits.Create(null, null));
		Assert.Equal(1L << 24, normal.MaxPixels);
		Assert.Equal(1L << 28, normal.MaxTotalBytes);

		CodecLimits lowered = Icon.CreateLimits(CodecLimits.Create(1000L, 5000L));
		Assert.Equal(1000, lowered.MaxPixels);
		Assert.Equal(5000, lowered.MaxTotalBytes);
		Assert.Equal(4096, lowered.MaxDimension);
		Assert.Equal(1024, lowered.MaxFrames);
	}
}
