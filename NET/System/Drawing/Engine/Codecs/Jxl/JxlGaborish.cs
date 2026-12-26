// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The Gaborish filter: a slight blur over 3 x 3 samples that hides block edges (ISO/IEC 18181-1, J.2).</summary>
internal static unsafe class JxlGaborish
{
	/// <summary>Filters the color planes.</summary>
	/// <param name="planes">The planes; the first three are replaced.</param>
	/// <param name="spare">Planes of the same size to write to, exchanged with the planes; null for new ones.</param>
	/// <param name="weights">The weights of the edge and corner neighbors per color channel.</param>
	public static void Apply(JxlPlane[] planes, JxlPlane?[] spare, float[] weights)
	{
		for (int c = 0; c < 3; c++)
		{
			float scale = 1f / (1f + (4 * (weights[2 * c] + weights[(2 * c) + 1])));
			JxlPlane target = spare[c] ?? JxlPlane.CreateUninitialized(planes[c].Width, planes[c].Height);
			Apply(planes[c], target, scale, weights[2 * c] * scale, weights[(2 * c) + 1] * scale);
			spare[c] = planes[c];
			planes[c] = target;
		}
	}

	private static void Apply(JxlPlane source, JxlPlane target, float center, float edge, float corner)
	{
		source.ExtendRows(1);
		ParallelRows.For(0, source.Height, source.Width * 2L, y =>
		{
			fixed (float* sourceSamples = source.Samples, targetSamples = target.Samples)
			{
				float* top = sourceSamples + source.MirroredStart(y - 1);
				float* middle = sourceSamples + source.Start(y);
				float* bottom = sourceSamples + source.MirroredStart(y + 1);
				float* to = targetSamples + target.Start(y);
				for (int x = 0; x < source.Width; x += Vector<float>.Count)
				{
					Vector<float> edges = JxlPlane.Load(middle + x - 1) + JxlPlane.Load(middle + x + 1) + (JxlPlane.Load(top + x) + JxlPlane.Load(bottom + x));
					Vector<float> corners = JxlPlane.Load(top + x - 1) + JxlPlane.Load(top + x + 1) + (JxlPlane.Load(bottom + x - 1) + JxlPlane.Load(bottom + x + 1));
					JxlPlane.Store(to + x, (corners * corner) + (edges * edge) + (JxlPlane.Load(middle + x) * center));
				}
			}
		});
	}
}
