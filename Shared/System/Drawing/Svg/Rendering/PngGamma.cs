// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// PNG gamma correction (PNG 1.2 §10.5, chunk gAMA), as browsers apply it to the raster images of an SVG: samples are
/// stored with the encoding exponent of the gAMA chunk and are converted for display (gamma 2.2, sRGB):
/// <c>sample ^ (1 / (gAMA × 2.2))</c>, only when the file has gAMA and no sRGB or iCCP chunk. System.Drawing follows
/// GDI+, which loads the stored samples unchanged, so the renderer corrects the decoded bitmap itself.
/// </summary>
internal static class PngGamma
{
	/// <summary>The display exponent the samples are corrected for (the sRGB approximation).</summary>
	private const double DisplayGamma = 2.2;

	/// <summary>
	/// Reads the file gamma of a PNG stream: the gAMA value (e.g. 0.45455), or null when the data is not a PNG,
	/// has no valid gAMA chunk before the image data, or has an sRGB or iCCP chunk (which take precedence and,
	/// lacking color management, are treated as sRGB).
	/// </summary>
	public static double? ReadFileGamma(byte[] bytes)
	{
		if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != (byte)'P' || bytes[2] != (byte)'N' || bytes[3] != (byte)'G'
			|| bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
		{
			return null;
		}

		double? gamma = null;
		long pos = 8;
		while (pos + 8 <= bytes.Length)
		{
			long length = ReadUInt32(bytes, pos);
			string type = new string(new[] { (char)bytes[pos + 4], (char)bytes[pos + 5], (char)bytes[pos + 6], (char)bytes[pos + 7] });
			long data = pos + 8;
			if (length > int.MaxValue || data + length > bytes.Length)
			{
				break;
			}

			switch (type)
			{
				case "gAMA":
					if (length == 4)
					{
						long value = ReadUInt32(bytes, data);
						gamma = value > 0 ? value / 100000.0 : null;
					}

					break;
				case "sRGB":
				case "iCCP":
					return null;
				case "IDAT":
				case "IEND":
					return gamma;
			}

			pos = data + length + 4;
		}

		return gamma;
	}

	/// <summary>
	/// Returns a 32bpp ARGB copy of <paramref name="bitmap"/> with the color samples corrected from
	/// <paramref name="fileGamma"/> to the display gamma, or null when the correction is an identity.
	/// Alpha is not changed (PNG 1.2: alpha samples are linear).
	/// </summary>
	public static unsafe Bitmap? Correct(Bitmap bitmap, double fileGamma)
	{
		double exponent = 1.0 / (fileGamma * DisplayGamma);
		if (!(exponent > 0) || double.IsInfinity(exponent) || Math.Abs(exponent - 1.0) < 0.01)
		{
			return null;
		}

		byte[] table = BuildTable(exponent);
		int width = bitmap.Width, height = bitmap.Height;
		var result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		var rect = new Rectangle(0, 0, width, height);
		BitmapData source = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			BitmapData target = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			try
			{
				for (int y = 0; y < height; y++)
				{
					byte* src = (byte*)source.Scan0 + ((long)y * source.Stride);
					byte* dst = (byte*)target.Scan0 + ((long)y * target.Stride);
					for (int i = 0; i < width * 4; i += 4)
					{
						dst[i] = table[src[i]];
						dst[i + 1] = table[src[i + 1]];
						dst[i + 2] = table[src[i + 2]];
						dst[i + 3] = src[i + 3];
					}
				}
			}
			finally
			{
				result.UnlockBits(target);
			}
		}
		catch
		{
			result.Dispose();
			throw;
		}
		finally
		{
			bitmap.UnlockBits(source);
		}

		return result;
	}

	/// <summary>The 8-bit lookup table of <c>out = in^exponent</c> on normalized samples.</summary>
	internal static byte[] BuildTable(double exponent)
	{
		var table = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			table[i] = (byte)Math.Round(255.0 * Math.Pow(i / 255.0, exponent));
		}

		return table;
	}

	private static long ReadUInt32(byte[] bytes, long pos)
		=> ((long)bytes[pos] << 24) | ((long)bytes[pos + 1] << 16) | ((long)bytes[pos + 2] << 8) | bytes[pos + 3];
}
