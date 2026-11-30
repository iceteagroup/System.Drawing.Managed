// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The frame header of an intra frame (AV1 specification, 5.9): the frame size, tiles, quantization, segmentation,
/// delta q and loop filter, loop filter, CDEF, loop restoration, transform mode and film grain parameters.
/// </summary>
internal sealed class Av1FrameHeader
{
	public const int MaxSegments = 8;
	public const int SegLvlMax = 8;
	public const int SegLvlAltQ = 0;
	public const int SegLvlAltLfYV = 1;
	public const int SegLvlRefFrame = 5;
	public const int RestoreNone = 0;
	public const int RestoreWiener = 1;
	public const int RestoreSgrproj = 2;
	public const int RestoreSwitchable = 3;
	public const int TxModeOnly4x4 = 0;
	public const int TxModeLargest = 1;
	public const int TxModeSelect = 2;
	public const int SuperresNum = 8;

	private static readonly int[] SegmentationFeatureBits = { 8, 6, 6, 6, 6, 3, 0, 0 };
	private static readonly bool[] SegmentationFeatureSigned = { true, true, true, true, true, false, false, false };
	private static readonly int[] SegmentationFeatureMax = { 255, 63, 63, 63, 63, 7, 0, 0 };
	private static readonly int[] RemapLrType = { RestoreNone, RestoreSwitchable, RestoreWiener, RestoreSgrproj };

	public int FrameType { get; private set; }

	public bool ShowFrame { get; private set; }

	public bool ShowableFrame { get; private set; }

	public bool ErrorResilientMode { get; private set; }

	public bool DisableCdfUpdate { get; private set; }

	public bool AllowScreenContentTools { get; private set; }

	public bool AllowIntrabc { get; private set; }

	public int FrameWidth { get; private set; }

	public int FrameHeight { get; private set; }

	public int UpscaledWidth { get; private set; }

	public int RenderWidth { get; private set; }

	public int RenderHeight { get; private set; }

	public bool UseSuperres { get; private set; }

	public int SuperresDenom { get; private set; } = SuperresNum;

	public int MiCols { get; private set; }

	public int MiRows { get; private set; }

	public bool DisableFrameEndUpdateCdf { get; private set; }

	// Tile info.
	public int TileCols { get; private set; }

	public int TileRows { get; private set; }

	public int TileColsLog2 { get; private set; }

	public int TileRowsLog2 { get; private set; }

	public int[] MiColStarts { get; } = new int[65];

	public int[] MiRowStarts { get; } = new int[65];

	public int ContextUpdateTileId { get; private set; }

	public int TileSizeBytes { get; private set; }

	// Quantization.
	public int BaseQIdx { get; private set; }

	public int DeltaQYDc { get; private set; }

	public int DeltaQUDc { get; private set; }

	public int DeltaQUAc { get; private set; }

	public int DeltaQVDc { get; private set; }

	public int DeltaQVAc { get; private set; }

	public bool UsingQmatrix { get; private set; }

	public int QmY { get; private set; }

	public int QmU { get; private set; }

	public int QmV { get; private set; }

	// Segmentation.
	public bool SegmentationEnabled { get; private set; }

	public bool[,] FeatureEnabled { get; } = new bool[MaxSegments, SegLvlMax];

	public int[,] FeatureData { get; } = new int[MaxSegments, SegLvlMax];

	public bool SegIdPreSkip { get; private set; }

	public int LastActiveSegId { get; private set; }

	// Delta q and delta loop filter.
	public bool DeltaQPresent { get; private set; }

	public int DeltaQRes { get; private set; }

	public bool DeltaLfPresent { get; private set; }

	public int DeltaLfRes { get; private set; }

	public bool DeltaLfMulti { get; private set; }

	// Lossless.
	public bool CodedLossless { get; private set; }

	public bool AllLossless { get; private set; }

	public bool[] LosslessArray { get; } = new bool[MaxSegments];

	public int[,] SegQMLevel { get; } = new int[3, MaxSegments];

	// Loop filter.
	public int[] LoopFilterLevel { get; } = new int[4];

	public int LoopFilterSharpness { get; private set; }

	public bool LoopFilterDeltaEnabled { get; private set; }

	public int[] LoopFilterRefDeltas { get; } = { 1, 0, 0, 0, -1, 0, -1, -1 };

	public int[] LoopFilterModeDeltas { get; } = new int[2];

	// CDEF.
	public int CdefDamping { get; private set; } = 3;

	public int CdefBits { get; private set; }

	public int[] CdefYPriStrength { get; } = new int[8];

	public int[] CdefYSecStrength { get; } = new int[8];

	public int[] CdefUvPriStrength { get; } = new int[8];

	public int[] CdefUvSecStrength { get; } = new int[8];

	// Loop restoration.
	public int[] FrameRestorationType { get; } = new int[3];

	public int[] LoopRestorationSize { get; } = new int[3];

	public bool UsesLr { get; private set; }

	public int TxMode { get; private set; }

	public bool ReducedTxSet { get; private set; }

	public Av1FilmGrain FilmGrain { get; } = new();

	/// <summary>Returns the quantizer index of a segment (get_qindex), with the current delta q index.</summary>
	/// <param name="ignoreDeltaQ">Whether to ignore the block's delta q.</param>
	/// <param name="segmentId">The segment.</param>
	/// <param name="currentQIndex">The current quantizer index of the block.</param>
	/// <returns>The quantizer index.</returns>
	public int GetQIndex(bool ignoreDeltaQ, int segmentId, int currentQIndex)
	{
		if (this.SegmentationEnabled && this.FeatureEnabled[segmentId, SegLvlAltQ])
		{
			int data = this.FeatureData[segmentId, SegLvlAltQ];
			int qindex = this.BaseQIdx + data;
			if (!ignoreDeltaQ && this.DeltaQPresent)
			{
				qindex = currentQIndex + data;
			}

			return MathCompat.Clamp(qindex, 0, 255);
		}

		return !ignoreDeltaQ && this.DeltaQPresent ? currentQIndex : this.BaseQIdx;
	}

	/// <summary>Returns whether a segmentation feature is active for a segment (seg_feature_active_idx).</summary>
	/// <param name="segmentId">The segment.</param>
	/// <param name="feature">The feature.</param>
	/// <returns>True when active.</returns>
	public bool SegFeatureActive(int segmentId, int feature) => this.SegmentationEnabled && this.FeatureEnabled[segmentId, feature];

	/// <summary>Parses the uncompressed header of an intra frame.</summary>
	/// <param name="r">The reader, at the start of the frame header.</param>
	/// <param name="seq">The sequence header.</param>
	/// <param name="temporalId">The temporal id of the OBU.</param>
	/// <param name="spatialId">The spatial id of the OBU.</param>
	/// <returns>The header.</returns>
	public static Av1FrameHeader Parse(ref Av1BitReader r, Av1SequenceHeader seq, int temporalId, int spatialId)
	{
		var h = new Av1FrameHeader();
		bool frameIsIntra;
		int idLen = seq.FrameIdNumbersPresent ? seq.AdditionalFrameIdLength + seq.DeltaFrameIdLength + 1 : 0;
		if (seq.ReducedStillPictureHeader)
		{
			h.FrameType = 0;
			frameIsIntra = true;
			h.ShowFrame = true;
		}
		else
		{
			if (r.Flag())
			{
				throw new NotSupportedException("An AV1 frame that shows an earlier frame is not supported.");
			}

			h.FrameType = (int)r.F(2);
			frameIsIntra = h.FrameType is 0 or 2;
			if (!frameIsIntra)
			{
				throw new NotSupportedException("AV1 inter frames are not supported: only the key frame of an image is decoded.");
			}

			h.ShowFrame = r.Flag();
			if (h.ShowFrame && seq.DecoderModelInfoPresent && !seq.EqualPictureInterval)
			{
				r.F(seq.FramePresentationTimeLength);
			}

			h.ShowableFrame = h.ShowFrame ? h.FrameType != 0 : r.Flag();

			h.ErrorResilientMode = (h.FrameType == 0 && h.ShowFrame) || r.Flag();
		}

		h.DisableCdfUpdate = r.Flag();
		h.AllowScreenContentTools = seq.ForceScreenContentTools == Av1SequenceHeader.Select ? r.Flag() : seq.ForceScreenContentTools != 0;
		if (h.AllowScreenContentTools && seq.ForceIntegerMv == Av1SequenceHeader.Select)
		{
			r.F(1);
		}

		if (seq.FrameIdNumbersPresent)
		{
			r.F(idLen);
		}

		bool frameSizeOverride = !seq.ReducedStillPictureHeader && r.Flag();
		r.F(seq.OrderHintBits);
		if (seq.DecoderModelInfoPresent && r.Flag())
		{
			for (int op = 0; op < seq.OperatingPointsCount; op++)
			{
				if (seq.DecoderModelPresentForOp[op])
				{
					int idc = seq.OperatingPointIdc[op];
					bool inTemporal = ((idc >> temporalId) & 1) != 0;
					bool inSpatial = ((idc >> (spatialId + 8)) & 1) != 0;
					if (idc == 0 || (inTemporal && inSpatial))
					{
						r.F(seq.BufferRemovalTimeLength);
					}
				}
			}
		}

		int refreshFrameFlags = h.FrameType == 0 && h.ShowFrame ? 0xFF : (int)r.F(8);
		if (refreshFrameFlags != 0xFF && h.ErrorResilientMode && seq.EnableOrderHint)
		{
			for (int i = 0; i < 8; i++)
			{
				r.F(seq.OrderHintBits);
			}
		}

		// frame_size, render_size.
		if (frameSizeOverride)
		{
			h.FrameWidth = (int)r.F(seq.FrameWidthBits) + 1;
			h.FrameHeight = (int)r.F(seq.FrameHeightBits) + 1;
		}
		else
		{
			h.FrameWidth = seq.MaxFrameWidth;
			h.FrameHeight = seq.MaxFrameHeight;
		}

		h.UseSuperres = seq.EnableSuperres && r.Flag();
		h.SuperresDenom = h.UseSuperres ? (int)r.F(3) + 9 : SuperresNum;
		h.UpscaledWidth = h.FrameWidth;
		h.FrameWidth = ((h.UpscaledWidth * SuperresNum) + (h.SuperresDenom / 2)) / h.SuperresDenom;
		h.MiCols = 2 * ((h.FrameWidth + 7) >> 3);
		h.MiRows = 2 * ((h.FrameHeight + 7) >> 3);
		if (r.Flag())
		{
			h.RenderWidth = (int)r.F(16) + 1;
			h.RenderHeight = (int)r.F(16) + 1;
		}
		else
		{
			h.RenderWidth = h.UpscaledWidth;
			h.RenderHeight = h.FrameHeight;
		}

		if (h.AllowScreenContentTools && h.UpscaledWidth == h.FrameWidth)
		{
			h.AllowIntrabc = r.Flag();
		}

		h.DisableFrameEndUpdateCdf = seq.ReducedStillPictureHeader || h.DisableCdfUpdate || r.Flag();
		h.ReadTileInfo(ref r, seq);
		h.ReadQuantizationParams(ref r, seq);
		h.ReadSegmentationParams(ref r);
		if (h.BaseQIdx > 0)
		{
			h.DeltaQPresent = r.Flag();
		}

		if (h.DeltaQPresent)
		{
			h.DeltaQRes = (int)r.F(2);
			if (!h.AllowIntrabc)
			{
				h.DeltaLfPresent = r.Flag();
			}

			if (h.DeltaLfPresent)
			{
				h.DeltaLfRes = (int)r.F(2);
				h.DeltaLfMulti = r.Flag();
			}
		}

		h.CodedLossless = true;
		for (int segmentId = 0; segmentId < MaxSegments; segmentId++)
		{
			int qindex = h.GetQIndex(true, segmentId, h.BaseQIdx);
			h.LosslessArray[segmentId] = qindex == 0 && h.DeltaQYDc == 0 && h.DeltaQUAc == 0 && h.DeltaQUDc == 0 && h.DeltaQVAc == 0 && h.DeltaQVDc == 0;
			if (!h.LosslessArray[segmentId])
			{
				h.CodedLossless = false;
			}

			if (h.UsingQmatrix)
			{
				bool lossless = h.LosslessArray[segmentId];
				h.SegQMLevel[0, segmentId] = lossless ? 15 : h.QmY;
				h.SegQMLevel[1, segmentId] = lossless ? 15 : h.QmU;
				h.SegQMLevel[2, segmentId] = lossless ? 15 : h.QmV;
			}
		}

		h.AllLossless = h.CodedLossless && h.FrameWidth == h.UpscaledWidth;
		h.ReadLoopFilterParams(ref r, seq);
		h.ReadCdefParams(ref r, seq);
		h.ReadLrParams(ref r, seq);
		h.TxMode = h.CodedLossless ? TxModeOnly4x4 : r.Flag() ? TxModeSelect : TxModeLargest;

		// frame_reference_mode, skip_mode_params, allow_warped_motion and global_motion_params read nothing for intra frames.
		h.ReducedTxSet = r.Flag();
		h.ReadFilmGrainParams(ref r, seq);
		return h;
	}

	private static int TileLog2(int blkSize, int target)
	{
		int k = 0;
		while ((blkSize << k) < target)
		{
			k++;
		}

		return k;
	}

	private void ReadTileInfo(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		int sbCols = seq.Use128x128Superblock ? (this.MiCols + 31) >> 5 : (this.MiCols + 15) >> 4;
		int sbRows = seq.Use128x128Superblock ? (this.MiRows + 31) >> 5 : (this.MiRows + 15) >> 4;
		int sbShift = seq.Use128x128Superblock ? 5 : 4;
		int sbSize = sbShift + 2;
		int maxTileWidthSb = 4096 >> sbSize;
		int maxTileAreaSb = (4096 * 2304) >> (2 * sbSize);
		int minLog2TileCols = TileLog2(maxTileWidthSb, sbCols);
		int maxLog2TileCols = TileLog2(1, Math.Min(sbCols, 64));
		int maxLog2TileRows = TileLog2(1, Math.Min(sbRows, 64));
		int minLog2Tiles = Math.Max(minLog2TileCols, TileLog2(maxTileAreaSb, sbRows * sbCols));
		if (r.Flag())
		{
			this.TileColsLog2 = minLog2TileCols;
			while (this.TileColsLog2 < maxLog2TileCols && r.Flag())
			{
				this.TileColsLog2++;
			}

			int tileWidthSb = (sbCols + (1 << this.TileColsLog2) - 1) >> this.TileColsLog2;
			int i = 0;
			for (int startSb = 0; startSb < sbCols; startSb += tileWidthSb)
			{
				this.MiColStarts[i++] = startSb << sbShift;
			}

			this.MiColStarts[i] = this.MiCols;
			this.TileCols = i;
			int minLog2TileRows = Math.Max(minLog2Tiles - this.TileColsLog2, 0);
			this.TileRowsLog2 = minLog2TileRows;
			while (this.TileRowsLog2 < maxLog2TileRows && r.Flag())
			{
				this.TileRowsLog2++;
			}

			int tileHeightSb = (sbRows + (1 << this.TileRowsLog2) - 1) >> this.TileRowsLog2;
			i = 0;
			for (int startSb = 0; startSb < sbRows; startSb += tileHeightSb)
			{
				this.MiRowStarts[i++] = startSb << sbShift;
			}

			this.MiRowStarts[i] = this.MiRows;
			this.TileRows = i;
		}
		else
		{
			int widestTileSb = 0;
			int startSb = 0;
			int i;
			for (i = 0; startSb < sbCols; i++)
			{
				if (i >= 64)
				{
					throw new InvalidDataException("The AV1 frame has too many tile columns.");
				}

				this.MiColStarts[i] = startSb << sbShift;
				int maxWidth = Math.Min(sbCols - startSb, maxTileWidthSb);
				int sizeSb = (int)r.Ns((uint)maxWidth) + 1;
				widestTileSb = Math.Max(sizeSb, widestTileSb);
				startSb += sizeSb;
			}

			this.MiColStarts[i] = this.MiCols;
			this.TileCols = i;
			this.TileColsLog2 = TileLog2(1, this.TileCols);
			maxTileAreaSb = minLog2Tiles > 0 ? (sbRows * sbCols) >> (minLog2Tiles + 1) : sbRows * sbCols;
			int maxTileHeightSb = Math.Max(maxTileAreaSb / widestTileSb, 1);
			startSb = 0;
			for (i = 0; startSb < sbRows; i++)
			{
				if (i >= 64)
				{
					throw new InvalidDataException("The AV1 frame has too many tile rows.");
				}

				this.MiRowStarts[i] = startSb << sbShift;
				int maxHeight = Math.Min(sbRows - startSb, maxTileHeightSb);
				startSb += (int)r.Ns((uint)maxHeight) + 1;
			}

			this.MiRowStarts[i] = this.MiRows;
			this.TileRows = i;
			this.TileRowsLog2 = TileLog2(1, this.TileRows);
		}

		if (this.TileColsLog2 > 0 || this.TileRowsLog2 > 0)
		{
			this.ContextUpdateTileId = (int)r.F(this.TileRowsLog2 + this.TileColsLog2);
			this.TileSizeBytes = (int)r.F(2) + 1;
		}
	}

	private void ReadQuantizationParams(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		this.BaseQIdx = (int)r.F(8);
		this.DeltaQYDc = ReadDeltaQ(ref r);
		if (seq.NumPlanes > 1)
		{
			bool diffUvDelta = seq.SeparateUvDeltaQ && r.Flag();
			this.DeltaQUDc = ReadDeltaQ(ref r);
			this.DeltaQUAc = ReadDeltaQ(ref r);
			if (diffUvDelta)
			{
				this.DeltaQVDc = ReadDeltaQ(ref r);
				this.DeltaQVAc = ReadDeltaQ(ref r);
			}
			else
			{
				this.DeltaQVDc = this.DeltaQUDc;
				this.DeltaQVAc = this.DeltaQUAc;
			}
		}

		this.UsingQmatrix = r.Flag();
		if (this.UsingQmatrix)
		{
			this.QmY = (int)r.F(4);
			this.QmU = (int)r.F(4);
			this.QmV = seq.SeparateUvDeltaQ ? (int)r.F(4) : this.QmU;
		}

		static int ReadDeltaQ(ref Av1BitReader r) => r.Flag() ? r.Su(7) : 0;
	}

	private void ReadSegmentationParams(ref Av1BitReader r)
	{
		this.SegmentationEnabled = r.Flag();
		if (this.SegmentationEnabled)
		{
			// primary_ref_frame is PRIMARY_REF_NONE for intra frames: the map and the data are always updated.
			for (int i = 0; i < MaxSegments; i++)
			{
				for (int j = 0; j < SegLvlMax; j++)
				{
					bool enabled = r.Flag();
					this.FeatureEnabled[i, j] = enabled;
					int value = 0;
					if (enabled)
					{
						int bits = SegmentationFeatureBits[j];
						int limit = SegmentationFeatureMax[j];
						value = SegmentationFeatureSigned[j]
							? MathCompat.Clamp(r.Su(1 + bits), -limit, limit)
							: MathCompat.Clamp((int)r.F(bits), 0, limit);
					}

					this.FeatureData[i, j] = value;
				}
			}
		}

		for (int i = 0; i < MaxSegments; i++)
		{
			for (int j = 0; j < SegLvlMax; j++)
			{
				if (this.FeatureEnabled[i, j])
				{
					this.LastActiveSegId = i;
					if (j >= SegLvlRefFrame)
					{
						this.SegIdPreSkip = true;
					}
				}
			}
		}
	}

	private void ReadLoopFilterParams(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		if (this.CodedLossless || this.AllowIntrabc)
		{
			return;
		}

		this.LoopFilterLevel[0] = (int)r.F(6);
		this.LoopFilterLevel[1] = (int)r.F(6);
		if (seq.NumPlanes > 1 && (this.LoopFilterLevel[0] != 0 || this.LoopFilterLevel[1] != 0))
		{
			this.LoopFilterLevel[2] = (int)r.F(6);
			this.LoopFilterLevel[3] = (int)r.F(6);
		}

		this.LoopFilterSharpness = (int)r.F(3);
		this.LoopFilterDeltaEnabled = r.Flag();
		if (this.LoopFilterDeltaEnabled && r.Flag())
		{
			for (int i = 0; i < 8; i++)
			{
				if (r.Flag())
				{
					this.LoopFilterRefDeltas[i] = r.Su(7);
				}
			}

			for (int i = 0; i < 2; i++)
			{
				if (r.Flag())
				{
					this.LoopFilterModeDeltas[i] = r.Su(7);
				}
			}
		}
	}

	private void ReadCdefParams(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		if (this.CodedLossless || this.AllowIntrabc || !seq.EnableCdef)
		{
			this.CdefBits = 0;
			this.CdefDamping = 3;
			return;
		}

		this.CdefDamping = (int)r.F(2) + 3;
		this.CdefBits = (int)r.F(2);
		for (int i = 0; i < (1 << this.CdefBits); i++)
		{
			this.CdefYPriStrength[i] = (int)r.F(4);
			this.CdefYSecStrength[i] = (int)r.F(2);
			if (this.CdefYSecStrength[i] == 3)
			{
				this.CdefYSecStrength[i]++;
			}

			if (seq.NumPlanes > 1)
			{
				this.CdefUvPriStrength[i] = (int)r.F(4);
				this.CdefUvSecStrength[i] = (int)r.F(2);
				if (this.CdefUvSecStrength[i] == 3)
				{
					this.CdefUvSecStrength[i]++;
				}
			}
		}
	}

	private void ReadLrParams(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		if (this.AllLossless || this.AllowIntrabc || !seq.EnableRestoration)
		{
			return;
		}

		bool usesChromaLr = false;
		for (int i = 0; i < seq.NumPlanes; i++)
		{
			this.FrameRestorationType[i] = RemapLrType[r.F(2)];
			if (this.FrameRestorationType[i] != RestoreNone)
			{
				this.UsesLr = true;
				usesChromaLr |= i > 0;
			}
		}

		if (this.UsesLr)
		{
			int lrUnitShift = (int)r.F(1);
			if (seq.Use128x128Superblock)
			{
				lrUnitShift++;
			}
			else if (lrUnitShift != 0)
			{
				lrUnitShift += (int)r.F(1);
			}

			this.LoopRestorationSize[0] = 256 >> (2 - lrUnitShift);
			int lrUvShift = seq.SubsamplingX != 0 && seq.SubsamplingY != 0 && usesChromaLr ? (int)r.F(1) : 0;
			this.LoopRestorationSize[1] = this.LoopRestorationSize[0] >> lrUvShift;
			this.LoopRestorationSize[2] = this.LoopRestorationSize[0] >> lrUvShift;
		}
	}

	private void ReadFilmGrainParams(ref Av1BitReader r, Av1SequenceHeader seq)
	{
		Av1FilmGrain g = this.FilmGrain;
		if (!seq.FilmGrainParamsPresent || (!this.ShowFrame && !this.ShowableFrame))
		{
			return;
		}

		g.ApplyGrain = r.Flag();
		if (!g.ApplyGrain)
		{
			return;
		}

		g.GrainSeed = (int)r.F(16);

		// update_grain is 1 for intra frames.
		g.NumYPoints = (int)r.F(4);
		if (g.NumYPoints > 14)
		{
			throw new InvalidDataException("The AV1 film grain has too many luma points.");
		}

		for (int i = 0; i < g.NumYPoints; i++)
		{
			g.PointYValue[i] = (byte)r.F(8);
			g.PointYScaling[i] = (byte)r.F(8);
		}

		g.ChromaScalingFromLuma = !seq.MonoChrome && r.Flag();
		if (seq.MonoChrome || g.ChromaScalingFromLuma || (seq.SubsamplingX == 1 && seq.SubsamplingY == 1 && g.NumYPoints == 0))
		{
			g.NumCbPoints = 0;
			g.NumCrPoints = 0;
		}
		else
		{
			g.NumCbPoints = (int)r.F(4);
			if (g.NumCbPoints > 10)
			{
				throw new InvalidDataException("The AV1 film grain has too many Cb points.");
			}

			for (int i = 0; i < g.NumCbPoints; i++)
			{
				g.PointCbValue[i] = (byte)r.F(8);
				g.PointCbScaling[i] = (byte)r.F(8);
			}

			g.NumCrPoints = (int)r.F(4);
			if (g.NumCrPoints > 10)
			{
				throw new InvalidDataException("The AV1 film grain has too many Cr points.");
			}

			for (int i = 0; i < g.NumCrPoints; i++)
			{
				g.PointCrValue[i] = (byte)r.F(8);
				g.PointCrScaling[i] = (byte)r.F(8);
			}
		}

		g.GrainScalingMinus8 = (int)r.F(2);
		g.ArCoeffLag = (int)r.F(2);
		int numPosLuma = 2 * g.ArCoeffLag * (g.ArCoeffLag + 1);
		int numPosChroma = numPosLuma;
		if (g.NumYPoints != 0)
		{
			numPosChroma = numPosLuma + 1;
			for (int i = 0; i < numPosLuma; i++)
			{
				g.ArCoeffsYPlus128[i] = (int)r.F(8);
			}
		}

		if (g.ChromaScalingFromLuma || g.NumCbPoints != 0)
		{
			for (int i = 0; i < numPosChroma; i++)
			{
				g.ArCoeffsCbPlus128[i] = (int)r.F(8);
			}
		}

		if (g.ChromaScalingFromLuma || g.NumCrPoints != 0)
		{
			for (int i = 0; i < numPosChroma; i++)
			{
				g.ArCoeffsCrPlus128[i] = (int)r.F(8);
			}
		}

		g.ArCoeffShiftMinus6 = (int)r.F(2);
		g.GrainScaleShift = (int)r.F(2);
		if (g.NumCbPoints != 0)
		{
			g.CbMult = (int)r.F(8);
			g.CbLumaMult = (int)r.F(8);
			g.CbOffset = (int)r.F(9);
		}

		if (g.NumCrPoints != 0)
		{
			g.CrMult = (int)r.F(8);
			g.CrLumaMult = (int)r.F(8);
			g.CrOffset = (int)r.F(9);
		}

		g.OverlapFlag = r.Flag();
		g.ClipToRestrictedRange = r.Flag();
	}
}
