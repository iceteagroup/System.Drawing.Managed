// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// An opened TIFF file: the header and the chain of image file directories (TIFF 6.0 section 2), with lazy access to
/// each page's pixels and property items. Use it to decode pages on demand (GDI+ <c>SelectActiveFrame</c> with
/// <c>FrameDimension.Page</c>); <see cref="TiffDecoder"/> decodes all pages at once.
/// </summary>
/// <remarks>
/// Every directory of the main chain is a page, except transparency masks (PhotometricInterpretation 4), which are
/// skipped. Reduced-resolution directories (NewSubfileType bit 0) count as pages (GDI+ parity: unverified, check
/// GetFrameCount of a file with such a directory). The chain ends at a zero offset, an offset outside the file or an
/// offset seen before (a loop).
/// </remarks>
internal sealed class TiffFile
{
	private readonly List<TiffDirectory> pages;
	private readonly CodecLimits limits;

	private TiffFile(byte[] data, int length, bool little, List<TiffDirectory> pages, CodecLimits limits)
	{
		this.Data = data;
		this.Length = length;
		this.LittleEndian = little;
		this.pages = pages;
		this.limits = limits;
	}

	/// <summary>Gets the file bytes.</summary>
	public byte[] Data { get; }

	/// <summary>Gets the number of valid bytes in <see cref="Data"/>.</summary>
	public int Length { get; }

	/// <summary>Gets a value indicating whether the file is little-endian ("II").</summary>
	public bool LittleEndian { get; }

	/// <summary>Gets the number of pages.</summary>
	public int PageCount => this.pages.Count;

	/// <summary>Gets whether <paramref name="header"/> starts like a TIFF file ("II*\0" or "MM\0*").</summary>
	/// <param name="header">The first bytes of the file.</param>
	/// <returns>Whether it is TIFF.</returns>
	public static bool IsTiff(ReadOnlySpan<byte> header) =>
		header.Length >= 4 && ((header[0] == 'I' && header[1] == 'I' && header[2] == 42 && header[3] == 0)
			|| (header[0] == 'M' && header[1] == 'M' && header[2] == 0 && header[3] == 42));

	/// <summary>Opens a TIFF file held in memory (the array must not change while the file is used).</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="length">The number of valid bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The file.</returns>
	/// <exception cref="InvalidDataException">The data is not a TIFF file or has no usable first directory.</exception>
	/// <exception cref="NotSupportedException">The file is a BigTIFF.</exception>
	public static TiffFile Open(byte[] data, int length, CodecLimits? limits = null)
	{
		Arguments.ThrowIfNull(data);
		Arguments.ThrowIfNegative(length);
		Arguments.ThrowIfGreaterThan(length, data.Length);
		limits ??= CodecLimits.Default;
		if (length >= 4 && ((data[0] == 'I' && data[1] == 'I' && data[2] == 43) || (data[0] == 'M' && data[1] == 'M' && data[3] == 43)))
		{
			throw new NotSupportedException("BigTIFF files are not supported.");
		}

		if (length < 8 || !IsTiff(data))
		{
			throw new InvalidDataException("Not a TIFF file.");
		}

		bool little = data[0] == 'I';
		var probe = new SpanReader(data.AsSpan(4, 4));
		long offset = little ? probe.U32LE() : probe.U32BE();
		var pages = new List<TiffDirectory>();
		var visited = new HashSet<long>();
		while (offset != 0 && visited.Add(offset))
		{
			TiffDirectory dir;
			try
			{
				dir = TiffDirectory.Read(data, length, little, offset);
			}
			catch (InvalidDataException) when (pages.Count > 0 || visited.Count > 1)
			{
				break;
			}

			if (!TiffPage.IsTransparencyMask(dir))
			{
				pages.Add(dir);
				CodecGuard.CheckFrameCount(pages.Count, limits);
			}

			if (visited.Count > limits.MaxFrames + 16)
			{
				break;
			}

			offset = dir.NextOffset;
		}

		if (pages.Count == 0)
		{
			throw new InvalidDataException("The TIFF file has no image.");
		}

		return new TiffFile(data, length, little, pages, limits);
	}

	/// <summary>Gets the validated structure of a page.</summary>
	/// <param name="index">The page index.</param>
	/// <returns>The page.</returns>
	/// <exception cref="InvalidDataException">The page is invalid or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The page uses an unsupported feature.</exception>
	public TiffPage GetPage(int index) => TiffPage.Parse(this.pages[index], this.limits);

	/// <summary>Decodes the pixels of a page.</summary>
	/// <param name="index">The page index.</param>
	/// <returns>The pixels, in the layout GDI+ reports for the page, with its resolution.</returns>
	/// <remarks>The limits apply to this decode alone (the pixels and the intermediate buffers of the page): a page that
	/// is selected again, or another page, is a new decode, since only the page the caller keeps is alive.</remarks>
	/// <exception cref="InvalidDataException">The page is invalid or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The page uses an unsupported feature.</exception>
	public PixelBuffer DecodePage(int index)
	{
		long totalBytes = 0;
		return this.DecodePage(index, ref totalBytes);
	}

	/// <summary>Decodes the pixels of a page that is kept together with the pages decoded before it.</summary>
	/// <param name="index">The page index.</param>
	/// <param name="totalBytes">The decoded bytes of the pages kept so far; updated.</param>
	/// <returns>The pixels.</returns>
	/// <exception cref="InvalidDataException">The page is invalid or the pages together exceed the limits.</exception>
	/// <exception cref="NotSupportedException">The page uses an unsupported feature.</exception>
	public PixelBuffer DecodePage(int index, ref long totalBytes) => TiffPageDecoder.Decode(this.GetPage(index), this.limits, ref totalBytes);

	/// <summary>Reads the property items of a page.</summary>
	/// <param name="index">The page index.</param>
	/// <returns>The items.</returns>
	public List<PropertyEntry> GetProperties(int index) => TiffProperties.Read(this.pages[index]);
}
