// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>An AV1 sequence header (AV1 specification, 5.5): the fields an intra frame decoder needs.</summary>
internal sealed class Av1SequenceHeader
{
	/// <summary>seq_force_screen_content_tools / seq_force_integer_mv: SELECT.</summary>
	public const int Select = 2;

	public int Profile { get; private set; }

	public bool StillPicture { get; private set; }

	public bool ReducedStillPictureHeader { get; private set; }

	public bool DecoderModelInfoPresent { get; private set; }

	public bool EqualPictureInterval { get; private set; }

	public int FramePresentationTimeLength { get; private set; }

	public int BufferRemovalTimeLength { get; private set; }

	public int OperatingPointsCount { get; private set; }

	public int[] OperatingPointIdc { get; } = new int[32];

	public bool[] DecoderModelPresentForOp { get; } = new bool[32];

	public int FrameWidthBits { get; private set; }

	public int FrameHeightBits { get; private set; }

	public int MaxFrameWidth { get; private set; }

	public int MaxFrameHeight { get; private set; }

	public bool FrameIdNumbersPresent { get; private set; }

	public int DeltaFrameIdLength { get; private set; }

	public int AdditionalFrameIdLength { get; private set; }

	public bool Use128x128Superblock { get; private set; }

	public bool EnableFilterIntra { get; private set; }

	public bool EnableIntraEdgeFilter { get; private set; }

	public bool EnableOrderHint { get; private set; }

	public int OrderHintBits { get; private set; }

	public int ForceScreenContentTools { get; private set; }

	public int ForceIntegerMv { get; private set; }

	public bool EnableSuperres { get; private set; }

	public bool EnableCdef { get; private set; }

	public bool EnableRestoration { get; private set; }

	public int BitDepth { get; private set; }

	public bool MonoChrome { get; private set; }

	public int NumPlanes => this.MonoChrome ? 1 : 3;

	public int ColorPrimaries { get; private set; } = 2;

	public int TransferCharacteristics { get; private set; } = 2;

	public int MatrixCoefficients { get; private set; } = 2;

	public bool ColorRange { get; private set; }

	public int SubsamplingX { get; private set; }

	public int SubsamplingY { get; private set; }

	public int ChromaSamplePosition { get; private set; }

	public bool SeparateUvDeltaQ { get; private set; }

	public bool FilmGrainParamsPresent { get; private set; }

	private int BufferDelayLength { get; set; }

	/// <summary>Parses a sequence header OBU payload.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The header.</returns>
	public static Av1SequenceHeader Parse(ReadOnlySpan<byte> payload)
	{
		var r = new Av1BitReader(payload);
		var s = new Av1SequenceHeader();
		s.Profile = (int)r.F(3);
		if (s.Profile > 2)
		{
			throw new InvalidDataException($"AV1 profile {s.Profile} is not valid.");
		}

		s.StillPicture = r.Flag();
		s.ReducedStillPictureHeader = r.Flag();
		if (s.ReducedStillPictureHeader)
		{
			s.OperatingPointsCount = 1;
			r.F(5);
		}
		else
		{
			bool timingInfoPresent = r.Flag();
			if (timingInfoPresent)
			{
				r.F(32);
				r.F(32);
				s.EqualPictureInterval = r.Flag();
				if (s.EqualPictureInterval)
				{
					r.Uvlc();
				}

				s.DecoderModelInfoPresent = r.Flag();
				if (s.DecoderModelInfoPresent)
				{
					int bufferDelayLength = (int)r.F(5) + 1;
					r.F(32);
					s.BufferRemovalTimeLength = (int)r.F(5) + 1;
					s.FramePresentationTimeLength = (int)r.F(5) + 1;
					s.BufferDelayLength = bufferDelayLength;
				}
			}

			bool initialDisplayDelayPresent = r.Flag();
			s.OperatingPointsCount = (int)r.F(5) + 1;
			for (int i = 0; i < s.OperatingPointsCount; i++)
			{
				s.OperatingPointIdc[i] = (int)r.F(12);
				int level = (int)r.F(5);
				if (level > 7)
				{
					r.F(1);
				}

				if (s.DecoderModelInfoPresent)
				{
					s.DecoderModelPresentForOp[i] = r.Flag();
					if (s.DecoderModelPresentForOp[i])
					{
						r.F(s.BufferDelayLength);
						r.F(s.BufferDelayLength);
						r.F(1);
					}
				}

				if (initialDisplayDelayPresent && r.Flag())
				{
					r.F(4);
				}
			}
		}

		s.FrameWidthBits = (int)r.F(4) + 1;
		s.FrameHeightBits = (int)r.F(4) + 1;
		s.MaxFrameWidth = (int)r.F(s.FrameWidthBits) + 1;
		s.MaxFrameHeight = (int)r.F(s.FrameHeightBits) + 1;
		s.FrameIdNumbersPresent = !s.ReducedStillPictureHeader && r.Flag();
		if (s.FrameIdNumbersPresent)
		{
			s.DeltaFrameIdLength = (int)r.F(4) + 2;
			s.AdditionalFrameIdLength = (int)r.F(3) + 1;
		}

		s.Use128x128Superblock = r.Flag();
		s.EnableFilterIntra = r.Flag();
		s.EnableIntraEdgeFilter = r.Flag();
		if (s.ReducedStillPictureHeader)
		{
			s.ForceScreenContentTools = Select;
			s.ForceIntegerMv = Select;
		}
		else
		{
			r.F(4);
			s.EnableOrderHint = r.Flag();
			if (s.EnableOrderHint)
			{
				r.F(2);
			}

			s.ForceScreenContentTools = r.Flag() ? Select : (int)r.F(1);
			s.ForceIntegerMv = s.ForceScreenContentTools > 0 ? (r.Flag() ? Select : (int)r.F(1)) : Select;
			s.OrderHintBits = s.EnableOrderHint ? (int)r.F(3) + 1 : 0;
		}

		s.EnableSuperres = r.Flag();
		s.EnableCdef = r.Flag();
		s.EnableRestoration = r.Flag();
		s.ReadColorConfig(ref r);
		s.FilmGrainParamsPresent = r.Flag();
		return s;
	}

	private void ReadColorConfig(ref Av1BitReader r)
	{
		bool highBitDepth = r.Flag();
		this.BitDepth = this.Profile == 2 && highBitDepth ? (r.Flag() ? 12 : 10) : highBitDepth ? 10 : 8;
		this.MonoChrome = this.Profile != 1 && r.Flag();
		if (r.Flag())
		{
			this.ColorPrimaries = (int)r.F(8);
			this.TransferCharacteristics = (int)r.F(8);
			this.MatrixCoefficients = (int)r.F(8);
		}

		if (this.MonoChrome)
		{
			this.ColorRange = r.Flag();
			this.SubsamplingX = 1;
			this.SubsamplingY = 1;
			return;
		}

		if (this.ColorPrimaries == 1 && this.TransferCharacteristics == 13 && this.MatrixCoefficients == 0)
		{
			this.ColorRange = true;
		}
		else
		{
			this.ColorRange = r.Flag();
			if (this.Profile == 0)
			{
				this.SubsamplingX = 1;
				this.SubsamplingY = 1;
			}
			else if (this.Profile == 2)
			{
				if (this.BitDepth == 12)
				{
					this.SubsamplingX = (int)r.F(1);
					this.SubsamplingY = this.SubsamplingX != 0 ? (int)r.F(1) : 0;
				}
				else
				{
					this.SubsamplingX = 1;
				}
			}

			if (this.SubsamplingX != 0 && this.SubsamplingY != 0)
			{
				this.ChromaSamplePosition = (int)r.F(2);
			}
		}

		this.SeparateUvDeltaQ = r.Flag();
	}
}
