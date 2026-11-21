// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>The result of decoding an ICO or CUR file.</summary>
internal sealed class IcoDecodeResult
{
	/// <summary>Gets the image: one Format32bppArgb frame per directory entry, in directory order.</summary>
	public DecodedImage Image { get; init; } = null!;

	/// <summary>Gets the directory entries, in the order of <see cref="DecodedImage.Frames"/>.</summary>
	public IReadOnlyList<IcoEntry> Entries { get; init; } = Array.Empty<IcoEntry>();

	/// <summary>Gets a value indicating whether the file is a cursor (CUR).</summary>
	public bool IsCursor { get; init; }
}
