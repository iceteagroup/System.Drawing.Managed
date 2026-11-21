// Copyright (c) Ice Tea Group LLC.

// The constants keep the names of the Windows SDK and CUPS headers.
#pragma warning disable SA1310

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Printing.Native;

/// <summary>
/// The CUPS 2 API used by <see cref="CupsPrintingBackend"/> (destinations, destination information, IPP attributes and
/// document streaming), loaded at run time from libcups (libcups.so.2 on Linux, libcups.2.dylib on macOS), from the
/// CUPS Programming Manual. Every call uses the default connection to the local scheduler (CUPS_HTTP_DEFAULT).
/// </summary>
internal sealed unsafe class Cups
{
	public const int HTTP_STATUS_CONTINUE = 100;
	public const int IPP_RES_PER_CM = 4;
	public const int IPP_STATUS_REDIRECTION_OTHER_SITE = 0x0200;

	private static readonly object LoadLock = new();
	private static Cups? instance;
	private static bool loaded;

	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest**, int> getDests2;
	private readonly delegate* unmanaged[Cdecl]<int, CupsDest*, void> freeDests;
	private readonly delegate* unmanaged[Cdecl]<byte*, byte*, int, CupsDest*, CupsDest*> getDest;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr> copyDestInfo;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, void> freeDestInfo;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, int> getDestMediaCount;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int, uint, CupsSize*, int> getDestMediaByIndex;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, CupsSize*, int> getDestMediaDefault;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, CupsSize*, byte*> localizeDestMedia;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, byte*, byte*> localizeDestValue;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, IntPtr> findDestSupported;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, IntPtr> findDestDefault;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, int> ippGetCount;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, int, byte**, byte*> ippGetString;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, int, int> ippGetInteger;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, int, int*, int*, int> ippGetResolution;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, int, int*, int> ippGetRange;
	private readonly delegate* unmanaged[Cdecl]<byte*, int, CupsOption*, byte*> getOption;
	private readonly delegate* unmanaged[Cdecl]<byte*, byte*, int, CupsOption**, int> addOption;
	private readonly delegate* unmanaged[Cdecl]<int, CupsOption*, void> freeOptions;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int*, byte*, int, CupsOption*, int> createDestJob;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int, byte*, byte*, int, CupsOption*, int, int> startDestDocument;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, byte*, nuint, int> writeRequestData;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int> finishDestDocument;
	private readonly delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, int, int> cancelDestJob;
	private readonly delegate* unmanaged[Cdecl]<byte*> lastErrorString;

	private Cups(IntPtr library)
	{
		this.getDests2 = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest**, int>)NativeLibrary.GetExport(library, "cupsGetDests2");
		this.freeDests = (delegate* unmanaged[Cdecl]<int, CupsDest*, void>)NativeLibrary.GetExport(library, "cupsFreeDests");
		this.getDest = (delegate* unmanaged[Cdecl]<byte*, byte*, int, CupsDest*, CupsDest*>)NativeLibrary.GetExport(library, "cupsGetDest");
		this.copyDestInfo = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr>)NativeLibrary.GetExport(library, "cupsCopyDestInfo");
		this.freeDestInfo = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(library, "cupsFreeDestInfo");
		this.getDestMediaCount = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, int>)NativeLibrary.GetExport(library, "cupsGetDestMediaCount");
		this.getDestMediaByIndex = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int, uint, CupsSize*, int>)NativeLibrary.GetExport(library, "cupsGetDestMediaByIndex");
		this.getDestMediaDefault = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, CupsSize*, int>)NativeLibrary.GetExport(library, "cupsGetDestMediaDefault");
		this.findDestSupported = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, IntPtr>)NativeLibrary.GetExport(library, "cupsFindDestSupported");
		this.findDestDefault = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, IntPtr>)NativeLibrary.GetExport(library, "cupsFindDestDefault");
		this.ippGetCount = (delegate* unmanaged[Cdecl]<IntPtr, int>)NativeLibrary.GetExport(library, "ippGetCount");
		this.ippGetString = (delegate* unmanaged[Cdecl]<IntPtr, int, byte**, byte*>)NativeLibrary.GetExport(library, "ippGetString");
		this.ippGetInteger = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)NativeLibrary.GetExport(library, "ippGetInteger");
		this.ippGetResolution = (delegate* unmanaged[Cdecl]<IntPtr, int, int*, int*, int>)NativeLibrary.GetExport(library, "ippGetResolution");
		this.ippGetRange = (delegate* unmanaged[Cdecl]<IntPtr, int, int*, int>)NativeLibrary.GetExport(library, "ippGetRange");
		this.getOption = (delegate* unmanaged[Cdecl]<byte*, int, CupsOption*, byte*>)NativeLibrary.GetExport(library, "cupsGetOption");
		this.addOption = (delegate* unmanaged[Cdecl]<byte*, byte*, int, CupsOption**, int>)NativeLibrary.GetExport(library, "cupsAddOption");
		this.freeOptions = (delegate* unmanaged[Cdecl]<int, CupsOption*, void>)NativeLibrary.GetExport(library, "cupsFreeOptions");
		this.createDestJob = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int*, byte*, int, CupsOption*, int>)NativeLibrary.GetExport(library, "cupsCreateDestJob");
		this.startDestDocument = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int, byte*, byte*, int, CupsOption*, int, int>)NativeLibrary.GetExport(library, "cupsStartDestDocument");
		this.writeRequestData = (delegate* unmanaged[Cdecl]<IntPtr, byte*, nuint, int>)NativeLibrary.GetExport(library, "cupsWriteRequestData");
		this.finishDestDocument = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, int>)NativeLibrary.GetExport(library, "cupsFinishDestDocument");
		this.cancelDestJob = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, int, int>)NativeLibrary.GetExport(library, "cupsCancelDestJob");
		this.lastErrorString = (delegate* unmanaged[Cdecl]<byte*>)NativeLibrary.GetExport(library, "cupsLastErrorString");

		// CUPS 2.2 and later: the localized names of media and option values.
		if (NativeLibrary.TryGetExport(library, "cupsLocalizeDestMedia", out IntPtr media))
		{
			this.localizeDestMedia = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, uint, CupsSize*, byte*>)media;
		}

		if (NativeLibrary.TryGetExport(library, "cupsLocalizeDestValue", out IntPtr value))
		{
			this.localizeDestValue = (delegate* unmanaged[Cdecl]<IntPtr, CupsDest*, IntPtr, byte*, byte*, byte*>)value;
		}
	}

	/// <summary>Gets the CUPS library, loaded at the first call, or <see langword="null"/> when there is none.</summary>
	public static Cups? Instance
	{
		get
		{
			if (!Volatile.Read(ref loaded))
			{
				lock (LoadLock)
				{
					if (!loaded)
					{
						instance = Load();
						Volatile.Write(ref loaded, true);
					}
				}
			}

			return instance;
		}
	}

	/// <summary>Returns the destinations (cupsGetDests2); free them with <see cref="FreeDests"/>.</summary>
	/// <param name="dests">The array.</param>
	/// <returns>The number of destinations.</returns>
	public int GetDests(out CupsDest* dests)
	{
		CupsDest* result = null;
		int count = this.getDests2(IntPtr.Zero, &result);
		dests = result;
		return Math.Max(0, count);
	}

	public void FreeDests(int count, CupsDest* dests)
	{
		if (dests is not null)
		{
			this.freeDests(count, dests);
		}
	}

	/// <summary>Finds a destination by name, or the default one (cupsGetDest).</summary>
	/// <param name="name">The name, or <see langword="null"/> for the default.</param>
	/// <param name="count">The number of destinations.</param>
	/// <param name="dests">The destinations.</param>
	/// <returns>The destination, or <see langword="null"/>.</returns>
	public CupsDest* GetDest(string? name, int count, CupsDest* dests)
	{
		if (dests is null || count == 0)
		{
			return null;
		}

		if (name is null)
		{
			return this.getDest(null, null, count, dests);
		}

		using Utf8 n = new(name);
		return this.getDest(n.Pointer, null, count, dests);
	}

	public IntPtr CopyDestInfo(CupsDest* dest) => this.copyDestInfo(IntPtr.Zero, dest);

	public void FreeDestInfo(IntPtr info)
	{
		if (info != IntPtr.Zero)
		{
			this.freeDestInfo(info);
		}
	}

	public int GetDestMediaCount(CupsDest* dest, IntPtr info, uint flags) => this.getDestMediaCount(IntPtr.Zero, dest, info, flags);

	public bool GetDestMediaByIndex(CupsDest* dest, IntPtr info, int index, uint flags, out CupsSize size)
	{
		CupsSize result;
		bool ok = this.getDestMediaByIndex(IntPtr.Zero, dest, info, index, flags, &result) != 0;
		size = result;
		return ok;
	}

	public bool GetDestMediaDefault(CupsDest* dest, IntPtr info, uint flags, out CupsSize size)
	{
		CupsSize result;
		bool ok = this.getDestMediaDefault(IntPtr.Zero, dest, info, flags, &result) != 0;
		size = result;
		return ok;
	}

	/// <summary>Returns the localized name of a media size, or <see langword="null"/>.</summary>
	/// <param name="dest">The destination.</param>
	/// <param name="info">The destination information.</param>
	/// <param name="size">The size.</param>
	/// <returns>The name.</returns>
	public string? LocalizeDestMedia(CupsDest* dest, IntPtr info, CupsSize size)
		=> this.localizeDestMedia is null ? null : Marshal.PtrToStringUTF8((IntPtr)this.localizeDestMedia(IntPtr.Zero, dest, info, 0, &size));

	/// <summary>Returns the localized name of an option value, or <see langword="null"/>.</summary>
	/// <param name="dest">The destination.</param>
	/// <param name="info">The destination information.</param>
	/// <param name="option">The option.</param>
	/// <param name="value">The value.</param>
	/// <returns>The name.</returns>
	public string? LocalizeDestValue(CupsDest* dest, IntPtr info, string option, string value)
	{
		if (this.localizeDestValue is null)
		{
			return null;
		}

		using Utf8 o = new(option);
		using Utf8 v = new(value);
		return Marshal.PtrToStringUTF8((IntPtr)this.localizeDestValue(IntPtr.Zero, dest, info, o.Pointer, v.Pointer));
	}

	/// <summary>Returns the supported values of an option (cupsFindDestSupported).</summary>
	/// <param name="dest">The destination.</param>
	/// <param name="info">The destination information.</param>
	/// <param name="option">The option.</param>
	/// <returns>The attribute, or zero.</returns>
	public IntPtr FindDestSupported(CupsDest* dest, IntPtr info, string option)
	{
		using Utf8 o = new(option);
		return this.findDestSupported(IntPtr.Zero, dest, info, o.Pointer);
	}

	/// <summary>Returns the default value of an option (cupsFindDestDefault).</summary>
	/// <param name="dest">The destination.</param>
	/// <param name="info">The destination information.</param>
	/// <param name="option">The option.</param>
	/// <returns>The attribute, or zero.</returns>
	public IntPtr FindDestDefault(CupsDest* dest, IntPtr info, string option)
	{
		using Utf8 o = new(option);
		return this.findDestDefault(IntPtr.Zero, dest, info, o.Pointer);
	}

	public int GetCount(IntPtr attribute) => attribute == IntPtr.Zero ? 0 : this.ippGetCount(attribute);

	public string? GetString(IntPtr attribute, int index)
		=> attribute == IntPtr.Zero ? null : Marshal.PtrToStringUTF8((IntPtr)this.ippGetString(attribute, index, null));

	public int GetInteger(IntPtr attribute, int index) => this.ippGetInteger(attribute, index);

	/// <summary>Returns a resolution value, in dots per inch.</summary>
	/// <param name="attribute">The attribute.</param>
	/// <param name="index">The value index.</param>
	/// <returns>The horizontal and vertical resolutions.</returns>
	public (int X, int Y) GetResolution(IntPtr attribute, int index)
	{
		int y, units;
		int x = this.ippGetResolution(attribute, index, &y, &units);
		return units == IPP_RES_PER_CM ? ((int)Math.Round(x * 2.54), (int)Math.Round(y * 2.54)) : (x, y);
	}

	public (int Lower, int Upper) GetRange(IntPtr attribute, int index)
	{
		int upper;
		int lower = this.ippGetRange(attribute, index, &upper);
		return (lower, upper);
	}

	/// <summary>Returns an option of a destination (cupsGetOption on its options).</summary>
	/// <param name="dest">The destination.</param>
	/// <param name="name">The option.</param>
	/// <returns>The value, or <see langword="null"/>.</returns>
	public string? GetDestOption(CupsDest* dest, string name)
	{
		using Utf8 n = new(name);
		return Marshal.PtrToStringUTF8((IntPtr)this.getOption(n.Pointer, dest->NumOptions, dest->Options));
	}

	public int AddOption(string name, string value, int count, ref CupsOption* options)
	{
		using Utf8 n = new(name);
		using Utf8 v = new(value);
		CupsOption* current = options;
		int result = this.addOption(n.Pointer, v.Pointer, count, &current);
		options = current;
		return result;
	}

	public void FreeOptions(int count, CupsOption* options)
	{
		if (options is not null)
		{
			this.freeOptions(count, options);
		}
	}

	/// <summary>Creates a job (cupsCreateDestJob).</summary>
	/// <returns>The IPP status.</returns>
	public int CreateDestJob(CupsDest* dest, IntPtr info, out int jobId, string title, int optionCount, CupsOption* options)
	{
		using Utf8 t = new(title);
		int id = 0;
		int status = this.createDestJob(IntPtr.Zero, dest, info, &id, t.Pointer, optionCount, options);
		jobId = id;
		return status;
	}

	/// <summary>Starts the document of a job (cupsStartDestDocument).</summary>
	/// <returns>The HTTP status (100, continue, on success).</returns>
	public int StartDestDocument(CupsDest* dest, IntPtr info, int jobId, string name, string format, int optionCount, CupsOption* options, bool last)
	{
		using Utf8 n = new(name);
		using Utf8 f = new(format);
		return this.startDestDocument(IntPtr.Zero, dest, info, jobId, n.Pointer, f.Pointer, optionCount, options, last ? 1 : 0);
	}

	public int WriteRequestData(byte* buffer, int length) => this.writeRequestData(IntPtr.Zero, buffer, (nuint)length);

	public int FinishDestDocument(CupsDest* dest, IntPtr info) => this.finishDestDocument(IntPtr.Zero, dest, info);

	public int CancelDestJob(CupsDest* dest, int jobId) => this.cancelDestJob(IntPtr.Zero, dest, jobId);

	public string LastErrorString() => Marshal.PtrToStringUTF8((IntPtr)this.lastErrorString()) ?? "unknown CUPS error";

	private static Cups? Load()
	{
		string[] names = OperatingSystem.IsMacOS()
			? ["libcups.2.dylib", "/usr/lib/libcups.2.dylib"]
			: ["libcups.so.2", "libcups.so"];
		foreach (string name in names)
		{
			if (NativeLibrary.TryLoad(name, out IntPtr library))
			{
				try
				{
					return new Cups(library);
				}
				catch (EntryPointNotFoundException)
				{
					// A CUPS 1.x library without the destination API.
					return null;
				}
			}
		}

		return null;
	}

	/// <summary>cups_dest_t.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct CupsDest
	{
		public byte* Name;
		public byte* Instance;
		public int IsDefault;
		public int NumOptions;
		public CupsOption* Options;
	}

	/// <summary>cups_option_t.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct CupsOption
	{
		public byte* Name;
		public byte* Value;
	}

	/// <summary>cups_size_t: a media name and its size and margins, in hundredths of a millimetre.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct CupsSize
	{
		public fixed byte Media[128];
		public int Width;
		public int Length;
		public int Bottom;
		public int Left;
		public int Right;
		public int Top;

		/// <summary>Gets the media name (a PWG self-describing name, such as "na_letter_8.5x11in").</summary>
		public string MediaName
		{
			get
			{
				fixed (byte* p = this.Media)
				{
					return Marshal.PtrToStringUTF8((IntPtr)p) ?? string.Empty;
				}
			}
		}
	}

	/// <summary>A NUL-terminated UTF-8 copy of a string in unmanaged memory.</summary>
	private readonly ref struct Utf8
	{
		private readonly IntPtr memory;

		public Utf8(string value)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(value);
			this.memory = Marshal.AllocHGlobal(bytes.Length + 1);
			Marshal.Copy(bytes, 0, this.memory, bytes.Length);
			((byte*)this.memory)[bytes.Length] = 0;
		}

		public byte* Pointer => (byte*)this.memory;

		public void Dispose() => Marshal.FreeHGlobal(this.memory);
	}
}
