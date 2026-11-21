// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;
using Xunit;

namespace System.Drawing.Icons.Tests;

/// <summary>
/// The design-time part of <see cref="FontConverter"/> follows System.Drawing.Common (no application-specific
/// property names or defaults).
/// </summary>
public class FontConverterTests
{
	[Fact]
	public void CreateInstanceReadsTheFontProperties()
	{
		FontConverter converter = new();
		Assert.True(converter.GetCreateInstanceSupported(null));
		using Font font = (Font)converter.CreateInstance(null, new Hashtable
		{
			["Name"] = "Arial", ["Size"] = 12F, ["Unit"] = GraphicsUnit.Pixel, ["Bold"] = true, ["Underline"] = true,
		});
		// Arial where it is installed, else the embedded Liberation Sans that stands in for it.
		using Font arial = new("Arial", 12F);
		Assert.Equal(arial.Name, font.Name);
		Assert.Equal(12F, font.Size);
		Assert.Equal(GraphicsUnit.Pixel, font.Unit);
		Assert.Equal(FontStyle.Bold | FontStyle.Underline, font.Style);

		using Font defaults = (Font)converter.CreateInstance(null, new Hashtable());
		Assert.Equal(8F, defaults.Size);
		Assert.Equal(GraphicsUnit.Point, defaults.Unit);
		Assert.Equal(FontStyle.Regular, defaults.Style);
		Assert.Throws<ArgumentNullException>(() => converter.CreateInstance(null, null!));
	}

	[Fact]
	public void PropertiesStartWithNameSizeUnit()
	{
		using Font font = new("Arial", 10F);
		PropertyDescriptorCollection properties = new FontConverter().GetProperties(null, font, null)!;
		Assert.Equal(new[] { "Name", "Size", "Unit" }, properties.Cast<PropertyDescriptor>().Take(3).Select(p => p.Name));
		Assert.DoesNotContain(properties.Cast<PropertyDescriptor>(), p => p.DisplayName == "Family");
	}
}
