// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The fonts of one <c>PrivateFontCollection</c>: files and memory fonts added by the application.
/// </summary>
internal sealed class PrivateFontStore : FontCollectionIndex
{
	/// <summary>Adds the faces of a font file (sfnt, collection, WOFF or WOFF2).</summary>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public IReadOnlyList<FontFaceInfo> AddFontFile(string path)
	{
		Arguments.ThrowIfNull(path);
		string full = Path.GetFullPath(path);
		if (!File.Exists(full))
		{
			throw new FileNotFoundException("The font file was not found.", path);
		}

		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadFile(full, map: false);
		this.Add(faces);
		return faces;
	}

	/// <summary>Adds the faces of font data in memory (copied).</summary>
	/// <exception cref="InvalidDataException">The data is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public IReadOnlyList<FontFaceInfo> AddMemoryFont(ReadOnlySpan<byte> data)
	{
		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadMemory(data);
		this.Add(faces);
		return faces;
	}
}
