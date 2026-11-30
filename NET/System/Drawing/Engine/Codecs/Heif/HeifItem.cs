// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>An item of a HEIF file: its type, location, properties and references.</summary>
internal sealed class HeifItem
{
	/// <summary>Initializes a new instance of the <see cref="HeifItem"/> class.</summary>
	/// <param name="id">The item id.</param>
	/// <param name="type">The item type (<c>av01</c>, <c>hvc1</c>, <c>grid</c>, <c>Exif</c>, ...).</param>
	/// <param name="hidden">Whether the item is hidden (not meant to be shown on its own).</param>
	public HeifItem(uint id, string type, bool hidden)
	{
		this.Id = id;
		this.Type = type;
		this.Hidden = hidden;
	}

	/// <summary>Gets the item id.</summary>
	public uint Id { get; }

	/// <summary>Gets the item type.</summary>
	public string Type { get; }

	/// <summary>Gets a value indicating whether the item is hidden.</summary>
	public bool Hidden { get; }

	/// <summary>Gets or sets the construction method of the data (0: in the file, 1: in the <c>idat</c> box).</summary>
	public int ConstructionMethod { get; set; }

	/// <summary>Gets the extents of the data: offset and length.</summary>
	public List<(long Offset, long Length)> Extents { get; } = new();

	/// <summary>Gets the references to other items, by type (<c>dimg</c>, <c>auxl</c>, <c>cdsc</c>, <c>thmb</c>).</summary>
	public Dictionary<string, List<uint>> References { get; } = new();

	/// <summary>Gets the size of the image (<c>ispe</c>), or zero.</summary>
	public Size Size { get; private set; }

	/// <summary>Gets the bits per channel (<c>pixi</c>), or null.</summary>
	public byte[]? BitsPerChannel { get; private set; }

	/// <summary>Gets the CICP color description (<c>colr</c> of type <c>nclx</c>), or null.</summary>
	public HeifColor? Color { get; private set; }

	/// <summary>Gets the ICC profile (<c>colr</c> of type <c>prof</c> or <c>rICC</c>), or null.</summary>
	public byte[]? IccProfile { get; private set; }

	/// <summary>Gets the rotation (<c>irot</c>): the number of 90° anticlockwise turns, 0 to 3.</summary>
	public int Rotation { get; private set; }

	/// <summary>Gets the mirroring (<c>imir</c> mode): -1 for none, 0 top to bottom, 1 left to right.</summary>
	public int Mirror { get; private set; } = -1;

	/// <summary>Gets the clean aperture (<c>clap</c>), or null.</summary>
	public HeifCleanAperture? CleanAperture { get; private set; }

	/// <summary>Gets the type of an auxiliary image (<c>auxC</c>), or null.</summary>
	public string? AuxiliaryType { get; private set; }

	/// <summary>Gets the codec configuration record (<c>av1C</c> or <c>hvcC</c>), or null.</summary>
	public ReadOnlyMemory<byte>? CodecConfiguration { get; private set; }

	/// <summary>Gets the essential properties this reader does not know: an item with one cannot be shown.</summary>
	public List<string> UnknownEssential { get; } = new();

	/// <summary>Records a property associated with the item.</summary>
	/// <param name="type">The property box type.</param>
	/// <param name="data">The property box body.</param>
	/// <param name="essential">Whether the property is essential.</param>
	public void AddProperty(string type, ReadOnlyMemory<byte> data, bool essential)
	{
		var r = new HeifFile.Reader(data.Span);
		switch (type)
		{
			case "ispe":
				r.Version();
				uint width = r.U32(), height = r.U32();
				if (width > int.MaxValue || height > int.MaxValue)
				{
					throw new InvalidDataException("The HEIF image size is not valid.");
				}

				this.Size = new Size((int)width, (int)height);
				break;
			case "pixi":
				r.Version();
				int channels = r.U8();
				this.BitsPerChannel = r.Bytes(channels).ToArray();
				break;
			case "colr":
				string colourType = Encoding.ASCII.GetString(r.Bytes(4));
				if (colourType == "nclx")
				{
					this.Color = new HeifColor(r.U16(), r.U16(), r.U16(), (r.U8() & 0x80) != 0);
				}
				else if (colourType is "prof" or "rICC")
				{
					this.IccProfile = data.Span.Slice(4).ToArray();
				}

				break;
			case "irot":
				this.Rotation = r.U8() & 3;
				break;
			case "imir":
				this.Mirror = r.U8() & 1;
				break;
			case "clap":
				this.CleanAperture = new HeifCleanAperture(
					r.U32(), r.U32(), r.U32(), r.U32(), (int)r.U32(), r.U32(), (int)r.U32(), r.U32());
				break;
			case "auxC":
				r.Version();
				ReadOnlySpan<byte> urn = r.Bytes(data.Length - 4);
				int end = urn.IndexOf((byte)0);
				this.AuxiliaryType = Encoding.ASCII.GetString(end < 0 ? urn : urn.Slice(0, end));
				break;
			case "av1C":
			case "hvcC":
				this.CodecConfiguration = data;
				break;
			case "pasp":
			case "lsel":
			case "a1op":
			case "a1lx":
			case "rloc":
				// Pixel aspect ratio, layer selection and operating points of single-layer images, relative location:
				// nothing to do for a still image shown on its own.
				break;
			default:
				if (essential)
				{
					this.UnknownEssential.Add(type);
				}

				break;
		}
	}
}
