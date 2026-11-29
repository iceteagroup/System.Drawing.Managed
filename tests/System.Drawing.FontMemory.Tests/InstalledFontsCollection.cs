// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.FontMemory.Tests;

/// <summary>
/// The installed fonts of the tests: a directory with the largest CJK collection of the OS and a symbol font, set
/// before the first use of the installed fonts (the process builds their index once).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class InstalledFontsCollection : ICollectionFixture<InstalledFontsCollection.Fonts>
{
	public const string Name = "Installed fonts";

	/// <summary>The font directory, or the reason it is missing.</summary>
	public sealed class Fonts : IDisposable
	{
		public Fonts()
		{
			string? cjk = FindCjkCollection();
			string? symbols = FindSymbolFont();
			if (cjk is null || symbols is null)
			{
				this.Missing = $"no large CJK font ({cjk}) or no DejaVu Sans / Segoe UI Symbol ({symbols}) installed";
				return;
			}

			this.Directory = Path.Combine(Path.GetTempPath(), "sdm-fontmemory-" + Guid.NewGuid().ToString("N"));
			IO.Directory.CreateDirectory(this.Directory);
			this.CjkSize = new FileInfo(cjk).Length;
			this.Cjk = Path.Combine(this.Directory, Path.GetFileName(cjk));
			this.Symbols = Path.Combine(this.Directory, Path.GetFileName(symbols));
			File.Copy(cjk, this.Cjk);
			File.Copy(symbols, this.Symbols);

			// As a host at startup: the font directories, then the first text. No index cache for a throwaway directory.
			AppContext.SetSwitch(FontIndexCache.DisableSwitch, true);
			FontDirectories.SetSystemDirectories([this.Directory]);
			Engine.Text.OpenType.SystemFonts.Reset();
		}

		public string? Missing { get; }

		public string? Directory { get; }

		public string Cjk { get; } = string.Empty;

		public long CjkSize { get; }

		public string Symbols { get; } = string.Empty;

		public void Dispose()
		{
			// The mapped files stay open: Linux deletes them when the process ends.
			if (this.Directory is not null)
			{
				try
				{
					IO.Directory.Delete(this.Directory, recursive: true);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
				}
			}
		}

		/// <summary>The font files of the OS.</summary>
		public static IEnumerable<string> OSFontFiles() => FontDirectories.EnumerateFontFiles(FontDirectories.GetOSDirectories());

		/// <summary>
		/// The largest installed file (at least 5 MB) with a regular face of a family the fallback takes for Han (Noto
		/// Sans CJK, WenQuanYi Zen Hei, Microsoft YaHei, SimSun...): a CJK collection.
		/// </summary>
		private static string? FindCjkCollection()
		{
			string[] han = FontScriptMap.GetFallbackList(ScriptClass.Han);
			return OSFontFiles()
				.Where(f => new FileInfo(f).Length > (5L << 20))
				.OrderByDescending(f => new FileInfo(f).Length)
				.FirstOrDefault(f => Read(f).Any(face => !face.IsBold && !face.IsItalic && face.MayHaveGlyph(0x4E16)
					&& face.FamilyNames.Concat(face.TypographicFamilyNames).Any(n => han.Contains(n, StringComparer.OrdinalIgnoreCase))));
		}

		/// <summary>DejaVu Sans (Linux) or Segoe UI Symbol (Windows), with every symbol of the tests.</summary>
		private static string? FindSymbolFont() => OSFontFiles()
			.Where(f => Path.GetFileName(f) is "DejaVuSans.ttf" or "seguisym.ttf")
			.FirstOrDefault(f => Read(f).Any(face => FallbackMemoryTests.Symbols.Where(c => c > 0x7F && c != ' ').All(c => face.MayHaveGlyph(c))));

		private static IReadOnlyList<FontFaceInfo> Read(string path)
		{
			try
			{
				return FontInfoReader.ReadFile(path, map: false);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException)
			{
				return [];
			}
		}
	}
}
