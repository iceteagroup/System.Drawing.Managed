// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace SystemDrawing.Mcp;

/// <summary>
/// Loads documents from file bytes and encodes them in every supported format.
/// </summary>
internal static class Codecs
{
	/// <summary>The formats save writes, by name.</summary>
	public static readonly string[] SaveFormats = { "png", "jpeg", "gif", "bmp", "tiff", "webp", "ico", "emf", "wmf", "svg", "svgz", "avi", "mp4" };

	/// <summary>
	/// Describes what each format supports.
	/// </summary>
	/// <returns>The table.</returns>
	public static object[] Describe() => new object[]
	{
		new { format = "png", load = true, save = true, alpha = true, frames = "single", notes = "Lossless; the default for new raster documents." },
		new { format = "jpeg", load = true, save = true, alpha = false, frames = "single", notes = "save: quality 0-100 (default 75). Transparency is flattened on 'background' (default white). EXIF metadata is kept." },
		new { format = "gif", load = true, save = true, alpha = "1-bit", frames = "animation", notes = "Saving all frames writes an animation with each frame's delay and the loop count. 256 colors: by default one adaptive palette shared by all frames (save: palette 'adaptive'|'halftone', dither 'auto'|'none'|'error'|'ordered')." },
		new { format = "bmp", load = true, save = true, alpha = false, frames = "single", notes = "Transparency is flattened on 'background' (default white)." },
		new { format = "tiff", load = true, save = true, alpha = true, frames = "pages", notes = "save: compression lzw (default), none, rle, ccitt3, ccitt4. Saving all frames writes a multi-page TIFF." },
		new { format = "webp", load = true, save = true, alpha = true, frames = "single (animations load as frames)", notes = "Lossy WebP files are saved lossy, other images lossless. Saving writes the active frame; build animations as gif." },
		new { format = "ico", load = true, save = true, alpha = true, frames = "sizes", notes = "Each icon image is a frame. save: 'sizes' (e.g. [16, 32, 48, 256]) scales the active frame to each size; without it every frame is written. PNG-compressed entries." },
		new { format = "emf", load = true, save = true, alpha = true, frames = "single", notes = "Vectors. Metafile documents record their drawing operations as EMF+ (dual by default); raster and SVG documents are embedded (SVG stays vectors)." },
		new { format = "wmf", load = true, save = "unchanged only", alpha = false, frames = "single", notes = "Loaded WMF files play as vectors and are saved as WMF only while unchanged; save as emf otherwise." },
		new { format = "svg", load = true, save = true, alpha = true, frames = "single", notes = "SVG documents save their source. Other documents are saved as an SVG that embeds a PNG. Build SVG text yourself and use create_svg to draw SVG vectors." },
		new { format = "svgz", load = true, save = true, alpha = true, frames = "single", notes = "Gzip-compressed SVG." },
		new { format = "avi", load = false, save = true, alpha = false, frames = "video", notes = "A video of all frames (Motion JPEG in AVI, for desktop players and video editors; browsers do not play it). Each frame is shown for its delay. save: quality 1-100 (default 85); transparency is flattened on 'background' (default black). No sound." },
		new { format = "mp4", load = false, save = true, alpha = false, frames = "video", notes = "A video of all frames as avi, but H.264 in MP4: much smaller, and browsers and phones play it. It needs an H.264 encoder on the server's computer: Windows and macOS contain one, Linux needs OpenH264 (libopenh264) installed; without one use avi. " + (System.Drawing.Video.VideoWriter.IsSupported(System.Drawing.Video.VideoFormat.Mp4) ? "This computer has one." : "This computer has none.") },
	};

	/// <summary>
	/// Normalizes a format name or file extension.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns>The format.</returns>
	public static string Normalize(string name)
	{
		string n = name.Trim().TrimStart('.').ToLowerInvariant();
		return n switch
		{
			"jpg" or "jpe" or "jfif" => "jpeg",
			"tif" => "tiff",
			"dib" => "bmp",
			"icon" => "ico",
			_ when SaveFormats.Contains(n) => n,
			_ => throw new ToolException($"Unknown format '{name}': use {string.Join(", ", SaveFormats)}."),
		};
	}

	/// <summary>
	/// Loads a document from file bytes. The format is detected from the content.
	/// </summary>
	/// <param name="bytes">The bytes.</param>
	/// <param name="options">The server options.</param>
	/// <returns>The document.</returns>
	public static Document Load(byte[] bytes, ServerOptions options)
	{
		if (bytes.Length == 0)
		{
			throw new ToolException("The file is empty.");
		}

		if (TrySvgText(bytes, out string? svg, out bool compressed))
		{
			return new SvgDocumentDoc(svg!) { Compressed = compressed };
		}

		if (bytes.Length >= 6 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0)
		{
			return LoadIcon(bytes, options);
		}

		Image image;
		try
		{
			image = Image.FromStream(new MemoryStream(bytes));
		}
		catch (Exception e) when (e is ArgumentException or OutOfMemoryException or ExternalException or InvalidDataException or NotSupportedException)
		{
			throw new ToolException($"The file is not an image this server can read (BMP, GIF, JPEG, PNG, TIFF, WebP, ICO, EMF, WMF, SVG, SVGZ): {e.Message}");
		}

		if (image is Metafile metafile)
		{
			bool wmf = !(bytes.Length >= 44 && bytes[40] == ' ' && bytes[41] == 'E' && bytes[42] == 'M' && bytes[43] == 'F');
			MetafileDocument doc = new(Math.Max(1, metafile.Width), Math.Max(1, metafile.Height), EmfType.EmfPlusDual)
			{
				Base = metafile,
				BaseBytes = bytes,
				BaseFormat = wmf ? "wmf" : "emf",
			};
			return doc;
		}

		return LoadRaster(image, options);
	}

	/// <summary>
	/// Gets the name of the format of an image.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <returns>The format name.</returns>
	public static string FormatOf(Image image)
	{
		Guid g = image.RawFormat.Guid;
		return g == ImageFormat.Jpeg.Guid ? "jpeg"
			: g == ImageFormat.Gif.Guid ? "gif"
			: g == ImageFormat.Bmp.Guid ? "bmp"
			: g == ImageFormat.Tiff.Guid ? "tiff"
			: g == ImageFormat.Webp.Guid ? "webp"
			: g == ImageFormat.Icon.Guid ? "ico"
			: "png";
	}

	private static Document LoadRaster(Image image, ServerOptions options)
	{
		string format = FormatOf(image);
		options.CheckSize(image.Width, image.Height);
		List<RasterFrame> frames = new();
		int loop = 0;
		Guid[] dimensions = image.FrameDimensionsList;
		FrameDimension? dimension = dimensions.Contains(FrameDimension.Time.Guid) ? FrameDimension.Time
			: dimensions.Contains(FrameDimension.Page.Guid) ? FrameDimension.Page
			: null;
		int count = dimension is null ? 1 : image.GetFrameCount(dimension);
		if (count <= 1 || image is not Bitmap)
		{
			Bitmap bitmap = image as Bitmap ?? Raster.ToArgb(image);
			frames.Add(new RasterFrame(bitmap));
		}
		else
		{
			int[] delays = new int[count];
			if (dimension == FrameDimension.Time)
			{
				PropertyItem? delay = image.PropertyItems.FirstOrDefault(p => p.Id == 0x5100);
				for (int i = 0; delay?.Value is { } v && i < count && (4 * i) + 4 <= v.Length; i++)
				{
					int d = BinaryPrimitives.ReadInt32LittleEndian(v.AsSpan(4 * i));
					delays[i] = d * 10; // 1/100 s
				}

				if (image.PropertyItems.FirstOrDefault(p => p.Id == 0x5101)?.Value is { Length: >= 2 } l)
				{
					loop = BinaryPrimitives.ReadUInt16LittleEndian(l);
				}
			}

			for (int i = 0; i < count; i++)
			{
				image.SelectActiveFrame(dimension!, i);
				Bitmap copy = Raster.ToArgb(image);
				if (i == 0)
				{
					foreach (PropertyItem p in image.PropertyItems.Where(p => p.Id is not 0x5100 and not 0x5101))
					{
						TrySetProperty(copy, p);
					}
				}

				frames.Add(new RasterFrame(copy, delays[i] > 0 ? delays[i] : 100));
			}

			image.Dispose();
		}

		return new RasterDocument(frames, format) { LoopCount = loop };
	}

	private static Document LoadIcon(byte[] bytes, ServerOptions options)
	{
		int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4));
		List<Size> sizes = new();
		for (int i = 0; i < count && 6 + (16 * i) + 16 <= bytes.Length; i++)
		{
			int w = bytes[6 + (16 * i)];
			int h = bytes[6 + (16 * i) + 1];
			Size size = new(w == 0 ? 256 : w, h == 0 ? 256 : h);
			if (!sizes.Contains(size))
			{
				sizes.Add(size);
			}
		}

		List<RasterFrame> frames = new();
		try
		{
			foreach (Size size in sizes)
			{
				using Icon icon = new(new MemoryStream(bytes), size);
				Bitmap bitmap = icon.ToBitmap();
				options.CheckSize(bitmap.Width, bitmap.Height);
				frames.Add(new RasterFrame(bitmap));
			}
		}
		catch (Exception e) when (e is ArgumentException or InvalidDataException or ExternalException)
		{
			foreach (RasterFrame f in frames)
			{
				f.Bitmap.Dispose();
			}

			throw new ToolException($"The icon file cannot be read: {e.Message}");
		}

		if (frames.Count == 0)
		{
			throw new ToolException("The icon file has no images.");
		}

		// the largest image first: it is the active frame that previews and edits use.
		frames.Sort((a, b) => (b.Bitmap.Width * b.Bitmap.Height).CompareTo(a.Bitmap.Width * a.Bitmap.Height));
		return new RasterDocument(frames, "ico");
	}

	/// <summary>
	/// Detects SVG text (optionally gzip-compressed).
	/// </summary>
	private static bool TrySvgText(byte[] bytes, out string? text, out bool compressed)
	{
		text = null;
		compressed = false;
		byte[] data = bytes;
		if (bytes.Length > 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
		{
			try
			{
				using GZipStream gz = new(new MemoryStream(bytes), CompressionMode.Decompress);
				using MemoryStream output = new();
				gz.CopyTo(output);
				data = output.ToArray();
				compressed = true;
			}
			catch (InvalidDataException)
			{
				return false;
			}
		}

		string head = Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 4096)).TrimStart('﻿', ' ', '\t', '\r', '\n');
		if (!head.StartsWith('<'))
		{
			return false;
		}

		if (head.Contains("<svg", StringComparison.Ordinal) || head.Contains(":svg", StringComparison.Ordinal) || head.Contains("<!DOCTYPE svg", StringComparison.OrdinalIgnoreCase))
		{
			text = Encoding.UTF8.GetString(data).TrimStart('﻿');
			return true;
		}

		return false;
	}

	/// <summary>
	/// Encodes a document.
	/// </summary>
	/// <param name="doc">The document.</param>
	/// <param name="format">The format (normalized).</param>
	/// <param name="request">The save options.</param>
	/// <param name="notes">Receives remarks about the conversion.</param>
	/// <returns>The file bytes.</returns>
	public static byte[] Save(Document doc, string format, SaveRequest request, List<string> notes)
	{
		switch (format)
		{
			case "svg" or "svgz":
				{
					string text;
					if (doc is SvgDocumentDoc svg)
					{
						text = svg.Source;
					}
					else
					{
						using Bitmap bitmap = doc.Render(doc.Width, doc.Height);
						string data = Convert.ToBase64String(Raster.Png(bitmap));
						text = $"""<svg xmlns="http://www.w3.org/2000/svg" width="{doc.Width}" height="{doc.Height}" viewBox="0 0 {doc.Width} {doc.Height}"><image width="{doc.Width}" height="{doc.Height}" href="data:image/png;base64,{data}"/></svg>""";
						notes.Add("The document is not SVG: the file is an SVG that embeds a PNG of it.");
					}

					byte[] utf8 = Encoding.UTF8.GetBytes(text);
					if (format == "svg")
					{
						return utf8;
					}

					using MemoryStream compressed = new();
					using (GZipStream gz = new(compressed, CompressionLevel.Optimal, leaveOpen: true))
					{
						gz.Write(utf8);
					}

					return compressed.ToArray();
				}

			case "emf":
				return SaveEmf(doc, request, notes);
			case "wmf":
				if (doc is MetafileDocument { Unchanged: true, BaseFormat: "wmf" } wmf)
				{
					return wmf.BaseBytes!;
				}

				throw new ToolException("WMF files cannot be written: only a WMF loaded and not changed is saved as WMF. Save as 'emf' instead.");
			case "ico":
				return SaveIcon(doc, request, notes);
			case "avi":
				return SaveVideo(doc, System.Drawing.Video.VideoFormat.Avi, request, notes);
			case "mp4":
				return SaveVideo(doc, System.Drawing.Video.VideoFormat.Mp4, request, notes);
			default:
				return SaveRaster(doc, format, request, notes);
		}
	}

	/// <summary>
	/// Describes a video file that <see cref="Save"/> wrote, from the file itself: the size, the frames and the frame
	/// rate of its headers, and its first picture.
	/// </summary>
	/// <param name="file">The AVI file.</param>
	/// <returns>The description, and the first frame as a PNG file.</returns>
	public static (Dictionary<string, object?> Info, byte[]? Preview) DescribeVideo(byte[] file)
	{
		// The main header and the first stream header (the video's) have fixed layouts; the pictures follow 'movi'.
		int main = file.AsSpan().IndexOf("avih"u8), stream = file.AsSpan().IndexOf("strh"u8), movie = file.AsSpan().IndexOf("movi"u8);
		if (main < 0 || stream < 0 || movie < 0)
		{
			return (new() { ["error"] = "The written file is not an AVI file." }, null);
		}

		uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
		uint scale = U32(stream + 28), rate = U32(stream + 32), frames = U32(stream + 40);
		Dictionary<string, object?> info = new()
		{
			["kind"] = "video",
			["format"] = "avi",
			["width"] = (int)U32(main + 40),
			["height"] = (int)U32(main + 44),
			["frames"] = (int)frames,
			["framesPerSecond"] = Math.Round((double)rate / scale, 3),
			["durationMs"] = (long)Math.Round(frames * 1000.0 * scale / rate),
		};
		byte[]? preview = null;
		if (frames > 0 && file.AsSpan(movie + 4, 4).SequenceEqual("00dc"u8))
		{
			using MemoryStream first = new(file, movie + 12, (int)U32(movie + 8));
			using Bitmap picture = new(first);
			preview = Raster.Png(picture);
		}

		return (info, preview);
	}

	/// <summary>
	/// Describes an MP4 file that <see cref="Save"/> wrote, from its headers: the size, the time and the number of stored pictures.
	/// SDM does not decode H.264, so there is no preview.
	/// </summary>
	/// <param name="file">The MP4 file.</param>
	/// <returns>The description.</returns>
	public static Dictionary<string, object?> DescribeMp4(byte[] file)
	{
		int headers = file.AsSpan().LastIndexOf("moov"u8);
		int movie = headers < 0 ? -1 : file.AsSpan(headers).IndexOf("mvhd"u8), entry = headers < 0 ? -1 : file.AsSpan(headers).IndexOf("avc1"u8), sizes = headers < 0 ? -1 : file.AsSpan(headers).IndexOf("stsz"u8);
		if (movie < 0 || entry < 0 || sizes < 0 || file[headers + movie + 4] != 0)
		{
			return new() { ["error"] = "The written file is not an MP4 file with a video." };
		}

		uint scale = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(headers + movie + 16)), time = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(headers + movie + 20));
		return new()
		{
			["kind"] = "video",
			["format"] = "mp4",
			["width"] = (int)BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(headers + entry + 28)),
			["height"] = (int)BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(headers + entry + 30)),
			["storedPictures"] = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(headers + sizes + 12)),
			["durationMs"] = (long)Math.Round(time * 1000.0 / scale),
			["preview"] = "none: the server does not decode H.264. Use preview on the document to see its frames.",
		};
	}

	/// <summary>
	/// Writes the frames of a document as a video. Each frame plays for its delay: the frame rate is the one at which
	/// every delay is a whole number of frames, up to 100 frames per second.
	/// </summary>
	private static byte[] SaveVideo(Document doc, System.Drawing.Video.VideoFormat format, SaveRequest request, List<string> notes)
	{
		List<Bitmap> owned = new();
		try
		{
			List<(Bitmap Bitmap, int Delay)> frames = new();
			if (doc is RasterDocument raster)
			{
				IEnumerable<int> indices = request.AllFrames ? Enumerable.Range(0, raster.Frames.Count) : new[] { raster.Active };
				frames.AddRange(indices.Select(i => (raster.Frames[i].Bitmap, Math.Max(10, raster.Frames[i].DelayMs))));
			}
			else
			{
				Bitmap b = doc.Render(doc.Width, doc.Height);
				owned.Add(b);
				frames.Add((b, 1000));
			}

			// Delays in steps of 10 ms, as GIF has them: their greatest common divisor is the time of one video frame.
			static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
			int unit = frames.Aggregate(0, (u, f) => Gcd(Math.Max(1, (int)Math.Round(f.Delay / 10.0)) * 10, u));

			System.Drawing.Video.VideoWriterOptions options = new()
			{
				Quality = Math.Clamp(request.Quality ?? 85, 1, 100),
				BackColor = request.Background is null ? Color.Black : Parse.Color(request.Background),
				Format = format,
			};
			bool mp4 = format == System.Drawing.Video.VideoFormat.Mp4;
			int width = frames[0].Bitmap.Width, height = frames[0].Bitmap.Height;
			bool odd = mp4 && ((width | height) & 1) != 0;
			if (odd)
			{
				// H.264 takes even sizes: the picture keeps its pixels, and a line of the background is added.
				(width, height) = (width + (width & 1), height + (height & 1));
				notes.Add($"MP4 videos have an even size: the video is {width} x {height}, with a line of the background at the right or the bottom.");
			}

			using MemoryStream stream = new();
			using (System.Drawing.Video.VideoWriter video = CreateVideo(stream, width, height, 1000.0 / unit, options))
			{
				foreach ((Bitmap bitmap, int delay) in frames)
				{
					int count = Math.Max(1, (int)Math.Round(delay / (double)unit));
					if (odd)
					{
						video.AddFrame(g => g.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height)), count);
					}
					else
					{
						video.AddFrame(bitmap, count);
					}
				}

				notes.Add($"A video of {video.FrameCount} frames at {1000.0 / unit:0.###} frames per second ({video.Duration.TotalSeconds:0.###} s), {(mp4 ? "H.264 in MP4" : "Motion JPEG in AVI")}. It plays once: a video has no loop count.");
			}

			return stream.ToArray();
		}
		finally
		{
			foreach (Bitmap b in owned)
			{
				b.Dispose();
			}
		}
	}

	private static System.Drawing.Video.VideoWriter CreateVideo(Stream stream, int width, int height, double framesPerSecond, System.Drawing.Video.VideoWriterOptions options)
	{
		try
		{
			return new System.Drawing.Video.VideoWriter(stream, width, height, framesPerSecond, options, leaveOpen: true);
		}
		catch (NotSupportedException exception)
		{
			throw new ToolException(exception.Message + " Save as 'avi' instead.");
		}
	}

	private static byte[] SaveEmf(Document doc, SaveRequest request, List<string> notes)
	{
		EmfType type = request.EmfType is null
			? (doc as MetafileDocument)?.Type ?? EmfType.EmfPlusDual
			: ParseEmfType(request.EmfType);
		if (doc is MetafileDocument metafile)
		{
			if (metafile.BaseFormat == "wmf" && metafile.Unchanged)
			{
				notes.Add("The WMF is converted to EMF (its records are played into an EMF+ recording).");
			}

			return metafile.RecordEmf(type);
		}

		using MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new RectangleF(0, 0, doc.Width, doc.Height), MetafileFrameUnit.Pixel, type))
		using (Graphics g = Graphics.FromImage(recording))
		{
			if (doc is SvgDocumentDoc svg)
			{
				// the SVG renderer draws shapes, gradients and text: the metafile records them as vectors.
				svg.Image.Document.Render(g, new RectangleF(0, 0, doc.Width, doc.Height), svg.Options);
			}
			else
			{
				using Image image = doc.Snapshot(null, raster: false);
				g.DrawImage(image, new RectangleF(0, 0, doc.Width, doc.Height));
			}
		}

		notes.Add(doc is SvgDocumentDoc ? "The SVG is recorded as EMF+ vectors." : "The bitmap is embedded in the EMF.");
		return stream.ToArray();
	}

	/// <summary>
	/// Parses a metafile type name.
	/// </summary>
	/// <param name="name">emf, emfplus or dual.</param>
	/// <returns>The type.</returns>
	public static EmfType ParseEmfType(string name) => name.Trim().ToLowerInvariant() switch
	{
		"emf" or "emfonly" => EmfType.EmfOnly,
		"emfplus" or "emf+" or "emfplusonly" => EmfType.EmfPlusOnly,
		"dual" or "emfplusdual" => EmfType.EmfPlusDual,
		_ => throw new ToolException($"Unknown metafile type '{name}': use 'dual' (EMF+ with an EMF fallback, default), 'emfplus' or 'emf'."),
	};

	private static byte[] SaveIcon(Document doc, SaveRequest request, List<string> notes)
	{
		List<Bitmap> images = new();
		try
		{
			if (request.Sizes is { Length: > 0 })
			{
				foreach (int size in request.Sizes.Distinct())
				{
					if (size is < 1 or > 256)
					{
						throw new ToolException("Icon sizes must be 1 to 256.");
					}

					images.Add(doc.Render(size, size));
				}

				if (doc.Width != doc.Height)
				{
					notes.Add($"The document is {doc.Width}x{doc.Height}: it is stretched to square icon images.");
				}
			}
			else if (doc is RasterDocument raster)
			{
				for (int i = 0; i < raster.Frames.Count; i++)
				{
					Bitmap b = raster.Frames[i].Bitmap;
					if (b.Width > 256 || b.Height > 256)
					{
						throw new ToolException($"Frame {i} is {b.Width}x{b.Height}: icon images are at most 256x256. Pass 'sizes', e.g. [16, 32, 48, 256].");
					}

					images.Add(raster.RenderFrame(i, b.Width, b.Height));
				}
			}
			else
			{
				throw new ToolException("Pass 'sizes' to save this document as an icon, e.g. [16, 32, 48, 256].");
			}

			using MemoryStream stream = new();
			using BinaryWriter w = new(stream);
			w.Write((ushort)0);
			w.Write((ushort)1);
			w.Write((ushort)images.Count);
			List<byte[]> pngs = images.Select(Raster.Png).ToList();
			int offset = 6 + (16 * images.Count);
			for (int i = 0; i < images.Count; i++)
			{
				w.Write((byte)(images[i].Width >= 256 ? 0 : images[i].Width));
				w.Write((byte)(images[i].Height >= 256 ? 0 : images[i].Height));
				w.Write((byte)0);
				w.Write((byte)0);
				w.Write((ushort)1);
				w.Write((ushort)32);
				w.Write(pngs[i].Length);
				w.Write(offset);
				offset += pngs[i].Length;
			}

			foreach (byte[] png in pngs)
			{
				w.Write(png);
			}

			w.Flush();
			return stream.ToArray();
		}
		finally
		{
			foreach (Bitmap b in images)
			{
				b.Dispose();
			}
		}
	}

	private static byte[] SaveRaster(Document doc, string format, SaveRequest request, List<string> notes)
	{
		ImageFormat imageFormat = format switch
		{
			"png" => ImageFormat.Png,
			"jpeg" => ImageFormat.Jpeg,
			"gif" => ImageFormat.Gif,
			"bmp" => ImageFormat.Bmp,
			"tiff" => ImageFormat.Tiff,
			"webp" => ImageFormat.Webp,
			_ => throw new ToolException($"Unknown format '{format}'."),
		};
		// WebP has no listed encoder (it is not a GDI+ format): Save(stream, ImageFormat.Webp) finds SDM's.
		ImageCodecInfo? codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == imageFormat.Guid);

		// SDM writes animations from new frames for GIF (SaveAdd) and pages for TIFF; WebP animations only when an
		// animated WebP is saved again, so a new WebP holds the active frame.
		bool multi = format is "gif" or "tiff";
		bool opaque = format is "jpeg" or "bmp";

		List<Bitmap> owned = new();
		try
		{
			List<(Bitmap Bitmap, int Delay)> frames = new();
			if (doc is RasterDocument raster)
			{
				bool all = multi && raster.Frames.Count > 1 && request.AllFrames;
				if (!multi && raster.Frames.Count > 1)
				{
					notes.Add($"{format} holds one image: only the active frame ({raster.Active}) is saved.");
				}

				IEnumerable<int> indices = all ? Enumerable.Range(0, raster.Frames.Count) : new[] { raster.Active };
				foreach (int i in indices)
				{
					Bitmap b = raster.Frames[i].Bitmap;
					// copies: the frames are flattened, quantized or read by SaveAdd, never the document's own bitmaps.
					if (opaque || all || format == "gif")
					{
						b = Raster.ToArgb(b);
						RasterDocument.CopyProperties(raster.Frames[i].Bitmap, b);
						owned.Add(b);
					}

					frames.Add((b, raster.Frames[i].DelayMs));
				}
			}
			else
			{
				Bitmap b = doc.Render(doc.Width, doc.Height);
				owned.Add(b);
				frames.Add((b, 100));
			}

			if (opaque)
			{
				Color background = request.Background is null ? Color.White : Parse.Color(request.Background);
				for (int i = 0; i < frames.Count; i++)
				{
					Bitmap flat = new(frames[i].Bitmap.Width, frames[i].Bitmap.Height, PixelFormat.Format24bppRgb);
					flat.SetResolution(frames[i].Bitmap.HorizontalResolution, frames[i].Bitmap.VerticalResolution);
					using (Graphics g = Graphics.FromImage(flat))
					{
						g.Clear(Color.FromArgb(255, background));
						g.DrawImageUnscaled(frames[i].Bitmap, 0, 0);
					}

					RasterDocument.CopyProperties(frames[i].Bitmap, flat);
					owned.Add(flat);
					frames[i] = (flat, frames[i].Delay);
				}
			}

			if (format == "gif")
			{
				Quantize(frames.Select(f => f.Bitmap).ToList(), request, notes);
			}

			using EncoderParameters parameters = new(2);
			List<EncoderParameter> list = new();
			if (format == "jpeg" && request.Quality is int quality)
			{
				list.Add(new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Clamp(quality, 0, 100)));
			}

			if (format == "tiff" && request.Compression is not null)
			{
				EncoderValue compression = request.Compression.Trim().ToLowerInvariant() switch
				{
					"lzw" => EncoderValue.CompressionLZW,
					"none" => EncoderValue.CompressionNone,
					"rle" => EncoderValue.CompressionRle,
					"ccitt3" => EncoderValue.CompressionCCITT3,
					"ccitt4" => EncoderValue.CompressionCCITT4,
					_ => throw new ToolException("TIFF compression: use lzw, none, rle, ccitt3, ccitt4."),
				};
				list.Add(new EncoderParameter(System.Drawing.Imaging.Encoder.Compression, (long)compression));
			}

			using MemoryStream stream = new();
			if (frames.Count == 1)
			{
				using EncoderParameters single = new(list.Count);
				for (int i = 0; i < list.Count; i++)
				{
					single.Param[i] = list[i];
				}

				if (codec is null)
				{
					frames[0].Bitmap.Save(stream, imageFormat);
				}
				else
				{
					frames[0].Bitmap.Save(stream, codec, list.Count == 0 ? null : single);
				}

				return stream.ToArray();
			}

			// an animation or multi-page file: delays (1/100 s) and the loop count on the first frame.
			Bitmap first = frames[0].Bitmap;
			if (format == "gif")
			{
				byte[] delays = new byte[4 * frames.Count];
				for (int i = 0; i < frames.Count; i++)
				{
					BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(4 * i), Math.Max(1, frames[i].Delay / 10));
				}

				first.SetPropertyItem(NewProperty(0x5100, 4, delays));
				byte[] loop = new byte[2];
				BinaryPrimitives.WriteUInt16LittleEndian(loop, (ushort)(doc is RasterDocument r ? r.LoopCount : 0));
				first.SetPropertyItem(NewProperty(0x5101, 3, loop));
			}

			list.Add(new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)EncoderValue.MultiFrame));
			using EncoderParameters firstParams = new(list.Count);
			for (int i = 0; i < list.Count; i++)
			{
				firstParams.Param[i] = list[i];
			}

			first.Save(stream, codec!, firstParams);
			FrameDimension dimension = format == "tiff" ? FrameDimension.Page : FrameDimension.Time;
			using EncoderParameters add = new(1);
			add.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)(format == "tiff" ? EncoderValue.FrameDimensionPage : EncoderValue.FrameDimensionTime));
			for (int i = 1; i < frames.Count; i++)
			{
				first.SaveAdd(frames[i].Bitmap, add);
			}

			using EncoderParameters flush = new(1);
			flush.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)EncoderValue.Flush);
			first.SaveAdd(flush);
			notes.Add($"{frames.Count} frames written.");
			return stream.ToArray();
		}
		finally
		{
			foreach (Bitmap b in owned)
			{
				b.Dispose();
			}
		}
	}

	/// <summary>
	/// Reduces GIF frames to 256 colours before encoding, in place. The default is one adaptive palette shared by every
	/// frame (no colour shifts between frames, one global colour table), built from samples of all frames; the GIF
	/// encoder keeps the palette of indexed frames. 'halftone' leaves the frames to the encoder, which maps them to the
	/// fixed GDI+ halftone palette (GDI+ output: smooth gradients band).
	/// </summary>
	private static void Quantize(List<Bitmap> frames, SaveRequest request, List<string> notes)
	{
		string palette = (request.Palette ?? "adaptive").Trim().ToLowerInvariant();
		if (palette == "halftone")
		{
			notes.Add("GIF palette: the fixed GDI+ halftone palette (gradients band).");
			return;
		}

		if (palette != "adaptive")
		{
			throw new ToolException("'palette' must be 'adaptive' (default) or 'halftone'.");
		}

		string dither = (request.Dither ?? "auto").Trim().ToLowerInvariant();
		DitherType type = dither switch
		{
			"auto" => frames.Count > 1 ? DitherType.None : DitherType.ErrorDiffusion,
			"none" => DitherType.None,
			"error" or "errordiffusion" or "floyd-steinberg" => DitherType.ErrorDiffusion,
			"ordered" => DitherType.Ordered8x8,
			_ => throw new ToolException("'dither' must be 'auto' (default: none for animations, which keeps static areas stable, error diffusion for one image), 'none', 'error' or 'ordered'."),
		};

		// a sample of the frames (up to 32, at most about 1 megapixel together), nearest-neighbour so no new colours.
		bool transparent = frames.Any(HasTransparency);
		List<Bitmap> picks = frames.Count <= 32 ? frames : Enumerable.Range(0, 32).Select(i => frames[i * frames.Count / 32]).ToList();
		double scale = Math.Min(1, Math.Sqrt(1_000_000.0 / picks.Sum(b => (double)b.Width * b.Height)));
		List<Size> sizes = picks.Select(b => new Size(Math.Max(1, (int)(b.Width * scale)), Math.Max(1, (int)(b.Height * scale)))).ToList();
		using Bitmap sample = new(sizes.Sum(z => z.Width), sizes.Max(z => z.Height), PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(sample))
		{
			g.Clear(Color.Transparent);
			g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
			g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
			int x = 0;
			for (int i = 0; i < picks.Count; i++)
			{
				g.DrawImage(picks[i], new Rectangle(x, 0, sizes[i].Width, sizes[i].Height));
				x += sizes[i].Width;
			}
		}

		ColorPalette shared = ColorPalette.CreateOptimalPalette(transparent ? 255 : 256, transparent, sample);
		foreach (Bitmap frame in frames)
		{
			frame.ConvertFormat(PixelFormat.Format8bppIndexed, type, PaletteType.Custom, shared, transparent ? 50f : 0f);
		}

		notes.Add($"GIF palette: {shared.Entries.Length} adaptive colours shared by all frames{(transparent ? " (one transparent)" : string.Empty)}, dithering: {(type == DitherType.None ? "none" : type == DitherType.ErrorDiffusion ? "error diffusion" : "ordered")}.");
	}

	private static bool HasTransparency(Bitmap bitmap)
	{
		int[] pixels = Raster.ReadArgb(bitmap);
		foreach (int p in pixels)
		{
			if ((uint)p >> 24 < 128)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Creates a property item (PropertyItem has no public constructor in GDI+).
	/// </summary>
	/// <param name="id">The tag.</param>
	/// <param name="type">The type.</param>
	/// <param name="value">The value.</param>
	/// <returns>The item.</returns>
	public static PropertyItem NewProperty(int id, short type, byte[] value)
	{
		PropertyItem item = (PropertyItem)Activator.CreateInstance(typeof(PropertyItem), nonPublic: true)!;
		item.Id = id;
		item.Type = type;
		item.Len = value.Length;
		item.Value = value;
		return item;
	}

	private static void TrySetProperty(Image image, PropertyItem item)
	{
		try
		{
			image.SetPropertyItem(item);
		}
		catch (Exception e) when (e is ArgumentException or NotSupportedException or ExternalException)
		{
			// a property this image cannot take.
		}
	}
}

/// <summary>
/// The options of save.
/// </summary>
internal sealed class SaveRequest
{
	/// <summary>Gets or sets the JPEG quality.</summary>
	public int? Quality { get; set; }

	/// <summary>Gets or sets the TIFF compression.</summary>
	public string? Compression { get; set; }

	/// <summary>Gets or sets the icon sizes.</summary>
	public int[]? Sizes { get; set; }

	/// <summary>Gets or sets the background of formats without transparency.</summary>
	public string? Background { get; set; }

	/// <summary>Gets or sets a value indicating whether every frame is saved.</summary>
	public bool AllFrames { get; set; } = true;

	/// <summary>Gets or sets the type of metafile.</summary>
	public string? EmfType { get; set; }

	/// <summary>Gets or sets the GIF palette: adaptive or halftone.</summary>
	public string? Palette { get; set; }

	/// <summary>Gets or sets the GIF dithering: auto, none, error or ordered.</summary>
	public string? Dither { get; set; }
}
