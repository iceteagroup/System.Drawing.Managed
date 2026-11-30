// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// Decodes the first frame of an AV1 bitstream (low-overhead format: OBUs with size fields, as in AVIF items and
/// <c>av1C</c>): an intra frame, as every AVIF image item is.
/// </summary>
/// <remarks>
/// Written from the AV1 specification (AOMedia), sections 5 (syntax), 7 (decoding process) and 8 (parsing process). The
/// first shown frame is decoded and returned with the loop filter, CDEF, superres, loop restoration and film grain
/// applied; later frames (an image sequence) are ignored.
/// </remarks>
internal static class Av1Decoder
{
	private const int ObuSequenceHeader = 1;
	private const int ObuTemporalDelimiter = 2;
	private const int ObuFrameHeader = 3;
	private const int ObuTileGroup = 4;
	private const int ObuFrame = 6;
	private const int ObuRedundantFrameHeader = 7;

	/// <summary>Decodes the first frame.</summary>
	/// <param name="data">The OBUs.</param>
	/// <param name="sequence">A sequence header to start from (the av1C configuration), or null.</param>
	/// <param name="limits">The decoder limits.</param>
	/// <returns>The image.</returns>
	public static Av1Image Decode(byte[] data, Av1SequenceHeader? sequence, CodecLimits limits)
	{
		try
		{
			return DecodeCore(data, sequence, limits);
		}
		catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException)
		{
			// A malformed stream that the syntax checks did not catch (a value no conformant stream has).
			throw new InvalidDataException("The AV1 data is not valid.", e);
		}
	}

	private static Av1Image DecodeCore(byte[] data, Av1SequenceHeader? sequence, CodecLimits limits)
	{
		Av1SequenceHeader? seq = sequence;
		Av1FrameHeader? header = null;
		Av1Frame? frame = null;
		Av1TileDecoder? tiles = null;
		int position = 0;
		while (position < data.Length)
		{
			var r = new Av1BitReader(data.AsSpan(position));
			r.F(1);
			int obuType = (int)r.F(4);
			bool extensionFlag = r.Flag();
			bool hasSizeField = r.Flag();
			r.F(1);
			int temporalId = 0, spatialId = 0;
			if (extensionFlag)
			{
				temporalId = (int)r.F(3);
				spatialId = (int)r.F(2);
				r.F(3);
			}

			long obuSize = hasSizeField ? (long)r.Leb128() : data.Length - position - 1 - (extensionFlag ? 1 : 0);
			int start = position + r.BytePosition;
			if (obuSize < 0 || start + obuSize > data.Length)
			{
				throw new InvalidDataException("An AV1 OBU is truncated.");
			}

			int size = (int)obuSize;
			position = start + size;

			// Layers not in the operating point are dropped (the first operating point is decoded).
			if (seq is not null && obuType != ObuSequenceHeader && obuType != ObuTemporalDelimiter && seq.OperatingPointIdc[0] != 0 && extensionFlag)
			{
				int idc = seq.OperatingPointIdc[0];
				if (((idc >> temporalId) & 1) == 0 || ((idc >> (spatialId + 8)) & 1) == 0)
				{
					continue;
				}
			}

			switch (obuType)
			{
				case ObuSequenceHeader:
					seq = Av1SequenceHeader.Parse(data.AsSpan(start, size));
					break;
				case ObuFrameHeader:
				case ObuRedundantFrameHeader:
				case ObuFrame:
				{
					if (seq is null)
					{
						throw new InvalidDataException("The AV1 frame has no sequence header.");
					}

					var fr = new Av1BitReader(data.AsSpan(start, size));
					if (header is null || obuType == ObuFrame)
					{
						header = Av1FrameHeader.Parse(ref fr, seq, temporalId, spatialId);
						CodecGuard.CheckDimensions(header.UpscaledWidth, header.FrameHeight, limits);
						frame = new Av1Frame(seq, header);
						AllocateRestorationUnits(frame);
						tiles = new Av1TileDecoder(frame);
					}

					if (obuType == ObuFrame)
					{
						fr.ByteAlign();
						int headerBytes = fr.BytePosition;
						if (DecodeTileGroup(data, start + headerBytes, size - headerBytes, header, tiles!))
						{
							return Finish(frame!);
						}
					}

					break;
				}

				case ObuTileGroup:
					if (header is null || tiles is null)
					{
						throw new InvalidDataException("An AV1 tile group has no frame header.");
					}

					if (DecodeTileGroup(data, start, size, header, tiles))
					{
						return Finish(frame!);
					}

					break;
			}
		}

		throw new InvalidDataException("The AV1 data has no complete frame.");
	}

	/// <summary>Reads the sequence header of an av1C configuration record (its configOBUs), or returns null.</summary>
	/// <param name="av1C">The av1C box body.</param>
	/// <returns>The sequence header.</returns>
	public static Av1SequenceHeader? ReadConfiguration(ReadOnlySpan<byte> av1C)
	{
		if (av1C.Length <= 4)
		{
			return null;
		}

		ReadOnlySpan<byte> obus = av1C.Slice(4);
		int position = 0;
		while (position < obus.Length)
		{
			var r = new Av1BitReader(obus.Slice(position));
			r.F(1);
			int obuType = (int)r.F(4);
			bool extensionFlag = r.Flag();
			bool hasSizeField = r.Flag();
			r.F(1);
			if (extensionFlag)
			{
				r.F(8);
			}

			if (!hasSizeField)
			{
				return null;
			}

			long size = (long)r.Leb128();
			int start = position + r.BytePosition;
			if (size < 0 || start + size > obus.Length)
			{
				return null;
			}

			if (obuType == ObuSequenceHeader)
			{
				return Av1SequenceHeader.Parse(obus.Slice(start, (int)size));
			}

			position = start + (int)size;
		}

		return null;
	}

	private static void AllocateRestorationUnits(Av1Frame frame)
	{
		Av1FrameHeader h = frame.Header;
		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			if (h.FrameRestorationType[plane] == Av1FrameHeader.RestoreNone)
			{
				continue;
			}

			int subX = plane == 0 ? 0 : frame.SubX;
			int subY = plane == 0 ? 0 : frame.SubY;
			int unitSize = h.LoopRestorationSize[plane];
			int unitRows = CountUnitsInFrame(unitSize, Round2(h.FrameHeight, subY));
			int unitCols = CountUnitsInFrame(unitSize, Round2(h.UpscaledWidth, subX));
			frame.Lr[plane] = new Av1LrPlane(unitSize, unitRows, unitCols);
		}

		static int CountUnitsInFrame(int unitSize, int frameSize) => Math.Max((frameSize + (unitSize >> 1)) / unitSize, 1);

		static int Round2(int x, int n) => n == 0 ? x : (x + (1 << (n - 1))) >> n;
	}

	/// <summary>Decodes a tile group; returns true after the last tile of the frame.</summary>
	private static bool DecodeTileGroup(byte[] data, int start, int size, Av1FrameHeader h, Av1TileDecoder tiles)
	{
		int numTiles = h.TileCols * h.TileRows;
		var r = new Av1BitReader(data.AsSpan(start, size));
		bool startAndEndPresent = numTiles > 1 && r.Flag();
		int tgStart = 0, tgEnd = numTiles - 1;
		if (numTiles > 1 && startAndEndPresent)
		{
			int tileBits = h.TileColsLog2 + h.TileRowsLog2;
			tgStart = (int)r.F(tileBits);
			tgEnd = (int)r.F(tileBits);
		}

		r.ByteAlign();
		int position = start + r.BytePosition;
		int remaining = size - r.BytePosition;
		if (tgEnd >= numTiles || tgStart > tgEnd)
		{
			throw new InvalidDataException("The AV1 tile group is not valid.");
		}

		for (int tileNum = tgStart; tileNum <= tgEnd; tileNum++)
		{
			int tileRow = tileNum / h.TileCols;
			int tileCol = tileNum % h.TileCols;
			int tileSize;
			if (tileNum == tgEnd)
			{
				tileSize = remaining;
			}
			else
			{
				var s = new Av1BitReader(data.AsSpan(position, Math.Min(h.TileSizeBytes, Math.Max(0, remaining))));
				tileSize = (int)s.Le(h.TileSizeBytes) + 1;
				position += h.TileSizeBytes;
				remaining -= h.TileSizeBytes;
			}

			if (tileSize <= 0 || tileSize > remaining)
			{
				throw new InvalidDataException("An AV1 tile is truncated.");
			}

			tiles.DecodeTile(data, position, tileSize, tileRow, tileCol);
			position += tileSize;
			remaining -= tileSize;
		}

		return tgEnd == numTiles - 1;
	}

	/// <summary>decode_frame_wrapup: the loop filter, CDEF, superres, loop restoration, then film grain.</summary>
	private static Av1Image Finish(Av1Frame frame)
	{
		Av1LoopFilter.Apply(frame);
		Av1Plane[] planes = Av1PostFilter.Apply(frame);
		planes = Av1FilmGrainSynthesis.Apply(frame, planes);
		return new Av1Image(frame.Sequence, frame.Header, planes);
	}
}
