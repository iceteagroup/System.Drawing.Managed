// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using Xunit;

namespace System.Drawing.Engine.Tests.Paint;

public class GradientTablesTests
{
	[Fact]
	public void EveryGradientGetsItsOwnColours()
	{
		// More gradients than are kept, and twice: some come from the kept ones, others push each other out.
		for (int round = 0; round < 2; round++)
		{
			for (int i = 0; i < 200; i++)
			{
				var colors = new GradientColorBlend([0xFF000000u + (uint)(i / 4), 0x80FF8000u, 0xFF0000FFu], [0f, i % 2 == 0 ? 0.25f : 0.75f, 1f]);
				bool gamma = i % 4 >= 2;
				foreach ((int length, float first) in new[] { (1024, 0.5f / 1024), (1025, 0f) })
				{
					uint[] expected = new uint[length];
					GradientRamp.FromColorBlend(colors, gamma).Fill(expected, first, 1f / 1024);
					Assert.Equal(expected, GradientTables.Get(colors, gamma, length, first, 1f / 1024));
				}
			}
		}
	}

	[Fact]
	public void EqualGradientsShareATable()
	{
		uint[] table = GradientTables.Get(new GradientColorBlend([1, 2], [0f, 1f]), false, 1024, 0, 1f / 1024);
		Assert.Same(table, GradientTables.Get(new GradientColorBlend([1, 2], [0f, 1f]), false, 1024, 0, 1f / 1024));
	}
}
