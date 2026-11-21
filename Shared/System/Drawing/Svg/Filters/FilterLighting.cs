// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Svg.Filters;

/// <summary>Kinds of light source.</summary>
internal enum FilterLightKind : byte
{
	Distant,
	Point,
	Spot,
}

/// <summary>
/// A light source in device (pixel) coordinates. Z values are in pixels too (scaled like x and y).
/// </summary>
/// <param name="Kind">The light kind.</param>
/// <param name="Azimuth">feDistantLight azimuth in degrees.</param>
/// <param name="Elevation">feDistantLight elevation in degrees.</param>
/// <param name="Position">fePointLight / feSpotLight position.</param>
/// <param name="PointsAt">feSpotLight target.</param>
/// <param name="SpotExponent">feSpotLight specularExponent.</param>
/// <param name="ConeAngle">feSpotLight limitingConeAngle in degrees, or null for none.</param>
internal sealed record FilterLight(
	FilterLightKind Kind,
	float Azimuth = 0f,
	float Elevation = 0f,
	Vector3 Position = default,
	Vector3 PointsAt = default,
	float SpotExponent = 1f,
	float? ConeAngle = null);

/// <summary>
/// feDiffuseLighting and feSpecularLighting (Filter Effects 1 §9.10, §9.19): the alpha channel of the input is a
/// height map; normals come from the spec's Sobel kernels (with the edge variants), lit by one light source.
/// </summary>
internal static class FilterLighting
{
	/// <summary>Lights the alpha of <paramref name="src"/> into <paramref name="dst"/> inside <paramref name="rect"/>.</summary>
	/// <param name="src">The input (its alpha is the bump map).</param>
	/// <param name="dst">The output.</param>
	/// <param name="rect">The output rectangle; its borders are the image edges for the normal kernels.</param>
	/// <param name="light">The light source in pixel coordinates.</param>
	/// <param name="lightColor">The light color (straight RGB in the operating color space).</param>
	/// <param name="surfaceScale">The surface scale, already multiplied by the device scale.</param>
	/// <param name="constant">kd (diffuse) or ks (specular).</param>
	/// <param name="specularExponent">The specular exponent (specular only).</param>
	/// <param name="specular">True for feSpecularLighting.</param>
	/// <param name="stepX">The horizontal kernel step in pixels (kernelUnitLength).</param>
	/// <param name="stepY">The vertical kernel step in pixels.</param>
	public static void Render(
		SvgPixelBuffer src,
		SvgPixelBuffer dst,
		Rectangle rect,
		FilterLight light,
		Vector3 lightColor,
		float surfaceScale,
		float constant,
		float specularExponent,
		bool specular,
		int stepX,
		int stepY)
	{
		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;
		stepX = Math.Max(1, stepX);
		stepY = Math.Max(1, stepY);

		Vector3 distant = Vector3.Zero;
		if (light.Kind == FilterLightKind.Distant)
		{
			double az = light.Azimuth * Math.PI / 180.0;
			double el = light.Elevation * Math.PI / 180.0;
			distant = new Vector3((float)(Math.Cos(az) * Math.Cos(el)), (float)(Math.Sin(az) * Math.Cos(el)), (float)Math.Sin(el));
		}

		Vector3 spotDirection = Vector3.Zero;
		float coneCos = -2f;
		float coneSin = 0f;
		if (light.Kind == FilterLightKind.Spot)
		{
			Vector3 dir = light.PointsAt - light.Position;
			spotDirection = dir.LengthSquared() > 0f ? Vector3.Normalize(dir) : Vector3.Zero;
			if (light.ConeAngle is float cone)
			{
				double angle = Math.Min(90.0, Math.Abs(cone)) * Math.PI / 180.0;
				coneCos = (float)Math.Cos(angle);
				coneSin = (float)Math.Sin(angle);
			}
		}

		ParallelRows.For(rect.Top, rect.Bottom, rect.Width * 12, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			bool hasTop = y - stepY >= rect.Top;
			bool hasBottom = y + stepY < rect.Bottom;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				bool hasLeft = x - stepX >= rect.Left;
				bool hasRight = x + stepX < rect.Right;
				Vector3 n = Normal(s, width, x, y, stepX, stepY, hasLeft, hasRight, hasTop, hasBottom, surfaceScale);
				float z = surfaceScale * s[o + 3];

				Vector3 l;
				Vector3 color = lightColor;
				if (light.Kind == FilterLightKind.Distant)
				{
					l = distant;
				}
				else
				{
					Vector3 toLight = light.Position - new Vector3(x + 0.5f, y + 0.5f, z);
					float distance = toLight.Length();
					l = distance > 0f ? toLight / distance : new Vector3(0f, 0f, 1f);
					if (light.Kind == FilterLightKind.Spot)
					{
						float minusLS = -Vector3.Dot(l, spotDirection);
						float cone = ConeCoverage(minusLS, coneCos, coneSin, distance);
						color = minusLS > 0f && cone > 0f ? lightColor * (cone * (float)Math.Pow(minusLS, light.SpotExponent)) : Vector3.Zero;
					}
				}

				if (!specular)
				{
					float nl = Math.Max(0f, Vector3.Dot(n, l));
					float k = constant * nl;
					d[o] = FilterOps.Clamp01(k * color.X);
					d[o + 1] = FilterOps.Clamp01(k * color.Y);
					d[o + 2] = FilterOps.Clamp01(k * color.Z);
					d[o + 3] = 1f;
				}
				else
				{
					Vector3 h = l + new Vector3(0f, 0f, 1f);
					float nh = h.LengthSquared() > 0f ? Vector3.Dot(n, Vector3.Normalize(h)) : 0f;
					float k = nh > 0f ? constant * (float)Math.Pow(nh, specularExponent) : 0f;
					float r = FilterOps.Clamp01(k * color.X);
					float g = FilterOps.Clamp01(k * color.Y);
					float b = FilterOps.Clamp01(k * color.Z);
					d[o] = r;
					d[o + 1] = g;
					d[o + 2] = b;
					d[o + 3] = Math.Max(r, Math.Max(g, b));
				}
			}
		});
	}

	/// <summary>
	/// The fraction of a pixel lit by a spot light's limiting cone: 1 inside, 0 outside, and a linear ramp over about
	/// one pixel across the cone boundary (Filter Effects 1 asks for smoothing there). The ramp is measured in the
	/// cosine of the angle to the spot axis: one pixel at <paramref name="distance"/> pixels from the light turns
	/// the direction by about 1 / distance radians, which changes the cosine by about sin(cone) / distance.
	/// </summary>
	/// <param name="cosAngle">The cosine of the angle between the spot axis and the direction to the pixel.</param>
	/// <param name="coneCos">The cosine of the limiting cone angle (-2 when there is no cone).</param>
	/// <param name="coneSin">The sine of the limiting cone angle.</param>
	/// <param name="distance">The distance from the light to the pixel, in pixels.</param>
	internal static float ConeCoverage(float cosAngle, float coneCos, float coneSin, float distance)
	{
		if (coneCos < -1f)
		{
			return 1f;
		}

		float band = distance > 0f ? coneSin / distance : 0f;
		if (!(band > 1e-6f))
		{
			return cosAngle >= coneCos ? 1f : 0f;
		}

		float t = ((cosAngle - coneCos) / band) + 0.5f;
		return t <= 0f ? 0f : t >= 1f ? 1f : t;
	}

	/// <summary>
	/// The unit surface normal per the spec's 3×3 Sobel kernels. The interior and edge kernels of the spec all follow
	/// one rule: the rows (or columns) that exist are weighted 1-2-1, a two-sided difference is used when both
	/// neighbours exist and a one-sided one (with a doubled factor) otherwise, and the factor divides by the sum of the
	/// weights used.
	/// </summary>
	private static Vector3 Normal(float[] s, int width, int x, int y, int stepX, int stepY, bool hasLeft, bool hasRight, bool hasTop, bool hasBottom, float surfaceScale)
	{
		float nx = 0f;
		float ny = 0f;
		int left = hasLeft ? x - stepX : x;
		int right = hasRight ? x + stepX : x;
		int top = hasTop ? y - stepY : y;
		int bottom = hasBottom ? y + stepY : y;

		if (hasLeft || hasRight)
		{
			float sum = 2f * (A(s, width, right, y) - A(s, width, left, y));
			float weight = 2f;
			if (hasTop)
			{
				sum += A(s, width, right, top) - A(s, width, left, top);
				weight += 1f;
			}

			if (hasBottom)
			{
				sum += A(s, width, right, bottom) - A(s, width, left, bottom);
				weight += 1f;
			}

			float factor = (hasLeft && hasRight ? 1f : 2f) / (weight * stepX);
			nx = -surfaceScale * factor * sum;
		}

		if (hasTop || hasBottom)
		{
			float sum = 2f * (A(s, width, x, bottom) - A(s, width, x, top));
			float weight = 2f;
			if (hasLeft)
			{
				sum += A(s, width, left, bottom) - A(s, width, left, top);
				weight += 1f;
			}

			if (hasRight)
			{
				sum += A(s, width, right, bottom) - A(s, width, right, top);
				weight += 1f;
			}

			float factor = (hasTop && hasBottom ? 1f : 2f) / (weight * stepY);
			ny = -surfaceScale * factor * sum;
		}

		return Vector3.Normalize(new Vector3(nx, ny, 1f));
	}

	private static float A(float[] s, int width, int x, int y) => s[(((y * width) + x) * 4) + 3];
}
