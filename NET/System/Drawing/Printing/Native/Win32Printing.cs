// Copyright (c) Ice Tea Group LLC.

// The constants keep the names of the Windows SDK and CUPS headers.
#pragma warning disable SA1310

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace System.Drawing.Printing.Native;

/// <summary>
/// The Win32 printing API used by <see cref="WinspoolPrintingBackend"/>: the print spooler (winspool.drv), the device
/// contexts of GDI (gdi32.dll) and global memory handles (kernel32.dll), from the Windows SDK documentation.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Win32Printing
{
	public const uint PRINTER_ENUM_LOCAL = 0x2;
	public const uint PRINTER_ENUM_CONNECTIONS = 0x4;

	public const ushort DC_PAPERS = 2;
	public const ushort DC_PAPERSIZE = 3;
	public const ushort DC_BINS = 6;
	public const ushort DC_DUPLEX = 7;
	public const ushort DC_BINNAMES = 12;
	public const ushort DC_ENUMRESOLUTIONS = 13;
	public const ushort DC_PAPERNAMES = 16;
	public const ushort DC_ORIENTATION = 17;
	public const ushort DC_COPIES = 18;
	public const ushort DC_COLLATE = 22;
	public const ushort DC_COLORDEVICE = 32;

	public const int TECHNOLOGY = 2;
	public const int DT_PLOTTER = 0;
	public const int HORZSIZE = 4;
	public const int VERTSIZE = 6;
	public const int HORZRES = 8;
	public const int VERTRES = 10;
	public const int BITSPIXEL = 12;
	public const int PLANES = 14;
	public const int LOGPIXELSX = 88;
	public const int LOGPIXELSY = 90;
	public const int PHYSICALWIDTH = 110;
	public const int PHYSICALHEIGHT = 111;
	public const int PHYSICALOFFSETX = 112;
	public const int PHYSICALOFFSETY = 113;

	public const int DM_OUT_BUFFER = 2;
	public const int DM_IN_BUFFER = 8;
	public const int IDOK = 1;

	public const int QUERYESCSUPPORT = 8;
	public const int CHECKJPEGFORMAT = 4119;
	public const int CHECKPNGFORMAT = 4120;

	public const uint DIB_RGB_COLORS = 0;
	public const uint SRCCOPY = 0x00CC0020;
	public const int HALFTONE = 4;

	public const uint GMEM_MOVEABLE = 0x2;
	public const uint GMEM_ZEROINIT = 0x40;

	public const int ERROR_INSUFFICIENT_BUFFER = 122;
	public const int ERROR_CANCELLED = 1223;

	[DllImport("winspool.drv", EntryPoint = "EnumPrintersW", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool EnumPrinters(uint flags, char* name, uint level, byte* printerEnum, uint bufferSize, out uint needed, out uint returned);

	[DllImport("winspool.drv", EntryPoint = "GetDefaultPrinterW", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool GetDefaultPrinter(char* buffer, ref uint size);

	[DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool OpenPrinter(char* printerName, out IntPtr printer, void* defaults);

	[DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool ClosePrinter(IntPtr printer);

	[DllImport("winspool.drv", EntryPoint = "GetPrinterW", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool GetPrinter(IntPtr printer, uint level, byte* buffer, uint bufferSize, out uint needed);

	[DllImport("winspool.drv", EntryPoint = "DocumentPropertiesW", SetLastError = true, ExactSpelling = true)]
	public static extern int DocumentProperties(IntPtr hwnd, IntPtr printer, char* deviceName, byte* devModeOutput, byte* devModeInput, int mode);

	[DllImport("winspool.drv", EntryPoint = "DeviceCapabilitiesW", SetLastError = true, ExactSpelling = true)]
	public static extern int DeviceCapabilities(char* device, char* port, ushort capability, void* output, byte* devMode);

	[DllImport("gdi32.dll", EntryPoint = "CreateDCW", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr CreateDC(char* driver, char* device, char* port, byte* devMode);

	[DllImport("gdi32.dll", EntryPoint = "CreateICW", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr CreateIC(char* driver, char* device, char* port, byte* devMode);

	[DllImport("gdi32.dll", EntryPoint = "ResetDCW", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr ResetDC(IntPtr hdc, byte* devMode);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool DeleteDC(IntPtr hdc);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	public static extern int GetDeviceCaps(IntPtr hdc, int index);

	[DllImport("gdi32.dll", EntryPoint = "StartDocW", SetLastError = true, ExactSpelling = true)]
	public static extern int StartDoc(IntPtr hdc, DOCINFOW* docInfo);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int StartPage(IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int EndPage(IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int EndDoc(IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int AbortDoc(IntPtr hdc);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	public static extern int SetStretchBltMode(IntPtr hdc, int mode);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int StretchDIBits(
		IntPtr hdc, int xDest, int yDest, int destWidth, int destHeight, int xSrc, int ySrc, int srcWidth, int srcHeight, void* bits, BITMAPINFOHEADER* info, uint usage, uint rop);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern int ExtEscape(IntPtr hdc, int escape, int inputSize, void* input, int outputSize, void* output);

	[DllImport("gdi32.dll", EntryPoint = "CreateEnhMetaFileW", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr CreateEnhMetaFile(IntPtr referenceHdc, char* fileName, RECT* frame, char* description);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr CloseEnhMetaFile(IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern uint GetEnhMetaFileBits(IntPtr hemf, uint size, byte* data);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr SetEnhMetaFileBits(uint size, byte* data);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool DeleteEnhMetaFile(IntPtr hemf);

	[DllImport("gdi32.dll", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool PlayEnhMetaFile(IntPtr hdc, IntPtr hemf, RECT* bounds);

	[DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr GlobalAlloc(uint flags, nuint bytes);

	[DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern IntPtr GlobalFree(IntPtr handle);

	[DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern void* GlobalLock(IntPtr handle);

	[DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool GlobalUnlock(IntPtr handle);

	[DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
	public static extern nuint GlobalSize(IntPtr handle);

	/// <summary>DOCINFOW.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct DOCINFOW
	{
		public int CbSize;
		public char* DocName;
		public char* Output;
		public char* Datatype;
		public uint Type;
	}

	/// <summary>RECT.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	/// <summary>BITMAPINFOHEADER (a BITMAPINFO without a color table for 24-bit DIBs).</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct BITMAPINFOHEADER
	{
		public uint Size;
		public int Width;
		public int Height;
		public ushort Planes;
		public ushort BitCount;
		public uint Compression;
		public uint SizeImage;
		public int XPelsPerMeter;
		public int YPelsPerMeter;
		public uint ClrUsed;
		public uint ClrImportant;
	}

	/// <summary>The PRINTER_INFO_2W fields used here (the start of the structure).</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct PRINTER_INFO_2W
	{
		public char* ServerName;
		public char* PrinterName;
		public char* ShareName;
		public char* PortName;
		public char* DriverName;
		public char* Comment;
		public char* Location;
		public byte* DevMode;
		public char* SepFile;
		public char* PrintProcessor;
		public char* Datatype;
		public char* Parameters;
		public void* SecurityDescriptor;
		public uint Attributes;
		public uint Priority;
		public uint DefaultPriority;
		public uint StartTime;
		public uint UntilTime;
		public uint Status;
		public uint Jobs;
		public uint AveragePPM;
	}

	/// <summary>PRINTER_INFO_4W.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct PRINTER_INFO_4W
	{
		public char* PrinterName;
		public char* ServerName;
		public uint Attributes;
	}
}
