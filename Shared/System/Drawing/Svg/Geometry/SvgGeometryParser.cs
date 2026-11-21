// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Geometry;

/// <summary>
/// Parsers for geometry attributes. Never throws on bad input.
/// </summary>
internal static class SvgGeometryParser
{
	/// <summary>
	/// Parses path data (SVG 1.1 §8.3 grammar, all commands, relative/absolute, implicit repeats,
	/// compact number forms like "M1.5.5" and arc flags without separators "a1 1 0 00 1 1").
	/// On an error, returns the path up to the last valid segment (as the spec requires) and sets <paramref name="error"/>.
	/// </summary>
	public static SvgPath ParsePathData(string? data, out string? error)
	{
		var path = new SvgPath();
		ParsePathData(data, path, out error);
		return path;
	}

	/// <summary>
	/// Parses path data like <see cref="ParsePathData(string?, out string?)"/>, appending the segments to
	/// <paramref name="path"/> (a reused scratch path of the renderer).
	/// </summary>
	/// <param name="data">The path data.</param>
	/// <param name="path">The path to append to.</param>
	/// <param name="error">The error, or null.</param>
	public static void ParsePathData(string? data, SvgPath path, out string? error)
	{
		error = null;
		if (data == null)
		{
			return;
		}

		var reader = new SvgNumberReader(data.AsSpan());
		Vector2 current = Vector2.Zero;
		Vector2 subpathStart = Vector2.Zero;
		Vector2 lastControl = Vector2.Zero;
		char previous = '\0';

		while (true)
		{
			reader.SkipWhitespace();
			if (reader.AtEnd)
			{
				break;
			}

			int commandPosition = reader.Position;
			char letter = reader.Current;
			char command = ToUpperAscii(letter);
			if (!IsPathCommand(command))
			{
				error = Error("unexpected character '" + letter + "'", commandPosition);
				break;
			}

			if (previous == '\0' && command != 'M')
			{
				error = Error("path data must start with a moveto", commandPosition);
				break;
			}

			reader.Position++;
			bool relative = letter != command;

			if (command == 'Z')
			{
				path.Close();
				current = subpathStart;
				previous = 'Z';
				continue;
			}

			if (previous == 'Z' && command != 'M')
			{
				// A drawing command right after ClosePath starts a new subpath at the same initial point.
				path.MoveTo(subpathStart, true);
			}

			bool first = true;
			while (true)
			{
				if (!first)
				{
					// Implicit repetition: another argument set follows (separated by comma-wsp).
					int save = reader.Position;
					bool comma = reader.SkipCommaWhitespace();
					if (!reader.IsNumberStart())
					{
						if (comma)
						{
							error = Error("unexpected comma", save);
						}
						else
						{
							reader.Position = save;
						}

						break;
					}
				}
				else
				{
					reader.SkipWhitespace();
				}

				int argsPosition = reader.Position;
				Vector2 offset = relative ? current : Vector2.Zero;
				bool ok;
				switch (command)
				{
					case 'M':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							p += offset;
							if (first)
							{
								path.MoveTo(p);
								subpathStart = p;
							}
							else
							{
								// Subsequent pairs of a moveto are implicit linetos.
								path.LineTo(p);
							}

							current = p;
						}

						break;
					}

					case 'L':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							current = p + offset;
							path.LineTo(current);
						}

						break;
					}

					case 'H':
					{
						ok = false;
						if (reader.TryReadNumber(out float x))
						{
							ok = true;
							current = new Vector2(relative ? current.X + x : x, current.Y);
							path.LineTo(current);
						}

						break;
					}

					case 'V':
					{
						ok = false;
						if (reader.TryReadNumber(out float y))
						{
							ok = true;
							current = new Vector2(current.X, relative ? current.Y + y : y);
							path.LineTo(current);
						}

						break;
					}

					case 'C':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 c1) && reader.SkipSeparator()
							&& TryReadPair(ref reader, out Vector2 c2) && reader.SkipSeparator()
							&& TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							path.CubicTo(c1 + offset, c2 + offset, p + offset);
							lastControl = c2 + offset;
							current = p + offset;
						}

						break;
					}

					case 'S':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 c2) && reader.SkipSeparator()
							&& TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							Vector2 c1 = previous is 'C' or 'S' ? (2f * current) - lastControl : current;
							path.CubicTo(c1, c2 + offset, p + offset);
							lastControl = c2 + offset;
							current = p + offset;
						}

						break;
					}

					case 'Q':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 c) && reader.SkipSeparator()
							&& TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							path.QuadTo(current, c + offset, p + offset);
							lastControl = c + offset;
							current = p + offset;
						}

						break;
					}

					case 'T':
					{
						ok = false;
						if (TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							Vector2 c = previous is 'Q' or 'T' ? (2f * current) - lastControl : current;
							path.QuadTo(current, c, p + offset);
							lastControl = c;
							current = p + offset;
						}

						break;
					}

					default:
					{
						// 'A': rx ry x-axis-rotation large-arc-flag sweep-flag x y.
						ok = false;
						if (reader.TryReadNumber(out float rx) && reader.SkipSeparator()
							&& reader.TryReadNumber(out float ry) && reader.SkipSeparator()
							&& reader.TryReadNumber(out float rotation) && reader.SkipSeparator()
							&& reader.TryReadFlag(out bool largeArc) && reader.SkipSeparator()
							&& reader.TryReadFlag(out bool sweep) && reader.SkipSeparator()
							&& TryReadPair(ref reader, out Vector2 p))
						{
							ok = true;
							p += offset;
							path.ArcTo(current, rx, ry, rotation, largeArc, sweep, p);
							current = p;
						}

						break;
					}
				}

				if (!ok)
				{
					error = Error("invalid arguments for '" + letter + "'", argsPosition);
					break;
				}

				previous = command;
				first = false;
			}

			if (error != null)
			{
				break;
			}
		}

		static string Error(string message, int position) => "Path data error at " + position.ToString(Globalization.CultureInfo.InvariantCulture) + ": " + message;
	}

	/// <summary>
	/// Parses points for polyline/polygon. An odd coordinate count drops the last coordinate; on a syntax
	/// error the pairs read so far are returned (the shape renders up to the error).
	/// </summary>
	public static IReadOnlyList<Vector2> ParsePoints(string? text)
	{
		Vector2[] buffer = ParsePointsPooled(text, out int count);
		var result = new List<Vector2>(count);
		for (int i = 0; i < count; i++)
		{
			result.Add(buffer[i]);
		}

		ArrayPool<Vector2>.Shared.Return(buffer);
		return result;
	}

	/// <summary>
	/// Parses polyline/polygon points (see <see cref="ParsePoints"/>) into the geometry of the shape: a MoveTo, a LineTo
	/// per further point and, when <paramref name="close"/> is set, a ClosePath. Returns null when there is no point.
	/// The path is sized exactly; only a pooled scratch array is used while parsing.
	/// </summary>
	/// <param name="text">The points attribute.</param>
	/// <param name="close">Whether the shape is closed (polygon).</param>
	/// <returns>The path, or null.</returns>
	public static SvgPath? ParsePolyPath(string? text, bool close)
	{
		var path = new SvgPath(0, 0);
		return ParsePolyPath(text, close, path) ? path : null;
	}

	/// <summary>
	/// Parses polyline/polygon points into <paramref name="path"/> (see <see cref="ParsePolyPath(string?, bool)"/>).
	/// Returns false, appending nothing, when there is no point.
	/// </summary>
	/// <param name="text">The points attribute.</param>
	/// <param name="close">Whether the shape is closed (polygon).</param>
	/// <param name="path">The path to append to.</param>
	/// <returns>Whether there was a point.</returns>
	public static bool ParsePolyPath(string? text, bool close, SvgPath path)
	{
		Vector2[] buffer = ParsePointsPooled(text, out int count);
		try
		{
			if (count == 0)
			{
				return false;
			}

			path.EnsureCapacity(close ? count + 1 : count, count);
			path.MoveTo(buffer[0]);
			for (int i = 1; i < count; i++)
			{
				path.LineTo(buffer[i]);
			}

			if (close)
			{
				path.Close();
			}

			return true;
		}
		finally
		{
			ArrayPool<Vector2>.Shared.Return(buffer);
		}
	}

	/// <summary>Parses points into a pooled array (give it back to <see cref="ArrayPool{T}.Shared"/>); <paramref name="count"/> are valid.</summary>
	private static Vector2[] ParsePointsPooled(string? text, out int count)
	{
		Vector2[] result = ArrayPool<Vector2>.Shared.Rent(16);
		count = 0;
		if (text == null)
		{
			return result;
		}

		var reader = new SvgNumberReader(text.AsSpan());
		reader.SkipWhitespace();
		while (!reader.AtEnd)
		{
			if (!reader.TryReadNumber(out float x))
			{
				break;
			}

			reader.SkipCommaWhitespace();
			if (!reader.TryReadNumber(out float y))
			{
				break;
			}

			if (count == result.Length)
			{
				Vector2[] larger = ArrayPool<Vector2>.Shared.Rent(count * 2);
				Array.Copy(result, larger, count);
				ArrayPool<Vector2>.Shared.Return(result);
				result = larger;
			}

			result[count++] = new Vector2(x, y);
			reader.SkipCommaWhitespace();
		}

		return result;
	}

	/// <summary>
	/// Parses a transform list ("translate(10) rotate(45 5 5) matrix(...)"). Transforms are separated by
	/// white space and/or commas. Angles may carry a CSS unit (deg, rad, grad, turn) and translations "px".
	/// Returns identity for null/empty and null for invalid text (the attribute is then ignored).
	/// </summary>
	public static Matrix3x2? ParseTransform(string? text)
	{
		if (text == null)
		{
			return Matrix3x2.Identity;
		}

		var reader = new SvgNumberReader(text.AsSpan());
		Matrix3x2 result = Matrix3x2.Identity;
		Span<float> args = stackalloc float[6];
		reader.SkipWhitespace();
		if (reader.AtEnd || reader.TryConsume("none"))
		{
			reader.SkipWhitespace();
			return reader.AtEnd ? Matrix3x2.Identity : null;
		}

		bool first = true;
		while (true)
		{
			// Transforms are separated by comma-wsp (SVG 1.1); like browsers, no separator is also accepted.
			bool comma = !first && reader.SkipCommaWhitespace();
			if (reader.AtEnd)
			{
				return comma ? null : result;
			}

			TransformKind kind;
			if (reader.TryConsume("matrix"))
			{
				kind = TransformKind.Matrix;
			}
			else if (reader.TryConsume("translate"))
			{
				kind = TransformKind.Translate;
			}
			else if (reader.TryConsume("scale"))
			{
				kind = TransformKind.Scale;
			}
			else if (reader.TryConsume("rotate"))
			{
				kind = TransformKind.Rotate;
			}
			else if (reader.TryConsume("skewX"))
			{
				kind = TransformKind.SkewX;
			}
			else if (reader.TryConsume("skewY"))
			{
				kind = TransformKind.SkewY;
			}
			else
			{
				return null;
			}

			reader.SkipWhitespace();
			if (!reader.TryConsume('('))
			{
				return null;
			}

			reader.SkipWhitespace();
			int count = 0;
			if (!reader.TryConsume(')'))
			{
				while (true)
				{
					if (count == args.Length || !reader.TryReadNumber(out float value))
					{
						return null;
					}

					value = ReadUnit(ref reader, kind, count, value, out bool unitOk);
					if (!unitOk)
					{
						return null;
					}

					args[count++] = value;
					reader.SkipWhitespace();
					if (reader.TryConsume(')'))
					{
						break;
					}

					reader.SkipCommaWhitespace();
				}
			}

			Matrix3x2 item;
			switch (kind)
			{
				case TransformKind.Matrix when count == 6:
					item = new Matrix3x2(args[0], args[1], args[2], args[3], args[4], args[5]);
					break;
				case TransformKind.Translate when count is 1 or 2:
					item = Matrix3x2.CreateTranslation(args[0], count == 2 ? args[1] : 0f);
					break;
				case TransformKind.Scale when count is 1 or 2:
					item = Matrix3x2.CreateScale(args[0], count == 2 ? args[1] : args[0]);
					break;
				case TransformKind.Rotate when count is 1 or 3:
					item = Rotation(args[0], count == 3 ? new Vector2(args[1], args[2]) : Vector2.Zero);
					break;
				case TransformKind.SkewX when count == 1:
					item = new Matrix3x2(1f, 0f, Tan(args[0]), 1f, 0f, 0f);
					break;
				case TransformKind.SkewY when count == 1:
					item = new Matrix3x2(1f, Tan(args[0]), 0f, 1f, 0f, 0f);
					break;
				default:
					return null;
			}

			// The list applies right to left to points: CTM = T1 · T2 · …; with row vectors that is … · T2 · T1.
			result = item * result;
			first = false;
		}
	}

	/// <summary>Parses a viewBox "minx miny width height". Returns null when invalid or when width/height ≤ 0.</summary>
	public static RectangleF? ParseViewBox(string? text)
	{
		if (text == null)
		{
			return null;
		}

		var reader = new SvgNumberReader(text.AsSpan());
		Span<float> v = stackalloc float[4];
		reader.SkipWhitespace();
		for (int i = 0; i < 4; i++)
		{
			if (i > 0)
			{
				reader.SkipCommaWhitespace();
			}

			if (!reader.TryReadNumber(out v[i]))
			{
				return null;
			}
		}

		reader.SkipWhitespace();
		if (!reader.AtEnd || !(v[2] > 0) || !(v[3] > 0))
		{
			return null;
		}

		return new RectangleF(v[0], v[1], v[2], v[3]);
	}

	/// <summary>
	/// Parses preserveAspectRatio ("xMidYMid meet", "none", "xMinYMax slice", optional leading "defer", which is ignored).
	/// Invalid text gives <see cref="SvgPreserveAspectRatio.Default"/>.
	/// </summary>
	public static SvgPreserveAspectRatio ParsePreserveAspectRatio(string? text)
	{
		if (text == null)
		{
			return SvgPreserveAspectRatio.Default;
		}

		var reader = new SvgNumberReader(text.AsSpan());
		reader.SkipWhitespace();
		if (reader.TryConsume("defer"))
		{
			if (!SvgNumberReader.IsWhitespace(reader.Current))
			{
				return SvgPreserveAspectRatio.Default;
			}

			reader.SkipWhitespace();
		}

		SvgAlign align;
		if (reader.TryConsume("none"))
		{
			align = SvgAlign.None;
		}
		else
		{
			int x = reader.TryConsume("xMin") ? 0 : reader.TryConsume("xMid") ? 1 : reader.TryConsume("xMax") ? 2 : -1;
			int y = x < 0 ? -1 : reader.TryConsume("YMin") ? 0 : reader.TryConsume("YMid") ? 1 : reader.TryConsume("YMax") ? 2 : -1;
			if (y < 0)
			{
				return SvgPreserveAspectRatio.Default;
			}

			align = (SvgAlign)(1 + (y * 3) + x);
		}

		bool slice = false;
		if (!reader.AtEnd)
		{
			if (!SvgNumberReader.IsWhitespace(reader.Current))
			{
				return SvgPreserveAspectRatio.Default;
			}

			reader.SkipWhitespace();
			if (reader.TryConsume("slice"))
			{
				slice = true;
			}
			else if (!reader.AtEnd && !reader.TryConsume("meet"))
			{
				return SvgPreserveAspectRatio.Default;
			}

			reader.SkipWhitespace();
			if (!reader.AtEnd)
			{
				return SvgPreserveAspectRatio.Default;
			}
		}

		return new SvgPreserveAspectRatio(align, slice);
	}

	private static bool TryReadPair(ref SvgNumberReader reader, out Vector2 point)
	{
		point = Vector2.Zero;
		if (!reader.TryReadNumber(out float x))
		{
			return false;
		}

		reader.SkipCommaWhitespace();
		if (!reader.TryReadNumber(out float y))
		{
			return false;
		}

		point = new Vector2(x, y);
		return true;
	}

	private static char ToUpperAscii(char c) => c >= 'a' && c <= 'z' ? (char)(c - 32) : c;

	private static bool IsPathCommand(char upper) => upper is 'M' or 'Z' or 'L' or 'H' or 'V' or 'C' or 'S' or 'Q' or 'T' or 'A';

	private static float ReadUnit(ref SvgNumberReader reader, TransformKind kind, int index, float value, out bool ok)
	{
		ok = true;
		bool isAngle = (kind == TransformKind.Rotate && index == 0) || kind == TransformKind.SkewX || kind == TransformKind.SkewY;
		if (isAngle)
		{
			if (reader.TryConsume("deg"))
			{
				return value;
			}

			if (reader.TryConsume("grad"))
			{
				return value * 0.9f;
			}

			if (reader.TryConsume("rad"))
			{
				return (float)(value * 180d / Math.PI);
			}

			if (reader.TryConsume("turn"))
			{
				return value * 360f;
			}
		}
		else if (kind == TransformKind.Translate || (kind == TransformKind.Rotate && index > 0))
		{
			reader.TryConsume("px");
		}

		char c = reader.Current;
		ok = !((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '%');
		return value;
	}

	/// <summary>Rotation by degrees around a centre, exact for multiples of 90°.</summary>
	private static Matrix3x2 Rotation(float degrees, Vector2 center)
	{
		double d = degrees % 360d;
		double cos, sin;
		if (d % 90d == 0)
		{
			int quarter = (int)(((d / 90d) + 4) % 4);
			cos = quarter switch { 0 => 1, 2 => -1, _ => 0 };
			sin = quarter switch { 1 => 1, 3 => -1, _ => 0 };
		}
		else
		{
			double radians = d * Math.PI / 180d;
			cos = Math.Cos(radians);
			sin = Math.Sin(radians);
		}

		float c = (float)cos, s = (float)sin;

		// x' = c x − s y + tx; y' = s x + c y + ty, with (tx, ty) keeping the centre fixed.
		float tx = (float)(center.X - (cos * center.X) + (sin * center.Y));
		float ty = (float)(center.Y - (sin * center.X) - (cos * center.Y));
		return new Matrix3x2(c, s, -s, c, tx, ty);
	}

	private static float Tan(float degrees) => (float)Math.Tan((degrees % 360d) * Math.PI / 180d);

	private enum TransformKind : byte
	{
		Matrix,
		Translate,
		Scale,
		Rotate,
		SkewX,
		SkewY,
	}
}

/// <summary>Alignment values of preserveAspectRatio.</summary>
internal enum SvgAlign : byte
{
	None,
	XMinYMin,
	XMidYMin,
	XMaxYMin,
	XMinYMid,
	XMidYMid,
	XMaxYMid,
	XMinYMax,
	XMidYMax,
	XMaxYMax,
}

/// <summary>A parsed preserveAspectRatio value.</summary>
internal readonly record struct SvgPreserveAspectRatio(SvgAlign Align = SvgAlign.XMidYMid, bool Slice = false)
{
	public static readonly SvgPreserveAspectRatio Default = new(SvgAlign.XMidYMid, false);

	/// <summary>
	/// The transform that maps <paramref name="viewBox"/> into <paramref name="viewport"/> (SVG 1.1 §7.8,
	/// SVG 2 §8.2 "equivalent transform of an SVG viewport"). Returns identity when the viewBox is empty.
	/// </summary>
	public Matrix3x2 GetTransform(RectangleF viewBox, RectangleF viewport)
	{
		if (!(viewBox.Width > 0) || !(viewBox.Height > 0))
		{
			return Matrix3x2.Identity;
		}

		float sx = viewport.Width / viewBox.Width;
		float sy = viewport.Height / viewBox.Height;
		if (this.Align != SvgAlign.None)
		{
			sx = sy = this.Slice ? Math.Max(sx, sy) : Math.Min(sx, sy);
		}

		float tx = viewport.X - (viewBox.X * sx);
		float ty = viewport.Y - (viewBox.Y * sy);
		if (this.Align != SvgAlign.None)
		{
			int index = (int)this.Align - 1;
			int ax = index % 3;
			int ay = index / 3;
			float extraX = viewport.Width - (viewBox.Width * sx);
			float extraY = viewport.Height - (viewBox.Height * sy);
			tx += ax == 1 ? extraX / 2f : ax == 2 ? extraX : 0f;
			ty += ay == 1 ? extraY / 2f : ay == 2 ? extraY : 0f;
		}

		return new Matrix3x2(sx, 0f, 0f, sy, tx, ty);
	}
}
