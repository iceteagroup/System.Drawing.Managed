// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Codecs.Common;
using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The kinds of extra channels of a JPEG XL image.</summary>
internal enum JxlExtraChannelType
{
	/// <summary>Opacity.</summary>
	Alpha = 0,

	/// <summary>Distance from the camera.</summary>
	Depth = 1,

	/// <summary>An ink with a color of its own.</summary>
	SpotColor = 2,

	/// <summary>A selection.</summary>
	SelectionMask = 3,

	/// <summary>The K of CMYK.</summary>
	Black = 4,

	/// <summary>A color filter array.</summary>
	Cfa = 5,

	/// <summary>Temperature.</summary>
	Thermal = 6,

	/// <summary>A channel that may be ignored.</summary>
	Optional = 16,
}

/// <summary>How samples are stored.</summary>
/// <param name="Bits">The number of bits of a sample.</param>
/// <param name="ExponentBits">The number of exponent bits of a floating point sample, 0 for integers.</param>
internal readonly record struct JxlBitDepth(int Bits, int ExponentBits)
{
	/// <summary>Reads a bit depth.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The bit depth.</returns>
	public static JxlBitDepth Read(JxlBitReader reader)
	{
		bool isFloat = reader.ReadBool();
		if (!isFloat)
		{
			int bits = (int)reader.ReadU32(8, 0, 10, 0, 12, 0, 1, 6);
			return bits <= 31 ? new JxlBitDepth(bits, 0) : throw new InvalidDataException("The JPEG XL bit depth is invalid.");
		}

		int floatBits = (int)reader.ReadU32(32, 0, 16, 0, 24, 0, 1, 6);
		int exponentBits = (int)reader.ReadBits(4) + 1;
		int mantissaBits = floatBits - exponentBits - 1;
		return exponentBits is >= 2 and <= 8 && mantissaBits is >= 2 and <= 23
			? new JxlBitDepth(floatBits, exponentBits)
			: throw new InvalidDataException("The JPEG XL bit depth is invalid.");
	}
}

/// <summary>Describes a channel next to the color channels.</summary>
internal sealed class JxlExtraChannel
{
	/// <summary>Gets the kind of channel.</summary>
	public JxlExtraChannelType Type { get; private set; } = JxlExtraChannelType.Alpha;

	/// <summary>Gets how the samples are stored.</summary>
	public JxlBitDepth BitDepth { get; private set; } = new(8, 0);

	/// <summary>Gets the logarithm of the channel's subsampling.</summary>
	public int DimShift { get; private set; }

	/// <summary>Gets a value indicating whether the colors are multiplied with this alpha channel.</summary>
	public bool AlphaAssociated { get; private set; }

	/// <summary>Gets the red, green and blue (linear) and the solidity of a spot color.</summary>
	public float[] SpotColor { get; } = new float[4];

	/// <summary>Reads the description of an extra channel.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The description.</returns>
	public static JxlExtraChannel Read(JxlBitReader reader)
	{
		JxlExtraChannel channel = new();
		if (reader.ReadBool())
		{
			return channel;
		}

		channel.Type = (JxlExtraChannelType)reader.ReadEnum();
		channel.BitDepth = JxlBitDepth.Read(reader);
		channel.DimShift = (int)reader.ReadU32(0, 0, 3, 0, 4, 0, 1, 3);
		if (channel.DimShift > 3)
		{
			throw new InvalidDataException("The subsampling of a JPEG XL extra channel is invalid.");
		}

		JxlImageHeader.SkipName(reader);
		switch (channel.Type)
		{
			case JxlExtraChannelType.Alpha:
				channel.AlphaAssociated = reader.ReadBool();
				break;
			case JxlExtraChannelType.SpotColor:
				for (int i = 0; i < 4; i++)
				{
					channel.SpotColor[i] = reader.ReadF16();
				}

				break;
			case JxlExtraChannelType.Cfa:
				reader.ReadU32(1, 0, 0, 2, 3, 4, 19, 8);
				break;
			default:
				if (channel.Type is not (JxlExtraChannelType.Depth or JxlExtraChannelType.SelectionMask or JxlExtraChannelType.Black or JxlExtraChannelType.Thermal or JxlExtraChannelType.Optional))
				{
					throw new NotSupportedException("The JPEG XL image has an unknown kind of extra channel.");
				}

				break;
		}

		return channel;
	}
}

/// <summary>
/// The headers of a JPEG XL codestream: the image size, how samples and colors are stored, the extra channels, the
/// animation, and the parameters of the transforms (ISO/IEC 18181-1, annex D).
/// </summary>
internal sealed class JxlImageHeader
{
	private JxlImageHeader(int width, int height)
	{
		this.Width = width;
		this.Height = height;
	}

	/// <summary>Gets the width before the orientation is applied.</summary>
	public int Width { get; }

	/// <summary>Gets the height before the orientation is applied.</summary>
	public int Height { get; }

	/// <summary>Gets the orientation, with the values of Exif.</summary>
	public int Orientation { get; private set; } = 1;

	/// <summary>Gets the size of the preview frame at the start; empty without one.</summary>
	public Size PreviewSize { get; private set; }

	/// <summary>Gets a value indicating whether the image is an animation.</summary>
	public bool IsAnimation { get; private set; }

	/// <summary>Gets the length of an animation tick in milliseconds.</summary>
	public double TickMilliseconds { get; private set; }

	/// <summary>Gets how often the animation is shown, 0 for endlessly.</summary>
	public uint LoopCount { get; private set; }

	/// <summary>Gets a value indicating whether the frames have time codes.</summary>
	public bool HasTimecodes { get; private set; }

	/// <summary>Gets how the color samples are stored.</summary>
	public JxlBitDepth BitDepth { get; private set; } = new(8, 0);

	/// <summary>Gets the extra channels.</summary>
	public JxlExtraChannel[] ExtraChannels { get; private set; } = Array.Empty<JxlExtraChannel>();

	/// <summary>Gets a value indicating whether the colors are stored as XYB, not in the color encoding itself.</summary>
	public bool IsXyb { get; private set; } = true;

	/// <summary>Gets the color encoding.</summary>
	public JxlColorEncoding ColorEncoding { get; private set; } = new();

	/// <summary>Gets the luminance of the brightest color, in candela per square meter.</summary>
	public float IntensityTarget { get; private set; } = 255;

	/// <summary>Gets the matrix from mixed cone responses to linear sRGB, by rows.</summary>
	public float[] OpsinInverseMatrix { get; private set; } =
	{
		11.031566901960783f, -9.866943921568629f, -0.16462299647058826f,
		-3.254147380392157f, 4.418770392156863f, -0.16462299647058826f,
		-3.6588512862745097f, 2.7129230470588235f, 1.9459282392156863f,
	};

	/// <summary>Gets the values added to the cone responses.</summary>
	public float[] OpsinBiases { get; private set; } = { -0.0037930732552754493f, -0.0037930732552754493f, -0.0037930732552754493f };

	/// <summary>Gets the values coefficients of 1 are read as, per channel, and the numerator of the bias of larger ones.</summary>
	public float[] QuantBiases { get; private set; } = { 1f - 0.05465007330715401f, 1f - 0.07005449891748593f, 1f - 0.049935103337343655f, 0.145f };

	/// <summary>Gets the custom weights of upsampling by 2, 4 and 8; null for the default ones.</summary>
	public float[]?[] UpsamplingWeights { get; } = new float[]?[3];

	/// <summary>Gets a value indicating whether the colors are cyan, magenta and yellow, and an extra channel holds black.</summary>
	public bool IsCmyk => !this.IsXyb && this.IccProfile is { Length: > 20 } profile
		&& profile[16] == 'C' && profile[17] == 'M' && profile[18] == 'Y' && profile[19] == 'K'
		&& Array.Exists(this.ExtraChannels, c => c.Type == JxlExtraChannelType.Black);

	/// <summary>Gets the ICC profile; null when the color encoding describes the colors.</summary>
	public byte[]? IccProfile { get; private set; }

	/// <summary>Reads the headers, up to the first frame.</summary>
	/// <param name="reader">The reader, at the start of the codestream.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The headers.</returns>
	public static JxlImageHeader Read(JxlBitReader reader, CodecLimits limits)
	{
		if (reader.ReadBits(16) != 0x0AFF)
		{
			throw new InvalidDataException("The data is not a JPEG XL codestream.");
		}

		(uint width, uint height) = ReadSize(reader);
		reader.CheckEnd();
		CodecGuard.CheckDimensions((int)Math.Min(width, int.MaxValue), (int)Math.Min(height, int.MaxValue), limits);
		JxlImageHeader header = new((int)width, (int)height);
		header.ReadMetadata(reader);
		header.ReadTransforms(reader);
		if (header.ColorEncoding.HasIccProfile)
		{
			header.IccProfile = JxlIccReader.Read(reader, limits);
		}

		reader.AlignToByte();
		reader.CheckEnd();
		return header;
	}

	/// <summary>Skips the name of a frame or channel.</summary>
	/// <param name="reader">The reader.</param>
	public static void SkipName(JxlBitReader reader) => reader.Skip(8UL * reader.ReadU32(0, 0, 0, 4, 16, 5, 48, 10));

	private static uint ApplyRatio(uint ratio, uint height) => ratio switch
	{
		1 => height,
		2 => (uint)((ulong)height * 12 / 10),
		3 => (uint)((ulong)height * 4 / 3),
		4 => (uint)((ulong)height * 3 / 2),
		5 => (uint)((ulong)height * 16 / 9),
		6 => (uint)((ulong)height * 5 / 4),
		_ => (uint)Math.Min((ulong)height * 2, uint.MaxValue),
	};

	private static (uint Width, uint Height) ReadSize(JxlBitReader reader)
	{
		bool small = reader.ReadBool();
		uint height = small ? (reader.ReadBits(5) + 1) * 8 : reader.ReadU32(1, 9, 1, 13, 1, 18, 1, 30);
		uint ratio = reader.ReadBits(3);
		uint width = ratio != 0 ? ApplyRatio(ratio, height) : small ? (reader.ReadBits(5) + 1) * 8 : reader.ReadU32(1, 9, 1, 13, 1, 18, 1, 30);
		return (width, height);
	}

	private static Size ReadPreviewSize(JxlBitReader reader)
	{
		bool small = reader.ReadBool();
		uint height = small ? 8 * reader.ReadU32(16, 0, 32, 0, 1, 5, 33, 9) : reader.ReadU32(1, 6, 65, 8, 321, 10, 1345, 12);
		uint ratio = reader.ReadBits(3);
		uint width = ratio != 0 ? ApplyRatio(ratio, height) : small ? 8 * reader.ReadU32(16, 0, 32, 0, 1, 5, 33, 9) : reader.ReadU32(1, 6, 65, 8, 321, 10, 1345, 12);
		return new Size((int)width, (int)height);
	}

	private void ReadMetadata(JxlBitReader reader)
	{
		if (reader.ReadBool())
		{
			return;
		}

		bool extraFields = reader.ReadBool();
		if (extraFields)
		{
			this.Orientation = (int)reader.ReadBits(3) + 1;
			if (reader.ReadBool())
			{
				// The size the image should be shown at.
				ReadSize(reader);
			}

			if (reader.ReadBool())
			{
				this.PreviewSize = ReadPreviewSize(reader);
			}

			if (reader.ReadBool())
			{
				this.IsAnimation = true;
				uint numerator = reader.ReadU32(100, 0, 1000, 0, 1, 10, 1, 30);
				uint denominator = reader.ReadU32(1, 0, 1001, 0, 1, 8, 1, 10);
				this.TickMilliseconds = 1000.0 * denominator / numerator;
				this.LoopCount = reader.ReadU32(0, 0, 0, 3, 0, 16, 0, 32);
				this.HasTimecodes = reader.ReadBool();
			}
		}

		this.BitDepth = JxlBitDepth.Read(reader);

		// Whether 16 bits are enough for the samples of modular images.
		reader.ReadBool();
		this.ExtraChannels = new JxlExtraChannel[reader.ReadU32(0, 0, 1, 0, 2, 4, 1, 12)];
		for (int i = 0; i < this.ExtraChannels.Length; i++)
		{
			this.ExtraChannels[i] = JxlExtraChannel.Read(reader);
		}

		this.IsXyb = reader.ReadBool();
		this.ColorEncoding = JxlColorEncoding.Read(reader);
		if (extraFields && !reader.ReadBool())
		{
			this.IntensityTarget = reader.ReadF16();
			float minimum = reader.ReadF16();
			bool relative = reader.ReadBool();
			float linearBelow = reader.ReadF16();
			if (this.IntensityTarget <= 0 || minimum < 0 || minimum > this.IntensityTarget || linearBelow < 0 || (relative && linearBelow > 1))
			{
				throw new InvalidDataException("The JPEG XL tone mapping is invalid.");
			}
		}

		reader.SkipExtensions();
	}

	private void ReadTransforms(JxlBitReader reader)
	{
		if (reader.ReadBool())
		{
			return;
		}

		if (this.IsXyb && !reader.ReadBool())
		{
			this.OpsinInverseMatrix = ReadFloats(reader, 9);
			this.OpsinBiases = ReadFloats(reader, 3);
			this.QuantBiases = ReadFloats(reader, 4);
		}

		uint mask = reader.ReadBits(3);
		for (int i = 0; i < 3; i++)
		{
			if ((mask & (1 << i)) != 0)
			{
				this.UpsamplingWeights[i] = ReadFloats(reader, JxlUpsampler.WeightCount(i));
			}
		}
	}

	private static float[] ReadFloats(JxlBitReader reader, int count)
	{
		float[] values = new float[count];
		for (int i = 0; i < count; i++)
		{
			values[i] = reader.ReadF16();
		}

		return values;
	}
}
