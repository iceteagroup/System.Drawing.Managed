// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace System.Drawing.Barcodes;

/// <summary>
/// Finds linear codes in a picture, at any angle.
/// </summary>
/// <remarks>
/// Lines in twelve directions cross the picture. The widths of the bars and spaces along a line are measured between pixels.
/// What one line reads must be read by a second one beside it too. Then the code is followed along its bars to its ends.
/// </remarks>
internal sealed class LinearReader
{
	/// <summary>The light space that must be before and after a code, in modules. The standards ask for 7 to 10.</summary>
	private const float Quiet = 4.5F;

	private static readonly float[][] Code128Patterns = MakeCode128Patterns();
	private static readonly float[][] EanPatterns = MakeEanPatterns();

	private readonly LevelImage image;
	private readonly HashSet<BarcodeFormat> formats;
	private readonly Func<FoundCode, bool> found;
	private readonly List<FoundCode> codes = new();
	private readonly Line line = new();
	private readonly Line beside = new();

	private LinearReader(LevelImage image, HashSet<BarcodeFormat> formats, Func<FoundCode, bool> found)
	{
		this.image = image;
		this.formats = formats;
		this.found = found;
	}

	private delegate bool Decoder(Line line, int start, out Reading reading);

	/// <summary>Finds all codes.</summary>
	/// <param name="image">The picture, in which values below 128 are dark.</param>
	/// <param name="formats">The formats to find.</param>
	/// <param name="found">Gets each code, and returns <see langword="false"/> to stop.</param>
	public static void Read(LevelImage image, HashSet<BarcodeFormat> formats, Func<FoundCode, bool> found) => new LinearReader(image, formats, found).Read();

	private void Read()
	{
		List<Decoder> decoders = new();
		if (this.Wants(BarcodeFormat.Code128, BarcodeFormat.Gs1Code128))
		{
			decoders.Add(this.DecodeCode128);
		}

		if (this.Wants(BarcodeFormat.Ean13, BarcodeFormat.UpcA))
		{
			decoders.Add(this.DecodeEan13);
		}

		if (this.Wants(BarcodeFormat.Ean8))
		{
			decoders.Add(DecodeEan8);
		}

		if (this.Wants(BarcodeFormat.UpcE))
		{
			decoders.Add(DecodeUpcE);
		}

		if (this.Wants(BarcodeFormat.Code39))
		{
			decoders.Add(DecodeCode39);
		}

		if (this.Wants(BarcodeFormat.Interleaved2of5, BarcodeFormat.Itf14))
		{
			decoders.Add(this.DecodeInterleaved);
		}

		if (this.Wants(BarcodeFormat.Codabar))
		{
			decoders.Add(DecodeCodabar);
		}

		if (decoders.Count == 0)
		{
			return;
		}

		Vector2 middle = new(this.image.Width / 2F, this.image.Height / 2F);
		foreach (int degrees in new[] { 0, 90, 45, 135, 15, 75, 105, 165, 30, 60, 120, 150 })
		{
			Vector2 direction = degrees switch
			{
				0 => new Vector2(1, 0),
				90 => new Vector2(0, 1),
				_ => new Vector2((float)Math.Cos(degrees * Math.PI / 180), (float)Math.Sin(degrees * Math.PI / 180)),
			};
			Vector2 across = new(-direction.Y, direction.X);
			float along = ((Math.Abs(direction.X) * this.image.Width) + (Math.Abs(direction.Y) * this.image.Height)) / 2;
			float reach = ((Math.Abs(across.X) * this.image.Width) + (Math.Abs(across.Y) * this.image.Height)) / 2;
			float step = degrees % 90 == 0 ? Math.Min(4, Math.Max(1, reach / 50)) : Math.Min(12, Math.Max(2, reach / 40));
			for (float offset = -reach + Math.Min(0.5F, reach); offset < reach; offset += step)
			{
				Vector2 center = middle + (across * offset);
				if (!this.ReadLine(center - (direction * along), center + (direction * along), decoders))
				{
					return;
				}
			}
		}
	}

	private bool Wants(BarcodeFormat first, BarcodeFormat? second = null) => this.formats.Contains(first) || (second is { } other && this.formats.Contains(other));

	/// <summary>Reads all codes on a line.</summary>
	/// <returns><see langword="false"/> when no more codes are wanted.</returns>
	private bool ReadLine(Vector2 from, Vector2 to, List<Decoder> decoders)
	{
		if (!this.line.Measure(this.image, from, to))
		{
			return true;
		}

		for (int direction = 0; direction < 2; direction++)
		{
			if (direction == 1)
			{
				this.line.Reverse();
			}

			for (int start = 1; start + 18 < this.line.Count; start += 2)
			{
				foreach (Decoder decoder in decoders)
				{
					if (!decoder(this.line, start, out Reading reading))
					{
						continue;
					}

					Vector2 first = this.line.Place(start), last = this.line.Place(reading.End);
					Vector2 middle = (first + last) / 2;
					bool known = false;
					foreach (FoundCode code in this.codes)
					{
						known |= code.Text == reading.Text && code.Contains(middle);
					}

					if (!known && this.Follow(decoder, reading, first, last, this.line.Widths[start], this.line.Widths[reading.End - 1]) is { } result)
					{
						this.codes.Add(result);
						if (!this.found(result))
						{
							return false;
						}
					}

					start = reading.End - 1;
					break;
				}
			}
		}

		return true;
	}

	/// <summary>Reads a code again on lines beside the first one, and returns it with its corners when enough of them agree.</summary>
	private FoundCode? Follow(Decoder decoder, Reading reading, Vector2 first, Vector2 last, float firstBar, float lastBar)
	{
		Vector2 along = Vector2.Normalize(last - first);
		Vector2 across = new(-along.Y, along.X);

		// A picture that is only a few pixels high has nothing beside the line.
		float room = (Math.Abs(across.X) * this.image.Width) + (Math.Abs(across.Y) * this.image.Height);
		int needed = room < 3 ? 1 : reading.Weak ? 3 : 2;
		int count = 1;
		for (int i = 0; i < 6 && count < needed; i++)
		{
			float offset = ((i / 2) + 1) * (i % 2 == 0 ? 1 : -1);
			count += this.TryBeside(decoder, reading, first, last, across * offset, out _, out _) ? 1 : 0;
		}

		if (count < needed)
		{
			return null;
		}

		Vector2[] corners = this.FindEnds(decoder, reading, first, last, across);
		Vector2 bars = ((corners[3] - corners[0]) + (corners[2] - corners[1])) / 2;
		if (bars.Length() > 2)
		{
			// Across the bars, the lines reach their ends at the same time.
			bars = Vector2.Normalize(bars);
			Vector2 straight = new(bars.Y, -bars.X);
			if (Math.Abs(Vector2.Dot(straight, across)) > 0.03F)
			{
				Vector2 middle = (corners[0] + corners[1] + corners[2] + corners[3]) / 4;
				Vector2 half = straight * (Vector2.Dot(last - first, straight) / 2);
				if (this.TryBeside(decoder, reading, middle - half, middle + half, Vector2.Zero, out Vector2 newFirst, out Vector2 newLast))
				{
					corners = this.FindEnds(decoder, reading, newFirst, newLast, bars);
				}
			}
		}

		if (reading.Format is BarcodeFormat.Interleaved2of5 or BarcodeFormat.Itf14
			&& (!this.IsWhole(corners[0], corners[3], along * (firstBar / 2)) || !this.IsWhole(corners[1], corners[2], along * (-lastBar / 2))))
		{
			return null;
		}

		// A code is not a thin line, unless the picture is one.
		if (reading.Weak && room > 20 && Vector2.Distance(corners[0], corners[3]) < Math.Max(3, 0.04F * Vector2.Distance(corners[0], corners[1])))
		{
			return null;
		}

		// The upper left corner first, as the text is read: the other way around for a mirrored code.
		Vector2 right = corners[1] - corners[0], down = corners[3] - corners[0];
		if ((right.X * down.Y) - (right.Y * down.X) < 0)
		{
			corners = new[] { corners[3], corners[2], corners[1], corners[0] };
		}

		return new FoundCode(reading.Format, reading.Text, reading.Data ?? RuntimeCompat.Latin1.GetBytes(reading.Text), corners);
	}

	/// <summary>
	/// Returns whether the first or the last bar was followed for most of its length. A line that leaves a code through its upper
	/// or lower edge can read a part of it, but not for long.
	/// </summary>
	private bool IsWhole(Vector2 upper, Vector2 lower, Vector2 inside)
	{
		float length = Vector2.Distance(upper, lower);
		Vector2 middle = ((upper + lower) / 2) + inside;
		Vector2 direction = length > 0 ? (lower - upper) / length : Vector2.Normalize(new Vector2(-inside.Y, inside.X));
		float all = 0;
		for (int side = -1; side <= 1; side += 2)
		{
			float limit = (2 * length) + 20;
			for (float distance = 0; distance < limit && this.image.Sample(middle + (direction * side * distance)) < 127.5F; distance++)
			{
				all++;
			}
		}

		return length + 3 > 0.6F * all;
	}

	/// <summary>Follows the bars to both of their ends.</summary>
	private Vector2[] FindEnds(Decoder decoder, Reading reading, Vector2 first, Vector2 last, Vector2 across)
	{
		const int Misses = 3;
		float step = Math.Max(1, Vector2.Distance(first, last) / 100);
		Vector2[] corners = { first, last, last, first };
		for (int side = 0; side < 2; side++)
		{
			Vector2 from = first, to = last, move = across * (side == 0 ? -step : step);
			for (int missed = 0, i = 1; missed < Misses && i < 2000; i++)
			{
				if (this.TryBeside(decoder, reading, from, to, move * (missed + 1), out Vector2 a, out Vector2 b))
				{
					(from, to) = (a, b);
					missed = 0;
				}
				else
				{
					missed++;
				}
			}

			corners[side == 0 ? 0 : 3] = from;
			corners[side == 0 ? 1 : 2] = to;
		}

		return corners;
	}

	/// <summary>Reads a line at some distance from one that read a code, and returns whether it reads the same.</summary>
	private bool TryBeside(Decoder decoder, Reading reading, Vector2 first, Vector2 last, Vector2 move, out Vector2 newFirst, out Vector2 newLast)
	{
		newFirst = first;
		newLast = last;
		Vector2 margin = (last - first) * 0.15F;
		if (!this.beside.Measure(this.image, first - margin + move, last + margin + move))
		{
			return false;
		}

		for (int start = 1; start + 18 < this.beside.Count; start += 2)
		{
			if (decoder(this.beside, start, out Reading other) && other.Text == reading.Text && other.Format == reading.Format)
			{
				newFirst = this.beside.Place(start);
				newLast = this.beside.Place(other.End);
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Compares bars and spaces with a pattern. Ink that spreads makes bars wider and spaces narrower, but not a bar with the
	/// space beside it: so those sums count most.
	/// </summary>
	private static float Compare(ReadOnlySpan<float> widths, float module, float[] pattern)
	{
		float sum = 0, before = 0;
		for (int i = 0; i < pattern.Length; i++)
		{
			float difference = (widths[i] / module) - pattern[i];
			sum += 0.3F * difference * difference;
			if (i > 0)
			{
				sum += (before + difference) * (before + difference);
			}

			before = difference;
		}

		return sum;
	}

	private static float Sum(ReadOnlySpan<float> widths)
	{
		float sum = 0;
		foreach (float width in widths)
		{
			sum += width;
		}

		return sum;
	}

	/// <summary>Returns the pattern that is nearest to bars and spaces, or -1 when none is near.</summary>
	private static int Find(ReadOnlySpan<float> widths, float module, float[][] patterns, int first, int count)
	{
		const float Limit = 1.2F;
		float best = Limit;
		int index = -1;
		for (int i = first; i < first + count; i++)
		{
			float difference = Compare(widths, module, patterns[i]);
			if (difference < best)
			{
				best = difference;
				index = i;
			}
		}

		return index;
	}

	private static float[][] MakeCode128Patterns()
	{
		string all = LinearEncoder.Code128Widths;
		float[][] patterns = new float[all.Length / 6][];
		for (int i = 0; i < patterns.Length; i++)
		{
			patterns[i] = new float[6];
			for (int j = 0; j < 6; j++)
			{
				patterns[i][j] = all[(i * 6) + j] - '0';
			}
		}

		return patterns;
	}

	/// <summary>Returns the widths of the digits of number set A, which are those of set C too, and then of set B.</summary>
	private static float[][] MakeEanPatterns()
	{
		float[][] patterns = new float[20][];
		for (int digit = 0; digit < 10; digit++)
		{
			float[] widths = new float[4];
			int index = 0;
			for (int bit = 6, last = 0; bit >= 0; bit--)
			{
				int value = (LinearEncoder.EanPatterns[digit] >> bit) & 1;
				index += value != last ? 1 : 0;
				widths[index]++;
				last = value;
			}

			patterns[digit] = widths;
			patterns[digit + 10] = new[] { widths[3], widths[2], widths[1], widths[0] };
		}

		return patterns;
	}

	private bool DecodeCode128(Line line, int start, out Reading reading)
	{
		reading = default;
		ReadOnlySpan<float> widths = line.Widths;
		if (start + 25 > line.Count)
		{
			return false;
		}

		float module = Sum(widths.Slice(start, 6)) / 11;
		if (!line.IsQuiet(start - 1, Quiet * module))
		{
			return false;
		}

		int character = Find(widths.Slice(start, 6), module, Code128Patterns, 103, 3);
		if (character < 0)
		{
			return false;
		}

		List<int> characters = new() { character };
		int position = start + 6;
		while (true)
		{
			if (position + 7 > line.Count)
			{
				return false;
			}

			float next = Sum(widths.Slice(position, 6)) / 11;
			if (next > 1.3F * module || next < 0.77F * module)
			{
				return false;
			}

			module = next;
			character = Find(widths.Slice(position, 6), module, Code128Patterns, 0, 107);
			if (character is < 0 or (>= 103 and < 106))
			{
				return false;
			}

			position += 6;
			if (character == 106)
			{
				break;
			}

			characters.Add(character);
		}

		// The stop character has one more bar, of two modules.
		if (position + 1 >= line.Count || widths[position] < module || widths[position] > 3.2F * module || !line.IsQuiet(position + 1, Quiet * module) || characters.Count < 3)
		{
			return false;
		}

		int check = characters[0];
		for (int i = 1; i < characters.Count - 1; i++)
		{
			check += characters[i] * i;
		}

		if (check % 103 != characters[characters.Count - 1])
		{
			return false;
		}

		string? text = GetCode128Text(characters, out bool gs1);
		BarcodeFormat format = gs1 ? BarcodeFormat.Gs1Code128 : BarcodeFormat.Code128;
		if (string.IsNullOrEmpty(text) || !this.formats.Contains(format))
		{
			return false;
		}

		reading = new Reading(format, gs1 ? Gs1Data.Format(text!) : text!, position + 1, false, RuntimeCompat.Latin1.GetBytes(text!));
		return true;
	}

	private static string? GetCode128Text(List<int> characters, out bool gs1)
	{
		StringBuilder text = new();
		gs1 = false;
		int set = characters[0] - 103;
		int shifted = -1;
		bool upperAlways = false, upperNext = false;
		for (int i = 1; i < characters.Count - 1; i++)
		{
			int value = characters[i];
			int active = shifted >= 0 ? shifted : set;
			shifted = -1;
			if (active == 2 && value < 100)
			{
				text.Append((char)('0' + (value / 10))).Append((char)('0' + (value % 10)));
				continue;
			}

			if (value < 96)
			{
				int c = value < 64 ? value + 32 : active == 0 ? value - 64 : value + 32;
				text.Append((char)(upperAlways != upperNext ? c + 128 : c));
				upperNext = false;
				continue;
			}

			switch (value)
			{
				case 96 or 97:
					// FNC3 is for the reader, FNC2 joins symbols.
					break;

				case 98:
					shifted = 1 - active;
					break;

				case 99:
					set = 2;
					break;

				case 100 when active != 1:
					set = 1;
					break;

				case 101 when active != 0:
					set = 0;
					break;

				case 100 or 101:
					// FNC4: once for the next character, twice for all that follow.
					(upperAlways, upperNext) = upperNext ? (!upperAlways, false) : (upperAlways, true);
					break;

				case 102 when i == 1:
					gs1 = true;
					break;

				case 102:
					text.Append(Gs1Data.Separator);
					break;

				default:
					return null;
			}
		}

		return text.ToString();
	}

	/// <summary>Reads digits of four elements each, and the number set of each of them as a bit: 1 for B.</summary>
	private static bool TryReadDigits(Line line, int start, int count, bool both, ref float module, Span<char> digits, out int sets)
	{
		sets = 0;
		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<float> widths = line.Widths.Slice(start + (i * 4), 4);
			float next = Sum(widths) / 7;
			if (next > 1.3F * module || next < 0.77F * module)
			{
				return false;
			}

			module = next;
			int digit = Find(widths, module, EanPatterns, 0, both ? 20 : 10);
			if (digit < 0)
			{
				return false;
			}

			digits[i] = (char)('0' + (digit % 10));
			sets = (sets << 1) | (digit / 10);
		}

		return true;
	}

	/// <summary>Returns whether there are bars and spaces of about one module each.</summary>
	private static bool IsGuard(Line line, int start, int count, float module)
	{
		for (int i = 0; i < count; i++)
		{
			float width = line.Widths[start + i];
			if (width > 2 * module || width < 0.3F * module)
			{
				return false;
			}
		}

		float mean = Sum(line.Widths.Slice(start, count)) / count;
		return mean > 0.65F * module && mean < 1.35F * module;
	}

	/// <summary>Checks the first guard bars and the space before them.</summary>
	private static bool TryStart(Line line, int start, int count, out float module)
	{
		module = 0;
		if (start + count >= line.Count)
		{
			return false;
		}

		module = Sum(line.Widths.Slice(start, 3)) / 3;
		if (!line.IsQuiet(start - 1, Quiet * module) || !IsGuard(line, start, 3, module))
		{
			return false;
		}

		// Three elements are a short measure: the first digit is a better one.
		float digit = Sum(line.Widths.Slice(start + 3, 4)) / 7;
		bool near = digit < 1.5F * module && digit > 0.67F * module;
		module = digit;
		return near;
	}

	private bool DecodeEan13(Line line, int start, out Reading reading)
	{
		reading = default;
		Span<char> digits = stackalloc char[13];
		if (!TryStart(line, start, 59, out float module)
			|| !TryReadDigits(line, start + 3, 6, true, ref module, digits.Slice(1, 6), out int sets)
			|| !IsGuard(line, start + 27, 5, module)
			|| !TryReadDigits(line, start + 32, 6, false, ref module, digits.Slice(7, 6), out _)
			|| !IsGuard(line, start + 56, 3, module)
			|| !line.IsQuiet(start + 59, Quiet * module))
		{
			return false;
		}

		int first = Array.IndexOf(LinearEncoder.EanParity, (byte)sets);
		if (first < 0)
		{
			return false;
		}

		digits[0] = (char)('0' + first);
		string text = digits.ToString();
		if (Gs1Data.CheckDigit(text.Substring(0, 12)) != text[12])
		{
			return false;
		}

		// A UPC-A number is an EAN-13 number that starts with 0.
		bool upc = first == 0 && this.formats.Contains(BarcodeFormat.UpcA);
		if (!upc && !this.formats.Contains(BarcodeFormat.Ean13))
		{
			return false;
		}

		reading = upc ? new Reading(BarcodeFormat.UpcA, text.Substring(1), start + 59, false) : new Reading(BarcodeFormat.Ean13, text, start + 59, false);
		return true;
	}

	private static bool DecodeEan8(Line line, int start, out Reading reading)
	{
		reading = default;
		Span<char> digits = stackalloc char[8];
		if (!TryStart(line, start, 43, out float module)
			|| !TryReadDigits(line, start + 3, 4, false, ref module, digits.Slice(0, 4), out _)
			|| !IsGuard(line, start + 19, 5, module)
			|| !TryReadDigits(line, start + 24, 4, false, ref module, digits.Slice(4, 4), out _)
			|| !IsGuard(line, start + 40, 3, module)
			|| !line.IsQuiet(start + 43, Quiet * module))
		{
			return false;
		}

		string text = digits.ToString();
		reading = new Reading(BarcodeFormat.Ean8, text, start + 43, true);
		return Gs1Data.CheckDigit(text.Substring(0, 7)) == text[7];
	}

	private static bool DecodeUpcE(Line line, int start, out Reading reading)
	{
		reading = default;
		Span<char> digits = stackalloc char[6];
		if (!TryStart(line, start, 33, out float module)
			|| !TryReadDigits(line, start + 3, 6, true, ref module, digits, out int sets)
			|| !IsGuard(line, start + 27, 6, module)
			|| !line.IsQuiet(start + 33, Quiet * module))
		{
			return false;
		}

		for (char system = '0'; system <= '1'; system++)
		{
			string number = system + digits.ToString();
			char check = Gs1Data.CheckDigit(LinearEncoder.ExpandUpcE(number));
			if (LinearEncoder.GetUpcEParity(system, check) == sets)
			{
				reading = new Reading(BarcodeFormat.UpcE, number + check, start + 33, true);
				return true;
			}
		}

		return false;
	}

	private static bool DecodeCode39(Line line, int start, out Reading reading)
	{
		reading = default;
		if (start + 29 >= line.Count || !TryReadWide(line.Widths.Slice(start, 9), out int pattern, out float narrow) || pattern != 0x094 || !line.IsQuiet(start - 1, Quiet * narrow))
		{
			return false;
		}

		StringBuilder text = new();
		int position = start + 9;
		float size = Sum(line.Widths.Slice(start, 9));
		while (true)
		{
			// A space of any width up to a few modules, and nine elements.
			if (position + 10 >= line.Count || line.Widths[position] > 5.3F * narrow)
			{
				return false;
			}

			ReadOnlySpan<float> widths = line.Widths.Slice(position + 1, 9);
			float next = Sum(widths);
			if (next > 1.3F * size || next < 0.77F * size || !TryReadWide(widths, out pattern, out narrow))
			{
				return false;
			}

			size = next;
			int value = Array.IndexOf(LinearEncoder.Code39Patterns, (short)pattern);
			if (value < 0)
			{
				return false;
			}

			position += 10;
			if (LinearEncoder.Code39Characters[value] == '*')
			{
				break;
			}

			text.Append(LinearEncoder.Code39Characters[value]);
		}

		reading = new Reading(BarcodeFormat.Code39, text.ToString(), position, true);
		return text.Length >= 2 && line.IsQuiet(position, Quiet * narrow);
	}

	/// <summary>Finds the three wide ones of nine elements.</summary>
	private static bool TryReadWide(ReadOnlySpan<float> widths, out int pattern, out float narrow)
	{
		pattern = 0;
		narrow = 0;
		float least = float.MaxValue;
		for (int i = 0; i < 3; i++)
		{
			int widest = -1;
			for (int j = 0; j < 9; j++)
			{
				if ((pattern & (0x100 >> j)) == 0 && (widest < 0 || widths[j] > widths[widest]))
				{
					widest = j;
				}
			}

			pattern |= 0x100 >> widest;
			least = Math.Min(least, widths[widest]);
		}

		float most = 0;
		for (int j = 0; j < 9; j++)
		{
			if ((pattern & (0x100 >> j)) == 0)
			{
				narrow += widths[j] / 6;
				most = Math.Max(most, widths[j]);
			}
		}

		return least > 1.25F * most && least > 1.5F * narrow && Sum(widths) < 17 * narrow;
	}

	private bool DecodeInterleaved(Line line, int start, out Reading reading)
	{
		// Shorter numbers would be found in many pictures without any code.
		const int LeastDigits = 4;

		// A pair of digits is 14 to 18 narrow elements wide.
		const float QuietOfPair = 0.28F;
		reading = default;
		if (start + 4 + 20 + 3 >= line.Count)
		{
			return false;
		}

		float narrow = Sum(line.Widths.Slice(start, 4)) / 4;
		if (!line.IsWide(start - 1, Quiet * narrow) || !IsGuard(line, start, 4, narrow))
		{
			return false;
		}

		StringBuilder text = new();
		int position = start + 4;
		float size = 0;
		while (true)
		{
			if (position + 3 >= line.Count)
			{
				return false;
			}

			if (line.IsWide(position + 3, Math.Max(Quiet * narrow, QuietOfPair * size)))
			{
				break;
			}

			if (position + 10 >= line.Count)
			{
				return false;
			}

			ReadOnlySpan<float> widths = line.Widths.Slice(position, 10);
			float next = Sum(widths);
			if (next < 12 * narrow || next > 21 * narrow || !line.IsWide(start - 1, QuietOfPair * next) || (size > 0 && (next > 1.3F * size || next < 0.77F * size))
				|| !TryReadDigit(widths, 0, out char first) || !TryReadDigit(widths, 1, out char second))
			{
				return false;
			}

			// Seen from the side, the elements become wider or narrower along the code.
			narrow *= size > 0 ? next / size : 1;
			size = next;
			text.Append(first).Append(second);
			position += 10;
		}

		if (text.Length < LeastDigits || line.Widths[position] < 1.5F * narrow || line.Widths[position] > 4 * narrow || !IsGuard(line, position + 1, 2, narrow))
		{
			return false;
		}

		string number = text.ToString();
		bool carton = number.Length == 14 && this.formats.Contains(BarcodeFormat.Itf14) && Gs1Data.CheckDigit(number.Substring(0, 13)) == number[13];
		if (!carton && !this.formats.Contains(BarcodeFormat.Interleaved2of5))
		{
			return false;
		}

		reading = new Reading(carton ? BarcodeFormat.Itf14 : BarcodeFormat.Interleaved2of5, number, position + 3, true);
		return true;

		// The two wide ones of the five bars, or of the five spaces, of a pair of digits.
		static bool TryReadDigit(ReadOnlySpan<float> widths, int offset, out char digit)
		{
			digit = '0';
			int a = -1, b = -1;
			for (int i = 0; i < 5; i++)
			{
				float width = widths[(i * 2) + offset];
				if (a < 0 || width > widths[(a * 2) + offset])
				{
					b = a;
					a = i;
				}
				else if (b < 0 || width > widths[(b * 2) + offset])
				{
					b = i;
				}
			}

			float most = 0;
			for (int i = 0; i < 5; i++)
			{
				most = i != a && i != b ? Math.Max(most, widths[(i * 2) + offset]) : most;
			}

			int value = Array.IndexOf(LinearEncoder.InterleavedPatterns, (byte)((0x10 >> a) | (0x10 >> b)));
			digit = (char)('0' + value);
			return value >= 0 && widths[(b * 2) + offset] > 1.3F * most;
		}
	}

	private static bool DecodeCodabar(Line line, int start, out Reading reading)
	{
		reading = default;
		StringBuilder text = new();
		int position = start;
		float size = 0;
		while (true)
		{
			if (position + 7 >= line.Count)
			{
				return false;
			}

			ReadOnlySpan<float> widths = line.Widths.Slice(position, 7);

			// Every character has wide and narrow bars. They tell which spaces are wide.
			float least = float.MaxValue, most = 0;
			for (int i = 0; i < 7; i += 2)
			{
				least = Math.Min(least, widths[i]);
				most = Math.Max(most, widths[i]);
			}

			float limit = (least + most) / 2;
			if (most < 1.6F * least || most > 4.5F * least)
			{
				return false;
			}

			if (size == 0 && !line.IsQuiet(start - 1, Quiet * least))
			{
				return false;
			}

			int pattern = 0;
			float narrow = 0, wide = float.MaxValue;
			for (int i = 0; i < 7; i++)
			{
				pattern = (pattern << 1) | (widths[i] > limit ? 1 : 0);
				narrow = widths[i] > limit ? narrow : Math.Max(narrow, widths[i]);
				wide = widths[i] > limit ? Math.Min(wide, widths[i]) : wide;
			}

			int value = Array.IndexOf(LinearEncoder.CodabarPatterns, (byte)pattern);
			float next = Sum(widths);
			if (value < 0 || wide < 1.25F * narrow || (size > 0 && (next > 1.5F * size || next < 0.67F * size)) || (text.Length == 0) != (value >= 16 && text.Length == 0))
			{
				return false;
			}

			size = next;
			text.Append(LinearEncoder.CodabarCharacters[value]);
			position += 7;
			if (value >= 16 && text.Length > 1)
			{
				reading = new Reading(BarcodeFormat.Codabar, text.ToString(), position, true);
				return text.Length >= 5 && line.IsQuiet(position, Quiet * least);
			}

			if (line.Widths[position] > 5.3F * least)
			{
				return false;
			}

			position++;
		}
	}

	/// <summary>What one line reads.</summary>
	private readonly struct Reading
	{
		public readonly BarcodeFormat Format;
		public readonly string Text;
		public readonly int End;
		public readonly bool Weak;
		public readonly byte[]? Data;

		public Reading(BarcodeFormat format, string text, int end, bool weak, byte[]? data = null)
		{
			this.Format = format;
			this.Text = text;
			this.End = end;
			this.Weak = weak;
			this.Data = data;
		}
	}

	/// <summary>The bars and spaces along a line. Those at even indexes are light, and the line starts and ends with a light one.</summary>
	private sealed class Line
	{
		private float[] widths = new float[256];
		private float[] starts = new float[256];
		private float[] values = Array.Empty<float>();
		private Vector2 from;
		private Vector2 direction;
		private float length;
		private bool startsAtEdge;
		private bool endsAtEdge;

		public int Count { get; private set; }

		public ReadOnlySpan<float> Widths => this.widths.AsSpan(0, this.Count);

		/// <summary>Measures the line between two points, as far as it is in the picture. Returns whether there are enough bars for a code.</summary>
		public bool Measure(LevelImage image, Vector2 first, Vector2 last)
		{
			this.Count = 0;
			if (!this.Clip(ref first, ref last, image.Width, image.Height))
			{
				return false;
			}

			this.from = first;
			this.direction = last - first;
			this.length = this.direction.Length();
			if (this.length < 20)
			{
				return false;
			}

			this.direction /= this.length;
			bool dark = false;
			float previous = 255, start = 0;
			int steps = (int)this.length;
			if (this.values.Length < steps + 1)
			{
				this.values = new float[2 * (steps + 1)];
			}

			// The pixels of a row need no interpolation.
			Span<float> samples = this.values.AsSpan(0, steps + 1);
			bool row = this.direction.Y == 0 && this.direction.X == 1;
			float offset = row ? (int)first.X + 0.5F - first.X : 0;
			if (row)
			{
				ReadOnlySpan<byte> pixels = image.Row(Math.Min(image.Height - 1, (int)first.Y)).Slice(Math.Min(image.Width - 1, (int)first.X));
				samples = samples.Slice(0, Math.Min(samples.Length, pixels.Length));
				for (int i = 0; i < samples.Length; i++)
				{
					samples[i] = pixels[i];
				}
			}
			else
			{
				image.Sample(first, this.direction, samples);
			}

			for (int i = 0; i < samples.Length; i++)
			{
				float value = samples[i];
				if (value < 127.5F != dark)
				{
					float edge = i == 0 ? 0 : i + offset - ((value - 127.5F) / (value - previous));
					this.Add(start, edge);
					start = edge;
					dark = !dark;
				}

				previous = value;
			}

			this.Add(start, this.length);
			if (dark)
			{
				this.Add(this.length, this.length);
			}

			return this.Count >= 21;
		}

		/// <summary>Turns the line around.</summary>
		public void Reverse()
		{
			Array.Reverse(this.widths, 0, this.Count);
			Array.Reverse(this.starts, 0, this.Count);
			for (int i = 0; i < this.Count; i++)
			{
				this.starts[i] = this.length - this.starts[i] - this.widths[i];
			}

			this.from += this.direction * this.length;
			this.direction = -this.direction;
			(this.startsAtEdge, this.endsAtEdge) = (this.endsAtEdge, this.startsAtEdge);
		}

		/// <summary>Returns where a bar or space starts.</summary>
		public Vector2 Place(int index) => this.from + (this.direction * this.starts[index]);

		/// <summary>Returns whether a space is wide enough, or reaches the edge of the picture.</summary>
		public bool IsQuiet(int index, float width) => this.widths[index] >= width || (index == 0 && this.startsAtEdge) || (index == this.Count - 1 && this.endsAtEdge);

		/// <summary>Returns whether a space is wide enough in the picture.</summary>
		public bool IsWide(int index, float width) => this.widths[index] >= width;

		private void Add(float start, float end)
		{
			if (this.Count == this.widths.Length)
			{
				Array.Resize(ref this.widths, 2 * this.Count);
				Array.Resize(ref this.starts, 2 * this.Count);
			}

			this.starts[this.Count] = start;
			this.widths[this.Count++] = end - start;
		}

		/// <summary>Cuts a line at the edges of a picture (Liang and Barsky).</summary>
		private bool Clip(ref Vector2 first, ref Vector2 last, float width, float height)
		{
			Vector2 d = last - first;
			float enter = 0, leave = 1;
			ReadOnlySpan<float> p = stackalloc float[] { -d.X, d.X, -d.Y, d.Y };
			ReadOnlySpan<float> q = stackalloc float[] { first.X, width - first.X, first.Y, height - first.Y };
			for (int i = 0; i < 4; i++)
			{
				if (p[i] == 0)
				{
					if (q[i] < 0)
					{
						return false;
					}
				}
				else if (p[i] < 0)
				{
					enter = Math.Max(enter, q[i] / p[i]);
				}
				else
				{
					leave = Math.Min(leave, q[i] / p[i]);
				}
			}

			if (!(enter < leave))
			{
				return false;
			}

			this.startsAtEdge = enter > 0 || first.X <= 0 || first.Y <= 0 || first.X >= width || first.Y >= height;
			this.endsAtEdge = leave < 1 || last.X <= 0 || last.Y <= 0 || last.X >= width || last.Y >= height;
			last = first + (d * leave);
			first += d * enter;
			return true;
		}
	}
}
