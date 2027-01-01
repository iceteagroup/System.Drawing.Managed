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

	/// <summary>The entries that are calculated four at once are those calculated alone.</summary>
	[Fact]
	public void ATableHasTheColoursOfItsPlaces()
	{
		var random = new Random(5);
		for (int round = 0; round < 60; round++)
		{
			int stops = 2 + (round % 5);
			uint[] colors = new uint[stops];
			float[] positions = new float[stops];
			for (int i = 0; i < stops; i++)
			{
				colors[i] = (uint)random.Next(0x1000000) | (random.Next(5) == 0 ? 0x80000000u : 0xFF000000u);
				positions[i] = i == stops - 1 ? 1 : i == 0 ? 0 : random.Next(8) == 0 ? positions[i - 1] : positions[i - 1] + ((1 - positions[i - 1]) * (float)random.NextDouble());
			}

			GradientRamp ramp = round % 3 == 0
				? GradientRamp.FromColors(colors[0], colors[1], new GradientBlend([0f, 1.5f, -0.5f, 1f], [0f, 0.2f, 0.7f, 1f]), false)
				: GradientRamp.FromColorBlend(new GradientColorBlend(colors, positions), round % 7 == 0);
			float first = (round % 4) * -0.1f, step = 1f / (100 + (50 * (round % 6)));
			uint[] table = new uint[301], expected = new uint[table.Length];
			ramp.Fill(table, first, step);
			for (int i = 0; i < table.Length; i++)
			{
				expected[i] = ramp.Evaluate(first + (i * step));
			}

			Assert.Equal(expected, table);
		}
	}
}
