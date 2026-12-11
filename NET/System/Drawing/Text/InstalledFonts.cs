// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Reflection;
using System.Runtime.CompilerServices;
using EngineSystemFonts = System.Drawing.Engine.Text.OpenType.SystemFonts;

namespace System.Drawing.Text;

/// <summary>
/// The installed fonts as the public API sees them: the fonts found on the system plus the fonts embedded in this
/// assembly (Liberation Sans, metric compatible with Arial, when the system has no Arial), and the cache of the faces
/// used by the layout.
/// </summary>
internal static class InstalledFonts
{
	/// <summary>The family of the embedded faces.</summary>
	internal const string EmbeddedFamily = "Liberation Sans";

	// The embedded faces (Resources/LiberationSans-*.ttf, Liberation Sans 2.1.5, unmodified, SIL Open Font License 1.1):
	// resource name, bold, italic. They replace the Arial files that were embedded before (Arial is not free to
	// redistribute). Liberation Sans has the advance widths and the vertical metrics of Arial, so the layout of text in
	// "Arial" is unchanged where the system has no Arial; only the glyph shapes differ slightly. There is no narrow
	// face (Liberation Sans Narrow exists only in old releases): "Arial Narrow" falls back to Liberation Sans, like it
	// fell back to the regular Arial face before (the embedded narrow and light Arial files were never indexed). There
	// is no light face either: weight-light requests use the regular face. With bold and italic faces, bold and italic
	// text in the fallback family is no longer simulated.
	private static readonly (string Resource, bool Bold, bool Italic)[] EmbeddedFaces =
	[
		("System.Drawing.Resources.LiberationSans-Regular.ttf", false, false),
		("System.Drawing.Resources.LiberationSans-Bold.ttf", true, false),
		("System.Drawing.Resources.LiberationSans-Italic.ttf", false, true),
		("System.Drawing.Resources.LiberationSans-BoldItalic.ttf", true, true),
	];

	private static readonly Lazy<FontCollectionIndex> LazyIndex = new(Build, LazyThreadSafetyMode.ExecutionAndPublication);

	// The resource streams of the embedded faces read in place (AddEmbedded), kept so that their memory stays valid.
	private static readonly List<UnmanagedMemoryStream> EmbeddedImages = new();

	// Weakly keyed by the face: the faces of a private font collection (and their layout faces) are collected with it.
	private static readonly ConditionalWeakTable<OpenTypeFace, LayoutFace?[]> LayoutFaces = new();

	static InstalledFonts()
	{
		// The OpenType SVG glyphs are drawn with SDM's SVG renderer (the text engine does not reference it).
		SvgGlyphTable.Renderer ??= SvgGlyphRenderer.Instance;
	}

	/// <summary>Gets the index of the installed fonts.</summary>
	public static FontCollectionIndex Index => LazyIndex.Value;

	/// <summary>
	/// Returns the layout face of a matched face, or <see langword="null"/> when the font file cannot be loaded.
	/// </summary>
	/// <param name="match">The match.</param>
	/// <returns>The layout face.</returns>
	public static LayoutFace? GetLayoutFace(FontMatch match)
	{
		OpenTypeFace face;
		try
		{
			face = match.Face.LoadFace();
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException or ArgumentException)
		{
			return null;
		}

		LayoutFace?[] slots = LayoutFaces.GetValue(face, static _ => new LayoutFace?[4]);
		int slot = (match.SimulateBold ? 1 : 0) | (match.SimulateItalic ? 2 : 0);
		LayoutFace? layoutFace = Volatile.Read(ref slots[slot]);
		if (layoutFace is null)
		{
			layoutFace = new LayoutFace(face, match.SimulateBold, match.SimulateItalic);
			layoutFace = Interlocked.CompareExchange(ref slots[slot], layoutFace, null) ?? layoutFace;
		}

		return layoutFace;
	}

	private static FontCollectionIndex Build()
	{
		FontCollectionIndex index = EngineSystemFonts.Index;

		// When the system has no Arial, the embedded Liberation Sans faces (same advance widths and vertical metrics)
		// stand in for it: "Arial" then resolves to "Liberation Sans" through the predefined alias (FontRegistry, also
		// for new FontFamily("Arial")) and the metric-compatible substitutes (FontFamily and
		// FontCollectionIndex.GetSubstitutes, for fonts and the fallback lists), so Font.Name and FontFamily.Name are
		// "Liberation Sans" (GDI+ also names the family it substituted). The faces are not renamed "Arial": that would
		// be a modified version of the fonts under another vendor's trademark, and it would hide that the text is not
		// drawn with Arial. Faces the system already has are not added twice. With Arial installed (Windows), nothing
		// is added and nothing changes.
		if (!index.ContainsFamily("Arial"))
		{
			IReadOnlyList<FontFaceInfo> installed = index.FindFamily(EmbeddedFamily);
			foreach ((string resource, bool bold, bool italic) in EmbeddedFaces)
			{
				if (!installed.Any(f => f.IsBold == bold && f.IsItalic == italic))
				{
					AddEmbedded(index, resource);
				}
			}
		}

		return index;
	}

	private static unsafe void AddEmbedded(FontCollectionIndex index, string resource)
	{
		Stream? stream = typeof(InstalledFonts).Assembly.GetManifestResourceStream(resource);
		if (stream is null)
		{
			return;
		}

		try
		{
			// The resource is part of the loaded assembly image: the font is read where it is, as an installed font is
			// read from its mapped file. Copied into arrays, the four faces were 1.6 MB of every process on a system
			// without Arial, whether it ever drew with them or not. The stream is kept (never disposed), so the image
			// it reads from stays loaded.
			if (stream is UnmanagedMemoryStream { CanRead: true, Position: 0, Length: > 0 and <= int.MaxValue } image)
			{
				index.Add(FontInfoReader.ReadData(FontData.FromPointer(image.PositionPointer, (int)image.Length)));
				lock (EmbeddedImages)
				{
					EmbeddedImages.Add(image);
				}

				return;
			}

			using (stream)
			{
				using MemoryStream ms = new();
				stream.CopyTo(ms);
				index.Add(FontInfoReader.ReadMemory(ms.GetBuffer().AsSpan(0, (int)ms.Length)));
			}
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
		{
			// The embedded fonts are part of the assembly: they cannot be malformed.
		}
	}
}
