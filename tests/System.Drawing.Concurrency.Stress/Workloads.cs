// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
#if !SDM_BASE
using System.Drawing.Printing;
#endif
using System.Drawing.Svg;
using System.Drawing.Text;

namespace System.Drawing.Concurrency;

/// <summary>A server-like operation: builds its own objects, draws, and returns a hash of the result.</summary>
/// <param name="inputs">The shared, read-only inputs (and the shared objects every thread reads).</param>
/// <param name="variant">The variant (0 .. <see cref="Workload.Variants"/> - 1): selects sizes, fonts and files.</param>
/// <returns>A hash of the pixels or bytes produced; equal to the single-threaded reference when nothing raced.</returns>
public delegate ulong WorkloadRun(WorkloadInputs inputs, int variant);

/// <summary>A named workload with its variants.</summary>
/// <param name="Name">The name.</param>
/// <param name="Variants">The number of variants.</param>
/// <param name="Run">The operation.</param>
public sealed record Workload(string Name, int Variants, WorkloadRun Run);

/// <summary>
/// The inputs of the workloads, prepared once and shared by all threads: encoded files, plus objects that GDI+ allows
/// to share for reading (a font family, a font, stock brushes and pens) and objects SDM can draw from concurrently (a
/// bitmap used as DrawImage source, a parsed SVG document).
/// </summary>
public sealed class WorkloadInputs : IDisposable
{
	/// <summary>Text in several scripts: most of it needs font fallback.</summary>
	public static readonly string[] Texts =
	[
		"The quick brown fox jumps over the lazy dog 0123456789",
		"Ελληνικά, Русский текст, עברית, العربية",
		"日本語のテキスト、中文文本、한국어 텍스트",
		"Mixed: Grüße – naïve café, fiancée; ½ ¾ € ™ ✓",
	];

	/// <summary>Complex-script text (shaping: joining, reordering, mark positioning, dotted circles).</summary>
	public static readonly string[] ComplexTexts =
	[
		"\u0628\u0650\u0633\u0652\u0645\u0650 \u0627\u0644\u0644\u0651\u064E\u0647\u0650 \u0627\u0644\u0631\u0651\u064E\u062D\u0652\u0645\u064E\u0646\u0650 \u0644\u0627",
		"\u0939\u093F\u0928\u094D\u0926\u0940 \u0930\u094D\u0915\u093F \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F \u0938\u094D\u0925\u093F\u0924\u093F \u094D",
		"\u09AC\u09BE\u0982\u09B2\u09BE \u0995\u09CB \u0BA4\u0BAE\u0BBF\u0BB4\u0BCD \u0D15\u0D4D\u0D30\u0D46 \u0DC1\u0DCA\u200D\u0DBB\u0DD3",
		"\u05E9\u05B8\u05C1\u05DC\u05D5\u05B9\u05DD e\u0301a\u0308 \u1A00\u1A17 \u0E19\u0E49\u0E33",
	];

	/// <summary>
	/// The font families the text workloads use: those of <see cref="TestFamilies"/> for each system, and Arial and Times
	/// New Roman, which Linux has as metric-compatible substitutes (<c>new Font(name, size)</c> falls back to another
	/// family for a name that is not installed, as in GDI+; <c>new FontFamily(name)</c> throws).
	/// </summary>
	public static readonly string[] Families = [TestFamilies.WideSans, TestFamilies.Serif, "Arial", TestFamilies.Mono, "Times New Roman"];

	/// <summary>Initializes a new instance of the <see cref="WorkloadInputs"/> class.</summary>
	/// <param name="svgDirectory">The directory of the SVG samples (<c>samples/svg</c>), or null to use built-in ones.</param>
	/// <param name="metafiles">The metafiles to play (WMF, EMF, EMF+ bytes).</param>
	public WorkloadInputs(string? svgDirectory, IReadOnlyList<byte[]> metafiles)
	{
		this.SharedBitmap = CreatePhoto(160, 120, 7);
		this.SharedFamily = new FontFamily(TestFamilies.WideSans);
		this.SharedFont = new Font(this.SharedFamily, 11f, FontStyle.Regular, GraphicsUnit.Pixel);
		this.SharedTexture = new TextureBrush(CreatePhoto(24, 24, 3), WrapMode.TileFlipXY);
		this.SharedFormat = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center };

		using (Bitmap photo = CreatePhoto(1024, 768, 11))
		using (MemoryStream ms = new())
		{
			photo.Save(ms, ImageFormat.Jpeg);
			this.Jpeg = ms.ToArray();
		}

		// A noisy photo that compresses badly (about 1 MB): its file bytes are read into a pooled array.
		using (Bitmap noisy = CreateNoise(1400, 1000, 13))
		using (MemoryStream ms = new())
		{
			noisy.Save(ms, ImageFormat.Jpeg);
			this.LargeJpeg = ms.ToArray();
		}

		// Decoded on first pixel access; the "thumb" workload only draws it reduced, so it stays pending.
		this.SharedJpeg = new Bitmap(new MemoryStream(this.Jpeg, writable: false));

		// The same photo with an EXIF thumbnail (160 × 120): GetThumbnailImage uses it and never decodes the photo.
		using (Bitmap small = CreatePhoto(160, 120, 5))
		using (MemoryStream ms = new())
		{
			small.Save(ms, ImageFormat.Jpeg);
			this.ExifJpeg = WithExifThumbnail(this.Jpeg, ms.ToArray());
		}

		this.SharedExifJpeg = new Bitmap(new MemoryStream(this.ExifJpeg, writable: false));

		List<byte[]> svgs = new();
		if (svgDirectory != null && Directory.Exists(svgDirectory))
		{
			foreach (string file in Directory.GetFiles(svgDirectory, "*.svg").OrderBy(f => f, StringComparer.Ordinal))
			{
				// The 900 KB stress sample is rendered too: it dominates the time of the SVG workload.
				svgs.Add(File.ReadAllBytes(file));
			}
		}

		if (svgs.Count == 0)
		{
			svgs.Add(global::System.Text.Encoding.UTF8.GetBytes(BuiltInSvg));
		}

		this.Svgs = svgs;
		this.SharedSvg = SvgDocument.Load(new MemoryStream(svgs[0]));
		this.SharedSvgs = svgs.Append(global::System.Text.Encoding.UTF8.GetBytes(FeatureSvg)).Select(b => SvgDocument.Load(new MemoryStream(b, writable: false))).ToList();
		this.SvgImageFile = global::System.Text.Encoding.UTF8.GetBytes(BuiltInSvg);
		using (MemoryStream gz = new())
		{
			using (global::System.IO.Compression.GZipStream zip = new(gz, global::System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
			{
				zip.Write(this.SvgImageFile, 0, this.SvgImageFile.Length);
			}

			this.SvgzImageFile = gz.ToArray();
		}

		this.Metafiles = metafiles;
#if !SDM_BASE
		this.AnimatedGif = CreateAnimatedGif();
		this.RegisteredFontFiles = RegisterTestFonts();
#endif
	}

	/// <summary>Gets a bitmap every thread draws from (DrawImage source).</summary>
	public Bitmap SharedBitmap { get; }

	/// <summary>Gets a font family every thread uses.</summary>
	public FontFamily SharedFamily { get; }

	/// <summary>Gets a font every thread uses.</summary>
	public Font SharedFont { get; }

	/// <summary>Gets a texture brush every thread clones.</summary>
	public TextureBrush SharedTexture { get; }

	/// <summary>Gets a string format every thread uses.</summary>
	public StringFormat SharedFormat { get; }

	/// <summary>Gets a 1024 × 768 JPEG photo-like image.</summary>
	public byte[] Jpeg { get; }

	/// <summary>Gets a 1400 × 1000 JPEG of noise (about 1 MB: read into a pooled array, see the "photo" workload).</summary>
	public byte[] LargeJpeg { get; }

	/// <summary>Gets a bitmap of <see cref="Jpeg"/> whose pixels are never decoded at full size (reduced draws only).</summary>
	public Bitmap SharedJpeg { get; }

	/// <summary>Gets <see cref="Jpeg"/> with an EXIF thumbnail of another picture.</summary>
	public byte[] ExifJpeg { get; }

	/// <summary>Gets a bitmap of <see cref="ExifJpeg"/> that only ever gives thumbnails (never decoded).</summary>
	public Bitmap SharedExifJpeg { get; }

	/// <summary>Gets the SVG files.</summary>
	public IReadOnlyList<byte[]> Svgs { get; }

	/// <summary>Gets an SVG document every thread renders.</summary>
	public SvgDocument SharedSvg { get; }

	/// <summary>Gets one document per SVG file and <see cref="FeatureSvg"/>, each rendered by every thread.</summary>
	public IReadOnlyList<SvgDocument> SharedSvgs { get; }

	/// <summary>Gets an SVG file loaded through <see cref="Image.FromStream(Stream)"/> (the built-in document).</summary>
	public byte[] SvgImageFile { get; }

	/// <summary>Gets <see cref="SvgImageFile"/> compressed with gzip (.svgz).</summary>
	public byte[] SvgzImageFile { get; }

	/// <summary>Gets the metafiles.</summary>
	public IReadOnlyList<byte[]> Metafiles { get; }

	/// <summary>
	/// Gets the font files registered with <c>FontRegistry</c> when the inputs are created (two renamed copies of the
	/// repository's Liberation Sans, families "SDM Stress Font 0" and "SDM Stress Font 1"); empty on the base build.
	/// </summary>
	public IReadOnlyList<string> RegisteredFontFiles { get; } = [];

	/// <summary>Gets a 12-frame 96 × 72 animated GIF (SaveAdd), with delays and a loop count; empty on the base build.</summary>
	public byte[] AnimatedGif { get; } = [];

	/// <summary>
	/// An SVG document for the renderer's shared state under load. Covers what the samples do not: masks (sRGB and linearRGB, objectBoundingBox content), nested clip paths and a
	/// clip path on a clipPath child, a pattern, markers with context paint, square-capped dashes, a non-scaling stroke,
	/// a zero-length round-capped line, text, and filter chains with in-place colour matrices.
	/// </summary>
	public const string FeatureSvg = """
		<svg xmlns="http://www.w3.org/2000/svg" width="240" height="160">
		<defs>
		<linearGradient id="g"><stop offset="0" stop-color="white"/><stop offset="1" stop-color="#204080" stop-opacity="0.5"/></linearGradient>
		<radialGradient id="r"><stop offset="0" stop-color="#ffe29f"/><stop offset="1" stop-color="#ff719a" stop-opacity="0"/></radialGradient>
		<mask id="m1" color-interpolation="linearRGB"><rect width="240" height="160" fill="url(#g)"/></mask>
		<mask id="m2" maskContentUnits="objectBoundingBox"><circle cx="0.5" cy="0.5" r="0.4" fill="#8a8"/></mask>
		<clipPath id="c1"><circle cx="60" cy="60" r="50"/><rect x="100" y="20" width="40" height="40" clip-path="url(#c2)"/></clipPath>
		<clipPath id="c2" clipPathUnits="objectBoundingBox"><circle cx="0.5" cy="0.5" r="0.5"/></clipPath>
		<pattern id="p" width="10" height="10" patternUnits="userSpaceOnUse"><path d="M0 0L10 10M10 0L0 10" stroke="black"/></pattern>
		<marker id="mk" markerWidth="6" markerHeight="6" refX="3" refY="3" orient="auto"><path d="M0,0L6,3L0,6z" fill="context-stroke"/></marker>
		<filter id="f1" x="0" y="0" width="100%" height="100%"><feTurbulence baseFrequency="0.05" numOctaves="2"/><feColorMatrix type="saturate" values="0.2"/><feColorMatrix type="hueRotate" values="90"/></filter>
		<filter id="f2" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="2" result="b"/><feColorMatrix in="b" type="luminanceToAlpha" result="l"/><feMerge><feMergeNode in="b"/><feMergeNode in="l"/></feMerge></filter>
		</defs>
		<rect width="240" height="160" filter="url(#f1)" opacity="0.4"/>
		<g mask="url(#m1)"><rect width="240" height="160" fill="crimson"/><ellipse cx="120" cy="80" rx="80" ry="40" fill="url(#p)"/></g>
		<rect x="150" y="90" width="80" height="60" fill="gold" mask="url(#m2)" opacity="0.7"/>
		<g clip-path="url(#c1)" opacity="0.6"><rect width="240" height="160" fill="navy"/><circle cx="60" cy="60" r="20" fill="url(#r)"/></g>
		<polyline points="10,150 40,120 70,150 100,120" fill="none" stroke="green" stroke-width="3" stroke-dasharray="6 3" stroke-linecap="square" marker-mid="url(#mk)" marker-end="url(#mk)"/>
		<path d="M120 150 q 20 -40 40 0 t 40 0" fill="none" stroke="purple" stroke-width="0.4" vector-effect="non-scaling-stroke"/>
		<line x1="5" y1="5" x2="5" y2="5" stroke="black" stroke-width="6" stroke-linecap="round"/>
		<circle cx="200" cy="40" r="25" fill="teal" filter="url(#f2)"/>
		<text x="10" y="20" font-size="14" fill="black" stroke="white" stroke-width="0.5">Mask Clip</text>
		</svg>
		""";

	private const string BuiltInSvg = "<svg xmlns='http://www.w3.org/2000/svg' width='200' height='150'><defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient><filter id='f'><feGaussianBlur stdDeviation='3'/></filter></defs><rect width='200' height='150' fill='url(#g)'/><circle cx='100' cy='75' r='40' fill='yellow' filter='url(#f)'/><text x='20' y='140' font-size='20'>Hello SVG</text></svg>";

	/// <summary>Gets all workloads.</summary>
	public static IReadOnlyList<Workload> All { get; } =
	[
		new("draw", 4, Draw),
		new("codec", 3, Codec),
		new("svg", 4, Svg),
		new("svg-shared", 2, SvgShared),
		new("svg-shared-all", 10, SvgSharedAll),
		new("svg-image", 4, SvgImageRun),
		new("metafile", 5, PlayMetafile),
#if !SDM_BASE
		new("metafile-enum", 5, EnumerateMetafile),
		new("metafile-record", 6, RecordMetafile),
		new("icons", 4, Icons),
		new("buffered", 4, Buffered),
		new("fontregistry", 4, FontRegistryText),
		new("winforms", 4, WinFormsApis),
		new("printing", 4, Printing),
#endif
		new("measure", 4, Measure),
		new("webtext", 6, WebText),
		new("hinted", 4, HintedText),
		new("resize", 2, LoadResizeSave),
		new("large", 2, Large),
		new("shaping", 4, Shaping),
		new("thumb", 6, Thumbnail),
#if !SDM_BASE
		new("gif", 5, PlayAnimatedGif),
#endif
		new("photo", 3, Photo),
	];

	/// <inheritdoc/>
	public void Dispose()
	{
		this.SharedBitmap.Dispose();
		this.SharedJpeg.Dispose();
		this.SharedExifJpeg.Dispose();
		this.SharedFont.Dispose();
		this.SharedFamily.Dispose();
		this.SharedTexture.Dispose();
		this.SharedFormat.Dispose();
	}

	/// <summary>
	/// Inserts an APP1 EXIF segment (EXIF 2.3 section 4.5.4: TIFF header, IFD0 with Orientation, IFD1 with
	/// Compression 6 and JPEGInterchangeFormat/JPEGInterchangeFormatLength, then the thumbnail) after the SOI of
	/// <paramref name="jpeg"/>.
	/// </summary>
	/// <param name="jpeg">The JPEG file.</param>
	/// <param name="thumbnail">The thumbnail bytes (a JPEG file, or anything for malformed-input tests).</param>
	/// <param name="offset">The JPEGInterchangeFormat value, or null for the right one.</param>
	/// <param name="length">The JPEGInterchangeFormatLength value, or null for the right one.</param>
	/// <returns>The new file.</returns>
	public static byte[] WithExifThumbnail(byte[] jpeg, byte[] thumbnail, uint? offset = null, uint? length = null)
	{
		const int ifd0 = 8;
		const int ifd1 = ifd0 + 2 + 12 + 4;
		const int thumbOffset = ifd1 + 2 + (3 * 12) + 4;
		byte[] tiff = new byte[thumbOffset + thumbnail.Length];
		tiff[0] = (byte)'I';
		tiff[1] = (byte)'I';
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), ifd0);
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(ifd0), 1);
		Entry(ifd0 + 2, 0x0112, 3, 1);
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(ifd0 + 14), ifd1);
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(ifd1), 3);
		Entry(ifd1 + 2, 0x0103, 3, 6);
		Entry(ifd1 + 14, 0x0201, 4, offset ?? thumbOffset);
		Entry(ifd1 + 26, 0x0202, 4, length ?? (uint)thumbnail.Length);
		thumbnail.CopyTo(tiff, thumbOffset);

		byte[] app1 = new byte[10 + tiff.Length];
		app1[0] = 0xFF;
		app1[1] = 0xE1;
		global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(app1.AsSpan(2), checked((ushort)(app1.Length - 2)));
		"Exif\0\0"u8.CopyTo(app1.AsSpan(4));
		tiff.CopyTo(app1, 10);
		byte[] file = new byte[jpeg.Length + app1.Length];
		jpeg.AsSpan(0, 2).CopyTo(file);
		app1.CopyTo(file, 2);
		jpeg.AsSpan(2).CopyTo(file.AsSpan(2 + app1.Length));
		return file;

		void Entry(int at, int tag, int type, uint value)
		{
			global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at), (ushort)tag);
			global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at + 2), (ushort)type);
			global::System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 4), 1);
			if (type == 3)
			{
				global::System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at + 8), (ushort)value);
			}
			else
			{
				global::System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 8), value);
			}
		}
	}

	/// <summary>Creates a deterministic bitmap of random bytes (a JPEG of it is large).</summary>
	public static Bitmap CreateNoise(int width, int height, int seed)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format24bppRgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
		byte[] row = new byte[data.Stride];
		Random random = new(seed);
		for (int y = 0; y < height; y++)
		{
			random.NextBytes(row);
			global::System.Runtime.InteropServices.Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), row.Length);
		}

		bitmap.UnlockBits(data);
		return bitmap;
	}

	/// <summary>Creates a deterministic photo-like bitmap (gradients, shapes, noise).</summary>
	public static Bitmap CreatePhoto(int width, int height, int seed)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using (LinearGradientBrush sky = new(new Rectangle(0, 0, width, height), Color.FromArgb(255, 40, 90, 160), Color.FromArgb(255, 250, 200, 120), 60f))
		{
			g.FillRectangle(sky, 0, 0, width, height);
		}

		Random random = new(seed);
		for (int i = 0; i < 24; i++)
		{
			using SolidBrush brush = new(Color.FromArgb(random.Next(60, 200), random.Next(256), random.Next(256), random.Next(256)));
			g.FillEllipse(brush, random.Next(-20, width), random.Next(-20, height), random.Next(10, Math.Max(11, width / 3)), random.Next(10, Math.Max(11, height / 3)));
		}

		return bitmap;
	}

	/// <summary>The pixels of <paramref name="bitmap"/> as 32 bpp ARGB, hashed.</summary>
	public static unsafe ulong HashPixels(Bitmap bitmap)
	{
		Rectangle rect = new(0, 0, bitmap.Width, bitmap.Height);
		BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			ulong hash = Fnv.Start;
			for (int y = 0; y < rect.Height; y++)
			{
				hash = Fnv.Add(hash, new ReadOnlySpan<byte>((byte*)data.Scan0 + ((nint)y * data.Stride), rect.Width * 4));
			}

			return Fnv.Add(hash, rect.Width, rect.Height);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	private static ulong Draw(WorkloadInputs inputs, int variant)
	{
		int width = 240 + (variant * 16);
		int height = 180;
		using Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.SmoothingMode = variant % 2 == 0 ? SmoothingMode.AntiAlias : SmoothingMode.None;
			g.TextRenderingHint = variant % 2 == 0 ? TextRenderingHint.AntiAlias : TextRenderingHint.SingleBitPerPixelGridFit;
			g.Clear(Color.White);
			using (LinearGradientBrush gradient = new(new Point(0, 0), new Point(width, height), Color.Navy, Color.Gold))
			{
				gradient.SetSigmaBellShape(0.4f + (variant * 0.1f));
				g.FillRectangle(gradient, 0, 0, width, height / 2);
			}

			using (GraphicsPath ellipse = new())
			{
				ellipse.AddEllipse(10, 10, 120, 80);
				using PathGradientBrush radial = new(ellipse) { CenterColor = Color.White, SurroundColors = [Color.FromArgb(200, 200, 30, 30)] };
				g.FillPath(radial, ellipse);
			}

			// Each thread clones the shared texture brush and configures its copy.
			using (TextureBrush texture = (TextureBrush)inputs.SharedTexture.Clone())
			{
				texture.WrapMode = (WrapMode)(variant % 4);
				texture.RotateTransform(variant * 15f);
				g.FillEllipse(texture, width - 110, 20, 90, 90);
			}

			using (HatchBrush hatch = new((HatchStyle)(variant * 7), Color.DarkGreen, Color.Transparent))
			{
				g.FillPolygon(hatch, [new Point(10, 170), new Point(80, 100), new Point(150, 170)]);
			}

			using (Pen dashed = new(Color.Crimson, 2.5f) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round })
			{
				// Changing the copy of the pattern must not change other pens (the pattern of a style is shared).
				float[] pattern = dashed.DashPattern;
				pattern[0] = 99;
				using Pen other = new(Color.Black) { DashStyle = DashStyle.Dash };
				if (other.DashPattern[0] != 3f)
				{
					throw new InvalidOperationException("The dash pattern of DashStyle.Dash was changed through another pen.");
				}

				g.DrawBezier(dashed, 0, 120, 80, 40, 160, 200, width, 100);
			}

			// Stock objects are shared by everybody.
			g.DrawRectangle(Pens.Black, 2, 2, width - 5, height - 5);
			g.FillRectangle(Brushes.SeaGreen, width - 40, height - 30, 30, 20);
			g.DrawLine(Pens.DodgerBlue, 0, height - 1, width, 0);

			// The shared bitmap is drawn by every thread.
			g.InterpolationMode = variant % 2 == 0 ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
			g.DrawImage(inputs.SharedBitmap, new Rectangle(width - 100, height - 80, 64 + (variant * 8), 48));

			using (Region clip = new(new Rectangle(0, height / 2, width, height / 2)))
			{
				g.Clip = clip;
				using Font font = new(Families[variant % Families.Length], 10f + variant, (FontStyle)(variant % 4));
				g.DrawString(Texts[variant], font, Brushes.Black, new RectangleF(4, (height / 2) + 4, width - 8, height / 2), inputs.SharedFormat);
				g.DrawString(Texts[(variant + 1) % Texts.Length], inputs.SharedFont, Brushes.DarkSlateBlue, 4, height - 20);
				g.ResetClip();
			}
		}

		return HashPixels(bitmap);
	}

	private static ulong Codec(WorkloadInputs inputs, int variant)
	{
		using Bitmap source = new(200, 150, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.Clear(Color.FromArgb(variant * 40, 255 - (variant * 50), 200));
			g.DrawImage(inputs.SharedBitmap, 20, 10, 160, 120);
			g.DrawString(Texts[variant], inputs.SharedFont, Brushes.White, 4, 4);
		}

		ImageFormat format = variant switch
		{
			0 => ImageFormat.Png,
			1 => ImageFormat.Jpeg,
			_ => ImageFormat.Gif,
		};

		using MemoryStream ms = new();
		source.Save(ms, format);
		ms.Position = 0;
		using Bitmap decoded = new(ms);
		return Fnv.Add(HashPixels(decoded), ms.Length, 0);
	}

	private static ulong Svg(WorkloadInputs inputs, int variant)
	{
		byte[] file = inputs.Svgs[variant % inputs.Svgs.Count];
		SvgDocument document = SvgDocument.Load(new MemoryStream(file, writable: false));
		using Bitmap bitmap = document.ToBitmap(variant % inputs.Svgs.Count == 3 ? 360 : 320);
		return HashPixels(bitmap);
	}

	private static ulong SvgShared(WorkloadInputs inputs, int variant)
	{
		using Bitmap bitmap = inputs.SharedSvg.ToBitmap(200 + (variant * 40));
		return HashPixels(bitmap);
	}

	/// <summary>
	/// One of <see cref="WorkloadInputs.SharedSvgs"/> (the samples, masks, clip paths, patterns, markers, filter chains),
	/// shared by all threads, upright or magnified, rotated and scaled: the per-element state that renders write
	/// (paint server answers) and the per-render scratch (paths, engine drawing state, pooled buffers) under load.
	/// </summary>
	private static ulong SvgSharedAll(WorkloadInputs inputs, int variant)
	{
		SvgDocument document = inputs.SharedSvgs[variant % inputs.SharedSvgs.Count];
		bool transformed = (variant / inputs.SharedSvgs.Count) % 2 == 1;
		int width = Math.Max(1, (int)Math.Ceiling(document.Size.Width * (transformed ? 1.25f : 1f)));
		int height = Math.Max(1, (int)Math.Ceiling(document.Size.Height * (transformed ? 1.25f : 1f)));
		using Bitmap bitmap = new(width, height);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			if (transformed)
			{
				g.TranslateTransform(width / 2f, height / 2f);
				g.RotateTransform(-11);
				g.TranslateTransform(-width / 2f, -height / 2f);
			}

			document.Render(g, new RectangleF(0, 0, width, height));
		}

		return HashPixels(bitmap);
	}

	/// <summary>
	/// An SVG loaded as an image (Image.FromStream, plain or .svgz), drawn as vectors (scaled, rotated with a source
	/// rectangle, or with image attributes), rasterized and saved as PNG.
	/// </summary>
	private static ulong SvgImageRun(WorkloadInputs inputs, int variant)
	{
		byte[] file = variant % 2 == 0 ? inputs.SvgImageFile : inputs.SvgzImageFile;
		using Image image = Image.FromStream(new MemoryStream(file, writable: false));
		using Bitmap bitmap = new(320, 240, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			switch (variant)
			{
				case 0:
				case 1:
					g.DrawImage(image, new Rectangle(10, 10, 300, 220));
					break;
				case 2:
					g.TranslateTransform(160, 120);
					g.RotateTransform(20);
					g.DrawImage(image, new RectangleF(-120, -90, 240, 180), new RectangleF(40, 20, 120, 100), GraphicsUnit.Pixel);
					break;
				default:
					using (ImageAttributes attributes = new())
					{
						attributes.SetGamma(0.7f);
						g.DrawImage(image, new Rectangle(0, 0, 320, 240), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
					}

					break;
			}
		}

		using Bitmap raster = new(image);
		using MemoryStream png = new();
		image.Save(png, ImageFormat.Png);
		return Fnv.Add(Fnv.Add(HashPixels(bitmap), unchecked((long)HashPixels(raster)), png.Length), image.Width, image.Height);
	}

	private static ulong PlayMetafile(WorkloadInputs inputs, int variant)
	{
		if (inputs.Metafiles.Count == 0)
		{
			return 0;
		}

		byte[] data = inputs.Metafiles[variant % inputs.Metafiles.Count];
		using Imaging.Metafile metafile = new(new MemoryStream(data, writable: false));
		using Bitmap bitmap = new(300, 225, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.DrawImage(metafile, new Rectangle(0, 0, 300, 225));
		}

		return HashPixels(bitmap);
	}

#if !SDM_BASE
	/// <summary>
	/// Enumerates a metafile and plays its records with Metafile.PlayRecord (each enumeration has its own player
	/// state); odd variants drop the ellipses and recolour the solid EMF+ fills; variants 2 and 3 modulo 4 stop after
	/// twelve records, which ends the enumeration with ExternalException (GDI+'s Aborted status). The hash covers the
	/// record sequence and the pixels.
	/// </summary>
	private static ulong EnumerateMetafile(WorkloadInputs inputs, int variant)
	{
		if (inputs.Metafiles.Count == 0)
		{
			return 0;
		}

		byte[] data = inputs.Metafiles[variant % inputs.Metafiles.Count];
		bool alter = (variant & 1) != 0;
		int limit = (variant & 2) != 0 ? 12 : int.MaxValue, calls = 0;
		ulong hash = Fnv.Start;
		using Imaging.Metafile metafile = new(new MemoryStream(data, writable: false));
		using Bitmap bitmap = new(300, 225, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			Graphics.EnumerateMetafileProc callback = (type, flags, size, pointer, callbackData) =>
			{
				byte[] record = new byte[size];
				if (size > 0)
				{
					global::System.Runtime.InteropServices.Marshal.Copy(pointer, record, 0, size);
				}

				hash = Fnv.Add(Fnv.Add(hash, record), (int)type, flags);
				if (alter && type is EmfPlusRecordType.WmfEllipse or EmfPlusRecordType.EmfEllipse or EmfPlusRecordType.FillEllipse)
				{
					return true;
				}

				if (alter && type == EmfPlusRecordType.FillRects && (flags & 0x8000) != 0)
				{
					global::System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(record, Color.Teal.ToArgb());
				}

				metafile.PlayRecord(type, flags, size, record);
				return ++calls < limit;
			};
			try
			{
				g.EnumerateMetafile(metafile, new Rectangle(0, 0, 300, 225), callback);
			}
			catch (global::System.Runtime.InteropServices.ExternalException) when (calls >= limit)
			{
				hash = Fnv.Add(hash, calls, 1);
			}
		}

		return Fnv.Add(hash, unchecked((long)HashPixels(bitmap)), 0);
	}
#endif

#if !SDM_BASE
	/// <summary>
	/// Records drawing scripts into a metafile (each recording graphics has its own recorder), then plays the metafile:
	/// the hash covers the bytes of the metafile and the pixels of the playback.
	/// </summary>
	private static ulong RecordMetafile(WorkloadInputs inputs, int variant)
	{
		IReadOnlyList<(string Name, Action<Graphics> Draw)> scripts = DrawingCorpus.Cases.MetafileRecordingScripts.All;
		ulong hash = Fnv.Start;
		for (int i = variant; i < scripts.Count; i += 6)
		{
			using MemoryStream stream = DrawingCorpus.Cases.MetafileRecordingScripts.Record(scripts[i].Draw);
			hash = Fnv.Add(hash, stream.GetBuffer().AsSpan(0, (int)stream.Length));
			using Imaging.Metafile metafile = new(stream);
			using Bitmap bitmap = new(DrawingCorpus.Cases.MetafileRecordingScripts.Width, DrawingCorpus.Cases.MetafileRecordingScripts.Height, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.DrawImage(metafile, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
			}

			hash = Fnv.Add(hash, (long)HashPixels(bitmap), i);
		}

		return hash;
	}
#endif

#if !SDM_BASE
	/// <summary>
	/// Icons: a multi-size icon file (the shared SystemIcons.Error saved) loaded at the variant's size, the shared
	/// SystemIcons.Warning drawn stretched, a resampled stock icon, ToBitmap, Clone and Save.
	/// </summary>
	private static ulong Icons(WorkloadInputs inputs, int variant)
	{
		int size = variant switch { 0 => 16, 1 => 24, 2 => 40, _ => 48 };
		using MemoryStream file = new();
		SystemIcons.Error.Save(file);
		file.Position = 0;
		using Icon icon = new(file, size, size);
		using Icon stock = SystemIcons.GetStockIcon((StockIconId)(variant * 3), size + 4);
		using Bitmap canvas = new(128, 96, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(canvas))
		{
			g.Clear(Color.White);
			g.DrawIcon(icon, 2, 2);
			g.DrawIcon(SystemIcons.Warning, new Rectangle(60, 2, 36 + variant, 36 + variant));
			g.DrawIconUnstretched(stock, new Rectangle(2, 50, 20, 20));
			using Icon clone = (Icon)icon.Clone();
			using Bitmap bitmap = clone.ToBitmap();
			g.DrawImage(bitmap, 70, 50);
		}

		using MemoryStream saved = new();
		stock.Save(saved);
		return Fnv.Add(HashPixels(canvas), saved.Length, icon.Width);
	}
#endif

#if !SDM_BASE
	/// <summary>
	/// Writes and registers the test fonts once per process (before any reference hash, so every text workload sees the
	/// same installed fonts), with an alias per font.
	/// </summary>
	private static string[] RegisterTestFonts()
	{
		string dir = Path.Combine(Path.GetTempPath(), "sdm-stress-fonts-" + Environment.ProcessId.ToString(Globalization.CultureInfo.InvariantCulture));
		Directory.CreateDirectory(dir);
		var files = new string[2];
		for (int i = 0; i < files.Length; i++)
		{
			files[i] = Path.Combine(dir, "stress" + i + ".ttf");
			File.WriteAllBytes(files[i], TestFontFiles.LiberationSansAs("SDM Stress Font " + i));
			FontRegistry.AddFontFile(files[i]);
			FontRegistry.AddAlias("SDM Stress Alias " + i, "SDM Stress Font " + i);
		}

		return files;
	}

	private static ulong Buffered(WorkloadInputs inputs, int variant)
	{
		// Double buffering: the process-wide context (variants 2 and 3, shared by every thread: a buffer in use is never
		// handed out twice) or an own one, a buffer within (0, 2) or beyond (1, 3) MaximumBuffer, reused 8 times.
		int width = variant % 2 == 0 ? 120 : 320;
		int height = variant % 2 == 0 ? 60 : 200;
		using Bitmap target = new(width + 20, height + 20, PixelFormat.Format32bppArgb);
		using BufferedGraphicsContext own = new();
		BufferedGraphicsContext context = variant >= 2 ? BufferedGraphicsManager.Current : own;
		using (Graphics g = Graphics.FromImage(target))
		{
			g.Clear(Color.FromArgb(255, 30, 60, 90));
			for (int i = 0; i < 8; i++)
			{
				using BufferedGraphics buffer = context.Allocate(g, new Rectangle(10, 10, width, height));
				Graphics bg = buffer.Graphics;
				bg.SmoothingMode = SmoothingMode.AntiAlias;
				bg.FillRectangle(Brushes.White, 10 + i, 10, width / 2, height / 2);
				bg.FillEllipse(inputs.SharedTexture, 20, 20 + i, width - 20, height - 20);
				bg.DrawString(Texts[0], inputs.SharedFont, Brushes.Black, 12, 12 + i);
				using (Brush translucent = new SolidBrush(Color.FromArgb(100, 200, 0, 0)))
				{
					bg.FillRectangle(translucent, width - 30, height - 20, 30, 20);
				}

				buffer.Render();
			}
		}

		return HashPixels(target);
	}

#if !SDM_BASE
	private static ulong Printing(WorkloadInputs inputs, int variant)
	{
		// A PrintDocument printed to a preview (variants 0, 1: metafile pages, drawn back) or a PDF (2, 3: raster
		// pages, Deflate), two pages whose second page is landscape A5 (QueryPageSettings), with the shared font.
		using PrintDocument document = new() { DocumentName = "Stress " + variant, OriginAtMargins = variant % 2 == 1 };
		int page = 0;
		document.QueryPageSettings += (_, e) =>
		{
			if (page == 1)
			{
				e.PageSettings.Landscape = true;
				e.PageSettings.PaperSize = new PaperSize("A5", 583, 827) { RawKind = (int)PaperKind.A5 };
			}
		};
		document.PrintPage += (_, e) =>
		{
			Graphics g = e.Graphics!;
			g.FillRectangle(inputs.SharedTexture, e.MarginBounds.Left, e.MarginBounds.Top, 200, 120);
			g.DrawEllipse(Pens.Navy, e.MarginBounds);
			g.DrawString(Texts[page % Texts.Length], inputs.SharedFont, Brushes.Black, e.MarginBounds.Left, e.MarginBounds.Top + 150);
			e.HasMorePages = ++page < 2;
		};

		ulong hash = Fnv.Start;
		if (variant < 2)
		{
			PreviewPrintController preview = new() { UseAntiAlias = variant == 1 };
			document.PrintController = preview;
			document.Print();
			foreach (PreviewPageInfo info in preview.GetPreviewPageInfo())
			{
				using Image image = info.Image;
				using Bitmap bitmap = new(image.Width / 2, image.Height / 2, PixelFormat.Format32bppArgb);
				using (Graphics g = Graphics.FromImage(bitmap))
				{
					g.DrawImage(image, 0, 0, bitmap.Width, bitmap.Height);
				}

				hash = Fnv.Add(hash, unchecked((long)HashPixels(bitmap)), (info.PhysicalSize.Width * 10000L) + info.PhysicalSize.Height);
			}
		}
		else
		{
			using MemoryStream stream = new();
			document.PrintController = new PdfPrintController(stream) { Dpi = 48, UseAntiAlias = variant == 3 };
			document.Print();
			hash = Fnv.Add(hash, stream.ToArray());
		}

		return hash;
	}
#endif

	private static ulong WinFormsApis(WorkloadInputs inputs, int variant)
	{
		// The WinForms APIs: rounded rectangles (arcs split in single precision), the span overloads, GetNearestColor on
		// a 16 bpp target, TransformElements and GetContextInfo, and a DrawImage abort callback that throws.
		PointF[] points = [new(5, 50), new(30, 8 + variant), new(60, 45), new(90, 10), new(110, 55)];
		PixelFormat format = variant % 2 == 0 ? PixelFormat.Format32bppArgb : PixelFormat.Format16bppRgb565;
		using Bitmap bitmap = new(140, 90, format);
		ulong hash = Fnv.Start;
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TransformElements = System.Numerics.Matrix3x2.CreateTranslation(variant, 2);
			g.FillRoundedRectangle(inputs.SharedTexture, new RectangleF(4.5F, 4, 70, 40), new SizeF(18 + variant, 12));
			g.DrawRoundedRectangle(Pens.Navy, new Rectangle(60, 30, 70, 50), new Size(30, 30));
			g.DrawLines(Pens.Crimson, points.AsSpan());
			g.FillClosedCurve(Brushes.SeaGreen, points.AsSpan(1, 3), FillMode.Winding, 0.5F);
			g.DrawString("WinForms".AsSpan(), inputs.SharedFont, Brushes.Black, 8, 70);
			g.GetContextInfo(out PointF offset, out Region? clip);
			clip?.Dispose();
			hash = Fnv.Add(hash, (long)(offset.X * 16), (long)(offset.Y * 16));

			// The cumulative offset and clip inside a scaled container, and the integer vector rounding.
			g.SetClip(new Rectangle(2, 3, 60 + variant, 40));
			GraphicsContainer container = g.BeginContainer();
			g.ScaleTransform(2, 2);
			g.SetClip(new Rectangle(1, 1, 10, 10));
			g.GetContextInfo(out offset, out clip);
			RectangleF clipBounds = clip?.GetBounds(g) ?? RectangleF.Empty;
			clip?.Dispose();
			g.EndContainer(container);
			g.ResetClip();
			hash = Fnv.Add(hash, (long)(offset.X * 16), (long)(offset.Y * 16));
			hash = Fnv.Add(hash, (long)(clipBounds.X * 16), (long)(clipBounds.Width * 16));
			using (Matrix skew = new(2, 0.5F, 0, 3, 10, 20))
			{
				Point[] vector = [new(3, 1 + variant)];
				skew.VectorTransformPoints((ReadOnlySpan<Point>)vector);
				hash = Fnv.Add(hash, vector[0].X, vector[0].Y);
			}

			hash = Fnv.Add(hash, g.GetNearestColor(Color.FromArgb(100, 200, 150, 50)).ToArgb(), 0);
			try
			{
				g.DrawImage(inputs.SharedBitmap, new Rectangle(0, 0, 40, 30), 0, 0, 160, 120, GraphicsUnit.Pixel, null, _ => true);
				throw new InvalidOperationException("An aborted DrawImage did not throw.");
			}
			catch (System.Runtime.InteropServices.ExternalException)
			{
			}

			using GraphicsPath path = new();
			path.AddRoundedRectangle(new RectangleF(1, 2, 30 + variant, 20), new SizeF(10, 6));
			hash = Fnv.Add(hash, path.PointCount, 0);
			PointF[] pathPoints = new PointF[path.PointCount];
			hash = Fnv.Add(hash, path.GetPathPoints(pathPoints.AsSpan()), (long)(pathPoints[^1].Y * 16));
			try
			{
				path.GetPathPoints(pathPoints.AsSpan(1));
				throw new InvalidOperationException("GetPathPoints into a short span did not throw.");
			}
			catch (OutOfMemoryException)
			{
			}
		}

		return Fnv.Add(hash, unchecked((long)HashPixels(bitmap)), 0);
	}

	private static ulong FontRegistryText(WorkloadInputs inputs, int variant)
	{
		// Registration again (the same files: no new faces) and alias updates while other threads draw text; then text
		// in the registered families, by name and through the alias.
		int index = variant % 2;
		FontRegistry.AddFontFile(inputs.RegisteredFontFiles[index]);
		FontRegistry.AddAlias("SDM Stress Alias " + index, "SDM Stress Font " + index);
		using Bitmap bitmap = new(240, 60, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = variant >= 2 ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.AntiAlias;
			using Font byName = new("SDM Stress Font " + index, 13f, FontStyle.Regular, GraphicsUnit.Pixel);
			using Font byAlias = new("SDM Stress Alias " + index, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
			g.DrawString(Texts[0], byName, Brushes.Black, 2, 2);
			g.DrawString(Texts[3], byAlias, Brushes.Navy, 2, 24);
			if (byName.Name != "SDM Stress Font " + index || byAlias.Name != "SDM Stress Font " + index)
			{
				throw new InvalidOperationException("A registered font was not found: " + byName.Name + ", " + byAlias.Name);
			}
		}

		return HashPixels(bitmap);
	}
#endif

	private static ulong Measure(WorkloadInputs inputs, int variant)
	{
		ulong hash = Fnv.Start;
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font own = new(Families[(variant + 2) % Families.Length], 9f + variant, FontStyle.Bold);
		using StringFormat wrap = new() { Trimming = StringTrimming.EllipsisWord };
		for (int i = 0; i < 50; i++)
		{
			string text = Texts[(i + variant) % Texts.Length];
			SizeF a = g.MeasureString(text, inputs.SharedFont);
			SizeF b = g.MeasureString(text, own, 120, wrap);
			SizeF c = g.MeasureString(text, inputs.SharedFont, new SizeF(200, 40), inputs.SharedFormat, out int chars, out int lines);
			hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(a.Width), BitConverter.SingleToInt32Bits(a.Height));
			hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(b.Width), BitConverter.SingleToInt32Bits(b.Height));
			hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(c.Width), chars + (lines << 16));
		}

		hash = Fnv.Add(hash, inputs.SharedFamily.GetLineSpacing(FontStyle.Regular), inputs.SharedFamily.GetEmHeight(FontStyle.Bold));
		return hash;
	}

	/// <summary>
	/// A web server's text measuring (Wisej style): each request creates its own fonts (a family, size and style of
	/// the page's controls), measures labels and wrapped text through a measuring graphics and TextRenderer, and
	/// disposes everything. No drawing.
	/// </summary>
	private static ulong WebText(WorkloadInputs inputs, int variant)
	{
		ulong hash = Fnv.Start;
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		float[] sizes = [8.25f, 9f, 10f, 12f, 14f, 18f];
		for (int f = 0; f < 4; f++)
		{
			FontStyle style = (FontStyle)((variant + f) % 4);
			using Font font = new(Families[(variant + f) % Families.Length], sizes[(variant + (f * 2)) % sizes.Length], style);
			for (int i = 0; i < 25; i++)
			{
				string text = Texts[(i + variant + f) % Texts.Length];
				SizeF label = g.MeasureString(text, font);
				SizeF wrapped = g.MeasureString(text, font, 160);
				SizeF typographic = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
				hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(label.Width), BitConverter.SingleToInt32Bits(wrapped.Height));
				hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(typographic.Width), font.Height);
			}
		}

		return hash;
	}

	private static ulong Shaping(WorkloadInputs inputs, int variant)
	{
		// Complex scripts through the shared font, the shared format and own fonts: shape plans and lookup caches of the
		// shared faces are filled concurrently.
		using Bitmap bitmap = new(360, 120, PixelFormat.Format32bppArgb);
		ulong hash = Fnv.Start;
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			// AntiAlias rounds Indic advances to pixels; the grid-fitting hints (SystemDefault included) round kerning
			// and baselines, and snap the character ranges to pixels.
			g.TextRenderingHint = variant switch
			{
				0 or 2 => TextRenderingHint.AntiAlias,
				1 => TextRenderingHint.SingleBitPerPixelGridFit,
				_ => TextRenderingHint.SystemDefault,
			};
			using Font own = new(variant % 2 == 0 ? TestFamilies.Indic : TestFamilies.WideSans, 12f + variant);
			using StringFormat format = new(variant == 3 ? StringFormatFlags.DirectionRightToLeft : 0);
			format.SetMeasurableCharacterRanges([new CharacterRange(0, 3), new CharacterRange(4, 2)]);
			for (int i = 0; i < ComplexTexts.Length; i++)
			{
				string text = ComplexTexts[(i + variant) % ComplexTexts.Length];
				g.DrawString(text, own, Brushes.Black, new RectangleF(2, 2 + (i * 28), 356, 28), format);
				g.DrawString(text, inputs.SharedFont, Brushes.DarkRed, 2, 90);
				SizeF size = g.MeasureString(text, own, 200, format);
				hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(size.Width), BitConverter.SingleToInt32Bits(size.Height));
				foreach (Region region in g.MeasureCharacterRanges(text, own, new RectangleF(0, 0, 300, 100), format))
				{
					RectangleF r = region.GetBounds(g);
					hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(r.X), BitConverter.SingleToInt32Bits(r.Width));
					region.Dispose();
				}
			}
		}

		return Fnv.Add(hash, (long)HashPixels(bitmap), 0L);
	}

	/// <summary>
	/// Grid-fitted text: the four grid-fit rendering hints, many sizes and families, the shared font, and
	/// MeasureCharacterRanges. Every thread runs the TrueType interpreter on the same faces at the same time.
	/// </summary>
	private static ulong HintedText(WorkloadInputs inputs, int variant)
	{
		TextRenderingHint hint = variant switch
		{
			0 => TextRenderingHint.SingleBitPerPixelGridFit,
			1 => TextRenderingHint.AntiAliasGridFit,
			2 => TextRenderingHint.ClearTypeGridFit,
			_ => TextRenderingHint.SystemDefault,
		};
		using Bitmap bitmap = new(320, 220, PixelFormat.Format32bppArgb);
		ulong hash = Fnv.Start;
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = hint;
			float y = 2;
			for (int i = 0; i < 8; i++)
			{
				using Font font = new(Families[(i + variant) % Families.Length], 6f + (i * 1.75f) + (variant * 0.5f), (FontStyle)((i + variant) % 4));
				g.DrawString(Texts[(i + variant) % Texts.Length], font, Brushes.Black, 2, y);
				y += font.GetHeight(g);
			}

			g.DrawString(Texts[variant], inputs.SharedFont, Brushes.DarkRed, new RectangleF(10, 150, 300, 60), inputs.SharedFormat);
			using StringFormat ranges = new();
			ranges.SetMeasurableCharacterRanges([new CharacterRange(0, 3), new CharacterRange(4, 5), new CharacterRange(10, 6)]);
			foreach (Region region in g.MeasureCharacterRanges(Texts[0], inputs.SharedFont, new RectangleF(0, 0, 300, 60), ranges))
			{
				RectangleF r = region.GetBounds(g);
				hash = Fnv.Add(hash, BitConverter.SingleToInt32Bits(r.X), BitConverter.SingleToInt32Bits(r.Width));
				region.Dispose();
			}
		}

		return Fnv.Add(hash, unchecked((long)HashPixels(bitmap)), 0);
	}

	private static ulong LoadResizeSave(WorkloadInputs inputs, int variant)
	{
		using Image photo = Image.FromStream(new MemoryStream(inputs.Jpeg, writable: false));
		int width = variant == 0 ? 512 : 300;
		int height = photo.Height * width / photo.Width;
		using Bitmap thumb = new(width, height, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(thumb))
		{
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			g.CompositingQuality = CompositingQuality.HighQuality;
			g.DrawImage(photo, new Rectangle(0, 0, width, height));
		}

		using MemoryStream output = new();
		ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
		using EncoderParameters parameters = new(1);
		parameters.Param[0] = new EncoderParameter(Encoder.Quality, 80L + (variant * 10));
		thumb.Save(output, jpeg, parameters);
		return Fnv.Add(Fnv.Start, output.GetBuffer().AsSpan(0, (int)output.Length));
	}

	/// <summary>
	/// Thumbnails of JPEG files decoded on first use: own bitmaps drawn reduced (variant 0), the shared pending bitmap
	/// drawn reduced at two scales that replace each other in its cache (1, 2), a clone of it that shares the file
	/// and is decoded at full size (3), and GetThumbnailImage of a JPEG with an EXIF thumbnail: an own bitmap (4) and a
	/// shared one (5), both never decoded.
	/// </summary>
	private static ulong Thumbnail(WorkloadInputs inputs, int variant)
	{
		if (variant >= 4)
		{
			using Bitmap? ownExif = variant == 4 ? new Bitmap(new MemoryStream(inputs.ExifJpeg, writable: false)) : null;
			Bitmap exif = ownExif ?? inputs.SharedExifJpeg;
			using Bitmap embedded = (Bitmap)exif.GetThumbnailImage(80, 60, null, IntPtr.Zero);
			return Fnv.Add(HashPixels(embedded), exif.Width, exif.Height);
		}

		if (variant == 3)
		{
			using Bitmap clone = (Bitmap)inputs.SharedJpeg.Clone();
			return Fnv.Add(HashPixels(clone), clone.GetPixel(511, 383).ToArgb(), clone.Width);
		}

		using Bitmap own = variant == 0 ? new Bitmap(new MemoryStream(inputs.Jpeg, writable: false)) : null!;
		Bitmap source = variant == 0 ? own : inputs.SharedJpeg;
		int width = variant == 1 ? 40 : 120;
		int height = source.Height * width / source.Width;
		using Bitmap thumb = new(width, height, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(thumb))
		using (ImageAttributes attributes = new())
		{
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			g.CompositingMode = CompositingMode.SourceCopy;
			attributes.SetWrapMode(WrapMode.TileFlipXY);
			g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
		}

		return HashPixels(thumb);
	}

#if !SDM_BASE
	/// <summary>Writes the animated GIF of <see cref="AnimatedGif"/> with Save(MultiFrame) + SaveAdd + Flush.</summary>
	private static byte[] CreateAnimatedGif()
	{
		ImageCodecInfo gif = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Gif.Guid);
		List<Bitmap> frames = new();
		try
		{
			for (int i = 0; i < 12; i++)
			{
				Bitmap frame = new(96, 72, PixelFormat.Format32bppArgb);
				using (Graphics g = Graphics.FromImage(frame))
				{
					g.Clear(Color.FromArgb(255, 20 * i, 255 - (20 * i), 128));
					g.FillEllipse(Brushes.Yellow, i * 6, 10, 30, 30);
					using Bitmap photo = CreatePhoto(24, 24, i);
					g.DrawImage(photo, 60, 40);
				}

				frames.Add(frame);
			}

			byte[] delays = new byte[frames.Count * 4];
			for (int i = 0; i < frames.Count; i++)
			{
				BitConverter.TryWriteBytes(delays.AsSpan(i * 4), 2 + (i % 3));
			}

			PropertyItem delay = (PropertyItem)global::System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
			delay.Id = 0x5100;
			delay.Type = 4;
			delay.Len = delays.Length;
			delay.Value = delays;
			frames[0].SetPropertyItem(delay);

			// SaveAdd writes animated GIFs only with this opt-in (GDI+ writes a file that loads as one frame). Set for the
			// whole process: the tests that check the default reset it themselves (GifSaveAddTests, not parallelized).
			AppContext.SetSwitch("System.Drawing.Managed.GifSaveAddFrames", true);
			using MemoryStream ms = new();
			EncoderParameters parameters = new(1);
			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			frames[0].Save(ms, gif, parameters);
			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionTime);
			for (int i = 1; i < frames.Count; i++)
			{
				frames[0].SaveAdd(frames[i], parameters);
			}

			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			frames[0].SaveAdd(parameters);
			return ms.ToArray();
		}
		finally
		{
			frames.ForEach(f => f.Dispose());
		}
	}

	/// <summary>
	/// Animated GIF on its own image: frames forward (0), backward (1), saved again as GIF and reloaded (2), or played
	/// with <see cref="ImageAnimator"/> (Animate, UpdateFrames and DrawImage for a few milliseconds, StopAnimate) and
	/// then frame 5 selected (3), or one frame saved alone as GIF (the colour cube palette), reloaded and saved again
	/// (the 8bpp palette kept), with its property items (4). The result hashes the selected frames (never a
	/// timing-dependent frame).
	/// </summary>
	private static ulong PlayAnimatedGif(WorkloadInputs inputs, int variant)
	{
		using Bitmap image = new(new MemoryStream(inputs.AnimatedGif, writable: false));
		int count = image.GetFrameCount(FrameDimension.Time);
		ulong hash = Fnv.Add(Fnv.Start, count, image.PropertyItems.Length);
		switch (variant)
		{
			case 0:
			case 1:
				for (int i = 0; i < count; i += 3)
				{
					image.SelectActiveFrame(FrameDimension.Time, variant == 0 ? i : count - 1 - i);
					hash = Fnv.Add(hash, HashPixels(image), i);
				}

				break;

			case 2:
			{
				image.SelectActiveFrame(FrameDimension.Time, 7);
				using MemoryStream ms = new();
				image.Save(ms, ImageFormat.Gif);
				ms.Position = 0;
				using Bitmap copy = new(ms);
				copy.SelectActiveFrame(FrameDimension.Time, copy.GetFrameCount(FrameDimension.Time) - 1);
				hash = Fnv.Add(hash, HashPixels(copy), copy.GetFrameCount(FrameDimension.Time));
				break;
			}

			case 4:
			{
				image.SelectActiveFrame(FrameDimension.Time, 4);
				using MemoryStream still = new();
				using (Bitmap frame = image.Clone(new Rectangle(0, 0, image.Width, image.Height), PixelFormat.Format32bppArgb))
				{
					frame.Save(still, ImageFormat.Gif);
				}

				still.Position = 0;
				using Bitmap indexed = new(still);
				using MemoryStream again = new();
				indexed.Save(again, ImageFormat.Gif);
				again.Position = 0;
				using Bitmap reloaded = new(again);
				hash = Fnv.Add(hash, HashPixels(reloaded), reloaded.Palette.Entries.Length + (reloaded.Palette.Flags << 16));
				hash = Fnv.Add(hash, reloaded.PropertyIdList.Length, reloaded.Flags);
				break;
			}

			default:
			{
				int changes = 0;
				EventHandler handler = (s, e) => Interlocked.Increment(ref changes);
				ImageAnimator.Animate(image, handler);
				using Bitmap canvas = new(image.Width, image.Height);
				using (Graphics g = Graphics.FromImage(canvas))
				{
					long end = Environment.TickCount64 + 30;
					while (Environment.TickCount64 < end)
					{
						ImageAnimator.UpdateFrames(image);
						g.DrawImageUnscaled(image, 0, 0);
					}
				}

				ImageAnimator.StopAnimate(image, handler);
				image.SelectActiveFrame(FrameDimension.Time, 5);
				hash = Fnv.Add(hash, HashPixels(image), 5);
				break;
			}
		}

		return hash;
	}
#endif
	/// <summary>
	/// Large JPEG files whose bytes live in a pooled array owned by the images that may decode them: GetThumbnailImage
	/// without an EXIF thumbnail (full decode, bilinear rows converted on demand) (variant 0), a clone decoded after
	/// the original was disposed (1), and a default (bilinear) DrawImage of an image from <see cref="Image.FromStream(Stream)"/> (2).
	/// </summary>
	private static ulong Photo(WorkloadInputs inputs, int variant)
	{
		if (variant == 1)
		{
			Bitmap original = new(new MemoryStream(inputs.LargeJpeg, writable: false));
			using Bitmap clone = (Bitmap)original.Clone();
			original.Dispose();
			return Fnv.Add(HashPixels(clone), clone.Width, clone.Height);
		}

		using Image photo = variant == 0 ? new Bitmap(new MemoryStream(inputs.LargeJpeg, writable: false)) : Image.FromStream(new MemoryStream(inputs.LargeJpeg, writable: false));
		if (variant == 0)
		{
			using Bitmap thumb = (Bitmap)photo.GetThumbnailImage(140, 100, null, IntPtr.Zero);
			return HashPixels(thumb);
		}

		using Bitmap target = new(420, 300, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(photo, new Rectangle(0, 0, 420, 300));
		}

		return HashPixels(target);
	}

	private static ulong Large(WorkloadInputs inputs, int variant)
	{
		// Large enough to go through the pixel memory pool (more than 1 MB).
		int width = variant == 0 ? 1024 : 800;
		int height = variant == 0 ? 768 : 600;
		using Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using LinearGradientBrush brush = new(new Rectangle(0, 0, width, height), Color.Black, Color.Orange, 30f);
			g.FillEllipse(brush, 50, 50, width - 100, height - 100);
			g.DrawImage(inputs.SharedBitmap, width / 4, height / 4, width / 2, height / 2);
			g.DrawString(Texts[variant + 1], inputs.SharedFont, Brushes.White, 20, 20);
		}

		return HashPixels(bitmap);
	}
}

/// <summary>FNV-1a style 64-bit hashing over 8-byte words (deterministic, allocation free).</summary>
public static class Fnv
{
	/// <summary>The initial hash.</summary>
	public const ulong Start = 14695981039346656037UL;

	private const ulong Prime = 1099511628211UL;

	/// <summary>Adds bytes.</summary>
	public static ulong Add(ulong hash, ReadOnlySpan<byte> data)
	{
		int i = 0;
		for (; i + 8 <= data.Length; i += 8)
		{
			hash = (hash ^ BitConverter.ToUInt64(data.Slice(i, 8))) * Prime;
			hash ^= hash >> 29;
		}

		for (; i < data.Length; i++)
		{
			hash = (hash ^ data[i]) * Prime;
		}

		return hash;
	}

	/// <summary>Adds two numbers.</summary>
	public static ulong Add(ulong hash, long a, long b)
	{
		hash = (hash ^ (ulong)a) * Prime;
		hash ^= hash >> 29;
		hash = (hash ^ (ulong)b) * Prime;
		return hash ^ (hash >> 29);
	}

	/// <summary>Adds two floats (bit patterns).</summary>
	public static ulong Add(ulong hash, float a, float b)
		=> Add(hash, BitConverter.SingleToInt32Bits(a), BitConverter.SingleToInt32Bits(b));
}
