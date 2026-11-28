// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace SystemDrawing.Mcp;

/// <summary>
/// Converts SVG path data (<c>d</c>) to a <see cref="GraphicsPath"/>: M L H V C S Q T A Z, absolute and relative.
/// </summary>
internal static class SvgPathData
{
	/// <summary>
	/// Parses path data.
	/// </summary>
	/// <param name="d">The path data.</param>
	/// <param name="fillMode">The fill mode of the path.</param>
	/// <returns>The path.</returns>
	public static GraphicsPath ToPath(string d, FillMode fillMode)
	{
		GraphicsPath path = new(fillMode);
		try
		{
			Build(d, path);
		}
		catch
		{
			path.Dispose();
			throw;
		}

		return path;
	}

	private static void Build(string d, GraphicsPath path)
	{
		int pos = 0;
		char command = '\0';
		PointF current = PointF.Empty;
		PointF start = PointF.Empty;
		PointF lastControl = PointF.Empty;
		char lastCommand = '\0';
		bool open = false;

		while (true)
		{
			SkipSeparators(d, ref pos);
			if (pos >= d.Length)
			{
				break;
			}

			char c = d[pos];
			if (char.IsLetter(c))
			{
				command = c;
				pos++;
			}
			else if (command == '\0')
			{
				throw new ToolException($"Path data must start with a command (M): '{Excerpt(d, pos)}'.");
			}
			else if (command is 'M')
			{
				command = 'L';
			}
			else if (command is 'm')
			{
				command = 'l';
			}
			else if (command is 'Z' or 'z')
			{
				throw new ToolException($"Unexpected number after Z in path data: '{Excerpt(d, pos)}'.");
			}

			bool relative = char.IsLower(command);
			PointF origin = relative ? current : PointF.Empty;
			PointF Pt() => new(origin.X + Num(d, ref pos), origin.Y + Num(d, ref pos));

			switch (char.ToUpperInvariant(command))
			{
				case 'M':
					current = Pt();
					start = current;
					path.StartFigure();
					open = false;
					break;
				case 'L':
					{
						PointF p = Pt();
						path.AddLine(current, p);
						current = p;
						open = true;
						break;
					}

				case 'H':
					{
						PointF p = new((relative ? current.X : 0) + Num(d, ref pos), current.Y);
						path.AddLine(current, p);
						current = p;
						open = true;
						break;
					}

				case 'V':
					{
						PointF p = new(current.X, (relative ? current.Y : 0) + Num(d, ref pos));
						path.AddLine(current, p);
						current = p;
						open = true;
						break;
					}

				case 'C':
					{
						PointF c1 = Pt();
						PointF c2 = Pt();
						PointF p = Pt();
						path.AddBezier(current, c1, c2, p);
						lastControl = c2;
						current = p;
						open = true;
						break;
					}

				case 'S':
					{
						PointF c1 = char.ToUpperInvariant(lastCommand) is 'C' or 'S' ? Reflect(lastControl, current) : current;
						PointF c2 = Pt();
						PointF p = Pt();
						path.AddBezier(current, c1, c2, p);
						lastControl = c2;
						current = p;
						open = true;
						break;
					}

				case 'Q':
					{
						PointF q = Pt();
						PointF p = Pt();
						AddQuadratic(path, current, q, p);
						lastControl = q;
						current = p;
						open = true;
						break;
					}

				case 'T':
					{
						PointF q = char.ToUpperInvariant(lastCommand) is 'Q' or 'T' ? Reflect(lastControl, current) : current;
						PointF p = Pt();
						AddQuadratic(path, current, q, p);
						lastControl = q;
						current = p;
						open = true;
						break;
					}

				case 'A':
					{
						float rx = Math.Abs(Num(d, ref pos));
						float ry = Math.Abs(Num(d, ref pos));
						float angle = Num(d, ref pos);
						bool large = Flag(d, ref pos);
						bool sweep = Flag(d, ref pos);
						PointF p = Pt();
						AddArc(path, current, rx, ry, angle, large, sweep, p);
						current = p;
						open = true;
						break;
					}

				case 'Z':
					if (open)
					{
						path.CloseFigure();
					}

					current = start;
					open = false;
					break;
				default:
					throw new ToolException($"Unknown path command '{command}': use M L H V C S Q T A Z.");
			}

			lastCommand = command;
		}
	}

	private static PointF Reflect(PointF control, PointF about) => new((2 * about.X) - control.X, (2 * about.Y) - control.Y);

	private static void AddQuadratic(GraphicsPath path, PointF p0, PointF q, PointF p) => path.AddBezier(
		p0,
		new PointF(p0.X + (2f / 3 * (q.X - p0.X)), p0.Y + (2f / 3 * (q.Y - p0.Y))),
		new PointF(p.X + (2f / 3 * (q.X - p.X)), p.Y + (2f / 3 * (q.Y - p.Y))),
		p);

	/// <summary>
	/// Adds an elliptical arc in endpoint parameterization (SVG 1.1 appendix F.6) as cubic Béziers.
	/// </summary>
	private static void AddArc(GraphicsPath path, PointF p0, float rx, float ry, float angleDeg, bool large, bool sweep, PointF p1)
	{
		if (p0 == p1)
		{
			return;
		}

		if (rx == 0 || ry == 0)
		{
			path.AddLine(p0, p1);
			return;
		}

		double phi = angleDeg * Math.PI / 180;
		double cos = Math.Cos(phi);
		double sin = Math.Sin(phi);
		double dx = (p0.X - p1.X) / 2.0;
		double dy = (p0.Y - p1.Y) / 2.0;
		double x1 = (cos * dx) + (sin * dy);
		double y1 = (-sin * dx) + (cos * dy);
		double rxs = rx;
		double rys = ry;
		double lambda = (x1 * x1 / (rxs * rxs)) + (y1 * y1 / (rys * rys));
		if (lambda > 1)
		{
			double s = Math.Sqrt(lambda);
			rxs *= s;
			rys *= s;
		}

		double num = (rxs * rxs * rys * rys) - (rxs * rxs * y1 * y1) - (rys * rys * x1 * x1);
		double den = (rxs * rxs * y1 * y1) + (rys * rys * x1 * x1);
		double coef = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
		double cx1 = coef * rxs * y1 / rys;
		double cy1 = coef * -rys * x1 / rxs;
		double cx = (cos * cx1) - (sin * cy1) + ((p0.X + p1.X) / 2.0);
		double cy = (sin * cx1) + (cos * cy1) + ((p0.Y + p1.Y) / 2.0);

		double theta1 = Angle(1, 0, (x1 - cx1) / rxs, (y1 - cy1) / rys);
		double delta = Angle((x1 - cx1) / rxs, (y1 - cy1) / rys, (-x1 - cx1) / rxs, (-y1 - cy1) / rys);
		if (!sweep && delta > 0)
		{
			delta -= 2 * Math.PI;
		}
		else if (sweep && delta < 0)
		{
			delta += 2 * Math.PI;
		}

		int segments = (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2));
		double step = delta / segments;
		double k = 4.0 / 3 * Math.Tan(step / 4);
		PointF Map(double x, double y) => new((float)((cos * rxs * x) - (sin * rys * y) + cx), (float)((sin * rxs * x) + (cos * rys * y) + cy));

		double t = theta1;
		PointF from = p0;
		for (int i = 0; i < segments; i++)
		{
			double a = Math.Cos(t), b = Math.Sin(t);
			double t2 = t + step;
			double c = Math.Cos(t2), e = Math.Sin(t2);
			PointF c1 = Map(a - (k * b), b + (k * a));
			PointF c2 = Map(c + (k * e), e - (k * c));
			PointF to = i == segments - 1 ? p1 : Map(c, e);
			path.AddBezier(from, c1, c2, to);
			from = to;
			t = t2;
		}
	}

	private static double Angle(double ux, double uy, double vx, double vy)
	{
		double a = Math.Atan2((ux * vy) - (uy * vx), (ux * vx) + (uy * vy));
		return a;
	}

	private static void SkipSeparators(string d, ref int pos)
	{
		while (pos < d.Length && (char.IsWhiteSpace(d[pos]) || d[pos] == ','))
		{
			pos++;
		}
	}

	private static bool Flag(string d, ref int pos)
	{
		SkipSeparators(d, ref pos);
		if (pos < d.Length && d[pos] is '0' or '1')
		{
			return d[pos++] == '1';
		}

		throw new ToolException($"An arc flag (0 or 1) is expected in path data: '{Excerpt(d, pos)}'.");
	}

	private static float Num(string d, ref int pos)
	{
		SkipSeparators(d, ref pos);
		int begin = pos;
		if (pos < d.Length && d[pos] is '+' or '-')
		{
			pos++;
		}

		bool dot = false, digits = false;
		while (pos < d.Length && (char.IsDigit(d[pos]) || (d[pos] == '.' && !dot)))
		{
			dot |= d[pos] == '.';
			digits |= char.IsDigit(d[pos]);
			pos++;
		}

		if (digits && pos < d.Length && d[pos] is 'e' or 'E')
		{
			int save = pos;
			pos++;
			if (pos < d.Length && d[pos] is '+' or '-')
			{
				pos++;
			}

			if (pos < d.Length && char.IsDigit(d[pos]))
			{
				while (pos < d.Length && char.IsDigit(d[pos]))
				{
					pos++;
				}
			}
			else
			{
				pos = save;
			}
		}

		if (!digits)
		{
			throw new ToolException($"A number is expected in path data: '{Excerpt(d, begin)}'.");
		}

		return float.Parse(d.AsSpan(begin, pos - begin), NumberStyles.Float, CultureInfo.InvariantCulture);
	}

	private static string Excerpt(string d, int pos) => pos >= d.Length ? "(end)" : d.Substring(pos, Math.Min(20, d.Length - pos));
}
