// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A font file shared by the faces it holds, loaded on first use and kept loaded.
/// </summary>
internal sealed class FontFileHandle
{
	private readonly byte[]? memory;
	private FontFile? loaded;

	/// <summary>Initializes a new instance of the <see cref="FontFileHandle"/> class.</summary>
	/// <remarks>Creates a handle for a file on disk.</remarks>
	public FontFileHandle(string path)
	{
		this.Path = path;
	}

	/// <summary>Initializes a new instance of the <see cref="FontFileHandle"/> class.</summary>
	/// <remarks>Creates a handle for font data in memory (the array is owned by the handle).</remarks>
	public FontFileHandle(byte[] memory)
	{
		this.memory = memory;
	}

	/// <summary>Gets the path, or <see langword="null"/> for memory fonts.</summary>
	public string? Path { get; }

	/// <summary>Loads the file.</summary>
	public FontFile Load()
	{
		FontFile? file = Volatile.Read(ref this.loaded);
		if (file is null)
		{
			file = this.memory is not null ? FontFile.Load(this.memory) : FontFile.Load(this.Path!);
			file = Interlocked.CompareExchange(ref this.loaded, file, null) ?? file;
		}

		return file;
	}
}
