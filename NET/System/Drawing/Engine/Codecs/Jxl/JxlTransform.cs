// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>A reversible transform of a modular image (ISO/IEC 18181-1, H.6).</summary>
internal abstract class JxlTransform
{
	/// <summary>Reads a transform.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The transform.</returns>
	public static JxlTransform Read(JxlBitReader reader) => reader.ReadBits(2) switch
	{
		0 => new JxlColorDecorrelation(reader),
		1 => new JxlPalette(reader),
		2 => new JxlSqueeze(reader),
		_ => throw new InvalidDataException("A JPEG XL transform is invalid."),
	};

	/// <summary>Changes the list of channels to that of the transformed image.</summary>
	/// <param name="image">The image.</param>
	public abstract void Prepare(JxlModularImage image);

	/// <summary>Undoes the transform.</summary>
	/// <param name="image">The image.</param>
	/// <param name="parameters">The parameters of the weighted predictor.</param>
	public abstract void Undo(JxlModularImage image, JxlWeightedParameters parameters);

	/// <summary>Reads the index of a channel.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The index.</returns>
	protected static int ReadChannel(JxlBitReader reader) => (int)reader.ReadU32(0, 3, 8, 6, 72, 10, 1096, 13);

	/// <summary>Throws unless channels exist and all have the same layout.</summary>
	/// <param name="image">The image.</param>
	/// <param name="first">The first channel.</param>
	/// <param name="count">The number of channels.</param>
	protected static void CheckChannels(JxlModularImage image, int first, int count)
	{
		bool isValid = first + count <= image.Channels.Count && (first >= image.MetaChannels || first + count <= image.MetaChannels);
		for (int i = 1; isValid && i < count; i++)
		{
			isValid = image.Channels[first].HasLayoutOf(image.Channels[first + i]);
		}

		if (!isValid)
		{
			throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
		}
	}
}

/// <summary>Undoes a reversible color transform of three channels.</summary>
internal sealed class JxlColorDecorrelation : JxlTransform
{
	private readonly int first;
	private readonly int type;

	/// <summary>Reads the transform.</summary>
	/// <param name="reader">The reader.</param>
	public JxlColorDecorrelation(JxlBitReader reader)
	{
		this.first = ReadChannel(reader);
		this.type = (int)reader.ReadU32(6, 0, 0, 2, 2, 4, 10, 6);
		if (this.type >= 42)
		{
			throw new InvalidDataException("A JPEG XL transform is invalid.");
		}
	}

	/// <inheritdoc/>
	public override void Prepare(JxlModularImage image) => CheckChannels(image, this.first, 3);

	/// <inheritdoc/>
	public override void Undo(JxlModularImage image, JxlWeightedParameters parameters)
	{
		CheckChannels(image, this.first, 3);
		JxlChannel channel0 = image.Channels[this.first];
		JxlChannel channel1 = image.Channels[this.first + 1];
		JxlChannel channel2 = image.Channels[this.first + 2];
		int width = channel0.Width;
		int kind = this.type % 7;
		if (kind != 0 && !channel0.IsEmpty)
		{
			int[] samples0 = channel0.Samples;
			int[] samples1 = channel1.Samples;
			int[] samples2 = channel2.Samples;
			ParallelRows.For(0, channel0.Height, width * 2L, y => UndoRow(kind, samples0.AsSpan(y * width, width), samples1.AsSpan(y * width, width), samples2.AsSpan(y * width, width)));
		}

		int permutation = this.type / 7;
		image.Channels[this.first + (permutation % 3)] = channel0;
		image.Channels[this.first + ((permutation + 1 + (permutation / 3)) % 3)] = channel1;
		image.Channels[this.first + ((permutation + 2 - (permutation / 3)) % 3)] = channel2;
	}

	private static unsafe void UndoRow(int kind, Span<int> row0, Span<int> row1, Span<int> row2)
	{
		int width = row0.Length;
		int second = kind >> 1;
		bool third = (kind & 1) != 0;
		fixed (int* p0 = row0, p1 = row1, p2 = row2)
		{
			int x = 0;
#if NET
			if (SimdMath.UseVectorBasic)
			{
				for (; x <= width - Vector<int>.Count; x += Vector<int>.Count)
				{
					Vector<int> a = Unsafe.ReadUnaligned<Vector<int>>(p0 + x);
					Vector<int> b = Unsafe.ReadUnaligned<Vector<int>>(p1 + x);
					Vector<int> c = Unsafe.ReadUnaligned<Vector<int>>(p2 + x);
					if (kind == 6)
					{
						Vector<int> t = a - Vector.ShiftRightArithmetic(c, 1);
						Vector<int> green = c + t;
						c = t - Vector.ShiftRightArithmetic(b, 1);
						a = c + b;
						b = green;
					}
					else
					{
						c = third ? c + a : c;
						b = second == 1 ? b + a : second == 2 ? b + Vector.ShiftRightArithmetic(a + c, 1) : b;
					}

					Unsafe.WriteUnaligned(p0 + x, a);
					Unsafe.WriteUnaligned(p1 + x, b);
					Unsafe.WriteUnaligned(p2 + x, c);
				}
			}
#endif

			for (; x < width; x++)
			{
				int a = p0[x];
				int b = p1[x];
				int c = p2[x];
				if (kind == 6)
				{
					// YCoCg.
					int t = a - (c >> 1);
					int green = c + t;
					c = t - (b >> 1);
					a = c + b;
					b = green;
				}
				else
				{
					c = third ? c + a : c;
					b = second == 1 ? b + a : second == 2 ? b + ((a + c) >> 1) : b;
				}

				p0[x] = a;
				p1[x] = b;
				p2[x] = c;
			}
		}
	}
}

/// <summary>Replaces indices by the colors of a palette, some of which are added to predictions.</summary>
internal sealed unsafe class JxlPalette : JxlTransform
{
	private const int SmallCube = 4;
	private const int LargeCube = 5;
	private const int LargeCubeOffset = SmallCube * SmallCube * SmallCube;

	/// <summary>The differences negative indices stand for; every second one is negated.</summary>
	private static readonly short[] Deltas =
	{
		0, 0, 0, 4, 4, 4, 11, 0, 0, 0, 0, -13, 0, -12, 0, -10, -10, -10, -18, -18, -18, -27, -27, -27,
		-18, -18, 0, 0, 0, -32, -32, 0, 0, -37, -37, -37, 0, -32, -32, 24, 24, 45, 50, 50, 50, -45, -24, -24,
		-24, -45, -45, 0, -24, -24, -34, -34, 0, -24, 0, -24, -45, -45, -24, 64, 64, 64, -32, 0, -32, 0, -32, 0,
		-32, 0, 32, -24, -45, -24, 45, 24, 45, 24, -24, -45, -45, -24, 24, 80, 80, 80, 64, 0, 0, 0, 0, -64,
		0, -64, -64, -24, -24, 45, 96, 96, 96, 64, 64, 0, 45, -24, -24, 34, -34, 0, 112, 112, 112, 24, -45, -45,
		45, 45, -24, 0, -32, 32, 24, -24, 45, 0, 96, 96, 45, -24, 24, 24, -45, -24, -24, -45, 24, 0, -64, 0,
		96, 0, 0, 128, 128, 128, 64, 0, 64, 144, 144, 144, 96, 96, 0, -36, -36, 36, 45, -24, -45, 45, -45, -24,
		0, 0, -96, 0, 128, 128, 0, 96, 0, 45, 24, -45, -128, 0, 0, 24, -45, 24, -45, 24, -45, 64, 0, -64,
		64, -64, -64, 96, 0, 96, 45, -45, 24, 24, 45, -45, 64, 64, -64, 128, 128, 0, 0, 0, -128, -24, 45, -45,
	};

	private readonly int first;
	private readonly int channels;
	private readonly int colors;
	private readonly int deltas;
	private readonly JxlPredictor predictor;

	/// <summary>Reads the transform.</summary>
	/// <param name="reader">The reader.</param>
	public JxlPalette(JxlBitReader reader)
	{
		this.first = ReadChannel(reader);
		this.channels = (int)reader.ReadU32(1, 0, 3, 0, 4, 0, 1, 13);
		this.colors = (int)reader.ReadU32(0, 8, 256, 10, 1280, 12, 5376, 16);
		this.deltas = (int)reader.ReadU32(0, 0, 1, 8, 257, 10, 1281, 16);
		this.predictor = (JxlPredictor)reader.ReadBits(4);
		if ((int)this.predictor >= JxlModularTree.PredictorCount)
		{
			throw new InvalidDataException("A JPEG XL transform is invalid.");
		}
	}

	/// <inheritdoc/>
	public override void Prepare(JxlModularImage image)
	{
		CheckChannels(image, this.first, this.channels);
		image.MetaChannels += this.first >= image.MetaChannels ? 1 : 2 - this.channels;
		image.Channels.RemoveRange(this.first + 1, this.channels - 1);
		image.Channels.Insert(0, new JxlChannel(this.colors + this.deltas, this.channels, -1, -1));
	}

	/// <inheritdoc/>
	public override void Undo(JxlModularImage image, JxlWeightedParameters parameters)
	{
		JxlChannel palette = image.Channels[0];
		int index = this.first + 1;
		JxlChannel indices = image.Channels[index];
		JxlChannel[] results = new JxlChannel[this.channels];
		results[0] = indices;
		for (int c = 1; c < results.Length; c++)
		{
			results[c] = new JxlChannel(indices.Width, indices.Height, indices.HShift, indices.VShift);
			image.Channels.Insert(index + c, results[c]);
		}

		int bitDepth = Math.Min(image.BitDepth, 24);
		if (!indices.IsEmpty)
		{
			if (this.deltas == 0 && this.predictor == JxlPredictor.Zero)
			{
				ParallelRows.For(0, indices.Height, indices.Width * (long)this.channels, y => this.UndoRow(palette, results, y, bitDepth));
			}
			else
			{
				int[] copy = (int[])indices.Samples.Clone();
				ParallelRows.For(0, results.Length, copy.Length, c => this.UndoPredicted(palette, copy, results[c], c, bitDepth, parameters));
			}
		}

		image.MetaChannels -= index >= image.MetaChannels ? 1 : 2 - this.channels;
		image.Channels.RemoveAt(0);
	}

	private static int Color(JxlChannel palette, int index, int channel, int bitDepth)
	{
		if (index >= 0 && index < palette.Width)
		{
			return palette.Samples[(channel * palette.Width) + index];
		}

		if (channel >= 3)
		{
			return 0;
		}

		if (index < 0)
		{
			index = -(index + 1) % (1 + (2 * ((Deltas.Length / 3) - 1)));
			int delta = Deltas[(((index + 1) >> 1) * 3) + channel];
			delta = (index & 1) != 0 ? delta : -delta;
			return bitDepth > 8 ? delta << (bitDepth - 8) : delta;
		}

		index -= palette.Width;
		long max = (1L << bitDepth) - 1;
		if (index < LargeCubeOffset)
		{
			return (int)((((index >> (channel * 2)) % SmallCube) * max) >> 2) + (1 << Math.Max(0, bitDepth - 3));
		}

		index -= LargeCubeOffset;
		index = channel == 0 ? index : channel == 1 ? index / LargeCube : index / (LargeCube * LargeCube);
		return (int)(((index % LargeCube) * max) >> 2);
	}

	private void UndoRow(JxlChannel palette, JxlChannel[] results, int y, int bitDepth)
	{
		int width = results[0].Width;
		Span<int> indices = results[0].Samples.AsSpan(y * width, width);
		for (int c = results.Length - 1; c >= 0; c--)
		{
			Span<int> output = results[c].Samples.AsSpan(y * width, width);
			ReadOnlySpan<int> colors = palette.Samples.AsSpan(c * palette.Width, palette.Width);
			for (int x = 0; x < indices.Length; x++)
			{
				int index = indices[x];
				if (results.Length == 1)
				{
					index = Math.Max(0, Math.Min(index, palette.Width - 1));
				}

				output[x] = (uint)index < (uint)colors.Length ? colors[index] : Color(palette, index, c, bitDepth);
			}
		}
	}

	private void UndoPredicted(JxlChannel palette, int[] indices, JxlChannel result, int channel, int bitDepth, JxlWeightedParameters parameters)
	{
		int width = result.Width;
		JxlWeightedPredictor? weighted = this.predictor == JxlPredictor.Weighted ? new JxlWeightedPredictor(parameters, width) : null;
		JxlNeighbors near = default;
		fixed (int* samples = result.Samples)
		{
			for (int y = 0; y < result.Height; y++)
			{
				int* row = samples + ((long)y * width);
				for (int x = 0; x < width; x++)
				{
					int index = indices[(y * width) + x];
					long value = Color(palette, index, channel, bitDepth);
					if (weighted is not null || index < this.deltas)
					{
						near.Load(row, x, y, width);
						long prediction = weighted?.Predict(x, near.Top, near.Left, near.TopRight, near.TopLeft, near.TopTop) ?? 0;
						value += index < this.deltas ? near.Predict(this.predictor, prediction) : 0;
					}

					row[x] = (int)value;
					weighted?.Update(x, row[x]);
				}

				weighted?.NextRow();
			}
		}
	}
}

/// <summary>Joins channels of half the width or height with the channels that hold the differences.</summary>
internal sealed unsafe class JxlSqueeze : JxlTransform
{
	private const int MaxPreviewSize = 8;

	/// <summary>The number of columns that are joined vertically at once.</summary>
	private const int SliceWidth = 256;

	private readonly List<Step> steps = new();

	/// <summary>Reads the transform.</summary>
	/// <param name="reader">The reader.</param>
	public JxlSqueeze(JxlBitReader reader)
	{
		uint count = reader.ReadU32(0, 0, 1, 4, 9, 6, 41, 8);
		for (uint i = 0; i < count; i++)
		{
			bool isHorizontal = reader.ReadBool();
			bool isInPlace = reader.ReadBool();
			int first = ReadChannel(reader);
			this.steps.Add(new Step(isHorizontal, isInPlace, first, (int)reader.ReadU32(1, 0, 2, 0, 3, 0, 4, 4)));
		}
	}

	/// <inheritdoc/>
	public override void Prepare(JxlModularImage image)
	{
		if (this.steps.Count == 0)
		{
			this.AddDefaultSteps(image);
		}

		foreach (Step step in this.steps)
		{
			int end = step.First + step.Count;
			if (end > image.Channels.Count || (step.First < image.MetaChannels && (end > image.MetaChannels || !step.IsInPlace)))
			{
				throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
			}

			if (step.First < image.MetaChannels)
			{
				image.MetaChannels += step.Count;
			}

			int offset = step.IsInPlace ? end : image.Channels.Count;
			for (int i = 0; i < step.Count; i++)
			{
				JxlChannel channel = image.Channels[step.First + i];
				if (channel.HShift > 30 || channel.VShift > 30 || channel.IsEmpty)
				{
					throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
				}

				int width = channel.Width;
				int height = channel.Height;
				if (step.IsHorizontal)
				{
					channel.Resize((width + 1) / 2, height);
					channel.HShift += channel.HShift >= 0 ? 1 : 0;
					width /= 2;
				}
				else
				{
					channel.Resize(width, (height + 1) / 2);
					channel.VShift += channel.VShift >= 0 ? 1 : 0;
					height /= 2;
				}

				image.Channels.Insert(offset + i, new JxlChannel(width, height, channel.HShift, channel.VShift));
			}
		}
	}

	/// <inheritdoc/>
	public override void Undo(JxlModularImage image, JxlWeightedParameters parameters)
	{
		for (int s = this.steps.Count - 1; s >= 0; s--)
		{
			Step step = this.steps[s];
			int end = step.First + step.Count;
			int offset = step.IsInPlace ? end : image.Channels.Count - step.Count;
			if (offset < end || offset + step.Count > image.Channels.Count)
			{
				throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
			}

			if (step.First < image.MetaChannels)
			{
				image.MetaChannels -= step.Count;
			}

			for (int i = 0; i < step.Count; i++)
			{
				JxlChannel channel = image.Channels[step.First + i];
				JxlChannel differences = image.Channels[offset + i];
				if (step.IsHorizontal)
				{
					UndoHorizontal(channel, differences);
				}
				else
				{
					UndoVertical(channel, differences);
				}
			}

			image.Channels.RemoveRange(offset, step.Count);
		}
	}

	private static void UndoHorizontal(JxlChannel channel, JxlChannel differences)
	{
		int width = channel.Width;
		int half = differences.Width;
		if (width != (width + half + 1) / 2 || channel.Height != differences.Height)
		{
			throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
		}

		channel.HShift -= channel.HShift > 0 ? 1 : 0;
		if (half == 0)
		{
			return;
		}

		JxlChannel joined = new(width + half, channel.Height);
		if (!joined.IsEmpty)
		{
			int[] averages = channel.Samples;
			int[] residuals = differences.Samples;
			int[] output = joined.Samples;
			ParallelRows.For(0, channel.Height, joined.Width * 4L, y => JoinRow(averages.AsSpan(y * width, width), residuals.AsSpan(y * half, half), output.AsSpan(y * (width + half), width + half)));
		}

		channel.TakeSamples(joined);
	}

	private static void JoinRow(ReadOnlySpan<int> averages, ReadOnlySpan<int> residuals, Span<int> output)
	{
		int previous = averages[0];
		for (int x = 0; x < residuals.Length; x++)
		{
			int average = averages[x];
			int next = x + 1 < averages.Length ? averages[x + 1] : average;
			long difference = residuals[x] + Tendency(previous, average, next);
			int sample = (int)(average + (difference / 2));
			output[x * 2] = sample;
			previous = (int)(sample - difference);
			output[(x * 2) + 1] = previous;
		}

		if ((output.Length & 1) != 0)
		{
			output[output.Length - 1] = averages[averages.Length - 1];
		}
	}

	private static void UndoVertical(JxlChannel channel, JxlChannel differences)
	{
		int height = channel.Height;
		int half = differences.Height;
		int width = channel.Width;
		if (height != (height + half + 1) / 2 || width != differences.Width)
		{
			throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
		}

		channel.VShift -= channel.VShift > 0 ? 1 : 0;
		if (half == 0)
		{
			return;
		}

		JxlChannel joined = new(width, height + half);
		if (!joined.IsEmpty)
		{
			int[] averages = channel.Samples;
			int[] residuals = differences.Samples;
			int[] output = joined.Samples;
			ParallelRows.For(0, (width + SliceWidth - 1) / SliceWidth, height * 4L * SliceWidth, slice =>
			{
				int x = slice * SliceWidth;
				int count = Math.Min(SliceWidth, width - x);
				for (int y = 0; y < half; y++)
				{
					ReadOnlySpan<int> average = averages.AsSpan((y * width) + x, count);
					ReadOnlySpan<int> next = averages.AsSpan((Math.Min(y + 1, height - 1) * width) + x, count);
					ReadOnlySpan<int> previous = y > 0 ? output.AsSpan((((y * 2) - 1) * width) + x, count) : average;
					JoinColumns(previous, average, next, residuals.AsSpan((y * width) + x, count), output.AsSpan((y * 2 * width) + x, count), output.AsSpan((((y * 2) + 1) * width) + x, count));
				}

				if (height > half)
				{
					averages.AsSpan(((height - 1) * width) + x, count).CopyTo(output.AsSpan((half * 2 * width) + x, count));
				}
			});
		}

		channel.TakeSamples(joined);
	}

	private static void JoinColumns(ReadOnlySpan<int> previous, ReadOnlySpan<int> averages, ReadOnlySpan<int> next, ReadOnlySpan<int> residuals, Span<int> output, Span<int> below)
	{
		for (int x = 0; x < averages.Length; x++)
		{
			long difference = residuals[x] + Tendency(previous[x], averages[x], next[x]);
			long sample = averages[x] + (difference / 2);
			output[x] = (int)sample;
			below[x] = (int)(sample - difference);
		}
	}

	/// <summary>Returns the difference a smooth picture would have between the two samples of an average.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static long Tendency(long previous, long average, long next)
	{
		long difference = 0;
		if (previous >= average && average >= next)
		{
			difference = ((4 * previous) - (3 * next) - average + 6) / 12;
			if (difference - (difference & 1) > 2 * (previous - average))
			{
				difference = (2 * (previous - average)) + 1;
			}

			if (difference + (difference & 1) > 2 * (average - next))
			{
				difference = 2 * (average - next);
			}
		}
		else if (previous <= average && average <= next)
		{
			difference = ((4 * previous) - (3 * next) - average - 6) / 12;
			if (difference + (difference & 1) < 2 * (previous - average))
			{
				difference = (2 * (previous - average)) - 1;
			}

			if (difference - (difference & 1) < 2 * (average - next))
			{
				difference = 2 * (average - next);
			}
		}

		return difference;
	}

	private void AddDefaultSteps(JxlModularImage image)
	{
		int first = image.MetaChannels;
		int count = image.Channels.Count - first;
		if (count == 0)
		{
			throw new InvalidDataException("A JPEG XL transform has the wrong channels.");
		}

		int width = image.Channels[first].Width;
		int height = image.Channels[first].Height;
		if (count > 2 && image.Channels[first + 1].Width == width && image.Channels[first + 1].Height == height)
		{
			this.steps.Add(new Step(true, false, first + 1, 2));
			this.steps.Add(new Step(false, false, first + 1, 2));
		}

		if (width <= height && height > MaxPreviewSize)
		{
			this.steps.Add(new Step(false, true, first, count));
			height = (height + 1) / 2;
		}

		while (width > MaxPreviewSize || height > MaxPreviewSize)
		{
			if (width > MaxPreviewSize)
			{
				this.steps.Add(new Step(true, true, first, count));
				width = (width + 1) / 2;
			}

			if (height > MaxPreviewSize)
			{
				this.steps.Add(new Step(false, true, first, count));
				height = (height + 1) / 2;
			}
		}
	}

	/// <summary>Halves the width or height of some channels.</summary>
	/// <param name="IsHorizontal">Whether the width is halved, not the height.</param>
	/// <param name="IsInPlace">Whether the differences follow the channels, not all channels.</param>
	/// <param name="First">The first channel.</param>
	/// <param name="Count">The number of channels.</param>
	private readonly record struct Step(bool IsHorizontal, bool IsInPlace, int First, int Count);
}
