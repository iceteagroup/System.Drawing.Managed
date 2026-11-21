// Copyright (c) Ice Tea Group LLC.

// The constants keep the names of the Windows SDK and CUPS headers.
#pragma warning disable SA1310

// Stacked fixed statements pin several buffers for one call.
#pragma warning disable SA1503

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static System.Drawing.Printing.Native.Win32Printing;

namespace System.Drawing.Printing.Native;

/// <summary>
/// A Windows DEVMODEW of a printer, with its driver data, held in managed memory. The fields are read and written at
/// their offsets in the structure (Windows SDK, wingdi.h: the printer part of DEVMODEW).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class DevMode
{
	public const int DM_ORIENTATION = 0x1;
	public const int DM_PAPERSIZE = 0x2;
	public const int DM_PAPERLENGTH = 0x4;
	public const int DM_PAPERWIDTH = 0x8;
	public const int DM_COPIES = 0x100;
	public const int DM_DEFAULTSOURCE = 0x200;
	public const int DM_PRINTQUALITY = 0x400;
	public const int DM_COLOR = 0x800;
	public const int DM_DUPLEX = 0x1000;
	public const int DM_YRESOLUTION = 0x2000;
	public const int DM_COLLATE = 0x8000;

	public const short DMORIENT_PORTRAIT = 1;
	public const short DMORIENT_LANDSCAPE = 2;
	public const short DMCOLOR_MONOCHROME = 1;
	public const short DMCOLOR_COLOR = 2;

	private const int DeviceNameChars = 32;
	private const int OffsetSize = 68;
	private const int OffsetDriverExtra = 70;
	private const int OffsetFields = 72;
	private const int OffsetOrientation = 76;
	private const int OffsetPaperSize = 78;
	private const int OffsetPaperLength = 80;
	private const int OffsetPaperWidth = 82;
	private const int OffsetCopies = 86;
	private const int OffsetDefaultSource = 88;
	private const int OffsetPrintQuality = 90;
	private const int OffsetColor = 92;
	private const int OffsetDuplex = 94;
	private const int OffsetYResolution = 96;
	private const int OffsetCollate = 100;

	/// <summary>The smallest DEVMODEW that has every field used here (up to dmCollate).</summary>
	private const int MinimumSize = OffsetCollate + 2;

	private DevMode(byte[] data) => this.Data = data;

	/// <summary>Gets the bytes of the structure and its driver data.</summary>
	public byte[] Data { get; private set; }

	/// <summary>Gets the name of the printer.</summary>
	public string DeviceName
	{
		get
		{
			fixed (byte* p = this.Data)
			{
				return new string((char*)p, 0, DeviceNameChars).TrimEnd('\0').Split('\0')[0];
			}
		}
	}

	/// <summary>Gets the dmFields bits.</summary>
	public int Fields => BinaryPrimitives.ReadInt32LittleEndian(this.Data.AsSpan(OffsetFields));

	public short Orientation
	{
		get => this.Read(OffsetOrientation);
		set => this.Write(OffsetOrientation, value, DM_ORIENTATION);
	}

	public short PaperSize
	{
		get => this.Read(OffsetPaperSize);
		set => this.Write(OffsetPaperSize, value, DM_PAPERSIZE);
	}

	/// <summary>Gets or sets the paper length, in tenths of a millimetre.</summary>
	public short PaperLength
	{
		get => this.Read(OffsetPaperLength);
		set => this.Write(OffsetPaperLength, value, DM_PAPERLENGTH);
	}

	/// <summary>Gets or sets the paper width, in tenths of a millimetre.</summary>
	public short PaperWidth
	{
		get => this.Read(OffsetPaperWidth);
		set => this.Write(OffsetPaperWidth, value, DM_PAPERWIDTH);
	}

	public short Copies
	{
		get => this.Read(OffsetCopies);
		set => this.Write(OffsetCopies, value, DM_COPIES);
	}

	public short DefaultSource
	{
		get => this.Read(OffsetDefaultSource);
		set => this.Write(OffsetDefaultSource, value, DM_DEFAULTSOURCE);
	}

	public short PrintQuality
	{
		get => this.Read(OffsetPrintQuality);
		set => this.Write(OffsetPrintQuality, value, DM_PRINTQUALITY);
	}

	public short Color
	{
		get => this.Read(OffsetColor);
		set => this.Write(OffsetColor, value, DM_COLOR);
	}

	public short Duplex
	{
		get => this.Read(OffsetDuplex);
		set => this.Write(OffsetDuplex, value, DM_DUPLEX);
	}

	public short YResolution
	{
		get => this.Read(OffsetYResolution);
		set => this.Write(OffsetYResolution, value, DM_YRESOLUTION);
	}

	public short Collate
	{
		get => this.Read(OffsetCollate);
		set => this.Write(OffsetCollate, value, DM_COLLATE);
	}

	/// <summary>
	/// Returns the default DEVMODE of a printer (DocumentProperties with an output buffer).
	/// </summary>
	/// <param name="printerName">The printer.</param>
	/// <returns>The DEVMODE, or <see langword="null"/> when the printer cannot be opened.</returns>
	public static DevMode? GetDefault(string printerName)
	{
		using PrinterHandle? printer = PrinterHandle.Open(printerName);
		if (printer is null)
		{
			return null;
		}

		fixed (char* name = printerName)
		{
			int size = DocumentProperties(IntPtr.Zero, printer.Handle, name, null, null, 0);
			if (size < MinimumSize)
			{
				return null;
			}

			byte[] data = new byte[size];
			fixed (byte* output = data)
			{
				return DocumentProperties(IntPtr.Zero, printer.Handle, name, output, null, DM_OUT_BUFFER) == IDOK ? new DevMode(data) : null;
			}
		}
	}

	/// <summary>
	/// Copies a DEVMODE from a global memory handle.
	/// </summary>
	/// <param name="handle">The handle.</param>
	/// <returns>The DEVMODE.</returns>
	/// <exception cref="ArgumentException">The handle is not a DEVMODE.</exception>
	public static DevMode FromHandle(IntPtr handle)
	{
		if (handle == IntPtr.Zero)
		{
			throw new ArgumentException($"Handle {handle} is not valid.");
		}

		byte* p = (byte*)GlobalLock(handle);
		if (p is null)
		{
			throw new ArgumentException($"Handle {handle} is not valid.");
		}

		try
		{
			long available = (long)GlobalSize(handle);
			int size = BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(p + OffsetSize, 2));
			int extra = BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(p + OffsetDriverExtra, 2));
			if (size < MinimumSize || size + extra > available)
			{
				throw new ArgumentException($"Handle {handle} is not valid.");
			}

			return new DevMode(new ReadOnlySpan<byte>(p, size + extra).ToArray());
		}
		finally
		{
			GlobalUnlock(handle);
		}
	}

	/// <summary>Copies the DEVMODE into new movable global memory (a DEVMODE handle of the Windows API).</summary>
	/// <returns>The handle; the caller frees it with GlobalFree.</returns>
	public IntPtr ToHandle()
	{
		IntPtr handle = GlobalAlloc(GMEM_MOVEABLE, (nuint)this.Data.Length);
		if (handle == IntPtr.Zero)
		{
			throw new OutOfMemoryException();
		}

		this.CopyTo(handle);
		return handle;
	}

	/// <summary>Copies the DEVMODE into an existing DEVMODE handle (as much as it holds).</summary>
	/// <param name="handle">The handle.</param>
	public void CopyTo(IntPtr handle)
	{
		byte* p = (byte*)GlobalLock(handle);
		if (p is null)
		{
			throw new ArgumentException($"Handle {handle} is not valid.");
		}

		try
		{
			int length = (int)Math.Min((long)GlobalSize(handle), this.Data.Length);
			this.Data.AsSpan(0, length).CopyTo(new Span<byte>(p, length));
		}
		finally
		{
			GlobalUnlock(handle);
		}
	}

	/// <summary>
	/// Lets the driver validate the fields that were set and merge them with its own data (DocumentProperties with an
	/// input and an output buffer). The DEVMODE is unchanged when the driver refuses it.
	/// </summary>
	/// <param name="printerName">The printer.</param>
	public void Merge(string printerName)
	{
		using PrinterHandle? printer = PrinterHandle.Open(printerName);
		if (printer is null)
		{
			return;
		}

		fixed (char* name = printerName)
		{
			int size = DocumentProperties(IntPtr.Zero, printer.Handle, name, null, null, 0);
			if (size < MinimumSize)
			{
				return;
			}

			byte[] output = new byte[Math.Max(size, this.Data.Length)];
			fixed (byte* input = this.Data)
			fixed (byte* o = output)
			{
				if (DocumentProperties(IntPtr.Zero, printer.Handle, name, o, input, DM_IN_BUFFER | DM_OUT_BUFFER) == IDOK)
				{
					this.Data = output;
				}
			}
		}
	}

	/// <summary>Returns a copy.</summary>
	/// <returns>The copy.</returns>
	public DevMode Clone() => new((byte[])this.Data.Clone());

	/// <summary>Returns whether a field was set (dmFields).</summary>
	/// <param name="field">The DM_ bit.</param>
	/// <returns><see langword="true"/> when the field is set.</returns>
	public bool Has(int field) => (this.Fields & field) != 0;

	private short Read(int offset) => BinaryPrimitives.ReadInt16LittleEndian(this.Data.AsSpan(offset));

	private void Write(int offset, short value, int field)
	{
		BinaryPrimitives.WriteInt16LittleEndian(this.Data.AsSpan(offset), value);
		BinaryPrimitives.WriteInt32LittleEndian(this.Data.AsSpan(OffsetFields), this.Fields | field);
	}
}

/// <summary>A printer handle of OpenPrinter, closed on dispose.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class PrinterHandle : IDisposable
{
	private PrinterHandle(IntPtr handle) => this.Handle = handle;

	/// <summary>Gets the handle.</summary>
	public IntPtr Handle { get; private set; }

	/// <summary>Opens a printer.</summary>
	/// <param name="printerName">The printer.</param>
	/// <returns>The handle, or <see langword="null"/> when the printer does not exist.</returns>
	public static PrinterHandle? Open(string printerName)
	{
		if (string.IsNullOrEmpty(printerName))
		{
			return null;
		}

		fixed (char* name = printerName)
		{
			return OpenPrinter(name, out IntPtr handle, null) && handle != IntPtr.Zero ? new PrinterHandle(handle) : null;
		}
	}

	/// <summary>Returns the port of the printer (PRINTER_INFO_2).</summary>
	/// <returns>The port, or an empty string.</returns>
	public string GetPortName()
	{
		GetPrinter(this.Handle, 2, null, 0, out uint needed);
		if (needed == 0)
		{
			return string.Empty;
		}

		byte[] buffer = new byte[needed];
		fixed (byte* p = buffer)
		{
			if (!GetPrinter(this.Handle, 2, p, needed, out _))
			{
				return string.Empty;
			}

			char* port = ((PRINTER_INFO_2W*)p)->PortName;
			return port is null ? string.Empty : new string(port);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (this.Handle != IntPtr.Zero)
		{
			ClosePrinter(this.Handle);
			this.Handle = IntPtr.Zero;
		}
	}
}
