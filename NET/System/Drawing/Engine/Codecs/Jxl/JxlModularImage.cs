// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// An image of the modular mode: integer channels that are entropy coded with a decision tree and undergo reversible
/// transforms (ISO/IEC 18181-1, annex H).
/// </summary>
internal sealed unsafe class JxlModularImage
{
	/// <summary>The largest threshold the lookup tables of trees of a single property can hold.</summary>
	private const int LookupRange = 8192;

	/// <summary>The number of samples a channel must have to be worth a lookup table.</summary>
	private const int LookupMinSamples = 4096;

	/// <summary>The property that is the left plus the top minus the top left sample.</summary>
	private const int GradientProperty = 9;

	/// <summary>The property that is the largest error of the weighted predictor.</summary>
	private const int WeightedProperty = 15;

	/// <summary>The number of properties that don't look at other channels.</summary>
	private const int OwnProperties = 16;

	private JxlTransform[] transforms = Array.Empty<JxlTransform>();
	private JxlWeightedParameters weightedParameters = new();

	/// <summary>Creates an image.</summary>
	/// <param name="bitDepth">The number of bits of a sample, for palettes with implicit colors.</param>
	/// <param name="channels">The channels.</param>
	public JxlModularImage(int bitDepth, params JxlChannel[] channels)
	{
		this.BitDepth = bitDepth;
		this.Channels = new List<JxlChannel>(channels);
	}

	/// <summary>Gets the number of bits of a sample.</summary>
	public int BitDepth { get; }

	/// <summary>Gets the channels.</summary>
	public List<JxlChannel> Channels { get; }

	/// <summary>Gets or sets the number of channels at the start that hold palettes.</summary>
	public int MetaChannels { get; set; }

	/// <summary>Reads an image and undoes its transforms.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="stream">The index of the stream.</param>
	/// <param name="globalTree">The tree of the frame.</param>
	public void Read(JxlBitReader reader, int stream, JxlModularTree? globalTree)
	{
		if (this.Channels.Count > 0)
		{
			this.Read(reader, stream, globalTree, int.MaxValue);
			this.UndoTransforms();
		}
	}

	/// <summary>Reads the header and the channels up to the first that is larger than a group.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="stream">The index of the stream.</param>
	/// <param name="globalTree">The tree of the frame.</param>
	/// <param name="maxSize">The largest width or height of a channel read here.</param>
	public void Read(JxlBitReader reader, int stream, JxlModularTree? globalTree, int maxSize)
	{
		if (this.Channels.Count == 0)
		{
			return;
		}

		bool useGlobalTree = reader.ReadBool();
		this.weightedParameters = JxlWeightedParameters.Read(reader);
		this.transforms = new JxlTransform[reader.ReadU32(0, 0, 1, 0, 2, 4, 18, 8)];
		for (int i = 0; i < this.transforms.Length; i++)
		{
			this.transforms[i] = JxlTransform.Read(reader);
		}

		reader.CheckEnd();
		foreach (JxlTransform transform in this.transforms)
		{
			transform.Prepare(this);
		}

		int count = 0;
		int widest = 0;
		long samples = 0;
		foreach (JxlChannel channel in this.Channels)
		{
			if (count >= this.MetaChannels && (channel.Width > maxSize || channel.Height > maxSize))
			{
				break;
			}

			count++;
			samples += (long)channel.Width * channel.Height;
			if (!channel.IsEmpty)
			{
				widest = Math.Max(widest, channel.Width);
			}
		}

		if (widest == 0)
		{
			return;
		}

		JxlModularTree tree = useGlobalTree
			? globalTree ?? throw new InvalidDataException("A JPEG XL frame has no decision tree.")
			: JxlModularTree.Read(reader, Math.Min(1 << 20, 1024 + samples));
		JxlSymbolReader symbols = new(tree.Code, reader, widest);
		for (int i = 0; i < count; i++)
		{
			if (!this.Channels[i].IsEmpty)
			{
				this.ReadChannel(symbols, tree.ForChannel(i, stream), i, stream);
				reader.CheckEnd();
			}
		}

		symbols.CheckFinalState();
	}

	/// <summary>Undoes the transforms, after all channels were read.</summary>
	public void UndoTransforms()
	{
		for (int i = this.transforms.Length - 1; i >= 0; i--)
		{
			this.transforms[i].Undo(this, this.weightedParameters);
		}

		this.transforms = Array.Empty<JxlTransform>();
	}

	/// <summary>
	/// Returns the table that holds the cluster for each value of the only property a tree compares, or null for other
	/// trees. The leaves must all have the same predictor and leave the samples as they are.
	/// </summary>
	private static byte[]? CreateLookup(JxlModularTree.Node[] tree, int property, JxlPredictor predictor)
	{
		foreach (JxlModularTree.Node node in tree)
		{
			if (node.Property < 0 ? node.Predictor != predictor || node.Value != 0 || node.Below != 1 : node.Property != property || node.Value is < -LookupRange or > LookupRange - 2)
			{
				return null;
			}
		}

		byte[] lookup = new byte[LookupRange * 2];
		Stack<(int Node, int From, int To)> work = new();
		work.Push((0, 0, lookup.Length));
		while (work.Count > 0)
		{
			(int index, int from, int to) = work.Pop();
			JxlModularTree.Node node = tree[index];
			if (node.Property < 0)
			{
				lookup.AsSpan(from, to - from).Fill((byte)node.Above);
			}
			else
			{
				int split = Math.Max(from, Math.Min(to, node.Value + LookupRange + 1));
				work.Push((node.Above, split, to));
				work.Push((node.Below, from, split));
			}
		}

		return lookup;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int LookupIndex(int value) => Math.Max(-LookupRange, Math.Min(LookupRange - 1, value)) + LookupRange;

	private void ReadChannel(JxlSymbolReader symbols, JxlModularTree.Node[] tree, int index, int stream)
	{
		JxlChannel channel = this.Channels[index];
		if (tree.Length == 1 && tree[0].Predictor == JxlPredictor.Zero)
		{
			ReadUnpredicted(symbols, tree[0], channel);
			return;
		}

		if (tree.Length == 1 && tree[0].Predictor == JxlPredictor.Gradient && tree[0].Value == 0 && tree[0].Below == 1)
		{
			ReadGradient(symbols, tree[0].Above, null, channel);
			return;
		}

		bool usesWeighted = false;
		int properties = 0;
		foreach (JxlModularTree.Node node in tree)
		{
			usesWeighted |= node.Property == WeightedProperty || (node.Property < 0 && node.Predictor == JxlPredictor.Weighted);
			properties = Math.Max(properties, node.Property + 1);
		}

		if (channel.Samples.Length >= LookupMinSamples && tree.Length > 1)
		{
			if (CreateLookup(tree, GradientProperty, JxlPredictor.Gradient) is byte[] gradientLookup)
			{
				ReadGradient(symbols, 0, gradientLookup, channel);
				return;
			}

			if (CreateLookup(tree, WeightedProperty, JxlPredictor.Weighted) is byte[] weightedLookup)
			{
				this.ReadWeighted(symbols, weightedLookup, channel);
				return;
			}
		}

		this.ReadGeneral(symbols, tree, index, stream, properties, usesWeighted);
	}

	private static void ReadUnpredicted(JxlSymbolReader symbols, JxlModularTree.Node leaf, JxlChannel channel)
	{
		int[] samples = channel.Samples;
		int cluster = leaf.Above;
		if (symbols.IsConstant(cluster, out uint value))
		{
			samples.AsSpan().Fill((JxlSymbolReader.UnpackSigned(value) * leaf.Below) + leaf.Value);
			return;
		}

		for (int i = 0; i < samples.Length; i++)
		{
			samples[i] = (symbols.ReadSignedClustered(cluster) * leaf.Below) + leaf.Value;
		}
	}

	private static void ReadGradient(JxlSymbolReader symbols, int cluster, byte[]? lookup, JxlChannel channel)
	{
		int width = channel.Width;
		fixed (int* samples = channel.Samples)
		{
			for (int y = 0; y < channel.Height; y++)
			{
				int* row = samples + ((long)y * width);
				int* above = row - width;
				int left = y > 0 ? above[0] : 0;
				int topLeft = left;
				for (int x = 0; x < width; x++)
				{
					int top = y > 0 ? above[x] : left;
					if (lookup is not null)
					{
						cluster = lookup[LookupIndex(left + top - topLeft)];
					}

					int sample = symbols.ReadSignedClustered(cluster) + JxlNeighbors.Gradient(left, top, topLeft);
					row[x] = sample;
					left = sample;
					topLeft = y > 0 ? top : sample;
				}
			}
		}
	}

	private void ReadWeighted(JxlSymbolReader symbols, byte[] lookup, JxlChannel channel)
	{
		int width = channel.Width;
		JxlWeightedPredictor predictor = new(this.weightedParameters, width);
		JxlNeighbors near = default;
		fixed (int* samples = channel.Samples)
		{
			for (int y = 0; y < channel.Height; y++)
			{
				int* row = samples + ((long)y * width);
				for (int x = 0; x < width; x++)
				{
					near.Load(row, x, y, width);
					long prediction = predictor.Predict(x, near.Top, near.Left, near.TopRight, near.TopLeft, near.TopTop);
					int cluster = lookup[LookupIndex(predictor.MaxError)];
					int sample = (int)(symbols.ReadSignedClustered(cluster) + prediction);
					row[x] = sample;
					predictor.Update(x, sample);
				}

				predictor.NextRow();
			}
		}
	}

	private void ReadGeneral(JxlSymbolReader symbols, JxlModularTree.Node[] tree, int index, int stream, int propertyCount, bool usesWeighted)
	{
		JxlChannel channel = this.Channels[index];
		int width = channel.Width;
		JxlWeightedPredictor? predictor = usesWeighted ? new JxlWeightedPredictor(this.weightedParameters, width) : null;
		int references = Math.Max(0, (propertyCount - OwnProperties + 3) / 4);
		int[]? referenceProperties = references > 0 ? new int[references * 4 * width] : null;
		JxlNeighbors near = default;
		int* properties = stackalloc int[OwnProperties + (references * 4)];
		properties[0] = index;
		properties[1] = stream;
		properties[WeightedProperty] = 0;
		fixed (int* samples = channel.Samples)
		{
			fixed (JxlModularTree.Node* nodes = tree)
			{
				for (int y = 0; y < channel.Height; y++)
				{
					int* row = samples + ((long)y * width);
					if (referenceProperties is not null)
					{
						this.LoadReferences(index, y, references, referenceProperties);
					}

					properties[2] = y;
					properties[GradientProperty] = 0;
					for (int x = 0; x < width; x++)
					{
						near.Load(row, x, y, width);
						properties[3] = x;
						properties[4] = near.Top > 0 ? near.Top : -near.Top;
						properties[5] = near.Left > 0 ? near.Left : -near.Left;
						properties[6] = near.Top;
						properties[7] = near.Left;
						properties[8] = near.Left - properties[GradientProperty];
						properties[GradientProperty] = near.Left + near.Top - near.TopLeft;
						properties[10] = near.Left - near.TopLeft;
						properties[11] = near.TopLeft - near.Top;
						properties[12] = near.Top - near.TopRight;
						properties[13] = near.Top - near.TopTop;
						properties[14] = near.Left - near.LeftLeft;
						long weighted = 0;
						if (predictor is not null)
						{
							weighted = predictor.Predict(x, near.Top, near.Left, near.TopRight, near.TopLeft, near.TopTop);
							properties[WeightedProperty] = predictor.MaxError;
						}

						for (int i = 0; i < references * 4; i++)
						{
							properties[OwnProperties + i] = referenceProperties![(x * references * 4) + i];
						}

						JxlModularTree.Node* node = nodes;
						while (node->Property >= 0)
						{
							node = nodes + (properties[node->Property] > node->Value ? node->Above : node->Below);
						}

						int sample = (int)(((long)symbols.ReadSignedClustered(node->Above) * node->Below) + node->Value + near.Predict(node->Predictor, weighted));
						row[x] = sample;
						predictor?.Update(x, sample);
					}

					predictor?.NextRow();
				}
			}
		}
	}

	/// <summary>Computes the properties that look at the samples of earlier channels with the same layout.</summary>
	private void LoadReferences(int index, int y, int references, int[] properties)
	{
		JxlChannel channel = this.Channels[index];
		int width = channel.Width;
		int found = 0;
		for (int i = index - 1; i >= 0 && found < references; i--)
		{
			JxlChannel other = this.Channels[i];
			if (!other.HasLayoutOf(channel))
			{
				continue;
			}

			ReadOnlySpan<int> row = other.Samples.AsSpan(y * width, width);
			ReadOnlySpan<int> above = y > 0 ? other.Samples.AsSpan((y - 1) * width, width) : default;
			for (int x = 0; x < width; x++)
			{
				int left = x > 0 ? row[x - 1] : 0;
				int top = y > 0 ? above[x] : left;
				int topLeft = x > 0 && y > 0 ? above[x - 1] : left;
				int value = row[x];
				int difference = value - JxlNeighbors.Gradient(left, top, topLeft);
				int at = ((x * references) + found) * 4;
				properties[at] = value < 0 ? -value : value;
				properties[at + 1] = value;
				properties[at + 2] = difference < 0 ? -difference : difference;
				properties[at + 3] = difference;
			}

			found++;
		}
	}
}
