// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Text;

namespace System.Drawing.Barcodes;

/// <summary>
/// Collects the bytes of a code, and turns them into text with the character sets that the code names (ECI, the AIM list of
/// assignments).
/// </summary>
internal sealed class CodeText
{
	private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

	private readonly List<byte> data = new();
	private readonly StringBuilder text = new();
	private readonly bool guess;
	private Encoding? encoding;
	private int start;

	/// <summary>Initializes a new instance of the <see cref="CodeText"/> class.</summary>
	/// <param name="guess">
	/// Whether bytes without a named character set that are valid UTF-8 are read as that. Otherwise they are Latin-1.
	/// </param>
	public CodeText(bool guess) => this.guess = guess;

	/// <summary>Adds a byte.</summary>
	/// <param name="value">The byte.</param>
	public void Add(byte value) => this.data.Add(value);

	/// <summary>Adds the two bytes of a character of Shift JIS.</summary>
	/// <param name="value">The character.</param>
	public void AddKanji(int value)
	{
		Encoding? named = this.encoding;
		this.Flush();
		this.encoding = GetEncoding(932);
		this.data.Add((byte)(value >> 8));
		this.data.Add((byte)value);
		this.Flush();
		this.encoding = named;
	}

	/// <summary>Sets the character set of the bytes that follow.</summary>
	/// <param name="assignment">The number of the ECI.</param>
	public void SetCharacterSet(int assignment)
	{
		this.Flush();
		this.encoding = assignment switch
		{
			1 or 3 => RuntimeCompat.Latin1,
			0 or 2 => GetEncoding(437),
			>= 4 and <= 18 and not 14 => GetEncoding(28590 + assignment - 2),
			20 => GetEncoding(932),
			21 => GetEncoding(1250),
			22 => GetEncoding(1251),
			23 => GetEncoding(1252),
			24 => GetEncoding(1256),
			25 => Encoding.BigEndianUnicode,
			26 => Encoding.UTF8,
			27 => Encoding.ASCII,
			28 => GetEncoding(950),
			29 => GetEncoding(54936),
			30 => GetEncoding(51949),
			_ => RuntimeCompat.Latin1,
		};
	}

	/// <summary>Returns the bytes.</summary>
	/// <returns>All of them.</returns>
	public byte[] GetBytes() => this.data.ToArray();

	/// <summary>Returns the text.</summary>
	/// <param name="gs1">Whether the data are GS1 element strings, which get their parentheses.</param>
	/// <returns>The text.</returns>
	public string GetText(bool gs1)
	{
		this.Flush();
		string all = this.text.ToString();
		return gs1 ? Gs1Data.Format(all) : all;
	}

	private static Encoding GetEncoding(int codePage)
	{
		try
		{
			return CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
		}
		catch (Exception e) when (e is ArgumentException or NotSupportedException)
		{
			return RuntimeCompat.Latin1;
		}
	}

	private void Flush()
	{
		if (this.start == this.data.Count)
		{
			return;
		}

		byte[] part = this.data.GetRange(this.start, this.data.Count - this.start).ToArray();
		this.start = this.data.Count;
		if (this.encoding is null && this.guess)
		{
			try
			{
				this.text.Append(StrictUtf8.GetString(part));
				return;
			}
			catch (DecoderFallbackException)
			{
				// It is not UTF-8.
			}
		}

		this.text.Append((this.encoding ?? RuntimeCompat.Latin1).GetString(part));
	}
}
