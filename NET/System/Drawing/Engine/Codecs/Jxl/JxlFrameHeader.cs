// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Codecs.Common;
using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The kinds of JPEG XL frames.</summary>
internal enum JxlFrameType
{
	/// <summary>A frame that is shown.</summary>
	Regular = 0,

	/// <summary>The low frequencies of a later frame.</summary>
	LowFrequency = 1,

	/// <summary>A frame only other frames refer to.</summary>
	ReferenceOnly = 2,

	/// <summary>A frame that is shown, but not while the image loads.</summary>
	SkipProgressive = 3,
}

/// <summary>How the color channels of a frame are stored.</summary>
internal enum JxlColorTransform
{
	/// <summary>As they are.</summary>
	None = 0,

	/// <summary>As XYB.</summary>
	Xyb = 1,

	/// <summary>As YCbCr.</summary>
	YCbCr = 2,
}

/// <summary>How a frame is combined with the one below it.</summary>
internal enum JxlBlendMode
{
	/// <summary>It replaces the one below.</summary>
	Replace = 0,

	/// <summary>The samples are added.</summary>
	Add = 1,

	/// <summary>It is drawn over the one below with its alpha.</summary>
	Blend = 2,

	/// <summary>The samples are multiplied with alpha and added.</summary>
	AlphaWeightedAdd = 3,

	/// <summary>The samples are multiplied.</summary>
	Multiply = 4,
}

/// <summary>How a channel of a frame is combined with a reference frame.</summary>
/// <param name="Mode">The blend mode.</param>
/// <param name="AlphaChannel">The extra channel that holds the alpha.</param>
/// <param name="Clamp">Whether the alpha is limited to 0 to 1.</param>
/// <param name="Source">The reference frame.</param>
internal readonly record struct JxlBlending(JxlBlendMode Mode, int AlphaChannel, bool Clamp, int Source)
{
	/// <summary>Reads the blending of a channel.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="extraChannels">The number of extra channels.</param>
	/// <param name="isPartial">Whether the frame doesn't cover the image.</param>
	/// <returns>The blending.</returns>
	public static JxlBlending Read(JxlBitReader reader, int extraChannels, bool isPartial)
	{
		JxlBlendMode mode = (JxlBlendMode)reader.ReadU32(0, 0, 1, 0, 2, 0, 3, 2);
		if (mode > JxlBlendMode.Multiply)
		{
			throw new InvalidDataException("The blend mode of a JPEG XL frame is invalid.");
		}

		int alpha = 0;
		bool clamp = false;
		bool usesAlpha = extraChannels > 0 && mode is JxlBlendMode.Blend or JxlBlendMode.AlphaWeightedAdd;
		if (usesAlpha && extraChannels > 0)
		{
			alpha = (int)reader.ReadU32(0, 0, 1, 0, 2, 0, 3, 3);
			if (alpha >= extraChannels)
			{
				throw new InvalidDataException("The alpha channel of a JPEG XL frame is invalid.");
			}

			clamp = reader.ReadBool();
		}
		else if (mode == JxlBlendMode.Multiply)
		{
			clamp = reader.ReadBool();
		}

		int source = mode != JxlBlendMode.Replace || isPartial ? (int)reader.ReadBits(2) : 0;
		return new JxlBlending(mode, alpha, clamp, source);
	}
}

/// <summary>The header of a JPEG XL frame (ISO/IEC 18181-1, annex F).</summary>
internal sealed class JxlFrameHeader
{
	private const ulong FlagNoise = 1;
	private const ulong FlagPatches = 2;
	private const ulong FlagSplines = 16;
	private const ulong FlagUseLfFrame = 32;
	private const ulong FlagSkipSmoothing = 128;

	private static readonly int[] HorizontalShifts = { 0, 1, 1, 0 };
	private static readonly int[] VerticalShifts = { 0, 1, 0, 1 };

	private ulong flags;

	/// <summary>Gets the kind of frame.</summary>
	public JxlFrameType Type { get; private set; } = JxlFrameType.Regular;

	/// <summary>Gets a value indicating whether the frame is stored in the modular mode, not as VarDCT.</summary>
	public bool IsModular { get; private set; }

	/// <summary>Gets a value indicating whether noise is added.</summary>
	public bool HasNoise => (this.flags & FlagNoise) != 0;

	/// <summary>Gets a value indicating whether patches are drawn.</summary>
	public bool HasPatches => (this.flags & FlagPatches) != 0;

	/// <summary>Gets a value indicating whether splines are drawn.</summary>
	public bool HasSplines => (this.flags & FlagSplines) != 0;

	/// <summary>Gets a value indicating whether the low frequencies are those of an earlier frame.</summary>
	public bool UsesLfFrame => (this.flags & FlagUseLfFrame) != 0;

	/// <summary>Gets a value indicating whether the low frequencies are smoothed.</summary>
	public bool SmoothsLf => (this.flags & (FlagSkipSmoothing | FlagUseLfFrame)) == 0;

	/// <summary>Gets how the colors are stored.</summary>
	public JxlColorTransform ColorTransform { get; private set; }

	/// <summary>Gets the logarithm of the horizontal subsampling of each color channel.</summary>
	public int[] HShift { get; } = new int[3];

	/// <summary>Gets the logarithm of the vertical subsampling of each color channel.</summary>
	public int[] VShift { get; } = new int[3];

	/// <summary>Gets a value indicating whether a color channel is subsampled.</summary>
	public bool IsSubsampled { get; private set; }

	/// <summary>Gets the factor the color channels are upsampled by.</summary>
	public int Upsampling { get; private set; } = 1;

	/// <summary>Gets the factor each extra channel is upsampled by.</summary>
	public int[] ExtraUpsampling { get; private set; } = Array.Empty<int>();

	/// <summary>Gets the width and height of a group.</summary>
	public int GroupSize { get; private set; } = 256;

	/// <summary>Gets the scale of the quantization of X, as an exponent.</summary>
	public int XQuantScale { get; private set; } = 2;

	/// <summary>Gets the scale of the quantization of B, as an exponent.</summary>
	public int BQuantScale { get; private set; } = 2;

	/// <summary>Gets the number of bits the coefficients of each pass are shifted by.</summary>
	public int[] PassShifts { get; private set; } = { 0 };

	/// <summary>Gets the number of passes.</summary>
	public int PassCount => this.PassShifts.Length;

	/// <summary>Gets the smallest subsampling shift of the modular channels each pass completes, and the largest.</summary>
	public (int Min, int Max)[] PassChannelShifts { get; private set; } = { (0, 2) };

	/// <summary>Gets the level of a low frequency frame: each is 8 times smaller; 0 for other frames.</summary>
	public int LfLevel { get; private set; }

	/// <summary>Gets the position of the frame in the image.</summary>
	public Point Origin { get; private set; }

	/// <summary>Gets the width of the frame after upsampling.</summary>
	public int UpsampledWidth { get; private set; }

	/// <summary>Gets the height of the frame after upsampling.</summary>
	public int UpsampledHeight { get; private set; }

	/// <summary>Gets the width of the coded frame.</summary>
	public int Width { get; private set; }

	/// <summary>Gets the height of the coded frame.</summary>
	public int Height { get; private set; }

	/// <summary>Gets the width in blocks of 8 x 8 pixels.</summary>
	public int BlockWidth { get; private set; }

	/// <summary>Gets the height in blocks of 8 x 8 pixels.</summary>
	public int BlockHeight { get; private set; }

	/// <summary>Gets the number of groups in a row.</summary>
	public int GroupColumns { get; private set; }

	/// <summary>Gets the number of rows of groups.</summary>
	public int GroupRows { get; private set; }

	/// <summary>Gets the number of low frequency groups in a row.</summary>
	public int LfGroupColumns { get; private set; }

	/// <summary>Gets the number of rows of low frequency groups.</summary>
	public int LfGroupRows { get; private set; }

	/// <summary>Gets the number of groups.</summary>
	public int GroupCount => this.GroupColumns * this.GroupRows;

	/// <summary>Gets the number of low frequency groups.</summary>
	public int LfGroupCount => this.LfGroupColumns * this.LfGroupRows;

	/// <summary>Gets how the colors are combined with the image so far.</summary>
	public JxlBlending Blending { get; private set; }

	/// <summary>Gets how the extra channels are combined with the image so far.</summary>
	public JxlBlending[] ExtraBlending { get; private set; } = Array.Empty<JxlBlending>();

	/// <summary>Gets how long the frame is shown, in ticks.</summary>
	public uint Duration { get; private set; }

	/// <summary>Gets a value indicating whether this is the last frame.</summary>
	public bool IsLast { get; private set; } = true;

	/// <summary>Gets the reference slot the frame is saved in.</summary>
	public int SaveAsReference { get; private set; }

	/// <summary>Gets a value indicating whether the frame is saved as it is before the color transform and blending.</summary>
	public bool SaveBeforeColorTransform { get; private set; }

	/// <summary>Gets a value indicating whether other frames can refer to this one.</summary>
	public bool CanBeReferenced => !this.IsLast && this.Type != JxlFrameType.LowFrequency && (this.Duration == 0 || this.SaveAsReference != 0);

	/// <summary>Gets a value indicating whether the frame is part of the picture.</summary>
	public bool IsShown => this.Type is JxlFrameType.Regular or JxlFrameType.SkipProgressive;

	/// <summary>Gets a value indicating whether the Gaborish filter is applied.</summary>
	public bool HasGaborish { get; private set; } = true;

	/// <summary>Gets the weights of the Gaborish filter: of the edge and corner neighbors per color channel.</summary>
	public float[] GaborishWeights { get; private set; } = { 0.1151695248f, 0.0612485918f, 0.1151695248f, 0.0612485918f, 0.1151695248f, 0.0612485918f };

	/// <summary>Gets the number of iterations of the edge preserving filter.</summary>
	public int EpfIterations { get; private set; } = 2;

	/// <summary>Gets the strength of the edge preserving filter for each sharpness.</summary>
	public float[] EpfSharpness { get; } = { 0f, 1f / 7, 2f / 7, 3f / 7, 4f / 7, 5f / 7, 6f / 7, 1f };

	/// <summary>Gets the weight of each color channel in the edge preserving filter.</summary>
	public float[] EpfChannelScale { get; } = { 40f, 5f, 3.5f };

	/// <summary>Gets the strength of the edge preserving filter relative to the quantization.</summary>
	public float EpfQuantScale { get; private set; } = 0.46f;

	/// <summary>Gets the factor of the strength in the first iteration of the edge preserving filter.</summary>
	public float EpfPass0Scale { get; private set; } = 0.9f;

	/// <summary>Gets the factor of the strength in the last iteration of the edge preserving filter.</summary>
	public float EpfPass2Scale { get; private set; } = 6.5f;

	/// <summary>Gets the factor of the strength at the edges of blocks.</summary>
	public float EpfBorderScale { get; private set; } = 2f / 3;

	/// <summary>Gets the strength of the edge preserving filter in modular frames.</summary>
	public float EpfModularSigma { get; private set; } = 1f;

	/// <summary>Reads a frame header.</summary>
	/// <param name="reader">The reader, at the start of the frame.</param>
	/// <param name="image">The image headers.</param>
	/// <param name="isPreview">Whether the frame is the preview.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The header.</returns>
	public static JxlFrameHeader Read(JxlBitReader reader, JxlImageHeader image, bool isPreview, CodecLimits limits)
	{
		JxlFrameHeader header = new()
		{
			ColorTransform = image.IsXyb ? JxlColorTransform.Xyb : JxlColorTransform.None,
			ExtraUpsampling = new int[image.ExtraChannels.Length],
			ExtraBlending = new JxlBlending[image.ExtraChannels.Length],
		};

		for (int i = 0; i < image.ExtraChannels.Length; i++)
		{
			header.ExtraUpsampling[i] = 1 << image.ExtraChannels[i].DimShift;
		}

		int width = isPreview ? image.PreviewSize.Width : image.Width;
		int height = isPreview ? image.PreviewSize.Height : image.Height;
		int groupShift = 1;
		if (reader.ReadBool())
		{
			if (image.IsXyb)
			{
				header.XQuantScale = 3;
			}
		}
		else
		{
			header.ReadFields(reader, image, ref width, ref height, ref groupShift);
		}

		reader.CheckEnd();
		CodecGuard.CheckDimensions(width, height, limits);
		header.SetDimensions(width, height, groupShift);
		return header;
	}

	private static int CeilDiv(int value, int divisor) => (int)(((long)value + divisor - 1) / divisor);

	private static uint ReadExtent(JxlBitReader reader) => reader.ReadU32(0, 8, 256, 11, 2304, 14, 18688, 30);

	private void SetDimensions(int width, int height, int groupShift)
	{
		if (this.LfLevel != 0)
		{
			width = CeilDiv(width, 1 << (3 * this.LfLevel));
			height = CeilDiv(height, 1 << (3 * this.LfLevel));
		}

		int maxHShift = Math.Max(this.HShift[0], Math.Max(this.HShift[1], this.HShift[2]));
		int maxVShift = Math.Max(this.VShift[0], Math.Max(this.VShift[1], this.VShift[2]));
		this.GroupSize = 128 << groupShift;
		this.UpsampledWidth = width;
		this.UpsampledHeight = height;
		this.Width = CeilDiv(width, this.Upsampling);
		this.Height = CeilDiv(height, this.Upsampling);
		this.BlockWidth = CeilDiv(this.Width, 8 << maxHShift) << maxHShift;
		this.BlockHeight = CeilDiv(this.Height, 8 << maxVShift) << maxVShift;
		this.GroupColumns = CeilDiv(this.Width, this.GroupSize);
		this.GroupRows = CeilDiv(this.Height, this.GroupSize);
		this.LfGroupColumns = CeilDiv(this.BlockWidth, this.GroupSize);
		this.LfGroupRows = CeilDiv(this.BlockHeight, this.GroupSize);
	}

	private void ReadFields(JxlBitReader reader, JxlImageHeader image, ref int width, ref int height, ref int groupShift)
	{
		this.Type = (JxlFrameType)reader.ReadBits(2);
		this.IsModular = reader.ReadBool();
		this.flags = reader.ReadU64();
		if (!image.IsXyb && reader.ReadBool())
		{
			this.ColorTransform = JxlColorTransform.YCbCr;
		}

		if (!this.UsesLfFrame)
		{
			this.ReadSampling(reader, image);
		}

		if (this.IsModular)
		{
			groupShift = (int)reader.ReadBits(2);
		}
		else if (this.ColorTransform == JxlColorTransform.Xyb)
		{
			this.XQuantScale = (int)reader.ReadBits(3);
			this.BQuantScale = (int)reader.ReadBits(3);
		}

		if (this.Type != JxlFrameType.ReferenceOnly)
		{
			this.ReadPasses(reader);
		}

		bool isPartial = false;
		if (this.Type == JxlFrameType.LowFrequency)
		{
			this.LfLevel = (int)reader.ReadBits(2) + 1;
		}
		else if (reader.ReadBool())
		{
			isPartial = this.ReadCrop(reader, image, ref width, ref height);
		}

		if (this.IsShown)
		{
			this.Blending = JxlBlending.Read(reader, image.ExtraChannels.Length, isPartial);
			for (int i = 0; i < this.ExtraBlending.Length; i++)
			{
				this.ExtraBlending[i] = JxlBlending.Read(reader, image.ExtraChannels.Length, isPartial);
			}

			if (image.IsAnimation)
			{
				this.Duration = reader.ReadU32(0, 0, 1, 0, 0, 8, 0, 32);
				if (image.HasTimecodes)
				{
					reader.ReadBits(32);
				}
			}

			this.IsLast = reader.ReadBool();
		}
		else
		{
			this.IsLast = false;
		}

		if (this.Type != JxlFrameType.LowFrequency && !this.IsLast)
		{
			this.SaveAsReference = (int)reader.ReadBits(2);
		}

		if (this.Type == JxlFrameType.LowFrequency)
		{
			this.SaveBeforeColorTransform = true;
		}
		else if (this.Type == JxlFrameType.ReferenceOnly || (this.CanBeReferenced && this.Blending.Mode == JxlBlendMode.Replace && !isPartial))
		{
			this.SaveBeforeColorTransform = reader.ReadBool();
			if (this.Type == JxlFrameType.ReferenceOnly && !this.SaveBeforeColorTransform && (width < image.Width || height < image.Height))
			{
				throw new InvalidDataException("A JPEG XL reference frame is smaller than the image.");
			}
		}

		JxlImageHeader.SkipName(reader);
		this.ReadFilters(reader);
		reader.SkipExtensions();
	}

	private void ReadSampling(JxlBitReader reader, JxlImageHeader image)
	{
		if (this.ColorTransform == JxlColorTransform.YCbCr)
		{
			int[] modes = { (int)reader.ReadBits(2), (int)reader.ReadBits(2), (int)reader.ReadBits(2) };
			int maxHShift = Math.Max(HorizontalShifts[modes[0]], Math.Max(HorizontalShifts[modes[1]], HorizontalShifts[modes[2]]));
			int maxVShift = Math.Max(VerticalShifts[modes[0]], Math.Max(VerticalShifts[modes[1]], VerticalShifts[modes[2]]));
			for (int c = 0; c < 3; c++)
			{
				this.HShift[c] = maxHShift - HorizontalShifts[modes[c]];
				this.VShift[c] = maxVShift - VerticalShifts[modes[c]];
				this.IsSubsampled |= this.HShift[c] != 0 || this.VShift[c] != 0;
			}
		}

		this.Upsampling = 1 << (int)reader.ReadBits(2);
		for (int i = 0; i < this.ExtraUpsampling.Length; i++)
		{
			this.ExtraUpsampling[i] = 1 << ((int)reader.ReadBits(2) + image.ExtraChannels[i].DimShift);
			if (this.ExtraUpsampling[i] < this.Upsampling || this.ExtraUpsampling[i] > 8)
			{
				throw new InvalidDataException("The upsampling of a JPEG XL extra channel is invalid.");
			}
		}
	}

	private void ReadPasses(JxlBitReader reader)
	{
		int passes = (int)reader.ReadU32(1, 0, 2, 0, 3, 0, 4, 3);
		this.PassShifts = new int[passes];
		int steps = 0;
		int[] downsampling = Array.Empty<int>();
		int[] lastPass = Array.Empty<int>();
		if (passes > 1)
		{
			steps = (int)reader.ReadU32(0, 0, 1, 0, 2, 0, 3, 1);
			downsampling = new int[steps];
			lastPass = new int[steps];
			for (int i = 0; i < passes - 1; i++)
			{
				this.PassShifts[i] = (int)reader.ReadBits(2);
			}

			for (int i = 0; i < steps; i++)
			{
				downsampling[i] = (int)reader.ReadBits(2);
			}

			for (int i = 0; i < steps; i++)
			{
				lastPass[i] = (int)reader.ReadU32(0, 0, 1, 0, 2, 0, 0, 3);
			}
		}

		bool isValid = steps < passes || passes == 1;
		for (int i = 0; i < steps; i++)
		{
			isValid &= lastPass[i] < passes && (i == 0 || (downsampling[i] < downsampling[i - 1] && lastPass[i] > lastPass[i - 1]));
		}

		if (!isValid)
		{
			throw new InvalidDataException("The passes of a JPEG XL frame are invalid.");
		}

		this.PassChannelShifts = new (int, int)[passes];
		int max = 2;
		int min = 3;
		for (int pass = 0; pass < passes; pass++)
		{
			int step = Array.IndexOf(lastPass, pass);
			if (step >= 0)
			{
				min = downsampling[step];
			}

			if (pass == passes - 1)
			{
				min = 0;
			}

			this.PassChannelShifts[pass] = (min, max);
			max = min - 1;
		}
	}

	private bool ReadCrop(JxlBitReader reader, JxlImageHeader image, ref int width, ref int height)
	{
		if (this.IsShown)
		{
			int x = JxlSymbolReader.UnpackSigned(ReadExtent(reader));
			this.Origin = new Point(x, JxlSymbolReader.UnpackSigned(ReadExtent(reader)));
		}

		uint cropWidth = ReadExtent(reader);
		uint cropHeight = ReadExtent(reader);
		if (cropWidth == 0 || cropHeight == 0)
		{
			throw new InvalidDataException("A JPEG XL frame is empty.");
		}

		width = (int)cropWidth;
		height = (int)cropHeight;
		return this.IsShown && (this.Origin.X > 0 || this.Origin.Y > 0 || (long)width + this.Origin.X < image.Width || (long)height + this.Origin.Y < image.Height);
	}

	private void ReadFilters(JxlBitReader reader)
	{
		if (reader.ReadBool())
		{
			return;
		}

		this.HasGaborish = reader.ReadBool();
		if (this.HasGaborish && reader.ReadBool())
		{
			for (int i = 0; i < 6; i++)
			{
				this.GaborishWeights[i] = reader.ReadF16();
			}

			for (int i = 0; i < 6; i += 2)
			{
				if (Math.Abs(1 + ((this.GaborishWeights[i] + this.GaborishWeights[i + 1]) * 4)) < 1e-8)
				{
					throw new InvalidDataException("The Gaborish weights of a JPEG XL frame are invalid.");
				}
			}
		}

		this.EpfIterations = (int)reader.ReadBits(2);
		if (this.EpfIterations > 0)
		{
			this.ReadEdgePreservingFilter(reader);
		}

		reader.SkipExtensions();
	}

	private void ReadEdgePreservingFilter(JxlBitReader reader)
	{
		if (!this.IsModular && reader.ReadBool())
		{
			for (int i = 0; i < this.EpfSharpness.Length; i++)
			{
				this.EpfSharpness[i] = reader.ReadF16();
			}
		}

		if (reader.ReadBool())
		{
			for (int c = 0; c < 3; c++)
			{
				this.EpfChannelScale[c] = reader.ReadF16();
			}

			// Two thresholds that aren't used.
			reader.ReadBits(32);
		}

		if (reader.ReadBool())
		{
			if (!this.IsModular)
			{
				this.EpfQuantScale = reader.ReadF16();
			}

			this.EpfPass0Scale = reader.ReadF16();
			this.EpfPass2Scale = reader.ReadF16();
			this.EpfBorderScale = reader.ReadF16();
		}

		if (this.IsModular)
		{
			this.EpfModularSigma = reader.ReadF16();
			if (this.EpfModularSigma < 1e-8f)
			{
				throw new InvalidDataException("The filter strength of a JPEG XL frame is invalid.");
			}
		}
	}
}
