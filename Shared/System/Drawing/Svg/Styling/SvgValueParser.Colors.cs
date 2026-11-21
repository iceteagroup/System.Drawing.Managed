// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// CSS color parsing (CSS Color Module Level 4).
/// </summary>
internal static partial class SvgValueParser
{
	// D50 reference white for Lab / LCH (CSS Color 4, §"Sample code for color conversions").
	private const double D50X = 0.3457 / 0.3585;
	private const double D50Z = (1.0 - 0.3457 - 0.3585) / 0.3585;

	private enum ComponentKind : byte
	{
		Number,
		Percent,
		Angle,
		None,
	}

	/// <summary>
	/// Parses a CSS color: named (148 CSS Color 4 names, case-insensitive), system colors (fixed values, see
	/// <see cref="SvgSystemColors"/>), #rgb, #rgba, #rrggbb, #rrggbbaa,
	/// rgb()/rgba() with numbers or percentages (comma or space syntax, "/ alpha"), hsl()/hsla(), hwb(),
	/// lab(), lch(), oklab(), oklch(), color(&lt;space&gt; ...), and "transparent". Out-of-range values are clamped
	/// (colors outside sRGB are clipped). "currentColor" is NOT handled here (returns false); callers resolve it.
	/// </summary>
	public static bool TryParseColor(string? text, out Color color)
	{
		color = default;
		if (text == null)
		{
			return false;
		}

		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		return TryScanColor(text, ref pos, end, out color) && pos == end;
	}

	/// <summary>
	/// Scans a color at <paramref name="pos"/> (see <see cref="TryParseColor"/>). On failure <paramref name="pos"/> is unchanged.
	/// </summary>
	internal static bool TryScanColor(string text, ref int pos, int end, out Color color)
	{
		color = default;
		int i = pos;
		if (i >= end)
		{
			return false;
		}

		if (text[i] == '#')
		{
			i++;
			int start = i;
			while (i < end && IsHexDigit(text[i]))
			{
				i++;
			}

			if (i < end && IsIdentifierChar(text[i]))
			{
				return false;
			}

			if (!TryHexColor(text, start, i - start, out color))
			{
				return false;
			}

			pos = i;
			return true;
		}

		int nameStart = i;
		while (i < end && IsIdentifierChar(text[i]))
		{
			i++;
		}

		int nameLength = i - nameStart;
		if (nameLength == 0)
		{
			return false;
		}

		if (i < end && text[i] == '(')
		{
			i++;
			if (!TryColorFunction(text, nameStart, nameLength, ref i, end, out color))
			{
				return false;
			}

			pos = i;
			return true;
		}

		if (nameLength == 11 && string.Compare(text, nameStart, "transparent", 0, 11, StringComparison.OrdinalIgnoreCase) == 0)
		{
			color = Color.FromArgb(0, 0, 0, 0);
			pos = i;
			return true;
		}

		if (nameLength > 20)
		{
			return false;
		}

		string name = text.Substring(nameStart, nameLength);
		if (!SvgNamedColors.TryGetArgb(name, out uint argb) && !SvgSystemColors.TryGetArgb(name, out argb))
		{
			return false;
		}

		color = Color.FromArgb(unchecked((int)argb));
		pos = i;
		return true;
	}

	private static bool TryHexColor(string text, int start, int length, out Color color)
	{
		color = default;
		int r, g, b, a = 255;
		switch (length)
		{
			case 3:
			case 4:
				r = HexValue(text[start]) * 17;
				g = HexValue(text[start + 1]) * 17;
				b = HexValue(text[start + 2]) * 17;
				if (length == 4)
				{
					a = HexValue(text[start + 3]) * 17;
				}

				break;
			case 6:
			case 8:
				r = (HexValue(text[start]) * 16) + HexValue(text[start + 1]);
				g = (HexValue(text[start + 2]) * 16) + HexValue(text[start + 3]);
				b = (HexValue(text[start + 4]) * 16) + HexValue(text[start + 5]);
				if (length == 8)
				{
					a = (HexValue(text[start + 6]) * 16) + HexValue(text[start + 7]);
				}

				break;
			default:
				return false;
		}

		color = Color.FromArgb(a, r, g, b);
		return true;
	}

	private static bool TryColorFunction(string text, int nameStart, int nameLength, ref int pos, int end, out Color color)
	{
		color = default;
		string name = text.Substring(nameStart, nameLength).ToLowerInvariant();
		Span<float> values = stackalloc float[4];
		Span<ComponentKind> kinds = stackalloc ComponentKind[4];

		string? colorSpace = null;
		if (name == "color")
		{
			SkipWhiteSpace(text, ref pos, end);
			int start = pos;
			while (pos < end && IsIdentifierChar(text[pos]))
			{
				pos++;
			}

			if (pos == start)
			{
				return false;
			}

			colorSpace = text.Substring(start, pos - start).ToLowerInvariant();
		}

		if (!TryScanColorArguments(text, ref pos, end, values, kinds, out int count, out bool legacy))
		{
			return false;
		}

		bool hasAlpha = count == 4;
		float alpha = 1f;
		if (hasAlpha && !TryGetAlpha(values[3], kinds[3], out alpha))
		{
			return false;
		}

		double r, g, b;
		switch (name)
		{
			case "rgb":
			case "rgba":
			{
				if (legacy && (kinds[0] != kinds[1] || kinds[1] != kinds[2] || kinds[0] > ComponentKind.Percent))
				{
					return false;
				}

				for (int k = 0; k < 3; k++)
				{
					if (kinds[k] == ComponentKind.Angle)
					{
						return false;
					}
				}

				color = Color.FromArgb(
					ToByte(alpha * 255.0),
					ToByte(RgbChannel(values[0], kinds[0])),
					ToByte(RgbChannel(values[1], kinds[1])),
					ToByte(RgbChannel(values[2], kinds[2])));
				return true;
			}

			case "hsl":
			case "hsla":
			{
				if (kinds[0] == ComponentKind.Percent)
				{
					return false;
				}

				if (legacy ? kinds[1] != ComponentKind.Percent || kinds[2] != ComponentKind.Percent : !IsNumberOrPercent(kinds[1]) || !IsNumberOrPercent(kinds[2]))
				{
					return false;
				}

				HslToRgb(Value(values[0], kinds[0]), Clamp(Value(values[1], kinds[1]), 0, 100) / 100.0, Clamp(Value(values[2], kinds[2]), 0, 100) / 100.0, out r, out g, out b);
				break;
			}

			case "hwb":
			{
				if (legacy || kinds[0] == ComponentKind.Percent || !IsNumberOrPercent(kinds[1]) || !IsNumberOrPercent(kinds[2]))
				{
					return false;
				}

				double white = Clamp(Value(values[1], kinds[1]), 0, 100) / 100.0;
				double black = Clamp(Value(values[2], kinds[2]), 0, 100) / 100.0;
				if (white + black >= 1.0)
				{
					r = g = b = white / (white + black);
				}
				else
				{
					HslToRgb(Value(values[0], kinds[0]), 1.0, 0.5, out r, out g, out b);
					double scale = 1.0 - white - black;
					r = (r * scale) + white;
					g = (g * scale) + white;
					b = (b * scale) + white;
				}

				break;
			}

			case "lab":
			case "oklab":
			{
				if (legacy || !IsNumberOrPercent(kinds[0]) || !IsNumberOrPercent(kinds[1]) || !IsNumberOrPercent(kinds[2]))
				{
					return false;
				}

				bool ok = name == "oklab";
				double l = Clamp(Scaled(values[0], kinds[0], ok ? 1.0 : 100.0), 0, ok ? 1.0 : 100.0);
				double a = Scaled(values[1], kinds[1], ok ? 0.4 : 125.0);
				double bb = Scaled(values[2], kinds[2], ok ? 0.4 : 125.0);
				LabToSrgb(ok, l, a, bb, out r, out g, out b);
				break;
			}

			case "lch":
			case "oklch":
			{
				if (legacy || !IsNumberOrPercent(kinds[0]) || !IsNumberOrPercent(kinds[1]) || kinds[2] == ComponentKind.Percent)
				{
					return false;
				}

				bool ok = name == "oklch";
				double l = Clamp(Scaled(values[0], kinds[0], ok ? 1.0 : 100.0), 0, ok ? 1.0 : 100.0);
				double c = Math.Max(0.0, Scaled(values[1], kinds[1], ok ? 0.4 : 150.0));
				double h = Value(values[2], kinds[2]) * Math.PI / 180.0;
				LabToSrgb(ok, l, c * Math.Cos(h), c * Math.Sin(h), out r, out g, out b);
				break;
			}

			case "color":
			{
				if (legacy || !IsNumberOrPercent(kinds[0]) || !IsNumberOrPercent(kinds[1]) || !IsNumberOrPercent(kinds[2]))
				{
					return false;
				}

				if (!PredefinedToSrgb(colorSpace!, Scaled(values[0], kinds[0], 1.0), Scaled(values[1], kinds[1], 1.0), Scaled(values[2], kinds[2], 1.0), out r, out g, out b))
				{
					return false;
				}

				break;
			}

			default:
				return false;
		}

		color = Color.FromArgb(ToByte(alpha * 255.0), ToByte(r * 255.0), ToByte(g * 255.0), ToByte(b * 255.0));
		return true;
	}

	/// <summary>
	/// Scans the arguments of a color function up to and including ")": either the legacy comma syntax
	/// (3 or 4 values, no "none") or the modern space syntax (3 values, optional "/ alpha").
	/// </summary>
	private static bool TryScanColorArguments(string text, ref int pos, int end, Span<float> values, Span<ComponentKind> kinds, out int count, out bool legacy)
	{
		count = 0;
		legacy = false;
		int commas = 0, slashAt = -1;
		bool hasNone = false;
		SkipWhiteSpace(text, ref pos, end);
		while (true)
		{
			if (count == 4 || pos >= end)
			{
				return false;
			}

			if (MatchKeyword(text, pos, end, "none"))
			{
				values[count] = 0f;
				kinds[count] = ComponentKind.None;
				hasNone = true;
				pos += 4;
			}
			else
			{
				if (!TryScanNumber(text, ref pos, end, out float value))
				{
					return false;
				}

				ComponentKind kind = ComponentKind.Number;
				if (pos < end && text[pos] == '%')
				{
					kind = ComponentKind.Percent;
					pos++;
				}
				else if (pos < end && IsAsciiLetter(text[pos]))
				{
					int unitStart = pos;
					while (pos < end && IsAsciiLetter(text[pos]))
					{
						pos++;
					}

					if (!TryAngleToDegrees(text, unitStart, pos - unitStart, ref value))
					{
						return false;
					}

					kind = ComponentKind.Angle;
				}

				values[count] = value;
				kinds[count] = kind;
			}

			count++;
			SkipWhiteSpace(text, ref pos, end);
			if (pos >= end)
			{
				return false;
			}

			char c = text[pos];
			if (c == ')')
			{
				pos++;
				break;
			}

			if (c == ',')
			{
				commas++;
				pos++;
				SkipWhiteSpace(text, ref pos, end);
			}
			else if (c == '/')
			{
				if (slashAt >= 0)
				{
					return false;
				}

				slashAt = count;
				pos++;
				SkipWhiteSpace(text, ref pos, end);
			}
		}

		if (commas > 0)
		{
			legacy = true;
			return commas == count - 1 && slashAt < 0 && !hasNone && count >= 3;
		}

		return count == 3 ? slashAt < 0 : count == 4 && slashAt == 3;
	}

	private static bool TryAngleToDegrees(string text, int start, int length, ref float value)
	{
		if (length == 3 && string.Compare(text, start, "deg", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
		{
			return true;
		}

		if (length == 3 && string.Compare(text, start, "rad", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
		{
			value = (float)(value * 180.0 / Math.PI);
			return true;
		}

		if (length == 4 && string.Compare(text, start, "grad", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
		{
			value *= 0.9f;
			return true;
		}

		if (length == 4 && string.Compare(text, start, "turn", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
		{
			value *= 360f;
			return true;
		}

		return false;
	}

	private static bool TryGetAlpha(float value, ComponentKind kind, out float alpha)
	{
		alpha = kind switch
		{
			ComponentKind.Number => value,
			ComponentKind.Percent => value / 100f,
			_ => 0f,
		};

		alpha = alpha < 0f ? 0f : alpha > 1f ? 1f : alpha;
		return kind != ComponentKind.Angle;
	}

	private static bool IsNumberOrPercent(ComponentKind kind) => kind != ComponentKind.Angle;

	/// <summary>The component value as written ("none" = 0); percentages keep their number (50% = 50).</summary>
	private static double Value(float value, ComponentKind kind) => kind == ComponentKind.None ? 0.0 : value;

	/// <summary>The component value where 100% equals <paramref name="hundredPercent"/>.</summary>
	private static double Scaled(float value, ComponentKind kind, double hundredPercent) => kind switch
	{
		ComponentKind.None => 0.0,
		ComponentKind.Percent => value / 100.0 * hundredPercent,
		_ => value,
	};

	private static double RgbChannel(float value, ComponentKind kind) => kind switch
	{
		ComponentKind.Percent => value / 100.0 * 255.0,
		ComponentKind.None => 0.0,
		_ => value,
	};

	private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;

	private static int ToByte(double value)
	{
		if (double.IsNaN(value) || value <= 0)
		{
			return 0;
		}

		return value >= 255 ? 255 : (int)Math.Floor(value + 0.5);
	}

	/// <summary>HSL to sRGB (CSS Color 4, "Converting HSL Colors to sRGB"). Saturation and lightness are 0..1.</summary>
	private static void HslToRgb(double hue, double saturation, double lightness, out double r, out double g, out double b)
	{
		hue %= 360.0;
		if (hue < 0)
		{
			hue += 360.0;
		}

		double a = saturation * Math.Min(lightness, 1.0 - lightness);
		r = Channel(0);
		g = Channel(8);
		b = Channel(4);

		double Channel(double n)
		{
			double k = (n + (hue / 30.0)) % 12.0;
			return lightness - (a * Math.Max(-1.0, Math.Min(Math.Min(k - 3.0, 9.0 - k), 1.0)));
		}
	}

	/// <summary>Lab (D50) or OKLab to gamma-encoded sRGB (unclamped).</summary>
	private static void LabToSrgb(bool ok, double l, double a, double b, out double r, out double g, out double bl)
	{
		double x, y, z;
		if (ok)
		{
			double lp = l + (0.3963377773761749 * a) + (0.2158037573099136 * b);
			double mp = l - (0.1055613458156586 * a) - (0.0638541728258133 * b);
			double sp = l - (0.0894841775298119 * a) - (1.2914855480194092 * b);
			lp = lp * lp * lp;
			mp = mp * mp * mp;
			sp = sp * sp * sp;
			x = (1.2268798758459243 * lp) - (0.5578149944602171 * mp) + (0.2813910456659647 * sp);
			y = (-0.0405757452148008 * lp) + (1.1122868032803170 * mp) - (0.0717110580655164 * sp);
			z = (-0.0763729366746601 * lp) - (0.4214933324022432 * mp) + (1.5869240198367816 * sp);
		}
		else
		{
			const double kappa = 24389.0 / 27.0;
			const double epsilon = 216.0 / 24389.0;
			double fy = (l + 16.0) / 116.0;
			double fx = fy + (a / 500.0);
			double fz = fy - (b / 200.0);
			double xr = fx * fx * fx > epsilon ? fx * fx * fx : ((116.0 * fx) - 16.0) / kappa;
			double yr = l > kappa * epsilon ? fy * fy * fy : l / kappa;
			double zr = fz * fz * fz > epsilon ? fz * fz * fz : ((116.0 * fz) - 16.0) / kappa;
			D50ToD65(xr * D50X, yr, zr * D50Z, out x, out y, out z);
		}

		XyzD65ToSrgb(x, y, z, out r, out g, out bl);
	}

	/// <summary>Converts a color in a predefined color space (color() function) to gamma-encoded sRGB (unclamped).</summary>
	private static bool PredefinedToSrgb(string space, double c0, double c1, double c2, out double r, out double g, out double b)
	{
		double x, y, z;
		switch (space)
		{
			case "srgb":
				r = c0;
				g = c1;
				b = c2;
				return true;
			case "srgb-linear":
				r = GammaSrgb(c0);
				g = GammaSrgb(c1);
				b = GammaSrgb(c2);
				return true;
			case "display-p3":
			{
				double lr = LinearSrgb(c0), lg = LinearSrgb(c1), lb = LinearSrgb(c2);
				x = (608311.0 / 1250200 * lr) + (189793.0 / 714400 * lg) + (198249.0 / 1000160 * lb);
				y = (35783.0 / 156275 * lr) + (247089.0 / 357200 * lg) + (198249.0 / 2500400 * lb);
				z = (32229.0 / 714400 * lg) + (5220557.0 / 5000800 * lb);
				break;
			}

			case "a98-rgb":
			{
				double lr = SignedPow(c0, 563.0 / 256), lg = SignedPow(c1, 563.0 / 256), lb = SignedPow(c2, 563.0 / 256);
				x = (573536.0 / 994567 * lr) + (263643.0 / 1420810 * lg) + (187206.0 / 994567 * lb);
				y = (591459.0 / 1989134 * lr) + (6239551.0 / 9945670 * lg) + (374412.0 / 4972835 * lb);
				z = (53769.0 / 1989134 * lr) + (351524.0 / 4972835 * lg) + (4929758.0 / 4972835 * lb);
				break;
			}

			case "prophoto-rgb":
			{
				double lr = LinearProPhoto(c0), lg = LinearProPhoto(c1), lb = LinearProPhoto(c2);
				double x50 = (0.79776664490064230 * lr) + (0.13518129740053308 * lg) + (0.03134773412839220 * lb);
				double y50 = (0.28807482881940130 * lr) + (0.71183523424187300 * lg) + (0.00008993693872564 * lb);
				double z50 = 0.82510460251046020 * lb;
				D50ToD65(x50, y50, z50, out x, out y, out z);
				break;
			}

			case "rec2020":
			{
				double lr = SignedPow(c0, 2.4), lg = SignedPow(c1, 2.4), lb = SignedPow(c2, 2.4);
				x = (63426534.0 / 99577255 * lr) + (20160776.0 / 139408157 * lg) + (47086771.0 / 278816314 * lb);
				y = (26158966.0 / 99577255 * lr) + (472592308.0 / 697040785 * lg) + (8267143.0 / 139408157 * lb);
				z = (19567812.0 / 697040785 * lg) + (295819943.0 / 278816314 * lb);
				break;
			}

			case "xyz":
			case "xyz-d65":
				x = c0;
				y = c1;
				z = c2;
				break;
			case "xyz-d50":
				D50ToD65(c0, c1, c2, out x, out y, out z);
				break;
			default:
				r = g = b = 0;
				return false;
		}

		XyzD65ToSrgb(x, y, z, out r, out g, out b);
		return true;
	}

	private static void D50ToD65(double x, double y, double z, out double ox, out double oy, out double oz)
	{
		ox = (0.955473421488075 * x) - (0.02309845494876471 * y) + (0.06325924320057072 * z);
		oy = (-0.0283697093338637 * x) + (1.0099953980813041 * y) + (0.021041441191917323 * z);
		oz = (0.012314014864481998 * x) - (0.020507649298898964 * y) + (1.330365926242124 * z);
	}

	private static void XyzD65ToSrgb(double x, double y, double z, out double r, out double g, out double b)
	{
		double lr = (12831.0 / 3959 * x) - (329.0 / 214 * y) - (1974.0 / 3959 * z);
		double lg = (-851781.0 / 878810 * x) + (1648619.0 / 878810 * y) + (36519.0 / 878810 * z);
		double lb = (705.0 / 12673 * x) - (2585.0 / 12673 * y) + (705.0 / 667 * z);
		r = GammaSrgb(lr);
		g = GammaSrgb(lg);
		b = GammaSrgb(lb);
	}

	private static double LinearSrgb(double v)
	{
		double abs = Math.Abs(v);
		return abs <= 0.04045 ? v / 12.92 : Math.Sign(v) * Math.Pow((abs + 0.055) / 1.055, 2.4);
	}

	private static double GammaSrgb(double v)
	{
		double abs = Math.Abs(v);
		return abs > 0.0031308 ? Math.Sign(v) * ((1.055 * Math.Pow(abs, 1 / 2.4)) - 0.055) : 12.92 * v;
	}

	private static double LinearProPhoto(double v)
	{
		double abs = Math.Abs(v);
		return abs <= 16.0 / 512 ? v / 16.0 : Math.Sign(v) * Math.Pow(abs, 1.8);
	}

	private static double SignedPow(double v, double exponent) => Math.Sign(v) * Math.Pow(Math.Abs(v), exponent);
}
