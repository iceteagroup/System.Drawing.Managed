// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Reads the data of a frame: its sections with the low frequencies, the groups, and the patches, splines and noise, into
/// planes that are not filtered yet (ISO/IEC 18181-1, annexes F to I).
/// </summary>
internal sealed unsafe class JxlFrame
{
	private const int MaxSections = 65536;
	private const int MaxLfShift = 1000;

	private readonly JxlImageHeader image;
	private readonly byte[] data;
	private readonly int[] offsets;
	private readonly int[] sizes;
	private readonly float[] lfQuantization = { 1f / 4096, 1f / 512, 1f / 256 };
	private JxlModularTree? globalTree;
	private JxlModularImage? modular;
	private JxlVarDct? varDct;

	private JxlFrame(JxlImageHeader image, JxlFrameHeader header, byte[] data, int[] offsets, int[] sizes, int end)
	{
		this.image = image;
		this.Header = header;
		this.data = data;
		this.offsets = offsets;
		this.sizes = sizes;
		this.End = end;
	}

	/// <summary>Gets the frame header.</summary>
	public JxlFrameHeader Header { get; }

	/// <summary>Gets the position after the frame in the codestream.</summary>
	public int End { get; }

	/// <summary>Gets the patches; null without any.</summary>
	public JxlPatches? Patches { get; private set; }

	/// <summary>Gets the splines; null without any.</summary>
	public JxlSplines? Splines { get; private set; }

	/// <summary>Gets the noise; null without any.</summary>
	public JxlNoise? Noise { get; private set; }

	/// <summary>Gets the share of Y in X in the whole frame.</summary>
	public float YToX => this.varDct?.YToX ?? 0f;

	/// <summary>Gets the share of Y in B in the whole frame.</summary>
	public float YToB => this.varDct?.YToB ?? 1f;

	/// <summary>Gets the inverse strength of the edge preserving filter for each block; null for the same one in the whole frame.</summary>
	public float[]? InverseSigmas => this.varDct?.InverseSigmas;

	/// <summary>Gets the stream of the first group: those of the low frequencies and the quantization tables come first.</summary>
	private int FirstPassStream => 1 + (3 * this.Header.LfGroupCount) + JxlQuantTables.Count;

	/// <summary>Reads the header and the table of contents of a frame.</summary>
	/// <param name="image">The image headers.</param>
	/// <param name="data">The codestream.</param>
	/// <param name="position">The start of the frame.</param>
	/// <param name="isPreview">Whether the frame is the preview.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The frame.</returns>
	public static JxlFrame Read(JxlImageHeader image, byte[] data, int position, bool isPreview, CodecLimits limits)
	{
		JxlBitReader reader = new(data, position, data.Length - position);
		JxlFrameHeader header = JxlFrameHeader.Read(reader, image, isPreview, limits);
		bool isSingle = header.GroupCount == 1 && header.PassCount == 1;
		long count = isSingle ? 1 : 2L + header.LfGroupCount + ((long)header.GroupCount * header.PassCount);
		if (count > MaxSections)
		{
			throw new InvalidDataException("A JPEG XL frame has too many sections.");
		}

		int[]? permutation = reader.ReadBool() ? JxlPermutation.Read(reader, (int)count) : null;
		reader.AlignToByte();
		int[] codedSizes = new int[count];
		for (int i = 0; i < codedSizes.Length; i++)
		{
			codedSizes[i] = (int)reader.ReadU32(0, 10, 1024, 14, 17408, 22, 4211712, 30);
		}

		reader.AlignToByte();
		reader.CheckEnd();
		long offset = reader.ByteOffset;
		int[] codedOffsets = new int[count];
		for (int i = 0; i < codedOffsets.Length; i++)
		{
			codedOffsets[i] = (int)Math.Min(offset, data.Length);
			offset += codedSizes[i];
		}

		int[] offsets = permutation == null ? codedOffsets : Array.ConvertAll(permutation, i => codedOffsets[i]);
		int[] sizes = permutation == null ? codedSizes : Array.ConvertAll(permutation, i => codedSizes[i]);
		return new JxlFrame(image, header, data, offsets, sizes, (int)Math.Min(offset, data.Length));
	}

	/// <summary>Decodes the frame.</summary>
	/// <param name="references">The reference frames.</param>
	/// <param name="lfFrame">The frame with the low frequencies; null if it isn't there.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The color planes and those of the extra channels.</returns>
	public JxlPlane[] Decode(JxlReferenceFrame?[] references, JxlPlane[]? lfFrame, CodecLimits limits)
	{
		JxlPlane[] planes = this.CreatePlanes(limits);
		JxlBitReader reader = this.OpenSection(0);
		this.ReadLfGlobal(reader, references, lfFrame);
		JxlFrameHeader header = this.Header;
		bool isSingle = this.sizes.Length == 1;
		long groupCost = (long)header.GroupSize * header.GroupSize;
		Run(header.LfGroupCount, groupCost, group => this.ReadLfGroup(isSingle ? reader : this.OpenSection(1 + group), group));
		if (this.varDct != null)
		{
			this.varDct.SmoothLowFrequencies();
			this.varDct.ReadHighFrequencyGlobal(isSingle ? reader : this.OpenSection(1 + header.LfGroupCount), this.globalTree);
		}

		int firstGroup = 2 + header.LfGroupCount;
		Run(
			header.GroupCount,
			groupCost * header.PassCount,
			() => this.varDct?.CreateGroupDecoder(),
			(group, decoder) =>
			{
				JxlBitReader[] readers = new JxlBitReader[header.PassCount];
				for (int pass = 0; pass < readers.Length; pass++)
				{
					readers[pass] = isSingle ? reader : this.OpenSection(firstGroup + (pass * header.GroupCount) + group);
				}

				decoder?.Decode(readers, group, planes);
				for (int pass = 0; pass < readers.Length; pass++)
				{
					this.ReadPassGroup(readers[pass], pass, group);
					readers[pass].CheckEnd();
				}
			});

		this.modular!.UndoTransforms();
		this.ConvertModular(planes);
		this.modular = null;
		return planes;
	}

	/// <summary>Runs a loop, in parallel if it is worthwhile, and throws the first exception as it is.</summary>
	private static void Run(int count, long itemCost, Action<int> body)
	{
		try
		{
			ParallelRows.For(0, count, itemCost, body);
		}
		catch (AggregateException e)
		{
			ExceptionDispatchInfo.Capture(e.Flatten().InnerExceptions[0]).Throw();
		}
	}

	/// <summary>Runs a loop with memory for each thread, in parallel if it is worthwhile, and throws the first exception as it is.</summary>
	private static void Run<T>(int count, long itemCost, Func<T> init, Action<int, T> body)
	{
		try
		{
			ParallelRows.For(0, count, itemCost, init, body);
		}
		catch (AggregateException e)
		{
			ExceptionDispatchInfo.Capture(e.Flatten().InnerExceptions[0]).Throw();
		}
	}

	private static int CeilDiv(int value, int divisor) => (int)(((long)value + divisor - 1) / divisor);

	private static void ToFloat(int* source, float* target, int width, JxlBitDepth depth)
	{
		if (depth.ExponentBits != 0)
		{
			for (int x = 0; x < width; x++)
			{
				target[x] = ToFloat((uint)source[x], depth);
			}
		}
		else if (depth.Bits < 23)
		{
			Scale(source, null, target, width, (float)(1.0 / ((1u << depth.Bits) - 1)));
		}
		else
		{
			double scale = 1.0 / ((1u << depth.Bits) - 1);
			for (int x = 0; x < width; x++)
			{
				target[x] = (float)(source[x] * scale);
			}
		}
	}

	/// <summary>Returns the value of a floating point number of any size.</summary>
	private static float ToFloat(uint value, JxlBitDepth depth)
	{
		if (depth.Bits == 32)
		{
			return *(float*)&value;
		}

		int mantissaBits = depth.Bits - depth.ExponentBits - 1;
		uint sign = (value >> (depth.Bits - 1)) << 31;
		uint magnitude = value & ((1u << (depth.Bits - 1)) - 1);
		int exponent = (int)(magnitude >> mantissaBits);
		uint mantissa = (magnitude & ((1u << mantissaBits) - 1)) << (23 - mantissaBits);
		if (magnitude != 0)
		{
			if (exponent == (1 << depth.ExponentBits) - 1)
			{
				exponent = 255;
			}
			else
			{
				if (exponent == 0 && depth.ExponentBits < 8)
				{
					// A denormal number, which is a normal one with 8 bits of exponent.
					while ((mantissa & 0x800000) == 0)
					{
						mantissa <<= 1;
						exponent--;
					}

					exponent++;
					mantissa &= 0x7FFFFF;
				}

				exponent += 127 - ((1 << (depth.ExponentBits - 1)) - 1);
			}
		}

		uint bits = sign | ((uint)exponent << 23) | mantissa;
		return *(float*)&bits;
	}

	private static void Scale(int* source, int* addend, float* target, int width, float scale)
	{
		int x = 0;
		for (; x <= width - Vector<int>.Count; x += Vector<int>.Count)
		{
			Vector<int> value = Unsafe.ReadUnaligned<Vector<int>>(source + x);
			if (addend != null)
			{
				value += Unsafe.ReadUnaligned<Vector<int>>(addend + x);
			}

			JxlPlane.Store(target + x, Vector.ConvertToSingle(value) * scale);
		}

		for (; x < width; x++)
		{
			target[x] = (addend != null ? source[x] + addend[x] : source[x]) * scale;
		}
	}

	private JxlBitReader OpenSection(int section)
	{
		int offset = this.offsets[section];
		return this.sizes[section] <= this.data.Length - offset
			? new JxlBitReader(this.data, offset, this.sizes[section])
			: throw new InvalidDataException("The JPEG XL data is truncated.");
	}

	private JxlPlane[] CreatePlanes(CodecLimits limits)
	{
		JxlFrameHeader header = this.Header;
		int extraChannels = this.image.ExtraChannels.Length;
		long samples = 3L * header.UpsampledWidth * header.UpsampledHeight;
		foreach (int scale in header.ExtraUpsampling)
		{
			samples += (long)header.UpsampledWidth * header.UpsampledHeight / (scale * scale);
		}

		if (samples * sizeof(float) > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		JxlPlane[] planes = new JxlPlane[3 + extraChannels];
		for (int c = 0; c < 3; c++)
		{
			planes[c] = new JxlPlane(
				CeilDiv(header.Width, 1 << header.HShift[c]),
				CeilDiv(header.Height, 1 << header.VShift[c]),
				(header.BlockWidth >> header.HShift[c]) * 8,
				(header.BlockHeight >> header.VShift[c]) * 8);
		}

		for (int i = 0; i < extraChannels; i++)
		{
			int scale = header.ExtraUpsampling[i];
			planes[3 + i] = new JxlPlane(CeilDiv(header.UpsampledWidth, scale), CeilDiv(header.UpsampledHeight, scale));
		}

		return planes;
	}

	private void ReadLfGlobal(JxlBitReader reader, JxlReferenceFrame?[] references, JxlPlane[]? lfFrame)
	{
		JxlFrameHeader header = this.Header;
		if (header.HasPatches)
		{
			this.Patches = JxlPatches.Read(reader, header, this.image.ExtraChannels.Length, references);
		}

		if (header.HasSplines)
		{
			this.Splines = JxlSplines.Read(reader, header);
		}

		if (header.HasNoise)
		{
			this.Noise = JxlNoise.Read(reader);
		}

		if (!reader.ReadBool())
		{
			for (int c = 0; c < 3; c++)
			{
				this.lfQuantization[c] = reader.ReadF16() / 128f;
				if (!(this.lfQuantization[c] >= 1e-8f))
				{
					throw new InvalidDataException("The quantization of the low frequencies of a JPEG XL frame is invalid.");
				}
			}
		}

		if (!header.IsModular)
		{
			this.varDct = new JxlVarDct(reader, this.image, header, this.lfQuantization, lfFrame);
		}

		this.ReadModularGlobal(reader);
	}

	private void ReadModularGlobal(JxlBitReader reader)
	{
		JxlFrameHeader header = this.Header;
		bool isGray = this.image.ColorEncoding.IsGray && header.ColorTransform == JxlColorTransform.None;
		int colorChannels = isGray ? 1 : 3;
		int extraChannels = this.image.ExtraChannels.Length;
		if (reader.ReadBool())
		{
			long samples = (long)header.Width * header.Height * (colorChannels + extraChannels);
			this.globalTree = JxlModularTree.Read(reader, Math.Min(1 << 22, 1024 + (samples / 16)));
		}

		List<JxlChannel> channels = new();
		if (header.IsModular)
		{
			if (header.ColorTransform != JxlColorTransform.Xyb && this.image.BitDepth is { Bits: > 31, ExponentBits: 0 })
			{
				throw new NotSupportedException("JPEG XL images with integers of 32 bits are not supported.");
			}

			for (int c = 0; c < colorChannels; c++)
			{
				int hShift = header.HShift[c];
				int vShift = header.VShift[c];
				channels.Add(new JxlChannel(CeilDiv(header.Width, 1 << hShift), CeilDiv(header.Height, 1 << vShift), hShift, vShift));
			}
		}

		foreach (int scale in header.ExtraUpsampling)
		{
			int shift = JxlEntropyCode.FloorLog2((uint)scale) - JxlEntropyCode.FloorLog2((uint)header.Upsampling);
			channels.Add(new JxlChannel(CeilDiv(header.UpsampledWidth, scale), CeilDiv(header.UpsampledHeight, scale), shift, shift));
		}

		this.modular = new JxlModularImage(this.image.BitDepth.Bits, channels.ToArray());
		this.modular.Read(reader, 0, this.globalTree, header.GroupSize);
		reader.CheckEnd();
		foreach (JxlChannel channel in this.modular.Channels)
		{
			// The groups write into the channels at the same time, so all must exist.
			_ = channel.Samples;
		}
	}

	private void ReadLfGroup(JxlBitReader reader, int group)
	{
		JxlFrameHeader header = this.Header;
		int size = header.GroupSize * 8;
		Rectangle area = new((group % header.LfGroupColumns) * size, (group / header.LfGroupColumns) * size, size, size);
		this.varDct?.ReadLowFrequencies(reader, group, this.globalTree);
		this.ReadModularGroup(reader, area, 3, MaxLfShift, 1 + header.LfGroupCount + group);
		this.varDct?.ReadBlocks(reader, group, this.globalTree);
	}

	private void ReadPassGroup(JxlBitReader reader, int pass, int group)
	{
		JxlFrameHeader header = this.Header;
		int size = header.GroupSize;
		Rectangle area = new((group % header.GroupColumns) * size, (group / header.GroupColumns) * size, size, size);
		(int min, int max) = header.PassChannelShifts[pass];
		this.ReadModularGroup(reader, area, min, max, this.FirstPassStream + (pass * header.GroupCount) + group);
	}

	/// <summary>Reads the part of the modular channels that lies in a group.</summary>
	private void ReadModularGroup(JxlBitReader reader, Rectangle area, int minShift, int maxShift, int stream)
	{
		JxlModularImage full = this.modular!;
		int groupSize = this.Header.GroupSize;
		int first = full.MetaChannels;
		while (first < full.Channels.Count && full.Channels[first].Width <= groupSize && full.Channels[first].Height <= groupSize)
		{
			first++;
		}

		List<(JxlChannel Target, int X, int Y, JxlChannel Part)> parts = new();
		for (int i = first; i < full.Channels.Count; i++)
		{
			JxlChannel channel = full.Channels[i];
			int shift = Math.Min(channel.HShift, channel.VShift);
			if (shift < minShift || shift > maxShift)
			{
				continue;
			}

			int x = area.X >> channel.HShift;
			int y = area.Y >> channel.VShift;
			int width = Math.Min(area.Width >> channel.HShift, channel.Width - x);
			int height = Math.Min(area.Height >> channel.VShift, channel.Height - y);
			if (width > 0 && height > 0)
			{
				parts.Add((channel, x, y, new JxlChannel(width, height, channel.HShift, channel.VShift)));
			}
		}

		if (parts.Count == 0)
		{
			return;
		}

		JxlModularImage image = new(full.BitDepth, parts.ConvertAll(p => p.Part).ToArray());
		image.Read(reader, stream, this.globalTree);
		for (int i = 0; i < parts.Count; i++)
		{
			(JxlChannel target, int x, int y, _) = parts[i];
			JxlChannel part = image.Channels[i];
			for (int row = 0; row < part.Height; row++)
			{
				Array.Copy(part.Samples, row * part.Width, target.Samples, ((y + row) * target.Width) + x, part.Width);
			}
		}
	}

	private void ConvertModular(JxlPlane[] planes)
	{
		List<JxlChannel> channels = this.modular!.Channels;
		int next = 0;
		if (this.Header.IsModular)
		{
			if (this.Header.ColorTransform == JxlColorTransform.Xyb)
			{
				this.ConvertXyb(planes, channels);
				next = 3;
			}
			else if (this.image.ColorEncoding.IsGray && this.Header.ColorTransform == JxlColorTransform.None)
			{
				ConvertChannel(channels[0], planes[0], this.image.BitDepth);
				planes[1] = planes[0].Clone();
				planes[2] = planes[0].Clone();
				next = 1;
			}
			else
			{
				for (; next < 3; next++)
				{
					ConvertChannel(channels[next], planes[next], this.image.BitDepth);
				}
			}
		}

		for (int i = 0; i < this.image.ExtraChannels.Length; i++)
		{
			ConvertChannel(channels[next + i], planes[3 + i], this.image.ExtraChannels[i].BitDepth);
		}
	}

	private static void ConvertChannel(JxlChannel channel, JxlPlane plane, JxlBitDepth depth)
	{
		ParallelRows.For(0, plane.Height, plane.Width, y =>
		{
			fixed (int* source = channel.Samples)
			{
				fixed (float* target = plane.Samples)
				{
					ToFloat(source + ((long)y * channel.Width), target + plane.Start(y), plane.Width, depth);
				}
			}
		});
		channel.Release();
	}

	private void ConvertXyb(JxlPlane[] planes, List<JxlChannel> channels)
	{
		int width = planes[0].Width;
		ParallelRows.For(0, planes[0].Height, width * 3L, row =>
		{
			fixed (int* y = channels[0].Samples, x = channels[1].Samples, b = channels[2].Samples)
			{
				fixed (float* targetX = planes[0].Samples, targetY = planes[1].Samples, targetB = planes[2].Samples)
				{
					long start = (long)row * width;
					int target = planes[0].Start(row);
					Scale(x + start, null, targetX + target, width, this.lfQuantization[0]);
					Scale(y + start, null, targetY + target, width, this.lfQuantization[1]);
					Scale(b + start, y + start, targetB + target, width, this.lfQuantization[2]);
				}
			}
		});
	}
}
