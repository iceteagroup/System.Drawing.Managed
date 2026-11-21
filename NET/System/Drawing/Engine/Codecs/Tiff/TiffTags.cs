// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>The TIFF 6.0 tag numbers the codec interprets (TIFF 6.0 sections 8, 10-23 and Technical Note 2).</summary>
internal static class TiffTags
{
	/// <summary>NewSubfileType (254).</summary>
	public const int NewSubfileType = 254;

	/// <summary>ImageWidth (256).</summary>
	public const int ImageWidth = 256;

	/// <summary>ImageLength (257).</summary>
	public const int ImageLength = 257;

	/// <summary>BitsPerSample (258).</summary>
	public const int BitsPerSample = 258;

	/// <summary>Compression (259).</summary>
	public const int Compression = 259;

	/// <summary>PhotometricInterpretation (262).</summary>
	public const int Photometric = 262;

	/// <summary>FillOrder (266).</summary>
	public const int FillOrder = 266;

	/// <summary>StripOffsets (273).</summary>
	public const int StripOffsets = 273;

	/// <summary>SamplesPerPixel (277).</summary>
	public const int SamplesPerPixel = 277;

	/// <summary>RowsPerStrip (278).</summary>
	public const int RowsPerStrip = 278;

	/// <summary>StripByteCounts (279).</summary>
	public const int StripByteCounts = 279;

	/// <summary>XResolution (282).</summary>
	public const int XResolution = 282;

	/// <summary>YResolution (283).</summary>
	public const int YResolution = 283;

	/// <summary>PlanarConfiguration (284).</summary>
	public const int PlanarConfiguration = 284;

	/// <summary>T4Options (292).</summary>
	public const int T4Options = 292;

	/// <summary>T6Options (293).</summary>
	public const int T6Options = 293;

	/// <summary>ResolutionUnit (296).</summary>
	public const int ResolutionUnit = 296;

	/// <summary>PageNumber (297).</summary>
	public const int PageNumber = 297;

	/// <summary>Predictor (317).</summary>
	public const int Predictor = 317;

	/// <summary>ColorMap (320).</summary>
	public const int ColorMap = 320;

	/// <summary>TileWidth (322).</summary>
	public const int TileWidth = 322;

	/// <summary>TileLength (323).</summary>
	public const int TileLength = 323;

	/// <summary>TileOffsets (324).</summary>
	public const int TileOffsets = 324;

	/// <summary>TileByteCounts (325).</summary>
	public const int TileByteCounts = 325;

	/// <summary>SubIFDs (330, TIFF Technical Note 1).</summary>
	public const int SubIfds = 330;

	/// <summary>InkSet (332).</summary>
	public const int InkSet = 332;

	/// <summary>ExtraSamples (338).</summary>
	public const int ExtraSamples = 338;

	/// <summary>SampleFormat (339).</summary>
	public const int SampleFormat = 339;

	/// <summary>JPEGTables (347, TIFF Technical Note 2).</summary>
	public const int JpegTables = 347;

	/// <summary>JPEGProc (512, old-style JPEG).</summary>
	public const int JpegProc = 512;

	/// <summary>YCbCrCoefficients (529).</summary>
	public const int YCbCrCoefficients = 529;

	/// <summary>YCbCrSubSampling (530).</summary>
	public const int YCbCrSubSampling = 530;

	/// <summary>YCbCrPositioning (531).</summary>
	public const int YCbCrPositioning = 531;

	/// <summary>ReferenceBlackWhite (532).</summary>
	public const int ReferenceBlackWhite = 532;

	/// <summary>The EXIF IFD pointer (34665).</summary>
	public const int ExifIfd = 0x8769;

	/// <summary>The GPS IFD pointer (34853).</summary>
	public const int GpsIfd = 0x8825;

	/// <summary>The Interoperability IFD pointer inside the EXIF IFD (40965).</summary>
	public const int InteropIfd = 0xA005;
}
