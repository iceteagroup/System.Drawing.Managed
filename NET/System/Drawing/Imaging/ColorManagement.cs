// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Icc;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// The color management of loaded images (<c>useEmbeddedColorManagement</c> of <see cref="Image.FromFile(string, bool)"/>,
/// <see cref="Image.FromStream(Stream, bool)"/> and the <see cref="Bitmap"/> constructors, or the
/// <see cref="SwitchName"/> switch for every load): the colors of the file are converted to sRGB from its embedded
/// description, as GDI+ converts them.
/// </summary>
/// <remarks>
/// <para>
/// The descriptions, in order of precedence: an ICC profile (property 0x8773: PNG iCCP, JPEG APP2, TIFF, WebP ICCP,
/// AVIF and HEIC colr), RGB or gray, with matrix and curves or with an A2B0 table; the CICP colors of an AVIF or HEIC
/// file (BT.709, Display P3, BT.2020, DCI-P3; PQ and HLG high dynamic range is mapped to the SDR reference white and
/// clipped); the gAMA and cHRM chunks of a PNG file without sRGB or iCCP (gamma 2.2 with the sRGB primaries is taken
/// as sRGB, as libpng does). CMYK and Lab profiles are not converted (CMYK JPEG and TIFF files are converted to RGB
/// without a profile, as before), nor are profiles that cannot be read.
/// </para>
/// <para>
/// The profile and the gamma and chromaticity properties are removed from a converted image, so that its pixels,
/// now sRGB, are not described by them when it is saved.
/// </para>
/// </remarks>
internal static class ColorManagement
{
	/// <summary>
	/// The name of the <see cref="AppContext"/> switch that applies color management to every image loaded, also by the
	/// overloads without <c>useEmbeddedColorManagement</c> (beyond GDI+, which converts only when asked).
	/// </summary>
	public const string SwitchName = "System.Drawing.Managed.UseEmbeddedColorManagement";

	/// <summary>Returns whether the colors of an image loaded with <paramref name="useEmbeddedColorManagement"/> are converted.</summary>
	/// <param name="useEmbeddedColorManagement">The argument of the load.</param>
	/// <returns><see langword="true"/> when color management applies.</returns>
	public static bool IsOn(bool useEmbeddedColorManagement)
		=> useEmbeddedColorManagement || (AppContext.TryGetSwitch(SwitchName, out bool enabled) && enabled);

	/// <summary>Converts the colors of decoded data to sRGB, in place.</summary>
	/// <param name="data">The decoded data.</param>
	public static void Apply(DecodedImageData data)
	{
		if (data.ColorManaged || Create(data.Properties, data.Cicp) is not { } transform)
		{
			return;
		}

		if (data.Deferred is { } deferred)
		{
			// A JPEG decoded on first use (at full or reduced size) converts as it decodes.
			deferred.ColorTransform = transform;
		}
		else if (data.FirstFrame is { } first && !transform.Apply(first))
		{
			// A layout that is not converted (48 and 64 bpp): the image keeps its description.
			return;
		}

		if (data.Frames is BufferFrameProvider buffers)
		{
			buffers.Apply(transform, data.FirstFrame);
		}
		else if (data.Frames is { } frames)
		{
			data.Frames = new ColorManagedFrameProvider(frames, transform);
		}

		RemoveDescription(data.Properties);
		data.ColorManaged = true;
	}

	/// <summary>Removes the color description of a converted image from its property items.</summary>
	/// <param name="properties">The property items.</param>
	public static void RemoveDescription(List<PropertyEntry> properties)
		=> properties.RemoveAll(p => p.Id is PropertyTags.IccProfile or PropertyTags.Gamma or PropertyTags.WhitePoint or PropertyTags.PrimaryChromaticities);

	/// <summary>Creates the transform of a color description, or returns null when there is none to apply.</summary>
	/// <param name="properties">The property items.</param>
	/// <param name="cicp">The CICP colors, if any.</param>
	/// <returns>The transform.</returns>
	public static IccTransform? Create(IReadOnlyList<PropertyEntry> properties, (int Primaries, int Transfer)? cicp)
	{
		PropertyEntry? icc = Find(properties, PropertyTags.IccProfile);
		if (icc is { } profile)
		{
			try
			{
				return IccTransform.FromIcc(profile.Value);
			}
			catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
			{
				// A profile that cannot be read is ignored, as browsers ignore it.
				return null;
			}
		}

		if (cicp is { } c)
		{
			return IccTransform.FromCicp(c.Primaries, c.Transfer);
		}

		return FromGammaAndChromaticities(properties);
	}

	/// <summary>The PNG gAMA and cHRM description (property items Gamma, WhitePoint and PrimaryChromaticities).</summary>
	private static IccTransform? FromGammaAndChromaticities(IReadOnlyList<PropertyEntry> properties)
	{
		if (Find(properties, PropertyTags.SrgbRenderingIntent) is not null || Find(properties, PropertyTags.Gamma) is not { } gammaEntry)
		{
			return null;
		}

		// PropertyTagGamma is 100000 / gAMA: the exponent from the encoded values to linear light.
		double[] gamma = Rationals(gammaEntry.Value, 1);
		if (gamma.Length != 1 || !(gamma[0] > 0.1 && gamma[0] < 10))
		{
			return null;
		}

		double[] xy = { 0.64, 0.33, 0.30, 0.60, 0.15, 0.06, 0.3127, 0.3290 };
		bool chromaticities = false;
		if (Find(properties, PropertyTags.WhitePoint) is { } white && Find(properties, PropertyTags.PrimaryChromaticities) is { } primaries)
		{
			double[] w = Rationals(white.Value, 2), p = Rationals(primaries.Value, 6);
			if (w.Length == 2 && p.Length == 6 && Array.TrueForAll(w, v => v > 0 && v < 1) && Array.TrueForAll(p, v => v >= 0 && v < 1) && p[1] > 0 && p[3] > 0 && p[5] > 0)
			{
				xy = new[] { p[0], p[1], p[2], p[3], p[4], p[5], w[0], w[1] };
				chromaticities = true;
			}
		}

		// Gamma 2.2 with the sRGB primaries (or none) is how many encoders write sRGB: taken as sRGB (libpng does).
		bool srgbPrimaries = !chromaticities || IsSrgb(xy);
		if (srgbPrimaries && Math.Abs(gamma[0] - 2.2) < 0.05)
		{
			return null;
		}

		double exponent = gamma[0];
		try
		{
			return IccTransform.FromPrimaries(xy, v => Math.Pow(v, exponent));
		}
		catch (InvalidDataException)
		{
			// Chromaticities that do not span a color space.
			return null;
		}

		static bool IsSrgb(double[] xy)
		{
			double[] srgb = { 0.64, 0.33, 0.30, 0.60, 0.15, 0.06, 0.3127, 0.3290 };
			for (int i = 0; i < 8; i++)
			{
				if (Math.Abs(xy[i] - srgb[i]) > 0.002)
				{
					return false;
				}
			}

			return true;
		}
	}

	private static PropertyEntry? Find(IReadOnlyList<PropertyEntry> properties, int id)
	{
		foreach (PropertyEntry p in properties)
		{
			if (p.Id == id && p.Value.Length > 0)
			{
				return p;
			}
		}

		return null;
	}

	/// <summary>Reads unsigned rationals (little-endian numerator and denominator), or returns an empty array.</summary>
	private static double[] Rationals(byte[] value, int count)
	{
		if (value.Length < count * 8)
		{
			return Array.Empty<double>();
		}

		double[] result = new double[count];
		for (int i = 0; i < count; i++)
		{
			uint numerator = BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(i * 8));
			uint denominator = BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan((i * 8) + 4));
			if (denominator == 0)
			{
				return Array.Empty<double>();
			}

			result[i] = (double)numerator / denominator;
		}

		return result;
	}

	/// <summary>The frames of a multi-frame image (TIFF pages, GIF frames), converted as they are decoded.</summary>
	private sealed class ColorManagedFrameProvider : ImageFrameProvider
	{
		private readonly ImageFrameProvider inner;
		private readonly IccTransform transform;

		public ColorManagedFrameProvider(ImageFrameProvider inner, IccTransform transform)
		{
			this.inner = inner;
			this.transform = transform;
		}

		public override int Count => this.inner.Count;

		public override Guid Dimension => this.inner.Dimension;

		public override PixelBuffer Decode(int index)
		{
			PixelBuffer frame = this.inner.Decode(index);

			// TIFF pages have property items of their own: a page is converted with its own profile, if any.
			IccTransform? transform = this.inner.GetProperties(index) is { } properties ? Create(properties, null) : this.transform;
			transform?.Apply(frame);
			return frame;
		}

		public override List<PropertyEntry>? GetProperties(int index)
		{
			if (this.inner.GetProperties(index) is not { } properties)
			{
				return null;
			}

			List<PropertyEntry> copy = new(properties);
			RemoveDescription(copy);
			return copy;
		}
	}
}
