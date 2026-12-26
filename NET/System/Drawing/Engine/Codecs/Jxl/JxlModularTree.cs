// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// A decision tree of the modular mode with its entropy code: it chooses the context, predictor, offset and factor of a
/// sample by the properties of its neighborhood (ISO/IEC 18181-1, H.4).
/// </summary>
internal sealed class JxlModularTree
{
	/// <summary>The number of predictors.</summary>
	public const int PredictorCount = 14;

	private const int MaxDepth = 2048;

	private readonly Node[] nodes;

	private JxlModularTree(Node[] nodes, JxlEntropyCode code)
	{
		this.nodes = nodes;
		this.Code = code;
	}

	/// <summary>Gets the entropy code of the samples.</summary>
	public JxlEntropyCode Code { get; }

	/// <summary>Reads a tree and the entropy code that follows it.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="maxNodes">The largest number of nodes.</param>
	/// <returns>The tree.</returns>
	public static JxlModularTree Read(JxlBitReader reader, long maxNodes)
	{
		JxlSymbolReader symbols = new(JxlEntropyCode.Read(reader, 6), reader);
		List<Node> nodes = new();
		int leaves = 0;
		for (int pending = 1; pending > 0; pending--)
		{
			reader.CheckEnd();
			if (nodes.Count > maxNodes)
			{
				throw new InvalidDataException("A JPEG XL decision tree is too large.");
			}

			uint property = symbols.ReadUint(1);
			if (property > 256)
			{
				throw new InvalidDataException("A JPEG XL decision tree is invalid.");
			}

			if (property > 0)
			{
				int threshold = JxlSymbolReader.UnpackSigned(symbols.ReadUint(0));
				nodes.Add(new Node { Property = (int)property - 1, Value = threshold, Above = nodes.Count + pending, Below = nodes.Count + pending + 1 });
				pending += 2;
				continue;
			}

			uint predictor = symbols.ReadUint(2);
			int offset = JxlSymbolReader.UnpackSigned(symbols.ReadUint(3));
			uint shift = symbols.ReadUint(4);
			uint factor = shift < 31 ? symbols.ReadUint(5) : 0;
			if (predictor >= PredictorCount || shift >= 31 || factor >= (1u << (31 - (int)shift)) - 1)
			{
				throw new InvalidDataException("A JPEG XL decision tree is invalid.");
			}

			nodes.Add(new Node { Property = -1, Value = offset, Above = leaves++, Below = (int)((factor + 1) << (int)shift), Predictor = (JxlPredictor)predictor });
		}

		symbols.CheckFinalState();
		Node[] tree = nodes.ToArray();
		Validate(tree);
		return new JxlModularTree(tree, JxlEntropyCode.Read(reader, leaves));
	}

	/// <summary>Returns the part of the tree that applies to one channel, with the clusters of the contexts in the leaves.</summary>
	/// <param name="channel">The index of the channel.</param>
	/// <param name="stream">The index of the stream.</param>
	/// <returns>The nodes; the first is the root.</returns>
	public Node[] ForChannel(int channel, int stream)
	{
		List<Node> result = new();
		Queue<int> queue = new();
		queue.Enqueue(0);
		while (queue.Count > 0)
		{
			Node node = this.nodes[queue.Dequeue()];
			while (node.Property is 0 or 1)
			{
				node = this.nodes[(node.Property == 0 ? channel : stream) > node.Value ? node.Above : node.Below];
			}

			if (node.Property < 0)
			{
				node.Above = this.Code.ContextMap[node.Above];
			}
			else
			{
				queue.Enqueue(node.Above);
				queue.Enqueue(node.Below);
				node.Above = result.Count + queue.Count - 1;
				node.Below = node.Above + 1;
			}

			result.Add(node);
		}

		return result.ToArray();
	}

	private static void Validate(Node[] tree)
	{
		// Each threshold must split the values its property can still have there, which bounds the depth.
		Stack<(int Node, int Depth, int Property, int Min, int Max)> work = new();
		int properties = 0;
		foreach (Node node in tree)
		{
			properties = Math.Max(properties, node.Property + 1);
		}

		int[] min = new int[properties];
		int[] max = new int[properties];
		min.AsSpan().Fill(int.MinValue);
		max.AsSpan().Fill(int.MaxValue);
		work.Push((0, 1, -1, 0, 0));
		while (work.Count > 0)
		{
			(int index, int depth, int property, int low, int high) = work.Pop();
			if (property >= 0)
			{
				min[property] = low;
				max[property] = high;
			}

			if (index < 0)
			{
				continue;
			}

			Node node = tree[index];
			if (node.Property < 0)
			{
				continue;
			}

			int lowest = min[node.Property];
			int highest = max[node.Property];
			if (depth >= MaxDepth || lowest > node.Value || highest <= node.Value)
			{
				throw new InvalidDataException("A JPEG XL decision tree is invalid.");
			}

			// The range is restored after both children.
			work.Push((-1, depth, node.Property, lowest, highest));
			work.Push((node.Below, depth + 1, node.Property, lowest, node.Value));
			work.Push((node.Above, depth + 1, node.Property, node.Value + 1, highest));
		}
	}

	/// <summary>A node of a tree.</summary>
	internal struct Node
	{
		/// <summary>The property compared with <see cref="Value"/>; -1 for leaves.</summary>
		public int Property;

		/// <summary>The threshold, or the offset added to samples of a leaf.</summary>
		public int Value;

		/// <summary>The node for values above the threshold, or the context (in trees of a channel the cluster) of a leaf.</summary>
		public int Above;

		/// <summary>The node for the other values, or the factor of a leaf.</summary>
		public int Below;

		/// <summary>The predictor of a leaf.</summary>
		public JxlPredictor Predictor;
	}
}
