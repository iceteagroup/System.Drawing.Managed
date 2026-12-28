// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace System.Drawing.Gpu;

/// <summary>
/// The measured speeds, kept on disk between processes: a process that finds those of its computer neither measures nor
/// compiles all shaders, so the GPU is ready in a fraction of the time.
/// </summary>
/// <remarks>
/// A small text file per GPU and kind of process, in the folder of SDM's font index. Its first line names everything the
/// speeds depend on: with another driver, runtime, processor count or build of the package it is measured and written again, and
/// after <see cref="ValidDays"/> days too, because the first measurement may have met a busy computer. A file that cannot be
/// read or written is ignored. The AppContext switch <see cref="DisableSwitch"/> turns it off.
/// </remarks>
internal static class GpuSpeedCache
{
	/// <summary>The AppContext switch that turns the cache off.</summary>
	public const string DisableSwitch = "System.Drawing.Managed.DisableGpuSpeedCache";

	private const int ValidDays = 7;

	/// <summary>Gets or sets the folder of the tests.</summary>
	public static string? FolderForTests { get; set; }

	/// <summary>Reads the speeds of this computer, or returns null when they have to be measured.</summary>
	/// <param name="gpu">The GPU and its driver.</param>
	public static GpuSpeed? Load(string gpu)
	{
		try
		{
			if (GetPath(gpu) is not { } path || !File.Exists(path) || Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalDays) > ValidDays)
			{
				return null;
			}

			string[] lines = File.ReadAllLines(path);
			return lines.Length == 2 && lines[0] == Key(gpu) ? GpuSpeed.Parse(lines[1]) : null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			return null;
		}
	}

	/// <summary>Writes the speeds of this computer, at once: processes that start together never read a part.</summary>
	/// <param name="gpu">The GPU and its driver.</param>
	/// <param name="speed">The measured speeds.</param>
	public static void Save(string gpu, GpuSpeed speed)
	{
		string? temp = null;
		try
		{
			if (GetPath(gpu) is not { } path)
			{
				return;
			}

			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
			File.WriteAllLines(temp, new[] { Key(gpu), speed.ToString() });
			if (File.Exists(path))
			{
				File.Delete(path);
			}

			File.Move(temp, path);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			try
			{
				if (temp != null)
				{
					File.Delete(temp);
				}
			}
			catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	/// <summary>
	/// Returns the versions of the display drivers that Windows has installed, because Direct3D 12 does not report the
	/// driver; an empty string elsewhere (Metal reports none either, but its driver changes only with macOS).
	/// </summary>
	public static string WindowsDrivers()
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return string.Empty;
		}

		List<string> versions = new();
		try
		{
			// The device class of the display adapters: a key 0000, 0001, ... per adapter.
			using RegistryKey? adapters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
			foreach (string name in adapters?.GetSubKeyNames() ?? [])
			{
				if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out _))
				{
					using RegistryKey? adapter = adapters!.OpenSubKey(name);
					if (adapter?.GetValue("DriverVersion") is string version)
					{
						versions.Add(version);
					}
				}
			}
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
		{
			// Without it a new driver is measured after a few days.
		}

		return string.Join(" ", versions);
	}

	/// <summary>Returns the file: a process of another architecture or runtime has a CPU speed, and a file, of its own.</summary>
	private static string? GetPath(string gpu)
	{
		if (AppContext.TryGetSwitch(DisableSwitch, out bool disabled) && disabled)
		{
			return null;
		}

		string? folder = FolderForTests ?? FontIndexCache.GetFolder();
		string name = gpu.Split('\t')[0] + "\t" + RuntimeInformation.ProcessArchitecture + "\t" + Environment.Version.Major;

		// FNV-1a.
		uint hash = 2166136261;
		foreach (char c in name)
		{
			hash = (hash ^ c) * 16777619;
		}

		return folder == null ? null : Path.Combine(folder, "gpu-" + hash.ToString("x8", CultureInfo.InvariantCulture) + ".txt");
	}

	private static string Key(string gpu) => string.Join(
		"\t",
		gpu.Replace('\r', ' ').Replace('\n', ' '),
		RuntimeInformation.ProcessArchitecture.ToString(),
		RuntimeInformation.FrameworkDescription,
		RuntimeInformation.OSDescription,
		Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture),
		typeof(GpuSpeedCache).Module.ModuleVersionId.ToString(),
		typeof(Bitmap).Module.ModuleVersionId.ToString());
}
