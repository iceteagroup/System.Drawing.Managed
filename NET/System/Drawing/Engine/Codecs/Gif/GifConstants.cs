// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>Constants of the GIF89a format (W3C/CompuServe GIF89a specification) and of the GDI+ GIF property items.</summary>
internal static class GifConstants
{
	/// <summary>GDI+ <c>PropertyTagFrameDelay</c>: LONG array, one delay per frame in 1/100 s.</summary>
	public const int PropertyFrameDelay = 0x5100;

	/// <summary>GDI+ <c>PropertyTagLoopCount</c>: one SHORT, the Netscape loop count (0 = forever).</summary>
	public const int PropertyLoopCount = 0x5101;

	/// <summary>GDI+ <c>PropertyTagGlobalPalette</c>: BYTE array of R, G, B triplets (the global colour table).</summary>
	public const int PropertyGlobalPalette = 0x5102;

	/// <summary>GDI+ <c>PropertyTagIndexBackground</c>: one BYTE, the background colour index.</summary>
	public const int PropertyIndexBackground = 0x5103;

	/// <summary>GDI+ <c>PropertyTagIndexTransparent</c>: one BYTE, the transparent colour index.</summary>
	public const int PropertyIndexTransparent = 0x5104;

	/// <summary>Property item type BYTE.</summary>
	public const short TypeByte = 1;

	/// <summary>Property item type SHORT.</summary>
	public const short TypeShort = 3;

	/// <summary>Property item type LONG.</summary>
	public const short TypeLong = 4;

	/// <summary>Extension Introducer (spec section 23).</summary>
	public const byte ExtensionIntroducer = 0x21;

	/// <summary>Image Separator (spec section 20).</summary>
	public const byte ImageSeparator = 0x2C;

	/// <summary>Trailer (spec section 27).</summary>
	public const byte Trailer = 0x3B;

	/// <summary>Graphic Control Label (spec section 23).</summary>
	public const byte GraphicControlLabel = 0xF9;

	/// <summary>Comment Label (spec section 24).</summary>
	public const byte CommentLabel = 0xFE;

	/// <summary>Plain Text Label (spec section 25).</summary>
	public const byte PlainTextLabel = 0x01;

	/// <summary>Application Extension Label (spec section 26).</summary>
	public const byte ApplicationLabel = 0xFF;

	/// <summary>The largest LZW code width (spec appendix F).</summary>
	public const int MaxCodeBits = 12;

	/// <summary>The number of LZW codes (2^12).</summary>
	public const int MaxCodes = 1 << MaxCodeBits;

	/// <summary>The GDI+ raw format GUID of GIF (<c>ImageFormat.Gif.Guid</c>).</summary>
	public static readonly Guid RawFormatGuid = new("b96b3cb0-0728-11d3-9d7b-0000f81ef32e");
}
