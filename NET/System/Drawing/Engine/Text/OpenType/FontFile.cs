// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A loaded font file: a single sfnt, a collection, or a WOFF/WOFF2 file decoded to one of those. Faces are parsed on
/// demand and cached.
/// </summary>
internal sealed class FontFile
{
	private readonly int[] faceOffsets;
	private readonly OpenTypeFace?[] faces;

	// The named instances of variable faces (see GetFace(int, float[])), by face index and design coordinates.
	private readonly ConcurrentDictionary<string, OpenTypeFace> instances = new(StringComparer.Ordinal);

	private FontFile(FontData data, FontContainer container, int[] faceOffsets)
	{
		this.Data = data;
		this.Container = container;
		this.faceOffsets = faceOffsets;
		this.faces = new OpenTypeFace?[faceOffsets.Length];
	}

	/// <summary>Gets the sfnt or collection bytes (decoded for WOFF/WOFF2; a read-only mapping of the file when mapped).</summary>
	public FontData Data { get; }

	/// <summary>Gets the container the data came from.</summary>
	public FontContainer Container { get; }

	/// <summary>Gets the number of faces.</summary>
	public int FaceCount => this.faceOffsets.Length;

	/// <summary>Returns whether <paramref name="header"/> starts like a supported font file.</summary>
	public static bool HasFontSignature(ReadOnlySpan<byte> header)
	{
		if (header.Length < 4)
		{
			return false;
		}

		uint tag = BigEndian.U32(header, 0);
		return tag is SfntDirectory.TrueTypeVersion or SfntDirectory.CffVersion or SfntDirectory.AppleTrueVersion
			or SfntDirectory.CollectionTag or WoffDecoder.Signature or Woff2Decoder.Signature;
	}

	/// <summary>Loads a font file from disk into memory.</summary>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static FontFile Load(string path) => Load(path, map: false);

	/// <summary>
	/// Loads a font file from disk: with <paramref name="map"/>, an sfnt or collection file is mapped read-only
	/// (<see cref="FontData"/>: shared, clean pages instead of a private copy), else (and for WOFF/WOFF2, which are
	/// decompressed, and files that cannot be mapped) it is read into memory.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="map">Whether to map the file.</param>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static FontFile Load(string path, bool map)
	{
		Arguments.ThrowIfNull(path);
		using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
		if (stream.Length > FontLimits.MaxFontFileSize)
		{
			throw new InvalidDataException("The font file is too large.");
		}

		if (map && stream.Length >= 12)
		{
			Span<byte> header = stackalloc byte[4];
			stream.ReadExactly(header);
			uint tag = BigEndian.U32(header, 0);
			if (tag is not WoffDecoder.Signature and not Woff2Decoder.Signature && FontData.TryMap(path, stream.Length) is { } mapped)
			{
				return Create(mapped, FontContainer.Sfnt);
			}

			stream.Position = 0;
		}

		var data = new byte[stream.Length];
		stream.ReadExactly(data);
		return Load(data);
	}

	/// <summary>
	/// Loads a font from memory. The array is used as is (not copied) for sfnt and collection data, so callers must
	/// not modify it afterwards.
	/// </summary>
	/// <exception cref="InvalidDataException">The data is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static FontFile Load(byte[] data)
	{
		Arguments.ThrowIfNull(data);
		if (data.Length > FontLimits.MaxFontFileSize)
		{
			throw new InvalidDataException("The font data is too large.");
		}

		uint tag = BigEndian.U32(data, 0);
		FontContainer container = FontContainer.Sfnt;
		if (tag == WoffDecoder.Signature)
		{
			data = WoffDecoder.Decode(data);
			container = FontContainer.Woff;
		}
		else if (tag == Woff2Decoder.Signature)
		{
			data = Woff2Decoder.Decode(data);
			container = FontContainer.Woff2;
		}

		return Create(FontData.FromArray(data), container);
	}

	/// <summary>Loads sfnt or collection data that is already in memory (not copied, not decompressed).</summary>
	/// <exception cref="InvalidDataException">The data is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static FontFile Load(FontData data)
	{
		Arguments.ThrowIfNull(data);
		if (data.Length < 12 || data.Length > FontLimits.MaxFontFileSize)
		{
			throw new InvalidDataException("Not a font file.");
		}

		return Create(data, FontContainer.Sfnt);
	}

	private static FontFile Create(FontData data, FontContainer container)
	{
		ReadOnlySpan<byte> bytes = data.Span;
		uint version = BigEndian.U32(bytes, 0);
		if (version == SfntDirectory.Type1Version)
		{
			throw new NotSupportedException("Type 1 fonts in an sfnt wrapper are not supported.");
		}

		if (version is not SfntDirectory.TrueTypeVersion and not SfntDirectory.CffVersion and not SfntDirectory.AppleTrueVersion and not SfntDirectory.CollectionTag)
		{
			throw new InvalidDataException("Not a font file.");
		}

		int[] offsets = ReadFaceOffsets(bytes, out bool isCollection);
		if (isCollection && container == FontContainer.Sfnt)
		{
			container = FontContainer.Collection;
		}

		return new FontFile(data, container, offsets);
	}

	/// <summary>Returns the offsets of the table directories of every face.</summary>
	internal static int[] ReadFaceOffsets(ReadOnlySpan<byte> data, out bool isCollection)
	{
		uint tag = BigEndian.U32(data, 0);
		isCollection = tag == SfntDirectory.CollectionTag;
		if (!isCollection)
		{
			return [0];
		}

		ushort major = BigEndian.U16(data, 4);
		if (major is not 1 and not 2)
		{
			throw new InvalidDataException("Unsupported font collection version.");
		}

		uint count = BigEndian.U32(data, 8);
		if (count == 0 || count > FontLimits.MaxCollectionFaces)
		{
			throw new InvalidDataException("Invalid number of fonts in the collection.");
		}

		var offsets = new int[count];
		for (int i = 0; i < offsets.Length; i++)
		{
			offsets[i] = BigEndian.Offset32(data, 12 + (4 * i));
			if (offsets[i] > data.Length - 12)
			{
				throw BigEndian.Truncated();
			}
		}

		return offsets;
	}

	/// <summary>
	/// Returns the instance at the design coordinates <paramref name="design"/> of face <paramref name="index"/> (a
	/// named instance of a variable font), parsed on first use, or the face itself for null.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a face index.</exception>
	/// <exception cref="InvalidDataException">The face is malformed.</exception>
	public OpenTypeFace GetFace(int index, float[]? design)
	{
		if (design is null)
		{
			return this.GetFace(index);
		}

		Arguments.ThrowIfNegative(index);
		Arguments.ThrowIfGreaterThanOrEqual(index, this.FaceCount);
		string key = index.ToString(Globalization.CultureInfo.InvariantCulture) + ":" + string.Join(",", design);
		return this.instances.GetOrAdd(key, _ => new OpenTypeFace(this.Data, this.faceOffsets[index], index, design));
	}

	/// <summary>Returns face <paramref name="index"/>, parsing it on first use.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a face index.</exception>
	/// <exception cref="InvalidDataException">The face is malformed.</exception>
	/// <exception cref="NotSupportedException">The face flavour is not supported.</exception>
	public OpenTypeFace GetFace(int index)
	{
		Arguments.ThrowIfNegative(index);
		Arguments.ThrowIfGreaterThanOrEqual(index, this.FaceCount);
		OpenTypeFace? face = Volatile.Read(ref this.faces[index]);
		if (face is null)
		{
			face = new OpenTypeFace(this.Data, this.faceOffsets[index], index);
			face = Interlocked.CompareExchange(ref this.faces[index], face, null) ?? face;
		}

		return face;
	}
}
