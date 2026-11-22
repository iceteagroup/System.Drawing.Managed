// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// Encapsulates a collection of <see cref='Font'/> objects.
/// Provides a collection of font families built from font files that are provided by the client application.
/// </summary>
public sealed class PrivateFontCollection : FontCollection
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PrivateFontCollection"/> class.
	/// </summary>
	public PrivateFontCollection()
	{
	}

	/// <summary>
	/// Adds a font from the specified file to this <see cref="PrivateFontCollection" />.
	/// </summary>
	/// <exception cref="FileNotFoundException">The specified font is not supported or the font file cannot be found.</exception>
	/// <param name="filename">A <see cref="string" /> that contains the file name of the font to add.</param>
	public void AddFontFile(string filename)
		=> this.Add(filename);

	/// <summary>
	/// Adds a font contained in system memory to this <see cref="PrivateFontCollection" />.
	/// </summary>
	/// <param name="memory">The memory address of the font to add.</param>
	/// <param name="length">The memory length of the font to add.</param>
	public void AddMemoryFont(IntPtr memory, int length)
		=> this.Add(memory, length);

	/// <inheritdoc/>
	protected override void Dispose(bool disposing) => base.Dispose(disposing);
}
