// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Markup;

/// <summary>What the layout asks about the direction of a text.</summary>
internal static class TextDirection
{
	/// <summary>Returns the direction of the first letter that has one.</summary>
	/// <param name="text">The text.</param>
	/// <returns>True for right to left, or null when no letter has a direction.</returns>
	public static bool? Find(string text)
	{
		int i = 0;
		while (i < text.Length)
		{
			int codePoint = UnicodeProperties.DecodeAt(text.AsSpan(), i, out int length);
			switch (UnicodeProperties.GetBidiClass(codePoint))
			{
				case BidiClass.L:
					return false;
				case BidiClass.R:
				case BidiClass.AL:
					return true;
			}

			i += length;
		}

		return null;
	}

	/// <summary>Returns whether a text can have parts that go right to left (all the letters that do are after U+0590).</summary>
	/// <param name="text">The text.</param>
	/// <returns>False when it has none.</returns>
	public static bool MayBeMixed(string text)
	{
		foreach (char c in text)
		{
			if (c is (>= '\u0590' and <= '\u08FF') or (>= '\u200F' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or (>= '\uD802' and <= '\uD83B') or (>= '\uFB1D' and <= '\uFEFC'))
			{
				return true;
			}
		}

		return false;
	}
}
