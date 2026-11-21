// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System;

/// <summary>
/// The part of the <c>GCMemoryInfo</c> of .NET that SDM reads, for .NET Framework: the physical memory of the machine
/// (GlobalMemoryStatusEx), with the high-load threshold of the .NET GC (90% of it).
/// </summary>
internal readonly struct GCMemoryInfo
{
	private GCMemoryInfo(long total, long load)
	{
		this.TotalAvailableMemoryBytes = total;
		this.MemoryLoadBytes = load;
		this.HighMemoryLoadThresholdBytes = total / 10 * 9;
	}

	/// <summary>Gets the memory available to the process (0 when unknown).</summary>
	public long TotalAvailableMemoryBytes { get; }

	/// <summary>Gets the memory in use on the machine.</summary>
	public long MemoryLoadBytes { get; }

	/// <summary>Gets the memory load from which the GC counts memory as high.</summary>
	public long HighMemoryLoadThresholdBytes { get; }

	/// <summary>Reads the current memory status.</summary>
	/// <returns>The information; zeros when the status is not available.</returns>
	public static GCMemoryInfo Current()
	{
		MemoryStatusEx status = new() { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
		try
		{
			if (Environment.OSVersion.Platform == PlatformID.Win32NT && GlobalMemoryStatusEx(ref status))
			{
				long total = (long)Math.Min(status.TotalPhys, (ulong)long.MaxValue);
				long available = (long)Math.Min(status.AvailPhys, (ulong)long.MaxValue);
				return new GCMemoryInfo(total, total - available);
			}
		}
		catch (EntryPointNotFoundException)
		{
		}
		catch (DllNotFoundException)
		{
		}

		return default;
	}

	[DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

	[StructLayout(LayoutKind.Sequential)]
	private struct MemoryStatusEx
	{
		public uint Length;
		public uint MemoryLoad;
		public ulong TotalPhys;
		public ulong AvailPhys;
		public ulong TotalPageFile;
		public ulong AvailPageFile;
		public ulong TotalVirtual;
		public ulong AvailVirtual;
		public ulong AvailExtendedVirtual;
	}
}
