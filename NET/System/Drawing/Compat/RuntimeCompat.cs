// Copyright (c) Ice Tea Group LLC.

#if !NET
using System.Diagnostics;
#endif
using System.Text;

namespace System.Drawing;

/// <summary>
/// Members of <see cref="Encoding"/>, <see cref="Environment"/> and <see cref="GC"/> that .NET Framework lacks: on .NET
/// they are the BCL members.
/// </summary>
internal static class RuntimeCompat
{
#if !NET
	private static readonly Encoding Latin1Encoding = Encoding.GetEncoding(28591);
#endif

	/// <summary>Gets the ISO-8859-1 encoding (<c>Encoding.Latin1</c>).</summary>
	public static Encoding Latin1
#if NET
		=> Encoding.Latin1;
#else
		=> Latin1Encoding;
#endif

	/// <summary>Gets a monotonic count of milliseconds (<c>Environment.TickCount64</c>; on .NET Framework from <c>Stopwatch</c>).</summary>
	public static long TickCount64
#if NET
		=> Environment.TickCount64;
#else
		=> (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency));
#endif

	/// <summary>Gets the memory information of the last garbage collection (<c>GC.GetGCMemoryInfo</c>).</summary>
	/// <returns>The information; on .NET Framework the physical memory of the machine.</returns>
	public static GCMemoryInfo GetGCMemoryInfo()
#if NET
		=> GC.GetGCMemoryInfo();
#else
		=> GCMemoryInfo.Current();
#endif
}
