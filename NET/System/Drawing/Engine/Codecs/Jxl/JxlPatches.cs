// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The patches of a frame: rectangles of reference frames that are drawn on it, such as letters that occur several times
/// (ISO/IEC 18181-1, K.3.1).
/// </summary>
internal sealed class JxlPatches
{
	private const int ReferenceCount = 4;
	private const int CountContext = 0;
	private const int ReferenceContext = 1;
	private const int SizeContext = 2;
	private const int SourceContext = 3;
	private const int PositionContext = 4;
	private const int ModeContext = 5;
	private const int OffsetContext = 6;
	private const int RepeatContext = 7;
	private const int AlphaContext = 8;
	private const int ClampContext = 9;
	private const int Contexts = 10;

	private readonly List<Patch> patches = new();
	private readonly int extraChannels;

	private JxlPatches(int extraChannels) => this.extraChannels = extraChannels;

	/// <summary>Reads the patches of a frame.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="header">The frame header.</param>
	/// <param name="extraChannels">The number of extra channels.</param>
	/// <param name="references">The reference frames.</param>
	/// <returns>The patches.</returns>
	public static JxlPatches Read(JxlBitReader reader, JxlFrameHeader header, int extraChannels, JxlReferenceFrame?[] references)
	{
		JxlPatches result = new(extraChannels);
		JxlSymbolReader symbols = new(JxlEntropyCode.Read(reader, Contexts), reader);
		int width = header.BlockWidth * 8;
		int height = header.BlockHeight * 8;
		uint count = symbols.ReadUint(CountContext);
		long maxSources = 1024 + ((long)width * height / 4);
		long maxPatches = maxSources * 4;
		if (count > maxSources)
		{
			throw new InvalidDataException("A JPEG XL frame has too many patches.");
		}

		for (uint i = 0; i < count; i++)
		{
			uint slot = symbols.ReadUint(ReferenceContext);
			if (slot >= ReferenceCount || references[slot] is not { IsBeforeColorTransform: true } reference)
			{
				throw new InvalidDataException("The reference frame of a JPEG XL patch is invalid.");
			}

			long sourceX = symbols.ReadUint(SourceContext);
			long sourceY = symbols.ReadUint(SourceContext);
			long patchWidth = symbols.ReadUint(SizeContext) + 1L;
			long patchHeight = symbols.ReadUint(SizeContext) + 1L;
			if (sourceX + patchWidth > reference.Width || sourceY + patchHeight > reference.Height || patchWidth > width || patchHeight > height)
			{
				throw new InvalidDataException("A JPEG XL patch is outside its reference frame.");
			}

			long repeats = symbols.ReadUint(RepeatContext) + 1L;
			if ((result.patches.Count + repeats) * (extraChannels + 1) > maxPatches * 4 || result.patches.Count + repeats > maxPatches)
			{
				throw new InvalidDataException("A JPEG XL frame has too many patches.");
			}

			Rectangle source = new((int)sourceX, (int)sourceY, (int)patchWidth, (int)patchHeight);
			long x = 0;
			long y = 0;
			for (long repeat = 0; repeat < repeats; repeat++)
			{
				x = repeat == 0 ? symbols.ReadUint(PositionContext) : x + JxlSymbolReader.UnpackSigned(symbols.ReadUint(OffsetContext));
				y = repeat == 0 ? symbols.ReadUint(PositionContext) : y + JxlSymbolReader.UnpackSigned(symbols.ReadUint(OffsetContext));
				if (x < 0 || y < 0 || x + patchWidth > width || y + patchHeight > height)
				{
					throw new InvalidDataException("A JPEG XL patch is outside its frame.");
				}

				JxlLayerBlending[] blendings = new JxlLayerBlending[extraChannels + 1];
				for (int c = 0; c < blendings.Length; c++)
				{
					blendings[c] = ReadBlending(symbols, extraChannels);
				}

				result.patches.Add(new Patch(reference, source, new Point((int)x, (int)y), blendings));
			}

			reader.CheckEnd();
		}

		symbols.CheckFinalState();
		return result;
	}

	/// <summary>Draws the patches.</summary>
	/// <param name="planes">The planes of the frame.</param>
	/// <param name="extraChannelInfo">The extra channels.</param>
	public void Draw(JxlPlane[] planes, JxlExtraChannel[] extraChannelInfo)
	{
		if (this.patches.Count == 0)
		{
			return;
		}

		int width = planes[0].Width;
		int height = planes[0].Height;
		for (int c = 3; c < planes.Length; c++)
		{
			if (planes[c].Width != width || planes[c].Height != height)
			{
				throw new InvalidDataException("The extra channels of a JPEG XL frame with patches differ in size.");
			}
		}

		JxlBlender blender = new(extraChannelInfo, width);
		foreach (Patch patch in this.patches)
		{
			int count = Math.Min(patch.Source.Width, width - patch.Position.X);
			int rows = Math.Min(patch.Source.Height, height - patch.Position.Y);
			for (int y = 0; y < rows && count > 0; y++)
			{
				JxlLayer layer = new(planes, patch.Position.X, patch.Position.Y + y);
				JxlLayer source = new(patch.Reference.Planes, patch.Source.X, patch.Source.Y + y);
				blender.Blend(layer, source, layer, count, patch.Blendings[0], patch.Blendings.AsSpan(1, this.extraChannels));
			}
		}
	}

	private static JxlLayerBlending ReadBlending(JxlSymbolReader symbols, int extraChannels)
	{
		uint mode = symbols.ReadUint(ModeContext);
		if (mode > (uint)JxlLayerMode.WeightedAddBelow)
		{
			throw new InvalidDataException("The blend mode of a JPEG XL patch is invalid.");
		}

		bool usesAlpha = mode >= (uint)JxlLayerMode.BlendAbove;
		uint alpha = usesAlpha && extraChannels > 1 ? symbols.ReadUint(AlphaContext) : 0;
		if (alpha > 0 && alpha >= extraChannels)
		{
			throw new InvalidDataException("The alpha channel of a JPEG XL patch is invalid.");
		}

		bool clamp = (usesAlpha || mode == (uint)JxlLayerMode.Multiply) && symbols.ReadUint(ClampContext) != 0;
		return new JxlLayerBlending((JxlLayerMode)mode, (int)alpha, clamp);
	}

	private sealed record Patch(JxlReferenceFrame Reference, Rectangle Source, Point Position, JxlLayerBlending[] Blendings);
}
