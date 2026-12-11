// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A font file shared by the faces it holds, loaded on first use and kept loaded.
/// </summary>
internal sealed class FontFileHandle
{
	private readonly byte[]? memory;
	private readonly FontData? data;
	private readonly bool map;
	private FontFile? loaded;

	/// <summary>Initializes a new instance of the <see cref="FontFileHandle"/> class.</summary>
	/// <remarks>Creates a handle for a file on disk.</remarks>
	/// <param name="path">The file.</param>
	/// <param name="map">
	/// Whether to map the file read-only when it is loaded (<see cref="FontData"/>: installed fonts) instead of reading it
	/// into memory (files an application registers or loads privately, which it may replace or delete).
	/// </param>
	public FontFileHandle(string path, bool map = true)
	{
		this.Path = path;
		this.map = map;
	}

	/// <summary>Initializes a new instance of the <see cref="FontFileHandle"/> class.</summary>
	/// <remarks>Creates a handle for font data in memory (the array is owned by the handle).</remarks>
	public FontFileHandle(byte[] memory)
	{
		this.memory = memory;
	}

	/// <summary>Initializes a new instance of the <see cref="FontFileHandle"/> class.</summary>
	/// <remarks>Creates a handle for sfnt or collection data that is already in memory (not copied).</remarks>
	public FontFileHandle(FontData data)
	{
		this.data = data;
	}

	/// <summary>Gets the path, or <see langword="null"/> for memory fonts.</summary>
	public string? Path { get; }

	/// <summary>
	/// Gets a value indicating whether the font data is in memory: loaded, or a memory font (whose load reads no file).
	/// </summary>
	public bool IsLoaded => this.memory is not null || this.data is not null || Volatile.Read(ref this.loaded) is not null;

	/// <summary>Loads the file.</summary>
	public FontFile Load()
	{
		FontFile? file = Volatile.Read(ref this.loaded);
		if (file is null)
		{
			file = this.memory is not null ? FontFile.Load(this.memory)
				: this.data is not null ? FontFile.Load(this.data)
				: FontFile.Load(this.Path!, this.map);
			file = Interlocked.CompareExchange(ref this.loaded, file, null) ?? file;
		}

		return file;
	}
}
