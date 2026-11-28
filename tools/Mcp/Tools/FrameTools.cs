// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Frames (animation frames, TIFF pages, icon images) and metadata of raster documents.
/// </summary>
[McpServerToolType]
public sealed class FrameTools : ToolBase
{
	private static readonly Dictionary<int, string> TagNames = new()
	{
		[0x010E] = "ImageDescription", [0x010F] = "Make", [0x0110] = "Model", [0x0112] = "Orientation",
		[0x011A] = "XResolution", [0x011B] = "YResolution", [0x0128] = "ResolutionUnit", [0x0131] = "Software",
		[0x0132] = "DateTime", [0x013B] = "Artist", [0x013C] = "HostComputer", [0x8298] = "Copyright",
		[0x8769] = "ExifIFD", [0x8825] = "GpsIFD", [0x829A] = "ExposureTime", [0x829D] = "FNumber",
		[0x8827] = "ISOSpeed", [0x9000] = "ExifVersion", [0x9003] = "DateTimeOriginal", [0x9004] = "DateTimeDigitized",
		[0x920A] = "FocalLength", [0x9286] = "UserComment", [0xA001] = "ColorSpace", [0xA002] = "PixelXDimension",
		[0xA003] = "PixelYDimension", [0x0000] = "GpsVersionID", [0x0001] = "GpsLatitudeRef", [0x0002] = "GpsLatitude",
		[0x0003] = "GpsLongitudeRef", [0x0004] = "GpsLongitude", [0x0005] = "GpsAltitudeRef", [0x0006] = "GpsAltitude",
		[0x5100] = "FrameDelay", [0x5101] = "LoopCount", [0x5090] = "LuminanceTable", [0x5091] = "ChrominanceTable",
		[0x0301] = "Gamma", [0x0302] = "ICCProfileDescriptor", [0x8773] = "ICCProfile", [0x0320] = "ImageTitle",
		[0x9C9B] = "XPTitle", [0x9C9C] = "XPComment", [0x9C9D] = "XPAuthor", [0x9C9E] = "XPKeywords", [0x9C9F] = "XPSubject",
	};

	private static readonly string[] TypeNames = { "?", "byte", "ascii", "short", "long", "rational", "?", "undefined", "?", "slong", "srational" };

	/// <summary>Initializes a new instance of the <see cref="FrameTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public FrameTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Lists the frames.</summary>
	[McpServerTool(Name = "list_frames", ReadOnly = true, Idempotent = true)]
	[Description("Lists the frames of a raster document (animation frames with their delays, TIFF pages, icon images) and the active one, which draw, edit and preview use.")]
	public CallToolResult ListFrames([Description("The document id.")] string doc) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "list_frames");
		return Ok(new
		{
			doc = raster.Id,
			active = raster.Active,
			loopCount = raster.LoopCount,
			frames = raster.Frames.Select((f, i) => new { index = i, width = f.Bitmap.Width, height = f.Bitmap.Height, pixelFormat = f.Bitmap.PixelFormat.ToString(), delayMs = f.DelayMs }).ToArray(),
		});
	});

	/// <summary>Selects a frame.</summary>
	[McpServerTool(Name = "select_frame")]
	[Description("Makes a frame the active one: draw, edits, pixels and preview work on it.")]
	public CallToolResult SelectFrame(
		[Description("The document id.")] string doc,
		[Description("The frame index.")] int index,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "select_frame");
		raster.Active = CheckFrame(raster, index);
		raster.ResetState();
		return Described(raster, preview);
	});

	/// <summary>Adds a frame.</summary>
	[McpServerTool(Name = "add_frame")]
	[Description("Adds a frame to a raster document: a copy of another document (rendered to the size) or a blank frame. Use it to build animations (save as gif/webp), multi-page TIFFs and multi-size icons.")]
	public CallToolResult AddFrame(
		[Description("The document id.")] string doc,
		[Description("The document to copy into the frame (default: a blank frame).")] string? source = null,
		[Description("Where to insert it (default: at the end).")] int? index = null,
		[Description("Width (default: the source's size, or the active frame's size for a blank frame).")] int? width = null,
		[Description("Height (default: as width).")] int? height = null,
		[Description("The animation delay in milliseconds (default 100).")] int delayMs = 100,
		[Description("A blank frame's color (default 'transparent').")] string? background = null,
		[Description("Make the new frame the active one (default true).")] bool select = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "add_frame");
		Document? src = source is null ? null : this.Store.Get(source);
		int w = width ?? src?.Width ?? raster.Width;
		int h = height ?? (width is not null && src is not null ? (int)Math.Round((double)width.Value * src.Height / src.Width) : src?.Height ?? raster.Height);
		this.Options.CheckSize(w, h);
		Bitmap bitmap;
		if (src is not null)
		{
			bitmap = src.Render(w, h);
		}
		else
		{
			bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
			bitmap.SetResolution(raster.Current.HorizontalResolution, raster.Current.VerticalResolution);
			if (background is not null)
			{
				using Graphics g = Graphics.FromImage(bitmap);
				g.Clear(Parse.Color(background));
			}
		}

		int at = index is int i ? Math.Clamp(i, 0, raster.Frames.Count) : raster.Frames.Count;
		raster.Frames.Insert(at, new RasterFrame(bitmap, delayMs));
		if (select)
		{
			raster.Active = at;
			raster.ResetState();
		}
		else if (at <= raster.Active)
		{
			raster.Active++;
		}

		return Described(raster, preview: false, new() { ["added"] = at });
	});

	/// <summary>Removes a frame.</summary>
	[McpServerTool(Name = "remove_frame", Destructive = true)]
	[Description("Removes a frame from a raster document (a document keeps at least one).")]
	public CallToolResult RemoveFrame(
		[Description("The document id.")] string doc,
		[Description("The frame index.")] int index) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "remove_frame");
		CheckFrame(raster, index);
		if (raster.Frames.Count == 1)
		{
			throw new ToolException("A document keeps at least one frame.");
		}

		if (index == 0)
		{
			// the metadata lives on the first frame.
			RasterDocument.CopyProperties(raster.Frames[0].Bitmap, raster.Frames[1].Bitmap);
		}

		raster.Frames[index].Bitmap.Dispose();
		raster.Frames.RemoveAt(index);
		if (raster.Active >= raster.Frames.Count || raster.Active > index)
		{
			raster.Active = Math.Max(0, raster.Active - 1);
		}

		return Described(raster, preview: false);
	});

	/// <summary>Sets the animation timing.</summary>
	[McpServerTool(Name = "set_animation")]
	[Description("Sets the delay of one or all frames and the loop count of an animation (saved by gif and webp).")]
	public CallToolResult SetAnimation(
		[Description("The document id.")] string doc,
		[Description("The delay in milliseconds (GIF stores 10 ms steps).")] int? delayMs = null,
		[Description("The frame to change (default: all frames).")] int? index = null,
		[Description("How many times the animation plays; 0 = forever.")] int? loopCount = null) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "set_animation");
		if (delayMs is int delay)
		{
			if (delay < 0)
			{
				throw new ToolException("'delayMs' must not be negative.");
			}

			foreach (RasterFrame f in index is int i ? new[] { raster.Frames[CheckFrame(raster, i)] } : raster.Frames.ToArray())
			{
				f.DelayMs = delay;
			}
		}

		if (loopCount is int loop)
		{
			raster.LoopCount = Math.Clamp(loop, 0, ushort.MaxValue);
		}

		return this.ListFrames(doc);
	});

	/// <summary>Reads the metadata.</summary>
	[McpServerTool(Name = "get_metadata", ReadOnly = true, Idempotent = true)]
	[Description("Lists the metadata (EXIF/TIFF property items) of a raster document: tag id, name, type and decoded value.")]
	public CallToolResult GetMetadata([Description("The document id.")] string doc) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "get_metadata");
		Image source = raster.Frames[0].Bitmap;
		var items = source.PropertyItems.Select(p => new
		{
			id = $"0x{p.Id:X4}",
			name = TagNames.TryGetValue(p.Id, out string? n) ? n : null,
			type = p.Type >= 0 && p.Type < TypeNames.Length ? TypeNames[p.Type] : p.Type.ToString(),
			length = p.Len,
			value = Decode(p),
		}).ToArray();
		return Ok(new { doc = raster.Id, count = items.Length, items });
	});

	private static object? Decode(PropertyItem p)
	{
		byte[] v = p.Value ?? Array.Empty<byte>();
		static T[] Read<T>(byte[] v, int size, Func<byte[], int, T> read) => Enumerable.Range(0, v.Length / size).Take(64).Select(i => read(v, i * size)).ToArray();
		switch (p.Type)
		{
			case 2:
				return Encoding.UTF8.GetString(v).TrimEnd('\0');
			case 3:
				return Read(v, 2, (b, o) => (int)BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o)));
			case 4:
				return Read(v, 4, (b, o) => (long)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o)));
			case 9:
				return Read(v, 4, (b, o) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o)));
			case 5:
				return Read(v, 8, (b, o) => $"{BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o))}/{BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 4))}");
			case 10:
				return Read(v, 8, (b, o) => $"{BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o))}/{BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o + 4))}");
			default:
				string hex = Convert.ToHexString(v, 0, Math.Min(v.Length, 64));
				if (p.Id is >= 0x9C9B and <= 0x9C9F)
				{
					return Encoding.Unicode.GetString(v).TrimEnd('\0');
				}

				return v.Length > 64 ? hex + "..." : hex;
		}
	}

	/// <summary>Writes a metadata item.</summary>
	[McpServerTool(Name = "set_metadata")]
	[Description("Sets a metadata (EXIF/TIFF) item of a raster document; JPEG, TIFF, PNG (text) and WebP keep it when saved. Example: id '0x010E' (ImageDescription) type 'ascii' value 'A cat'.")]
	public CallToolResult SetMetadata(
		[Description("The document id.")] string doc,
		[Description("The tag id: a number or hex ('0x0131'), or a known name (Make, Model, Software, Artist, Copyright, ImageDescription, DateTime, Orientation, ...).")] string id,
		[Description("The value: text for ascii; numbers separated by commas for byte/short/long/slong; 'num/den' pairs for rational/srational; hex for undefined.")] string value,
		[Description("byte, ascii (default), short, long, rational, undefined, slong, srational.")] string type = "ascii") => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "set_metadata");
		int tag = ParseTag(id);
		short t = (short)Array.IndexOf(TypeNames, type.Trim().ToLowerInvariant());
		if (t <= 0)
		{
			throw new ToolException("'type' must be byte, ascii, short, long, rational, undefined, slong or srational.");
		}

		string[] parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		byte[] bytes;
		switch (t)
		{
			case 2:
				bytes = Encoding.UTF8.GetBytes(value + "\0");
				break;
			case 1:
				bytes = parts.Select(byte.Parse).ToArray();
				break;
			case 3:
				bytes = parts.SelectMany(s => { byte[] b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, ushort.Parse(s)); return b; }).ToArray();
				break;
			case 4:
				bytes = parts.SelectMany(s => { byte[] b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, uint.Parse(s)); return b; }).ToArray();
				break;
			case 9:
				bytes = parts.SelectMany(s => { byte[] b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, int.Parse(s)); return b; }).ToArray();
				break;
			case 5 or 10:
				bytes = parts.SelectMany(s =>
				{
					string[] nd = s.Split('/');
					byte[] b = new byte[8];
					if (t == 5)
					{
						BinaryPrimitives.WriteUInt32LittleEndian(b, uint.Parse(nd[0]));
						BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), nd.Length > 1 ? uint.Parse(nd[1]) : 1);
					}
					else
					{
						BinaryPrimitives.WriteInt32LittleEndian(b, int.Parse(nd[0]));
						BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), nd.Length > 1 ? int.Parse(nd[1]) : 1);
					}

					return b;
				}).ToArray();
				break;
			default:
				bytes = Convert.FromHexString(value.Replace(" ", string.Empty));
				break;
		}

		raster.Frames[0].Bitmap.SetPropertyItem(Codecs.NewProperty(tag, t, bytes));
		return this.GetMetadata(doc);
	});

	/// <summary>Removes a metadata item.</summary>
	[McpServerTool(Name = "remove_metadata", Destructive = true)]
	[Description("Removes a metadata item from a raster document, or all of them with id '*'.")]
	public CallToolResult RemoveMetadata(
		[Description("The document id.")] string doc,
		[Description("The tag id (number, hex or name), or '*' for all.")] string id) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "remove_metadata");
		Bitmap b = raster.Frames[0].Bitmap;
		IEnumerable<int> ids = id.Trim() == "*" ? b.PropertyIdList.ToArray() : new[] { ParseTag(id) };
		foreach (int tag in ids)
		{
			if (b.PropertyIdList.Contains(tag))
			{
				b.RemovePropertyItem(tag);
			}
		}

		return this.GetMetadata(doc);
	});

	private static int ParseTag(string id)
	{
		string s = id.Trim();
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return Convert.ToInt32(s.Substring(2), 16);
		}

		if (int.TryParse(s, out int n))
		{
			return n;
		}

		foreach (KeyValuePair<int, string> kv in TagNames)
		{
			if (string.Equals(kv.Value, s, StringComparison.OrdinalIgnoreCase))
			{
				return kv.Key;
			}
		}

		throw new ToolException($"Unknown tag '{id}': use a number, hex (0x010E) or one of {string.Join(", ", TagNames.Values)}.");
	}
}
