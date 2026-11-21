// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using Xunit;

namespace System.Drawing.Svg.Tests;

public class SmokeTests
{
	[Fact]
	public void PixelBufferRoundTripsThroughLayer()
	{
		var buffer = new global::System.Drawing.Svg.Filters.SvgPixelBuffer(3, 2);
		int o = ((1 * 3) + 2) * 4;
		buffer.Data[o] = 0.5f;
		buffer.Data[o + 3] = 0.5f;
		using var layer = global::System.Drawing.Svg.Rendering.SvgLayer.FromBuffer(buffer);
		Assert.Equal(Color.FromArgb(128, 255, 0, 0), layer.Bitmap.GetPixel(2, 1));
		global::System.Drawing.Svg.Filters.SvgPixelBuffer back = layer.ToBuffer();
		Assert.Equal(128 / 255f, back.Data[o + 3], 5);
		Assert.Equal(128 / 255f, back.Data[o], 5);
	}

	[Fact]
	public void ElementTreeBasics()
	{
		var model = new SvgDocumentModel(new SvgLoadOptions());
		var root = new SvgElement("svg", SvgNames.SvgNamespace, model);
		var rect = new SvgElement("rect", SvgNames.SvgNamespace, model);
		rect.SetAttribute("xlink:href", "#a");
		root.AppendChild(rect);
		Assert.Same(root, rect.Parent);
		Assert.Equal("#a", rect.Href);
		Assert.True(rect.Is("rect"));
	}
}
