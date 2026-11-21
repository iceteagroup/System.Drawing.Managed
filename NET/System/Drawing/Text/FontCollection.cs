// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Text
{
	/// <summary>
	/// When inherited, enumerates the FontFamily objects in a collection of fonts.
	/// </summary>
	public abstract class FontCollection : IDisposable
	{
		private readonly object syncLock = new();
		private FontFamily[]? families;
		private int familiesVersion = -1;

		/// <summary>
		/// Initializes a new instance of the <see cref="FontCollection"/> class.
		/// </summary>
		protected FontCollection()
			: this(new PrivateFontStore())
		{
		}

		internal FontCollection(FontCollectionIndex index)
			=> this.Index = index;

		/// <summary>
		/// Finalizes an instance of the <see cref="FontCollection"/> class.
		/// </summary>
		~FontCollection() => this.Dispose(false);

		/// <summary>
		/// Gets the faces of this collection.
		/// </summary>
		internal FontCollectionIndex Index { get; }

		/// <summary>
		/// Gets the array of <see cref="FontFamily"/> objects associated with this <see cref="FontCollection"/>.
		/// </summary>
		public FontFamily[] Families
		{
			get
			{
				lock (this.syncLock)
				{
					// The index version also changes when fonts are registered application-wide (FontRegistry).
					int version = this.Index.Version;
					if (this.families is null || this.familiesVersion != version)
					{
						IReadOnlyList<string> names = this.Index.FamilyNames;
						FontFamily[] result = new FontFamily[names.Count];
						for (int i = 0; i < result.Length; i++)
						{
							result[i] = new FontFamily(names[i], this.Index);
						}

						this.families = result;
						this.familiesVersion = version;
					}

					// GDI+ returns a new array on each call.
					return (FontFamily[])this.families.Clone();
				}
			}
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			this.Dispose(true);
			GC.SuppressFinalize(this);
		}

		/// <summary>
		/// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
		/// </summary>
		/// <param name="disposing">Whether we are disposing of managed resources.</param>
		protected virtual void Dispose(bool disposing)
		{
		}

		/// <summary>
		/// Adds the faces of a font file (PrivateFontCollection.AddFontFile).
		/// </summary>
		/// <param name="path">The path of the font file.</param>
		/// <exception cref="FileNotFoundException">The file does not exist or is not a supported font.</exception>
		internal void Add(string path)
		{
			Arguments.ThrowIfNull(path);
			if (this.Index is not PrivateFontStore store)
			{
				throw new InvalidOperationException();
			}

			try
			{
				store.AddFontFile(path);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or (IOException and not FileNotFoundException))
			{
				// GDI+ reports a missing file and an unsupported font alike.
				throw new FileNotFoundException("The font file was not found or is not a supported font.", path, ex);
			}
		}

		/// <summary>
		/// Adds the faces of font data in memory (PrivateFontCollection.AddMemoryFont).
		/// </summary>
		/// <param name="ptr">The address of the font data.</param>
		/// <param name="length">The length of the font data.</param>
		internal unsafe void Add(IntPtr ptr, int length)
		{
			if (ptr == IntPtr.Zero || length <= 0)
			{
				throw new ArgumentException("Parameter is not valid.");
			}

			if (this.Index is not PrivateFontStore store)
			{
				throw new InvalidOperationException();
			}

			try
			{
				store.AddMemoryFont(new ReadOnlySpan<byte>((byte*)ptr, length));
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
			{
				// GDI+ parity: unverified (the exception GDI+ throws for unsupported font data in memory)
				throw new FileNotFoundException("The font data is not a supported font.", ex);
			}
		}
	}
}
