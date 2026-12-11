// Copyright (c) Ice Tea Group LLC.

#nullable disable

namespace System.Drawing.Pdf.Engine.Imaging
{
	/// <summary>
	/// The options of image decoding that the renderer uses (the extraction options of Wisej.AI.Pdf are not imported).
	/// </summary>
	internal sealed class PdfImageOptions
	{
		/// <summary>Gets or sets a value indicating whether the masks of images are applied.</summary>
		public bool ApplyMasks { get; set; } = true;
	}
}
