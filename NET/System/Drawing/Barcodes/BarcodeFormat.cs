// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// The kinds of codes that <see cref="Barcode.Create(string, BarcodeFormat, BarcodeOptions?)"/> makes.
/// </summary>
public enum BarcodeFormat
{
	/// <summary>QR Code (ISO/IEC 18004), for text and links: up to 7,089 digits, 4,296 capital letters or 2,953 bytes.</summary>
	QrCode,

	/// <summary>
	/// A QR Code with GS1 data: element strings such as <c>(01)09501101530003(17)280101(10)AB-123</c>.
	/// </summary>
	Gs1QrCode,

	/// <summary>Data Matrix (ISO/IEC 16022, ECC 200), for small labels and parts: up to 3,116 digits or 1,555 bytes.</summary>
	DataMatrix,

	/// <summary>GS1 DataMatrix, for medicines and medical devices: element strings, as for <see cref="Gs1QrCode"/>.</summary>
	Gs1DataMatrix,

	/// <summary>Code 128 (ISO/IEC 15417), for every ASCII character. It is the shortest linear code for most data.</summary>
	Code128,

	/// <summary>GS1-128, for logistics: element strings, as for <see cref="Gs1QrCode"/>, of up to 48 characters.</summary>
	Gs1Code128,

	/// <summary>Code 39 (ISO/IEC 16388), for digits, capital letters, spaces and <c>-.$/+%</c>.</summary>
	Code39,

	/// <summary>EAN-13 (ISO/IEC 15420), for products: 12 digits, or 13 with the check digit.</summary>
	Ean13,

	/// <summary>EAN-8 (ISO/IEC 15420), for small products: 7 digits, or 8 with the check digit.</summary>
	Ean8,

	/// <summary>UPC-A (ISO/IEC 15420), for products in North America: 11 digits, or 12 with the check digit.</summary>
	UpcA,

	/// <summary>
	/// UPC-E (ISO/IEC 15420), for small products in North America: 6 digits, 7 with the number system (0 or 1) in front, 8
	/// with the check digit too, or the 12 digits of a UPC-A number that has a short form.
	/// </summary>
	UpcE,

	/// <summary>Interleaved 2 of 5 (ISO/IEC 16390): an even number of digits.</summary>
	Interleaved2of5,

	/// <summary>ITF-14, for cartons: 13 digits, or 14 with the check digit, with bars above and below.</summary>
	Itf14,

	/// <summary>
	/// Codabar (NW-7), for libraries and blood banks: digits and <c>-$:/.+</c>. The start and stop characters (A to D) are
	/// A when the text has none.
	/// </summary>
	Codabar,
}
