// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Globalization;

namespace SystemDrawing.Mcp;

/// <summary>
/// Parses the values agents send: colors, rectangles, points and enumeration names.
/// </summary>
internal static class Parse
{
	/// <summary>
	/// Parses a CSS-like color: a name, <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, <c>rgb(r,g,b)</c>,
	/// <c>rgba(r,g,b,a)</c> (a 0..1) or <c>transparent</c>.
	/// </summary>
	/// <param name="value">The text.</param>
	/// <returns>The color.</returns>
	public static Color Color(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			throw new ToolException("A color is empty.");
		}

		string s = value.Trim();
		if (s[0] == '#')
		{
			string hex = s.Substring(1);
			if (!hex.All(Uri.IsHexDigit))
			{
				throw new ToolException($"'{value}' is not a hex color.");
			}

			int Digit(int i) => Convert.ToInt32(hex.Substring(i, 1), 16) * 17;
			int Pair(int i) => Convert.ToInt32(hex.Substring(i, 2), 16);
			return hex.Length switch
			{
				3 => System.Drawing.Color.FromArgb(Digit(0), Digit(1), Digit(2)),
				4 => System.Drawing.Color.FromArgb(Digit(3), Digit(0), Digit(1), Digit(2)),
				6 => System.Drawing.Color.FromArgb(Pair(0), Pair(2), Pair(4)),
				8 => System.Drawing.Color.FromArgb(Pair(6), Pair(0), Pair(2), Pair(4)),
				_ => throw new ToolException($"'{value}' is not a color: use #rgb, #rgba, #rrggbb or #rrggbbaa."),
			};
		}

		if (s.StartsWith("hsl", StringComparison.OrdinalIgnoreCase))
		{
			int open = s.IndexOf('(');
			int close = s.LastIndexOf(')');
			string[] parts = open < 0 || close < open ? Array.Empty<string>() : s.Substring(open + 1, close - open - 1).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length is < 3 or > 4)
			{
				throw new ToolException($"'{value}' is not a color: use hsl(hue, saturation%, lightness%) or hsla(h, s%, l%, alpha).");
			}

			double h = ((Number(parts[0].Replace("deg", string.Empty)) % 360) + 360) % 360;
			double sat = Math.Clamp(Number(parts[1].TrimEnd('%')) / 100, 0, 1);
			double light = Math.Clamp(Number(parts[2].TrimEnd('%')) / 100, 0, 1);
			double alpha = parts.Length == 4 ? (parts[3].EndsWith('%') ? Number(parts[3].TrimEnd('%')) / 100 : Number(parts[3])) : 1;
			double c = (1 - Math.Abs((2 * light) - 1)) * sat;
			double x = c * (1 - Math.Abs(((h / 60) % 2) - 1));
			double m = light - (c / 2);
			(double r, double g, double b) = h switch
			{
				< 60 => (c, x, 0d),
				< 120 => (x, c, 0d),
				< 180 => (0d, c, x),
				< 240 => (0d, x, c),
				< 300 => (x, 0d, c),
				_ => (c, 0d, x),
			};
			int B(double v) => (int)Math.Round(Math.Clamp(v + m, 0, 1) * 255);
			return System.Drawing.Color.FromArgb((int)Math.Round(Math.Clamp(alpha, 0, 1) * 255), B(r), B(g), B(b));
		}

		if (s.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
		{
			int open = s.IndexOf('(');
			int close = s.LastIndexOf(')');
			if (open < 0 || close < open)
			{
				throw new ToolException($"'{value}' is not a color.");
			}

			string[] parts = s.Substring(open + 1, close - open - 1).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length is < 3 or > 4)
			{
				throw new ToolException($"'{value}' is not a color: rgb() takes 3 values and rgba() 4.");
			}

			int Channel(string p) => p.EndsWith('%')
				? (int)Math.Round(Math.Clamp(Number(p.TrimEnd('%')), 0, 100) * 2.55)
				: (int)Math.Round(Math.Clamp(Number(p), 0, 255));
			int alpha = 255;
			if (parts.Length == 4)
			{
				alpha = parts[3].EndsWith('%')
					? (int)Math.Round(Math.Clamp(Number(parts[3].TrimEnd('%')), 0, 100) * 2.55)
					: (int)Math.Round(Math.Clamp(Number(parts[3]), 0, 1) * 255);
			}

			return System.Drawing.Color.FromArgb(alpha, Channel(parts[0]), Channel(parts[1]), Channel(parts[2]));
		}

		Color named = System.Drawing.Color.FromName(s);
		if (!named.IsKnownColor)
		{
			throw new ToolException($"'{value}' is not a known color name: use a CSS/.NET name such as 'red' or 'CornflowerBlue', or '#rrggbb'.");
		}

		return System.Drawing.Color.FromArgb(named.ToArgb());
	}

	/// <summary>
	/// Formats a color as <c>#rrggbb</c>, or <c>#rrggbbaa</c> when it is not opaque.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <returns>The text.</returns>
	public static string Hex(Color color) => color.A == 255
		? $"#{color.R:x2}{color.G:x2}{color.B:x2}"
		: $"#{color.R:x2}{color.G:x2}{color.B:x2}{color.A:x2}";

	/// <summary>
	/// Parses an invariant number.
	/// </summary>
	/// <param name="value">The text.</param>
	/// <returns>The number.</returns>
	public static float Number(string value)
		=> float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)
			? f
			: throw new ToolException($"'{value}' is not a number.");

	/// <summary>
	/// Reads a rectangle [x, y, width, height].
	/// </summary>
	/// <param name="values">The values.</param>
	/// <param name="name">The field name, for the error message.</param>
	/// <returns>The rectangle.</returns>
	public static RectangleF Rect(float[]? values, string name = "rect")
	{
		if (values is not { Length: 4 })
		{
			throw new ToolException($"'{name}' must be [x, y, width, height].");
		}

		return new RectangleF(values[0], values[1], values[2], values[3]);
	}

	/// <summary>
	/// Reads a point [x, y].
	/// </summary>
	/// <param name="values">The values.</param>
	/// <param name="name">The field name, for the error message.</param>
	/// <returns>The point.</returns>
	public static PointF Point(float[]? values, string name)
	{
		if (values is not { Length: 2 })
		{
			throw new ToolException($"'{name}' must be [x, y].");
		}

		return new PointF(values[0], values[1]);
	}

	/// <summary>
	/// Reads a flat list of points [x1, y1, x2, y2, ...].
	/// </summary>
	/// <param name="values">The values.</param>
	/// <param name="min">The fewest points.</param>
	/// <param name="op">The operation, for the error message.</param>
	/// <returns>The points.</returns>
	public static PointF[] Points(float[]? values, int min, string op)
	{
		if (values is null || values.Length % 2 != 0 || values.Length / 2 < min)
		{
			throw new ToolException($"'{op}' needs 'points' with at least {min} points as a flat list [x1, y1, x2, y2, ...].");
		}

		PointF[] points = new PointF[values.Length / 2];
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = new PointF(values[2 * i], values[(2 * i) + 1]);
		}

		return points;
	}

	/// <summary>
	/// Reads a matrix [m11, m12, m21, m22, dx, dy].
	/// </summary>
	/// <param name="values">The values.</param>
	/// <returns>The matrix.</returns>
	public static System.Drawing.Drawing2D.Matrix Matrix(float[] values)
	{
		if (values.Length != 6)
		{
			throw new ToolException("A matrix must be [m11, m12, m21, m22, dx, dy].");
		}

		return new System.Drawing.Drawing2D.Matrix(values[0], values[1], values[2], values[3], values[4], values[5]);
	}

	/// <summary>
	/// Parses an enumeration value by name, ignoring case, with a few aliases.
	/// </summary>
	/// <typeparam name="T">The enumeration.</typeparam>
	/// <param name="value">The name.</param>
	/// <param name="field">The field name, for the error message.</param>
	/// <param name="aliases">Extra names.</param>
	/// <returns>The value.</returns>
	public static T Enum<T>(string value, string field, params (string Name, T Value)[] aliases)
		where T : struct, Enum
	{
		foreach ((string name, T v) in aliases)
		{
			if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
			{
				return v;
			}
		}

		if (!int.TryParse(value, out _) && System.Enum.TryParse(value.Replace("-", string.Empty).Replace("_", string.Empty), ignoreCase: true, out T result))
		{
			return result;
		}

		IEnumerable<string> names = aliases.Select(a => a.Name).Concat(System.Enum.GetNames<T>()).Distinct(StringComparer.OrdinalIgnoreCase);
		throw new ToolException($"'{value}' is not a valid {field}: use one of {string.Join(", ", names)}.");
	}
}
