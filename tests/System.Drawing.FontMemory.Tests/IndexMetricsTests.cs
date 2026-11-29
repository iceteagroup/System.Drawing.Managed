// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.FontMemory.Tests;

/// <summary>
/// The GDI metrics of the installed faces come from the font index: <see cref="FontFamily.GetEmHeight"/> or
/// <see cref="Font.Height"/> on every family of a font list or dialog loaded every face.
/// </summary>
[Collection(InstalledFontsCollection.Name)]
public sealed class IndexMetricsTests
{
	private readonly ITestOutputHelper output;

	public IndexMetricsTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void IndexMetricsEqualTheMetricsOfTheLoadedFace()
	{
		// An index of its own: the installed-font index of the process is the directory of the collection fixture.
		FontCollectionIndex index = Engine.Text.OpenType.SystemFonts.Build(FontDirectories.GetOSDirectories());
		int compared = 0, withoutMetrics = 0;
		foreach (FontFaceInfo info in index.Faces)
		{
			if (info.Metrics is not { } indexed)
			{
				withoutMetrics++;
				continue;
			}

			OpenTypeFace face;
			try
			{
				face = info.LoadFace();
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException)
			{
				continue;
			}

			foreach (PropertyInfo p in typeof(GdiFontMetrics).GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				Assert.True(Equals(p.GetValue(indexed), p.GetValue(face.Metrics)), $"{info}: {p.Name} {p.GetValue(indexed)} in the index, {p.GetValue(face.Metrics)} loaded");
			}

			compared++;
		}

		this.output.WriteLine($"{compared} faces compared, {withoutMetrics} without index metrics (variable instances)");
		Assert.True(compared > 0 || !index.Faces.Any());
	}

	[Fact]
	public void FamilyMetricsAndFontHeightLoadNoFile()
	{
		// Every font file of the OS in a collection of its own (lazily loaded, as installed fonts).
		using PrivateFontCollection collection = new();
		foreach (string file in InstalledFontsCollection.Fonts.OSFontFiles())
		{
			try
			{
				collection.AddFontFile(file);
			}
			catch (Exception ex) when (ex is FileNotFoundException or ArgumentException or ExternalException)
			{
			}
		}

		FontFamily[] families = collection.Families;
		if (families.Length == 0)
		{
			this.output.WriteLine("Skipped: no font files installed");
			return;
		}

		foreach (FontFamily family in families)
		{
			foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
			{
				_ = family.GetEmHeight(style) + family.GetCellAscent(style) + family.GetCellDescent(style) + family.GetLineSpacing(style);
			}

			using Font font = new(family, 10);
			_ = font.Height;
			_ = font.GetHeight(96);
		}

		// Only faces without index metrics (named instances of variable fonts: MVAR) may be loaded.
		IReadOnlyList<FontFaceInfo> faces = families[0].Index.Faces;
		FontFaceInfo[] loaded = faces.Where(f => f.Handle.IsLoaded).ToArray();
		this.output.WriteLine($"{families.Length} families, {faces.Count} faces, {loaded.Length} loaded");
		Assert.All(loaded, f => Assert.True(
			faces.Any(o => o.Handle == f.Handle && o.Metrics is null),
			$"{f} was loaded for its metrics"));
	}
}
