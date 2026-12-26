// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>How the samples of two layers are combined.</summary>
internal enum JxlLayerMode
{
	/// <summary>Those of the background are kept.</summary>
	None = 0,

	/// <summary>Those of the foreground replace them.</summary>
	Replace = 1,

	/// <summary>They are added.</summary>
	Add = 2,

	/// <summary>They are multiplied.</summary>
	Multiply = 3,

	/// <summary>The foreground is drawn over the background with its alpha.</summary>
	BlendAbove = 4,

	/// <summary>The background is drawn over the foreground with its alpha.</summary>
	BlendBelow = 5,

	/// <summary>The foreground is multiplied with its alpha and added.</summary>
	WeightedAddAbove = 6,

	/// <summary>The background is multiplied with its alpha and added to the foreground.</summary>
	WeightedAddBelow = 7,
}

/// <summary>How a channel of two layers is combined.</summary>
/// <param name="Mode">The mode.</param>
/// <param name="AlphaChannel">The extra channel that holds the alpha.</param>
/// <param name="Clamp">Whether the alpha, or factor, is limited to 0 to 1.</param>
internal readonly record struct JxlLayerBlending(JxlLayerMode Mode, int AlphaChannel, bool Clamp);

/// <summary>A layer: planes, some of which may be missing (zeros), and a position in them.</summary>
/// <param name="Planes">The color planes and those of the extra channels.</param>
/// <param name="X">The first column.</param>
/// <param name="Y">The row.</param>
internal readonly record struct JxlLayer(JxlPlane?[] Planes, int X, int Y);

/// <summary>Combines the rows of two layers: a frame and what is below it, or a patch and the frame it is drawn on.</summary>
internal sealed class JxlBlender
{
	private const int ColorChannels = 3;

	private readonly JxlExtraChannel[] extraChannels;
	private readonly bool hasAlpha;
	private readonly int width;
	private readonly float[] results;
	private readonly float[] zeros;

	/// <summary>Creates a blender. It holds buffers, so each thread needs its own.</summary>
	/// <param name="extraChannels">The extra channels of the image.</param>
	/// <param name="width">The largest number of samples that are blended at once.</param>
	public JxlBlender(JxlExtraChannel[] extraChannels, int width)
	{
		this.extraChannels = extraChannels;
		this.hasAlpha = Array.Exists(extraChannels, c => c.Type == JxlExtraChannelType.Alpha);
		this.width = width;
		this.results = new float[checked((ColorChannels + extraChannels.Length) * width)];
		this.zeros = new float[width];
	}

	/// <summary>Combines a row of two layers.</summary>
	/// <param name="background">The background.</param>
	/// <param name="foreground">The foreground.</param>
	/// <param name="target">Where the result is written: it may be one of the layers.</param>
	/// <param name="count">The number of samples.</param>
	/// <param name="color">How the colors are combined.</param>
	/// <param name="extra">How each extra channel is combined.</param>
	public void Blend(in JxlLayer background, in JxlLayer foreground, in JxlLayer target, int count, JxlLayerBlending color, ReadOnlySpan<JxlLayerBlending> extra)
	{
		for (int i = 0; i < this.extraChannels.Length; i++)
		{
			this.BlendChannel(background, foreground, ColorChannels + i, extra[i], count);
		}

		if (color.Mode >= JxlLayerMode.BlendAbove && !this.hasAlpha)
		{
			color = color with { Mode = color.Mode >= JxlLayerMode.WeightedAddAbove ? JxlLayerMode.Add : JxlLayerMode.Replace };
		}

		for (int c = 0; c < ColorChannels; c++)
		{
			this.BlendChannel(background, foreground, c, color, count);
		}

		if (color.Mode is JxlLayerMode.BlendAbove or JxlLayerMode.BlendBelow)
		{
			// Blending the colors also sets the alpha, whatever the mode of the alpha channel is.
			this.BlendChannel(background, foreground, ColorChannels + color.AlphaChannel, color, count);
		}

		for (int c = 0; c < ColorChannels + this.extraChannels.Length; c++)
		{
			this.Result(c, count).CopyTo(target.Planes[c]!.Row(target.Y).Slice(target.X));
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static float Clamp(float value) => value < 0 ? 0 : value > 1 ? 1 : value;

	private static void Over(ReadOnlySpan<float> below, ReadOnlySpan<float> belowAlpha, ReadOnlySpan<float> above, ReadOnlySpan<float> aboveAlpha, Span<float> result, bool isAssociated, bool clamp)
	{
		for (int x = 0; x < result.Length; x++)
		{
			float alpha = clamp ? Clamp(aboveAlpha[x]) : aboveAlpha[x];
			if (isAssociated)
			{
				result[x] = above[x] + (below[x] * (1f - alpha));
			}
			else
			{
				float newAlpha = 1f - ((1f - alpha) * (1f - belowAlpha[x]));
				float scale = newAlpha > 0 ? 1f / newAlpha : 0f;
				result[x] = ((above[x] * alpha) + (below[x] * belowAlpha[x] * (1f - alpha))) * scale;
			}
		}
	}

	private static void OverAlpha(ReadOnlySpan<float> below, ReadOnlySpan<float> above, Span<float> result, bool clamp)
	{
		for (int x = 0; x < result.Length; x++)
		{
			float alpha = clamp ? Clamp(above[x]) : above[x];
			result[x] = 1f - ((1f - alpha) * (1f - below[x]));
		}
	}

	private Span<float> Result(int channel, int count) => this.results.AsSpan(channel * this.width, count);

	private ReadOnlySpan<float> Row(in JxlLayer layer, int channel, int count) =>
		layer.Planes[channel] is JxlPlane plane ? plane.Row(layer.Y).Slice(layer.X, count) : this.zeros.AsSpan(0, count);

	private void BlendChannel(in JxlLayer background, in JxlLayer foreground, int channel, JxlLayerBlending blending, int count)
	{
		ReadOnlySpan<float> back = this.Row(background, channel, count);
		ReadOnlySpan<float> front = this.Row(foreground, channel, count);
		Span<float> result = this.Result(channel, count);
		int alpha = ColorChannels + blending.AlphaChannel;
		switch (blending.Mode)
		{
			case JxlLayerMode.None:
				back.CopyTo(result);
				break;
			case JxlLayerMode.Replace:
				front.CopyTo(result);
				break;
			case JxlLayerMode.Add:
				for (int x = 0; x < result.Length; x++)
				{
					result[x] = back[x] + front[x];
				}

				break;
			case JxlLayerMode.Multiply:
				for (int x = 0; x < result.Length; x++)
				{
					result[x] = back[x] * (blending.Clamp ? Clamp(front[x]) : front[x]);
				}

				break;
			default:
				bool isAbove = blending.Mode is JxlLayerMode.BlendAbove or JxlLayerMode.WeightedAddAbove;
				ReadOnlySpan<float> below = isAbove ? back : front;
				ReadOnlySpan<float> above = isAbove ? front : back;
				ReadOnlySpan<float> aboveAlpha = this.Row(isAbove ? foreground : background, alpha, count);
				if (blending.Mode is JxlLayerMode.BlendAbove or JxlLayerMode.BlendBelow)
				{
					if (channel == alpha)
					{
						OverAlpha(below, above, result, blending.Clamp);
					}
					else
					{
						Over(below, this.Row(isAbove ? background : foreground, alpha, count), above, aboveAlpha, result, this.extraChannels[blending.AlphaChannel].AlphaAssociated, blending.Clamp);
					}
				}
				else if (channel == alpha)
				{
					below.CopyTo(result);
				}
				else
				{
					for (int x = 0; x < result.Length; x++)
					{
						result[x] = below[x] + (above[x] * (blending.Clamp ? Clamp(aboveAlpha[x]) : aboveAlpha[x]));
					}
				}

				break;
		}
	}
}
