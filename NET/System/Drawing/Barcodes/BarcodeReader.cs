// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// Finds and reads QR Codes, Data Matrix and linear barcodes in images: screenshots, scans, pages and photos.
/// </summary>
/// <example>
/// <code>
/// using Image photo = Image.FromFile("parcel.jpg");
/// foreach (BarcodeResult code in BarcodeReader.Read(photo))
/// {
///     Console.WriteLine($"{code.Format} at {code.Bounds}: {code.Text}");
/// }
/// </code>
/// </example>
public static class BarcodeReader
{
	/// <summary>The smallest side of a picture at which smaller sizes of it are looked at too.</summary>
	private const int LeastSide = 120;

	/// <summary>The most pixels of a picture that is sharpened when nothing is found in it. Larger ones have enough at half their size.</summary>
	private const int MostSharpened = 2_000_000;

	/// <summary>Finds and reads the codes in an image.</summary>
	/// <param name="image">The image. Of an image with several frames or pages, the active one is read.</param>
	/// <param name="options">The settings, or <see langword="null"/> to find every code of every format.</param>
	/// <returns>The codes from top to bottom, or an empty list.</returns>
	/// <remarks>
	/// <para>
	/// Codes are found at any angle, seen from the side, mirrored, in uneven light, and light on dark when there is none that is
	/// dark on light. Every format that <see cref="Barcode"/> makes is read, but for Interleaved 2 of 5 with fewer than 4 digits.
	/// </para>
	/// <para>
	/// A module must be at least about 1.5 pixels wide. An EAN-13 number that starts with 0 is returned as
	/// <see cref="BarcodeFormat.UpcA"/>, unless only <see cref="BarcodeFormat.Ean13"/> is asked for, and an Interleaved 2 of 5 number
	/// with 14 digits and a right check digit as <see cref="BarcodeFormat.Itf14"/>, likewise.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The image was disposed.</exception>
	/// <exception cref="InvalidOperationException">The image is locked by <see cref="Bitmap.LockBits(Rectangle, Imaging.ImageLockMode, Imaging.PixelFormat)"/>.</exception>
	public static IReadOnlyList<BarcodeResult> Read(Image image, BarcodeReaderOptions? options = null)
	{
		Arguments.ThrowIfNull(image);
		options ??= new BarcodeReaderOptions();
		HashSet<BarcodeFormat> formats = new(options.Formats);
		for (BarcodeFormat format = BarcodeFormat.QrCode; options.Formats.Count == 0 && format <= BarcodeFormat.Codabar; format++)
		{
			formats.Add(format);
		}

		LevelImage gray = LevelImage.Create(image.Raster);
		GC.KeepAlive(image);

		List<FoundCode> codes = new();
		ReadSizes(gray, formats, options.MaxResults, codes);
		if (codes.Count == 0)
		{
			ReadSizes(gray.Invert(), formats, options.MaxResults, codes);
		}

		RemoveParts(codes);
		codes.Sort((a, b) => a.Center.Y != b.Center.Y ? a.Center.Y.CompareTo(b.Center.Y) : a.Center.X.CompareTo(b.Center.X));
		BarcodeResult[] results = new BarcodeResult[codes.Count];
		for (int i = 0; i < results.Length; i++)
		{
			results[i] = new BarcodeResult(codes[i], Array.ConvertAll(codes[i].Corners, c => new PointF(c.X, c.Y)));
		}

		return results;
	}

	/// <summary>Reads a picture at its size, and at half of it and so on, where noise and blur are smaller.</summary>
	private static void ReadSizes(LevelImage gray, HashSet<BarcodeFormat> formats, int max, List<FoundCode> codes)
	{
		for (int scale = 1; ; scale *= 2)
		{
			int limit = gray.FindLimit(out int contrast);
			if (contrast < 8)
			{
				return;
			}

			for (int pass = 0; pass < (codes.Count == 0 && (long)gray.Width * gray.Height <= MostSharpened ? 3 : 2); pass++)
			{
				LevelImage levels = pass == 0 ? gray.ApplyLimit(limit) : pass == 1 ? gray.ApplyLocalLimits() : gray.Sharpen().ApplyLocalLimits();
				bool Found(FoundCode code)
				{
					Add(codes, code, scale);
					return codes.Count < max;
				}

				if (formats.Contains(BarcodeFormat.QrCode) || formats.Contains(BarcodeFormat.Gs1QrCode))
				{
					QrReader.Read(levels, code => !formats.Contains(code.Format) || Found(code));
				}

				if (codes.Count < max && (formats.Contains(BarcodeFormat.DataMatrix) || formats.Contains(BarcodeFormat.Gs1DataMatrix)))
				{
					DataMatrixReader.Read(levels, code => !formats.Contains(code.Format) || Found(code));
				}

				if (codes.Count < max)
				{
					LinearReader.Read(levels, formats, Found);
				}

				if (codes.Count >= max)
				{
					return;
				}
			}

			if (Math.Min(gray.Width, gray.Height) < 2 * LeastSide)
			{
				return;
			}

			gray = gray.Halve();
		}
	}

	/// <summary>Adds a code, unless it was found before.</summary>
	private static void Add(List<FoundCode> codes, FoundCode code, int scale)
	{
		if (scale > 1)
		{
			for (int i = 0; i < 4; i++)
			{
				code.Corners[i] *= scale;
			}
		}

		foreach (FoundCode known in codes)
		{
			if (known.Format == code.Format && known.Text == code.Text && (known.Contains(code.Center) || code.Contains(known.Center)))
			{
				return;
			}
		}

		codes.Add(code);
	}

	/// <summary>Removes what was read from a part of another code: formats without a strong check can be seen in the bars of others.</summary>
	private static void RemoveParts(List<FoundCode> codes)
	{
		static bool IsWeak(BarcodeFormat format) =>
			format is BarcodeFormat.Interleaved2of5 or BarcodeFormat.Itf14 or BarcodeFormat.Codabar or BarcodeFormat.Code39 or BarcodeFormat.UpcE or BarcodeFormat.Ean8;

		codes.RemoveAll(code => IsWeak(code.Format) && codes.Exists(other => other != code
			&& other.Contains(code.Center) && (!IsWeak(other.Format) || other.Text.Length > code.Text.Length)));
	}
}
