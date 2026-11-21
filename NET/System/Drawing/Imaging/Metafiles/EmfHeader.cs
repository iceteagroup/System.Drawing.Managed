// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>
/// Header of an enhanced metafile: the EMR_HEADER record ([MS-EMF] 2.3.4.2, with the optional extensions 1 and 2)
/// and, for EMF+ metafiles, the EmfPlusHeader record ([MS-EMFPLUS] 2.3.3.3) carried by the EMR_COMMENT that follows
/// it.
/// </summary>
/// <remarks>
/// <para>
/// The reference device resolution is the device size in pixels over its size in millimeters (micrometers when the
/// header has extension 2), as GDI+ reports it. The picture frame (<see cref="Frame"/>, in 0.01 mm) converted to
/// reference device pixels gives the size of the image.
/// </para>
/// <para>
/// A file whose first record after EMR_HEADER is an EMR_COMMENT holding an EmfPlusHeader is EMF+: dual when the header
/// has the D flag (it also carries the EMF fallback records), EMF+ only otherwise.
/// </para>
/// </remarks>
internal sealed class EmfHeader
{
	/// <summary>The EMR_HEADER record type.</summary>
	public const uint HeaderRecordType = 1;

	/// <summary>The " EMF" signature (ENHMETA_SIGNATURE) at offset 40 of the EMR_HEADER.</summary>
	public const uint Signature = 0x464D4520;

	/// <summary>The size in bytes of the EMR_HEADER without extensions.</summary>
	public const int MinimumHeaderSize = 88;

	/// <summary>The EMR_COMMENT record type.</summary>
	public const uint CommentRecordType = 70;

	/// <summary>The "EMF+" comment identifier.</summary>
	public const uint EmfPlusIdentifier = 0x2B464D45;

	/// <summary>Gets the bounds of the drawing in reference device pixels (inclusive), as stored.</summary>
	public (int Left, int Top, int Right, int Bottom) DeviceBounds { get; init; }

	/// <summary>Gets the picture frame in 0.01 millimeter units (inclusive), as stored.</summary>
	public (int Left, int Top, int Right, int Bottom) Frame { get; init; }

	/// <summary>Gets the EMF version (0x00010000).</summary>
	public int Version { get; init; }

	/// <summary>Gets the declared size of the metafile in bytes.</summary>
	public uint Bytes { get; init; }

	/// <summary>Gets the declared number of records.</summary>
	public uint Records { get; init; }

	/// <summary>Gets the declared size of the object table (index 0 is reserved).</summary>
	public ushort Handles { get; init; }

	/// <summary>Gets the number of entries of the palette stored in the EMR_EOF record.</summary>
	public uint PaletteEntries { get; init; }

	/// <summary>Gets the size of the reference device in pixels.</summary>
	public Size Device { get; init; }

	/// <summary>Gets the size of the reference device in millimeters.</summary>
	public Size Millimeters { get; init; }

	/// <summary>Gets the size of the reference device in micrometers (header extension 2), or empty.</summary>
	public Size Micrometers { get; init; }

	/// <summary>Gets the description string (application and picture names), or an empty string.</summary>
	public string Description { get; init; } = string.Empty;

	/// <summary>Gets the size of the EMR_HEADER record in bytes: the offset of the next record.</summary>
	public int RecordsOffset { get; init; }

	/// <summary>Gets a value indicating whether the metafile has an EmfPlusHeader.</summary>
	public bool IsEmfPlus { get; init; }

	/// <summary>Gets a value indicating whether the EMF+ metafile also has EMF records (dual).</summary>
	public bool IsDual { get; init; }

	/// <summary>Gets the EmfPlusHeader version (EmfPlusGraphicsVersion), or 0.</summary>
	public int PlusVersion { get; init; }

	/// <summary>Gets a value indicating whether the EMF+ metafile was recorded against a video display.</summary>
	public bool IsVideoDisplay { get; init; }

	/// <summary>Gets the logical horizontal resolution of the EMF+ header, or 0.</summary>
	public int LogicalDpiX { get; init; }

	/// <summary>Gets the logical vertical resolution of the EMF+ header, or 0.</summary>
	public int LogicalDpiY { get; init; }

	/// <summary>Gets the size of the EmfPlusHeader record in bytes, or 0.</summary>
	public int PlusHeaderSize { get; init; }

	/// <summary>Gets the horizontal resolution of the reference device, in pixels per inch.</summary>
	public float DpiX => Resolution(this.Device.Width, this.Micrometers.Width, this.Millimeters.Width, this.LogicalDpiX);

	/// <summary>Gets the vertical resolution of the reference device, in pixels per inch.</summary>
	public float DpiY => Resolution(this.Device.Height, this.Micrometers.Height, this.Millimeters.Height, this.LogicalDpiY);

	/// <summary>Gets the metafile type, as GDI+ reports it.</summary>
	public MetafileType Type => !this.IsEmfPlus ? MetafileType.Emf : this.IsDual ? MetafileType.EmfPlusDual : MetafileType.EmfPlusOnly;

	/// <summary>
	/// Gets the frame in reference device pixels: <see cref="Frame"/> at <see cref="DpiX"/> and <see cref="DpiY"/>, or
	/// the device bounds when the frame is empty. The width and height are positive.
	/// </summary>
	public RectangleF DeviceFrame
	{
		get
		{
			(int left, int top, int right, int bottom) = this.Frame;
			if (right > left && bottom > top)
			{
				float sx = this.DpiX / 2540f, sy = this.DpiY / 2540f;
				return new RectangleF(left * sx, top * sy, (right - (float)left) * sx, (bottom - (float)top) * sy);
			}

			(left, top, right, bottom) = this.DeviceBounds;
			return right >= left && bottom >= top
				? new RectangleF(left, top, right - (float)left + 1, bottom - (float)top + 1)
				: new RectangleF(0, 0, 1, 1);
		}
	}

	/// <summary>
	/// Gets the rectangle of reference device pixels that playback maps onto the destination. The frame is inclusive
	/// ([MS-EMF] 2.2.9: its right and bottom edges are part of the picture), so GDI+ maps one device pixel more than
	/// <see cref="DeviceFrame"/> spans: for an EMF+ metafile the whole pixels of <see cref="Bounds"/> (GDI+ plays it
	/// without a fractional scale), for a plain EMF <see cref="DeviceFrame"/> one pixel wider and higher (GDI+ goldens
	/// metafiles/play-all-emf: 68 differing pixels instead of 354 with the exclusive reading). A frame that is empty
	/// falls back to the device bounds, which already count their last pixel.
	/// </summary>
	public RectangleF PlaybackFrame
	{
		get
		{
			if (this.IsEmfPlus)
			{
				return this.Bounds;
			}

			RectangleF f = this.DeviceFrame;
			(int left, int top, int right, int bottom) = this.Frame;
			return right > left && bottom > top ? new RectangleF(f.X, f.Y, f.Width + 1, f.Height + 1) : f;
		}
	}

	/// <summary>Gets the bounds in pixels at the reference resolution, as <see cref="MetafileHeader.Bounds"/> reports them.</summary>
	public Rectangle Bounds
	{
		get
		{
			// The frame is inclusive ([MS-EMF] 2.2.9): GDI+ counts its last pixel, so a frame whose right edge is
			// (Right - 1) pixels reads as Right pixels wide (GDI+ 10.0.26100: its own 240 x 168 EMF+ recordings read as
			// 240 x 168, an EMF+ frame of 6350 x 4445 hundredths of a millimeter at 96 dpi as 241 x 169, the Windows
			// interop checker). A plain EMF is read the same way: drawn at a point (metafiles/play-point-emf) its natural
			// size is that of the inclusive frame, which keeps the scale of the frame at the graphics resolution. The
			// device bounds, used for an empty frame, already count the last pixel.
			RectangleF f = this.DeviceFrame;
			(int left, int top, int right, int bottom) = this.Frame;
			int inclusive = right > left && bottom > top ? 1 : 0;
			int x = Clamp(MathF.Round(f.X)), y = Clamp(MathF.Round(f.Y));
			return new Rectangle(x, y, Math.Max(1, Clamp(MathF.Round(f.Width)) + inclusive), Math.Max(1, Clamp(MathF.Round(f.Height)) + inclusive));

			static int Clamp(float v) => MathCompat.IsFinite(v) ? (int)MathCompat.Clamp(v, -(1 << 24), 1 << 24) : 0;
		}
	}

	/// <summary>Returns whether the bytes start with an EMR_HEADER (type 1 and the " EMF" signature at offset 40).</summary>
	/// <param name="data">The first bytes of the file (at least 44).</param>
	/// <returns><see langword="true"/> for EMF data.</returns>
	public static bool HasSignature(ReadOnlySpan<byte> data)
		=> data.Length >= 44 && BinaryPrimitives.ReadUInt32LittleEndian(data) == HeaderRecordType
			&& BinaryPrimitives.ReadUInt32LittleEndian(data[40..]) == Signature;

	/// <summary>Reads the header of an enhanced metafile.</summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="header">Receives the header.</param>
	/// <returns><see langword="false"/> when the data does not start with an EMR_HEADER.</returns>
	/// <exception cref="ArgumentException">The data starts with an EMR_HEADER that is malformed.</exception>
	public static bool TryRead(ReadOnlySpan<byte> data, out EmfHeader? header)
	{
		header = null;
		if (!HasSignature(data))
		{
			return false;
		}

		uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
		if (size < MinimumHeaderSize || size > data.Length)
		{
			throw new ArgumentException("The EMF header is malformed.");
		}

		ReadOnlySpan<byte> h = data[..(int)size];
		Size device = new(I32(h, 72), I32(h, 76));
		Size millimeters = new(I32(h, 80), I32(h, 84));
		Size micrometers = size >= 108 ? new Size(I32(h, 100), I32(h, 104)) : Size.Empty;
		if (device.Width <= 0 || device.Height <= 0 || ((millimeters.Width <= 0 || millimeters.Height <= 0) && (micrometers.Width <= 0 || micrometers.Height <= 0)))
		{
			// GDI writes these for every file; default to a 96 dpi screen of 320 x 240 mm when they are missing.
			device = new Size(1210, 907);
			millimeters = new Size(320, 240);
			micrometers = Size.Empty;
		}

		string description = string.Empty;
		uint chars = BinaryPrimitives.ReadUInt32LittleEndian(h[60..]);
		uint offset = BinaryPrimitives.ReadUInt32LittleEndian(h[64..]);
		if (chars > 0 && chars < 32768 && offset >= MinimumHeaderSize && offset + ((ulong)chars * 2) <= size)
		{
			description = System.Text.Encoding.Unicode.GetString(h.Slice((int)offset, (int)chars * 2)).TrimEnd('\0');
		}

		bool isPlus = false, dual = false, display = false;
		int plusVersion = 0, dpiX = 0, dpiY = 0, plusSize = 0;
		ReadOnlySpan<byte> next = data[(int)size..];

		// EMR_COMMENT: Type, Size, DataSize, "EMF+", then EmfPlusHeader: Type 0x4001, Flags, Size, DataSize, Version,
		// EmfPlusFlags, LogicalDpiX, LogicalDpiY.
		if (next.Length >= 16 + 28 && BinaryPrimitives.ReadUInt32LittleEndian(next) == CommentRecordType
			&& BinaryPrimitives.ReadUInt32LittleEndian(next[12..]) == EmfPlusIdentifier
			&& BinaryPrimitives.ReadUInt16LittleEndian(next[16..]) == 0x4001)
		{
			uint commentSize = BinaryPrimitives.ReadUInt32LittleEndian(next[4..]);
			uint recordSize = BinaryPrimitives.ReadUInt32LittleEndian(next[20..]);
			if (commentSize >= 16 + 28 && commentSize <= next.Length && recordSize >= 28 && recordSize <= commentSize - 16)
			{
				isPlus = true;
				dual = (BinaryPrimitives.ReadUInt16LittleEndian(next[18..]) & 1) != 0;
				plusSize = (int)recordSize;
				plusVersion = I32(next, 28);
				display = (I32(next, 32) & 1) != 0;
				dpiX = I32(next, 36);
				dpiY = I32(next, 40);
			}
		}

		header = new EmfHeader
		{
			DeviceBounds = (I32(h, 8), I32(h, 12), I32(h, 16), I32(h, 20)),
			Frame = (I32(h, 24), I32(h, 28), I32(h, 32), I32(h, 36)),
			Version = I32(h, 44),
			Bytes = BinaryPrimitives.ReadUInt32LittleEndian(h[48..]),
			Records = BinaryPrimitives.ReadUInt32LittleEndian(h[52..]),
			Handles = BinaryPrimitives.ReadUInt16LittleEndian(h[56..]),
			PaletteEntries = BinaryPrimitives.ReadUInt32LittleEndian(h[68..]),
			Device = device,
			Millimeters = millimeters,
			Micrometers = micrometers,
			Description = description,
			RecordsOffset = (int)size,
			IsEmfPlus = isPlus,
			IsDual = dual,
			PlusVersion = plusVersion,
			IsVideoDisplay = display,
			LogicalDpiX = dpiX,
			LogicalDpiY = dpiY,
			PlusHeaderSize = plusSize,
		};
		return true;
	}

	private static int I32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

	private static float Resolution(int pixels, int micrometers, int millimeters, int fallback)
	{
		float dpi = micrometers > 0 ? pixels * 25400f / micrometers : millimeters > 0 ? pixels * 25.4f / millimeters : 0;
		return MathCompat.IsFinite(dpi) && dpi > 0.1f && dpi < 100000 ? dpi : fallback > 0 ? fallback : 96;
	}
}
