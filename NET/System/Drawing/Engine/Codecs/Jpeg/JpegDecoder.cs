// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Decodes JPEG files: baseline, extended sequential and progressive DCT with Huffman coding, 8-bit samples, 1, 3 or 4
/// components with any sampling factors (ITU-T T.81), JFIF 1.02, EXIF and Adobe APP14 metadata.
/// </summary>
/// <remarks>
/// <para>
/// Output as GDI+: greyscale files decode to <see cref="PixelLayout.Format8bppIndexed"/> with a grey palette, all other
/// files to <see cref="PixelLayout.Format24bppRgb"/> (CMYK and YCCK are converted to RGB). The EXIF orientation is
/// reported as a property but not applied. Truncated or corrupt entropy-coded data does not fail the decode: the part
/// decoded so far is kept and the rest is grey (RGB 128, 128, 128), and decoding resumes at the next restart marker
/// when the file has restart intervals.
/// GDI+ parity: unverified (grey fill of truncated files; check a truncated baseline and progressive file on Windows).
/// Not supported (<see cref="NotSupportedException"/>): arithmetic coding (SOF9-SOF15), lossless and hierarchical
/// modes, 12-bit samples, and 2 or more than 4 components.
/// </para>
/// <para>
/// Decoding takes two passes over the segments. The header pass (<see cref="ReadHeader"/>) reads every table and scan
/// header, checks everything the decode checks and skips the entropy-coded data (it decodes only the first MCU of the
/// first scan, whose success the decode depends on), so it throws exactly what the decode would throw. The decode pass
/// then knows the scan structure: a sequential frame coded in one scan is decoded MCU line by MCU line into rings of
/// three MCU lines per component and converted into the output as it goes, so the output buffer is the only
/// full-size allocation; a progressive frame keeps its coefficients in pooled chunks (<see cref="JpegCoefficientStore"/>)
/// and is converted the same way after its last scan; any other sequential frame (several scans) uses whole planes.
/// </para>
/// <para>
/// The decode pass can produce the image at 1/2, 1/4 or 1/8 scale (<see cref="DecodePixels"/>): each output sample is
/// then the mean of the corresponding full-size samples, computed in the DCT domain (<see cref="JpegScaledIdct"/>), and
/// the AC scans of the components that need only DC coefficients are skipped.
/// </para>
/// </remarks>
internal sealed class JpegDecoder
{
	/// <summary>The largest number of scans processed; further scans are ignored.</summary>
	public const int MaxScans = 1024;

	/// <summary>The GDI+ raw format GUID of JPEG (ImageFormat.Jpeg).</summary>
	public static readonly Guid FormatGuid = new("b96b3cae-0728-11d3-9d7b-0000f81ef32e");

	private static readonly JpegHuffmanTable[] Defaults = CreateDefaults();

	private readonly byte[] data;
	private readonly int end;
	private readonly CodecLimits limits;
	private readonly ushort[]?[] quantization = new ushort[4][];
	private readonly JpegHuffmanTable[] dcTables = { new(), new(), new(), new() };
	private readonly JpegHuffmanTable[] acTables = { new(), new(), new(), new() };
	private readonly JpegMetadata metadata = new();
	private readonly JpegScanDecoder scanDecoder;

	/// <summary>
	/// The pins of the arrays the decode keeps pointers to (work blocks, dequantization tables, planes, coefficient
	/// chunks): released by <see cref="Run"/> and <see cref="RunHeader"/> on every exit, once nothing uses them.
	/// </summary>
	private readonly ArrayPins pins = new();

	/// <summary>The header pass result the decode pass follows, or <see langword="null"/> for the header pass itself.</summary>
	private readonly JpegHeader? header;
	private readonly int scale;
	private JpegFrame? frame;
	private int restartInterval;
	private int scans;
	private bool allocated;

	// Header pass state.
	private bool probed;
	private bool firstMcuDecoded;
	private bool uncertain;
	private int scanCount;
	private bool singleFullScan;

	// Decode pass state.
	private PixelBuffer? output;
	private LineWriter? lineWriter;

	private JpegDecoder(byte[] data, int end, CodecLimits limits, JpegHeader? header, int scale)
	{
		this.data = data;
		this.end = end;
		this.limits = limits;
		this.header = header;
		this.scale = scale;
		this.scanDecoder = new JpegScanDecoder(data, end, this.pins);
	}

	private bool HeaderPass => this.header is null;

	/// <summary>Gets or sets the description of the file made by the decode pass.</summary>
	private JpegHeader? Described { get; set; }

	/// <summary>
	/// Gets a value indicating whether an MCU has been decoded so far. The header pass knows it from the first MCU of
	/// the first scan: when that MCU decodes, the decode has decoded at least one MCU from then on; when it does not,
	/// the pass stops (<see cref="uncertain"/>). A decode that follows such a header pass may skip scans (AC scans at
	/// 1/8 scale), so it relies on the same fact rather than on its own count.
	/// </summary>
	private bool AnyMcuDecoded => this.HeaderPass ? this.firstMcuDecoded
		: this.scanDecoder.McusDecoded > 0 || (this.scans > 0 && this.header!.CanDecodeLater);

	/// <summary>Gets whether <paramref name="header"/> starts like a JPEG file (SOI followed by a marker).</summary>
	public static bool IsJpeg(ReadOnlySpan<byte> header) =>
		header.Length >= 3 && header[0] == 0xFF && header[1] == JpegTables.SOI && header[2] == 0xFF;

	/// <summary>Decodes a JPEG file.</summary>
	/// <exception cref="InvalidDataException">The data is not a valid JPEG file or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The file uses a coding process that is not supported.</exception>
	public static DecodedImage Decode(ReadOnlySpan<byte> data, CodecLimits? limits = null) => Decode(data, limits, out _);

	/// <summary>Decodes a JPEG file and reports facts about it.</summary>
	public static DecodedImage Decode(ReadOnlySpan<byte> data, CodecLimits? limits, out JpegInfo info)
	{
		byte[] copy = data.ToArray();
		return Decode(copy, copy.Length, limits, out info);
	}

	/// <summary>Decodes the first <paramref name="length"/> bytes of <paramref name="data"/> without copying them.</summary>
	/// <remarks>The array must not change while decoding.</remarks>
	public static DecodedImage Decode(byte[] data, int length, CodecLimits? limits, out JpegInfo info)
	{
		CheckArguments(data, length);
		limits ??= CodecLimits.Default;
		JpegHeader header = ReadHeader(data, length, limits);
		var decoder = new JpegDecoder(data, length, limits, header, 1);
		PixelBuffer pixels = decoder.Run();

		// The properties and facts of the decode pass itself: the header pass stops early on files whose first MCU is
		// corrupt (see JpegHeader.CanDecodeLater).
		JpegHeader decoded = decoder.Described!;
		var image = new DecodedImage { RawFormat = FormatGuid, EmbeddedThumbnail = decoded.Thumbnail };
		image.Properties.AddRange(decoded.Properties);
		image.Frames.Add(new DecodedFrame(pixels));
		info = decoded.Info with { HadErrors = decoder.scanDecoder.HadErrors };
		return image;
	}

	/// <summary>Decodes a JPEG file read from the current position of <paramref name="stream"/> to its end.</summary>
	public static DecodedImage Decode(Stream stream, CodecLimits? limits = null)
	{
		Arguments.ThrowIfNull(stream);
		limits ??= CodecLimits.Default;
		using var buffer = new MemoryStream();
		byte[] chunk = new byte[81920];
		int read;
		while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
		{
			if (buffer.Length + read > Math.Min(limits.MaxTotalBytes, ArrayCompat.MaxLength))
			{
				throw new InvalidDataException("JPEG data exceeds the size limit.");
			}

			buffer.Write(chunk, 0, read);
		}

		return Decode(buffer.GetBuffer(), (int)buffer.Length, limits, out _);
	}

	/// <summary>
	/// Reads the headers of a JPEG file: dimensions, colour space, resolution and property items, without decoding the
	/// pixels. Throws exactly what <see cref="Decode(byte[], int, CodecLimits?, out JpegInfo)"/> throws for the file.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="length">The number of bytes of the file.</param>
	/// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The header; see <see cref="JpegHeader.CanDecodeLater"/>.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid JPEG file or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The file uses a coding process that is not supported.</exception>
	public static JpegHeader ReadHeader(byte[] data, int length, CodecLimits? limits)
	{
		CheckArguments(data, length);
		var decoder = new JpegDecoder(data, length, limits ?? CodecLimits.Default, null, 1);
		return decoder.RunHeader();
	}

	/// <summary>
	/// Decodes the pixels of a file whose header was read by <see cref="ReadHeader"/>, at full size or reduced by
	/// <paramref name="scale"/> (2, 4 or 8: each pixel is then the mean of a <paramref name="scale"/> ×
	/// <paramref name="scale"/> square of the full-size image, the last row and column covering what remains).
	/// </summary>
	/// <param name="data">The same bytes as given to <see cref="ReadHeader"/>.</param>
	/// <param name="length">The number of bytes of the file.</param>
	/// <param name="limits">The limits given to <see cref="ReadHeader"/>.</param>
	/// <param name="header">The header.</param>
	/// <param name="scale">1, 2, 4 or 8.</param>
	/// <returns>The pixels, <see cref="JpegHeader.Width"/> / <paramref name="scale"/> × <see cref="JpegHeader.Height"/> / <paramref name="scale"/> (rounded up), with the resolution of the file.</returns>
	public static PixelBuffer DecodePixels(byte[] data, int length, CodecLimits? limits, JpegHeader header, int scale)
	{
		CheckArguments(data, length);
		Arguments.ThrowIfNull(header);
		if (scale is not (1 or 2 or 4 or 8))
		{
			throw new ArgumentOutOfRangeException(nameof(scale));
		}

		return new JpegDecoder(data, length, limits ?? CodecLimits.Default, header, scale).Run();
	}

	private static void CheckArguments(byte[] data, int length)
	{
		Arguments.ThrowIfNull(data);
		Arguments.ThrowIfNegative(length);
		Arguments.ThrowIfGreaterThan(length, data.Length);
	}

	private static InvalidDataException Invalid(string message) => new("Invalid JPEG data: " + message);

	private JpegHeader RunHeader()
	{
		try
		{
			this.ParseSegments();
			if (this.uncertain)
			{
				return new JpegHeader { CanDecodeLater = false };
			}

			return this.Describe(out _, out _);
		}
		finally
		{
			this.ReleaseTables();
			this.pins.Dispose();
		}
	}

	/// <summary>Drops the references to the dequantization tables, which are pinned only until the decode ends.</summary>
	private void ReleaseTables()
	{
		if (this.frame is { } frame)
		{
			foreach (JpegComponent c in frame.Components)
			{
				c.Dequantization = null;
				c.Quantizers = null;
			}
		}
	}

	/// <summary>Describes the file from the segments read so far (all of them once <see cref="ParseSegments"/> returned).</summary>
	private JpegHeader Describe(out float dpiX, out float dpiY)
	{
		JpegFrame f = this.frame!;
		JpegColorSpace colorSpace = this.DetermineColorSpace();
		List<PropertyEntry> properties = new();
		ushort[]? luminance = this.quantization[f.Components[0].QuantizationTable];
		ushort[]? chrominance = f.Components.Length > 1 ? this.quantization[f.Components[1].QuantizationTable] : null;
		this.metadata.Build(luminance, chrominance, properties, out dpiX, out dpiY);
		string sampling = string.Join(",", Array.ConvertAll(f.Components, c => $"{c.H}x{c.V}"));
		return new JpegHeader
		{
			Width = f.Width,
			Height = f.Height,
			ColorSpace = colorSpace,
			AdobeInverted = this.metadata.HasAdobe,
			DpiX = dpiX,
			DpiY = dpiY,
			Properties = properties,
			Thumbnail = this.metadata.Thumbnail,
			Progressive = f.Progressive,
			CanDecodeLater = true,
			SingleScan = this.singleFullScan && this.scanCount == 1,
			Info = new JpegInfo(f.Progressive, colorSpace, sampling, false, this.metadata.Comment),
		};
	}

	private PixelBuffer Run()
	{
		try
		{
			this.ParseSegments();
			JpegFrame f = this.frame!;

			// The decode pass has read every segment: its own colour space and resolution (the same as the header
			// pass found, unless that pass stopped early).
			JpegColorSpace colorSpace = this.DetermineColorSpace();
			bool adobeInverted = this.metadata.HasAdobe;
			if (f.Progressive)
			{
				this.TransformCoefficients(colorSpace, adobeInverted);
			}
			else if (this.lineWriter is LineWriter writer)
			{
				writer.Finish();
			}
			else
			{
				// Whole planes (several scans): convert everything now.
				this.output = JpegColorConverter.CreateOutput(f, colorSpace);
				new JpegColorConverter.RowConverter(f, colorSpace, adobeInverted, this.output).Convert(0, this.output.Height);
			}

			PixelBuffer pixels = this.output!;
			this.output = null;
			this.Described = this.Describe(out float dpiX, out float dpiY);
			pixels.DpiX = dpiX;
			pixels.DpiY = dpiY;
			return pixels;
		}
		finally
		{
			// The planes and coefficient chunks are pooled: the pixels have been converted (or decoding failed).
			if (this.frame is { } frame)
			{
				foreach (JpegComponent c in frame.Components)
				{
					if (c.Plane is { } plane)
					{
						c.Plane = null;
						LargeArrayPool<byte>.ReturnPinned(plane);
					}

					c.Coefficients?.Dispose();
					c.Coefficients = null;
				}
			}

			if (this.output is { } failed)
			{
				failed.Release();
			}

			// Nothing uses the pinned arrays any more (the planes and chunks went back to the pool above).
			this.ReleaseTables();
			this.pins.Dispose();
		}
	}

	/// <summary>Reads the segments and decodes (or, in the header pass, validates and skips) the scans.</summary>
	private void ParseSegments()
	{
		byte[] d = this.data;
		if (this.end < 4 || d[0] != 0xFF || d[1] != JpegTables.SOI)
		{
			throw Invalid("missing SOI marker.");
		}

		int p = 2;
		while (p < this.end)
		{
			if (d[p] != 0xFF)
			{
				// Garbage between segments: skip it.
				p++;
				continue;
			}

			while (p < this.end && d[p] == 0xFF)
			{
				p++;
			}

			if (p >= this.end)
			{
				break;
			}

			byte marker = d[p++];
			if (marker == 0 || marker == 0x01 || (marker >= JpegTables.RST0 && marker <= JpegTables.RST0 + 7) || marker == JpegTables.SOI)
			{
				continue;
			}

			if (marker == JpegTables.EOI)
			{
				break;
			}

			if (p + 2 > this.end)
			{
				break;
			}

			int length = (d[p] << 8) | d[p + 1];
			if (length < 2 || p + length > this.end)
			{
				if (this.AnyMcuDecoded)
				{
					break;
				}

				throw Invalid("segment length out of range.");
			}

			ReadOnlySpan<byte> segment = d.AsSpan(p + 2, length - 2);
			int next = p + length;
			switch (marker)
			{
				case JpegTables.SOF0:
				case JpegTables.SOF1:
				case JpegTables.SOF2:
					this.ReadFrame(marker, segment);
					break;
				case 0xC3:
				case 0xC5:
				case 0xC6:
				case 0xC7:
					throw new NotSupportedException("Lossless and hierarchical JPEG are not supported.");
				case 0xC9:
				case 0xCA:
				case 0xCB:
				case 0xCD:
				case 0xCE:
				case 0xCF:
					// Arithmetic coding (T.81 annex D) is not implemented in this round.
					throw new NotSupportedException("Arithmetic-coded JPEG is not supported.");
				case JpegTables.DHT:
					this.ReadHuffmanTables(segment);
					break;
				case JpegTables.DQT:
					this.ReadQuantizationTables(segment);
					break;
				case JpegTables.DRI:
					if (segment.Length < 2)
					{
						throw Invalid("DRI segment too short.");
					}

					this.restartInterval = (segment[0] << 8) | segment[1];
					break;
				case JpegTables.SOS:
					if (this.scans >= MaxScans)
					{
						next = this.end;
						break;
					}

					this.scans++;
					next = this.ReadScan(segment, next);
					if (this.uncertain)
					{
						// The header pass cannot tell what the decode does from here: the caller decodes now.
						return;
					}

					break;
				default:
					if ((marker >= JpegTables.APP0 && marker <= 0xEF) || marker == JpegTables.COM)
					{
						this.metadata.AddSegment(marker, segment);
					}

					// DNL (read ahead when the frame needs it), DAC, DHP, EXP and unknown segments are skipped.
					break;
			}

			p = next;
		}

		if (this.frame is null)
		{
			throw Invalid("missing frame header.");
		}

		if (!this.allocated || !this.AnyMcuDecoded)
		{
			throw Invalid("no image data.");
		}
	}

	private JpegColorSpace DetermineColorSpace()
	{
		JpegComponent[] c = this.frame!.Components;
		JpegMetadata m = this.metadata;
		switch (c.Length)
		{
			case 1:
				return JpegColorSpace.Grayscale;
			case 3:
				if (m.HasAdobe)
				{
					return m.AdobeTransform == 0 ? JpegColorSpace.Rgb : JpegColorSpace.YCbCr;
				}

				if (!m.HasJfif && c[0].Id == 'R' && c[1].Id == 'G' && c[2].Id == 'B')
				{
					return JpegColorSpace.Rgb;
				}

				return JpegColorSpace.YCbCr;
			default:
				// GDI+ parity: unverified (4-component files without an Adobe segment are taken as plain, non-inverted CMYK).
				return m.HasAdobe && m.AdobeTransform == 2 ? JpegColorSpace.Ycck : JpegColorSpace.Cmyk;
		}
	}

	private void ReadFrame(byte marker, ReadOnlySpan<byte> s)
	{
		if (this.frame is not null)
		{
			throw Invalid("more than one frame.");
		}

		if (s.Length < 6)
		{
			throw Invalid("frame header too short.");
		}

		int precision = s[0];
		int height = (s[1] << 8) | s[2];
		int width = (s[3] << 8) | s[4];
		int count = s[5];
		if (precision == 12 || precision == 16)
		{
			throw new NotSupportedException("JPEG with 12-bit samples is not supported.");
		}

		if (precision != 8)
		{
			throw Invalid("sample precision.");
		}

		if (width == 0 || count == 0)
		{
			throw Invalid("empty frame.");
		}

		if (count == 2 || count > 4)
		{
			throw new NotSupportedException($"JPEG with {count} components is not supported.");
		}

		if (s.Length < 6 + (count * 3))
		{
			throw Invalid("frame header too short.");
		}

		var components = new JpegComponent[count];
		for (int i = 0; i < count; i++)
		{
			int id = s[6 + (i * 3)];
			int h = s[7 + (i * 3)] >> 4;
			int v = s[7 + (i * 3)] & 15;
			int tq = s[8 + (i * 3)];
			if (h < 1 || h > 4 || v < 1 || v > 4 || tq > 3)
			{
				throw Invalid("component parameters.");
			}

			for (int j = 0; j < i; j++)
			{
				if (components[j].Id == id)
				{
					throw Invalid("duplicate component identifier.");
				}
			}

			components[i] = new JpegComponent { Id = id, Index = i, H = h, V = v, QuantizationTable = tq };
		}

		this.frame = new JpegFrame(marker, width, height, components);
		if (width > this.limits.MaxDimension)
		{
			throw Invalid("image too large.");
		}
	}

	private void ReadQuantizationTables(ReadOnlySpan<byte> s)
	{
		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
		while (s.Length > 0)
		{
			int pq = s[0] >> 4;
			int tq = s[0] & 15;
			int size = pq == 0 ? 64 : 128;
			if (pq > 1 || tq > 3 || s.Length < 1 + size)
			{
				throw Invalid("quantization table.");
			}

			ushort[] table = new ushort[64];
			for (int k = 0; k < 64; k++)
			{
				table[zigzag[k]] = pq == 0 ? s[1 + k] : (ushort)((s[1 + (2 * k)] << 8) | s[2 + (2 * k)]);
			}

			this.quantization[tq] = table;
			s = s[(1 + size)..];
		}
	}

	private void ReadHuffmanTables(ReadOnlySpan<byte> s)
	{
		while (s.Length > 0)
		{
			int tc = s[0] >> 4;
			int th = s[0] & 15;
			if (tc > 1 || th > 3 || s.Length < 17)
			{
				throw Invalid("Huffman table.");
			}

			ReadOnlySpan<byte> counts = s.Slice(1, 16);
			int total = 0;
			foreach (byte n in counts)
			{
				total += n;
			}

			if (total > 256 || s.Length < 17 + total)
			{
				throw Invalid("Huffman table.");
			}

			(tc == 0 ? this.dcTables : this.acTables)[th].Build(counts, s.Slice(17, total));
			s = s[(17 + total)..];
		}
	}

	private int ReadScan(ReadOnlySpan<byte> s, int dataStart)
	{
		JpegFrame f = this.frame ?? throw Invalid("scan before frame header.");
		if (s.Length < 1)
		{
			throw Invalid("scan header too short.");
		}

		int count = s[0];
		if (count < 1 || count > 4 || s.Length < 1 + (count * 2) + 3)
		{
			throw Invalid("scan header.");
		}

		var components = new JpegComponent[count];
		for (int i = 0; i < count; i++)
		{
			int id = s[1 + (i * 2)];
			int tables = s[2 + (i * 2)];
			JpegComponent? c = Array.Find(f.Components, x => x.Id == id);
			if (c is null || Array.IndexOf(components, c) >= 0 || (tables >> 4) > 3 || (tables & 15) > 3)
			{
				throw Invalid("scan component.");
			}

			// Tables not defined by the file fall back to the Annex K tables (as Motion-JPEG frames expect).
			c.DcTable = this.dcTables[tables >> 4].IsDefined ? this.dcTables[tables >> 4] : DefaultTable(true, (tables >> 4) != 0);
			c.AcTable = this.acTables[tables & 15].IsDefined ? this.acTables[tables & 15] : DefaultTable(false, (tables & 15) != 0);
			components[i] = c;
		}

		int o = 1 + (count * 2);
		int ss = s[o];
		int se = s[o + 1];
		int ah = s[o + 2] >> 4;
		int al = s[o + 2] & 15;

		if (f.Progressive)
		{
			bool valid = ss == 0 ? se == 0 : (se >= ss && se <= 63 && count == 1);
			if (!valid || ah > 13 || al > 13)
			{
				throw Invalid("progressive scan parameters.");
			}
		}

		if (count > 1)
		{
			int blocks = 0;
			foreach (JpegComponent c in components)
			{
				blocks += c.H * c.V;
			}

			if (blocks > 10)
			{
				throw Invalid("too many blocks per MCU.");
			}
		}

		if (!this.allocated)
		{
			this.Allocate(dataStart);
		}

		foreach (JpegComponent c in components)
		{
			ushort[] q = this.quantization[c.QuantizationTable] ?? throw Invalid("missing quantization table.");
			if (!f.Progressive || c.Dequantization is null)
			{
				c.Dequantization = JpegIdct.PrepareDequantization(q, this.pins);
				c.Quantizers = JpegScaledIdct.PrepareQuantizers(q, this.pins);
			}
		}

		if (this.HeaderPass)
		{
			this.scanCount++;
			this.singleFullScan = count == f.Components.Length;
			if (!this.probed)
			{
				this.probed = true;
				this.firstMcuDecoded = this.scanDecoder.ProbeFirstMcu(f, components, dataStart, ss, se, ah, al);
				this.uncertain = !this.firstMcuDecoded;
			}

			return this.SkipEntropyCodedData(dataStart);
		}

		if (f.Progressive && ss > 0 && components[0].Coefficients!.BlockElements == 1)
		{
			// Only the DC coefficients of this component are needed (1/8 scale): its AC scans are skipped.
			return this.SkipEntropyCodedData(dataStart);
		}

		return this.scanDecoder.DecodeScan(f, components, dataStart, ss, se, ah, al, this.restartInterval, this.lineWriter);
	}

	/// <summary>
	/// Returns the position the segment loop reaches after the entropy-coded data that starts at
	/// <paramref name="start"/>: the first marker other than a restart marker, TEM or SOI (which the loop skips), as
	/// the scan decoder never reads past such a marker.
	/// </summary>
	private int SkipEntropyCodedData(int start)
	{
		byte[] d = this.data;
		int p = start;
		while (true)
		{
			int i = Array.IndexOf(d, (byte)0xFF, p, this.end - p);
			if (i < 0 || i + 1 >= this.end)
			{
				return this.end;
			}

			byte m = d[i + 1];
			if (m == 0 || m == 0xFF || m == 0x01 || (m >= JpegTables.RST0 && m <= JpegTables.RST0 + 7) || m == JpegTables.SOI)
			{
				p = i + 1;
				continue;
			}

			return i;
		}
	}

	private static JpegHuffmanTable[] CreateDefaults()
	{
		var tables = new JpegHuffmanTable[4];
		tables[0] = new JpegHuffmanTable();
		tables[0].Build(JpegTables.DcLuminanceBits, JpegTables.DcLuminanceValues);
		tables[1] = new JpegHuffmanTable();
		tables[1].Build(JpegTables.DcChrominanceBits, JpegTables.DcChrominanceValues);
		tables[2] = new JpegHuffmanTable();
		tables[2].Build(JpegTables.AcLuminanceBits, JpegTables.AcLuminanceValues);
		tables[3] = new JpegHuffmanTable();
		tables[3].Build(JpegTables.AcChrominanceBits, JpegTables.AcChrominanceValues);
		return tables;
	}

	private static JpegHuffmanTable DefaultTable(bool dc, bool chroma) => Defaults[(dc ? 0 : 2) + (chroma ? 1 : 0)];

	private void Allocate(int dataStart)
	{
		JpegFrame f = this.frame!;
		if (f.Height == 0)
		{
			f.Height = this.FindDnl(dataStart);
		}

		CodecLimits l = this.limits;
		if (f.Width > l.MaxDimension || f.Height > l.MaxDimension || (long)f.Width * f.Height > l.MaxPixels)
		{
			throw Invalid("image too large.");
		}

		// The limit counts what a full-size decode with whole planes would hold, so that it does not depend on how the
		// pixels are decoded.
		f.ComputeGeometry();
		long bytes = (long)PixelLayoutInfo.Stride(PixelLayout.Format24bppRgb, f.Width) * f.Height;
		foreach (JpegComponent c in f.Components)
		{
			long planeBytes = (long)c.PlaneStride * c.BlockRows * 8;
			long coefficientBytes = f.Progressive ? planeBytes * 2 : 0;
			if (planeBytes > ArrayCompat.MaxLength || coefficientBytes / 2 > ArrayCompat.MaxLength)
			{
				throw Invalid("image too large.");
			}

			bytes += planeBytes + coefficientBytes;
		}

		if (bytes > l.MaxTotalBytes)
		{
			throw Invalid("image too large.");
		}

		this.allocated = true;
		if (this.HeaderPass)
		{
			return;
		}

		JpegHeader h = this.header!;
		f.ComputeGeometry(this.scale);
		bool single = f.Components.Length == 1;
		if (f.Progressive)
		{
			// Coefficients until the last scan, then rings for the conversion (see TransformCoefficients).
			foreach (JpegComponent c in f.Components)
			{
				c.Coefficients = new JpegCoefficientStore(c.BlocksPerLine, c.BlockRows, dcOnly: c.ScaleX == 8 && c.ScaleY == 8, this.pins);
				this.AllocateRing(c, single);
			}
		}
		else if (h.SingleScan)
		{
			// One scan: MCU line by MCU line into rings, converted as they complete.
			foreach (JpegComponent c in f.Components)
			{
				this.AllocateRing(c, single);
			}

			this.output = JpegColorConverter.CreateOutput(f, h.ColorSpace);
			this.lineWriter = new LineWriter(f, new JpegColorConverter.RowConverter(f, h.ColorSpace, h.AdobeInverted, this.output), single);
		}
		else
		{
			foreach (JpegComponent c in f.Components)
			{
				// Blocks never decoded (truncated or corrupt data) stay mid-grey.
				c.PlaneRows = c.BlockRows * c.BlockHeight;
				c.Plane = LargeArrayPool<byte>.RentPinned(checked(c.PlaneStride * c.PlaneRows), clear: false, this.pins);
				c.Plane.AsSpan().Fill(128);
			}
		}
	}

	/// <summary>Allocates the ring of three MCU lines of <paramref name="c"/> (grey).</summary>
	private void AllocateRing(JpegComponent c, bool single)
	{
		c.PlaneRows = 3 * LineWriter.LineRows(c, single);
		c.Plane = LargeArrayPool<byte>.RentPinned(checked(c.PlaneStride * c.PlaneRows), clear: false, this.pins);
		c.Plane.AsSpan().Fill(128);
	}

	/// <summary>Finds the DNL segment that follows the first scan (T.81 B.2.5) and returns its line count.</summary>
	private int FindDnl(int start)
	{
		byte[] d = this.data;
		for (int p = start; p + 5 < this.end; p++)
		{
			if (d[p] != 0xFF)
			{
				continue;
			}

			byte m = d[p + 1];
			if (m == 0 || m == 0xFF || (m >= JpegTables.RST0 && m <= JpegTables.RST0 + 7))
			{
				continue;
			}

			if (m == JpegTables.DNL && ((d[p + 2] << 8) | d[p + 3]) == 4)
			{
				int lines = (d[p + 4] << 8) | d[p + 5];
				if (lines > 0)
				{
					return lines;
				}
			}

			break;
		}

		throw Invalid("missing number of lines.");
	}

	/// <summary>
	/// Inverse-transforms the coefficients of a progressive frame MCU line by MCU line into the rings and converts
	/// them into the output.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private unsafe void TransformCoefficients(JpegColorSpace colorSpace, bool adobeInverted)
	{
		JpegFrame f = this.frame!;
		bool single = f.Components.Length == 1;
		this.output = JpegColorConverter.CreateOutput(f, colorSpace);
		var writer = new LineWriter(f, new JpegColorConverter.RowConverter(f, colorSpace, adobeInverted, this.output), single);
		int lines = writer.Lines;
		short* natural = stackalloc short[64];
		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
		for (int line = 0; line < lines; line++)
		{
			writer.StartLine(line);
			foreach (JpegComponent c in f.Components)
			{
				if (c.Dequantization is null)
				{
					// The component never appeared in a scan: mid-grey (the ring line is grey already).
					continue;
				}

				JpegCoefficientStore store = c.Coefficients!;
				int rowsPerLine = single ? 1 : c.V;
				int firstRow = line * rowsPerLine;
				int lastRow = Math.Min(firstRow + rowsPerLine, c.UsedBlockRows);
				float q0 = c.Quantizers![0];
				for (int by = firstRow; by < lastRow; by++)
				{
					for (int bx = 0; bx < c.UsedBlocksPerLine; bx++)
					{
						short* block = store.Block(by, bx);
						if (store.BlockElements == 1)
						{
							byte* o = (byte*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(c.Plane!)) + ((long)(by % c.PlaneRows) * c.PlaneStride) + bx;
							*o = JpegScaledIdct.DcValue(block[0], q0);
						}
						else if (IsDcOnly(block))
						{
							JpegScanDecoder.WriteBlock(c, block, true, by, bx);
						}
						else
						{
							// The store keeps the zig-zag order of the scans (see JpegScanDecoder.DecodeAcRefine).
							for (int k = 0; k < 64; k++)
							{
								natural[zigzag[k]] = block[k];
							}

							JpegScanDecoder.WriteBlock(c, natural, false, by, bx);
						}
					}
				}
			}
		}

		writer.Finish();
	}

	private static unsafe bool IsDcOnly(short* block)
	{
		ulong* words = (ulong*)block;
		ulong any = words[0] & ~0xFFFFUL;
		for (int i = 1; i < 16; i++)
		{
			any |= words[i];
		}

		return any == 0;
	}

	/// <summary>
	/// Consumes the MCU lines of rings of three lines: before line n is written, the output rows of line n − 2 are
	/// converted (they need the last sample row of line n − 3 and the first of line n − 1 for chroma upsampling), then
	/// the ring slot of line n is reset to grey.
	/// </summary>
	private sealed class LineWriter : IJpegLineSink
	{
		private readonly JpegFrame frame;
		private readonly JpegColorConverter.RowConverter converter;
		private readonly bool single;
		private readonly int outputRowsPerLine;
		private int started = -1;
		private int converted;

		public LineWriter(JpegFrame frame, JpegColorConverter.RowConverter converter, bool single)
		{
			this.frame = frame;
			this.converter = converter;
			this.single = single;
			JpegComponent first = frame.Components[0];
			this.outputRowsPerLine = single ? first.BlockHeight : frame.OutputRowsPerMcuLine;
			this.Lines = single ? first.UsedBlockRows : frame.McusY;
		}

		/// <summary>Gets the number of MCU lines (block rows for a single component).</summary>
		public int Lines { get; }

		/// <summary>Returns the number of sample rows of one MCU line of <paramref name="c"/>.</summary>
		public static int LineRows(JpegComponent c, bool single) => (single ? 1 : c.V) * c.BlockHeight;

		/// <inheritdoc/>
		public void StartLine(int line)
		{
			for (int n = this.started + 1; n <= line; n++)
			{
				this.ConvertThrough(n - 2);
				foreach (JpegComponent c in this.frame.Components)
				{
					int rows = LineRows(c, this.single);
					int first = (int)(((long)n * rows) % c.PlaneRows);
					c.Plane.AsSpan(first * c.PlaneStride, rows * c.PlaneStride).Fill(128);
				}

				this.started = n;
			}
		}

		/// <summary>Grey-fills the lines never started (truncated data) and converts every remaining output row.</summary>
		public void Finish()
		{
			this.StartLine(this.Lines - 1);
			this.converter.Convert(this.converted, this.frame.OutputHeight);
			this.converted = this.frame.OutputHeight;
		}

		private void ConvertThrough(int line)
		{
			if (line < 0)
			{
				return;
			}

			int last = (int)Math.Min(this.frame.OutputHeight, ((long)line + 1) * this.outputRowsPerLine);
			if (last > this.converted)
			{
				this.converter.Convert(this.converted, last);
				this.converted = last;
			}
		}
	}
}
