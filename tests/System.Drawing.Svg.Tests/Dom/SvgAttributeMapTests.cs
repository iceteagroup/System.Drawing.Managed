// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public class SvgAttributeMapTests
{
	[Fact]
	public void SetReplacesInPlaceAndKeepsInsertionOrder()
	{
		var map = new SvgAttributeMap();
		map["fill"] = "red";
		map["stroke"] = "blue";
		map["fill"] = "green";
		map.Set("opacity", "0.5");

		Assert.Equal(3, map.Count);
		Assert.Equal("green", map["fill"]);
		Assert.Equal(new[] { "fill", "stroke", "opacity" }, map.Keys);
		Assert.Equal(new[] { "green", "blue", "0.5" }, map.Values);
		var pairs = new List<KeyValuePair<string, string>>();
		foreach (KeyValuePair<string, string> pair in map)
		{
			pairs.Add(pair);
		}

		Assert.Equal(new[] { new KeyValuePair<string, string>("fill", "green"), new("stroke", "blue"), new("opacity", "0.5") }, pairs);
	}

	[Fact]
	public void LookupsAreOrdinal()
	{
		var map = new SvgAttributeMap();
		map["viewBox"] = "0 0 1 1";
		Assert.True(map.ContainsKey("viewBox"));
		Assert.False(map.ContainsKey("viewbox"));
		Assert.False(map.TryGetValue("missing", out string? value));
		Assert.Null(value);
		Assert.Throws<KeyNotFoundException>(() => map["missing"]);
		Assert.Throws<ArgumentNullException>(() => map.Set(null!, "x"));
	}

	[Theory]
	[InlineData(SvgAttributeMap.IndexThreshold - 1)]
	[InlineData(SvgAttributeMap.IndexThreshold)]
	[InlineData(SvgAttributeMap.IndexThreshold + 1)]
	[InlineData(5000)]
	public void ManyEntriesStayConsistentAcrossTheIndexThreshold(int count)
	{
		var map = new SvgAttributeMap();
		for (int i = 0; i < count; i++)
		{
			map["a" + i] = "v" + i;
		}

		// Replacing keeps the count and the position, before and after the index exists.
		map["a0"] = "first";
		map["a" + (count - 1)] = "last";
		Assert.Equal(count, map.Count);
		for (int i = 1; i < count - 1; i++)
		{
			Assert.True(map.TryGetValue("a" + i, out string? value));
			Assert.Equal("v" + i, value);
		}

		Assert.Equal("first", map["a0"]);
		Assert.Equal("last", map["a" + (count - 1)]);
		Assert.Equal("a0", map.Keys.First());
		Assert.False(map.ContainsKey("a" + count));
	}

	[Fact]
	public void ClearEmptiesTheMapAndDropsTheIndex()
	{
		var map = new SvgAttributeMap();
		for (int i = 0; i < 40; i++)
		{
			map["k" + i] = "v";
		}

		map.Clear();
		Assert.Equal(0, map.Count);
		Assert.False(map.ContainsKey("k1"));
		Assert.Empty(map);

		map["x"] = "1";
		map["k1"] = "2";
		Assert.Equal(new[] { "x", "k1" }, map.Keys);
		Assert.Equal("2", map["k1"]);
	}
}
