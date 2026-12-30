// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Text.OpenType;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// Randomized mutations (fixed seeds) of valid fonts: parsing and using the result may only throw
/// <see cref="InvalidDataException"/> or <see cref="NotSupportedException"/>, and must never hang.
/// </summary>
public class MutationTests
{
	private readonly ITestOutputHelper output;

	public MutationTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	public static IEnumerable<object[]> Inputs()
	{
		yield return ["builder-ttf", 600];
		yield return ["builder-cff", 400];
		yield return ["builder-cff2", 300];
		yield return ["builder-cid", 300];
		yield return ["Caladea-Regular.ttf", 600];
		yield return ["Loma.otf", 400];
		yield return ["woff:Caladea-Bold.ttf", 300];
		yield return ["woff2:Caladea-Italic.ttf", 500];
		yield return ["woff2:DejaVuSansMono.ttf", 200];
		yield return ["woff2-stream:Caladea-Italic.ttf", 600];
		yield return ["woff2-stream:LiberationMono-Regular.ttf", 150];
	}

	private static byte[]? Load(string name)
	{
		switch (name)
		{
			case "builder-ttf":
			{
				TestFontBuilder b = TrueTypeTests.Basic();
				b.ExtraTables["GPOS"] = LayoutTests.BuildGpos();
				b.ExtraTables["GSUB"] = LayoutTests.BuildGsub();
				b.ExtraTables["kern"] = LayoutTests.BuildWindowsKern((1, 2, -10), (3, 4, 5));
				return b.Build();
			}

			case "builder-cff":
			{
				TestFontBuilder b = TrueTypeTests.Basic();
				var local = new[] { CharString.Parse("10 0 rlineto return"), CharString.Parse("0 10 10 0 10 10 0 10 rrcurveto return") };
				var global = new[] { CharString.Parse("-107 callsubr -106 callsubr return") };
				b.CffTable = TestCffBuilder.Build(
					Enumerable.Range(0, b.Glyphs.Count).Select(i => CharString.Parse(i switch
					{
						1 => "50 0 0 rmoveto -107 callgsubr 10 hstem 20 vstem hintmask 0xC0 5 5 rlineto endchar",
						2 => "0 0 rmoveto 10 0 10 5 10 0 10 0 10 -5 10 0 50 flex 3 4 add 2 mul dup rlineto endchar",
						3 => "0 0 rmoveto 10 10 10 10 10 10 10 15 hvcurveto 10 1 10 4 10 10 10 -5 10 hflex1 endchar",
						4 => "100 5 7 65 194 endchar",
						_ => "endchar",
					})).ToArray(),
					global,
					local,
					charsetSids: Enumerable.Range(0, b.Glyphs.Count).Select(i => i == 1 ? 34 : i == 2 ? 125 : 300 + i).ToArray());
				return b.Build();
			}

			case "builder-cff2":
			{
				TestFontBuilder b = TrueTypeTests.Basic();
				b.Cff2 = true;
				b.CffTable = TestCffBuilder.BuildCff2(
					Enumerable.Range(0, b.Glyphs.Count).Select(i => CharString.Parse(i == 1 ? "0 vsindex 5 6 rmoveto 10 20 1 2 3 4 2 blend rlineto -107 callsubr" : "0 0 rmoveto 10 0 rlineto")).ToArray(),
					regions: 2,
					localSubrs: [CharString.Parse("0 10 rlineto")]);
				return b.Build();
			}

			case "builder-cid":
			{
				TestFontBuilder b = TrueTypeTests.Basic();
				var fd0 = new[] { CharString.Parse("1 0 rlineto return") };
				var fd1 = new[] { CharString.Parse("0 1 rlineto return") };
				byte[] fdSelect = new BeWriter().U8(3).U16(2).U16(0).U8(1).U16(4).U8(0).U16((ushort)b.Glyphs.Count).ToArray();
				b.CffTable = TestCffBuilder.Build(
					Enumerable.Range(0, b.Glyphs.Count).Select(i => CharString.Parse("0 0 rmoveto -107 callsubr endchar")).ToArray(),
					fdLocalSubrs: [fd0, fd1],
					fdSelect: fdSelect);
				return b.Build();
			}
		}

		string file = name.Contains(':', StringComparison.Ordinal) ? name.Split(':')[1] : name;
		if (name.StartsWith("woff2-stream:", StringComparison.Ordinal))
		{
			return TestFonts.Find(file) is { } p ? TestWoffEncoder.EncodeWoff2(File.ReadAllBytes(p)) : null;
		}

		string? path = TestFonts.Find(file);
		if (path is null)
		{
			return null;
		}

		byte[] data = File.ReadAllBytes(path);
		return name.StartsWith("woff2:", StringComparison.Ordinal) ? TestWoffEncoder.EncodeWoff2(data)
			: name.StartsWith("woff:", StringComparison.Ordinal) ? TestWoffEncoder.EncodeWoff(data)
			: data;
	}

	/// <summary>Uses a font the way the engine will: names, metrics, mapping, outlines, kerning, ligatures.</summary>
	internal static void Exercise(byte[] data)
	{
		FontFile file = FontFile.Load(data);
		for (int f = 0; f < file.FaceCount; f++)
		{
			OpenTypeFace face = file.GetFace(f);
			_ = face.FamilyName + face.SubfamilyName + face.FullName;
			_ = face.Metrics.LineSpacing;
			_ = face.IsBold;
			_ = face.Fvar;
			_ = face.Gasp?.GetBehavior(10);
			face.Cmap.Preferred?.Enumerate((c, g) => { }, 2000);
			var glyphs = new List<int>();
			foreach (int c in "AOVDCMLR fié一".Select(x => (int)x).Append(0x1F600))
			{
				glyphs.Add(face.GetGlyphIndex(c));
				_ = face.GetGlyphIndex(c, 0xFE0F);
			}

			int count = Math.Min(face.GlyphCount, 48);
			for (int g = 0; g < count; g++)
			{
				glyphs.Add(g);
			}

			foreach (int g in glyphs)
			{
				try
				{
					face.LoadGlyphOutline(g);
				}
				catch (InvalidDataException)
				{
				}

				_ = face.GetGlyphOutline(g);
				_ = face.GetGlyphBounds(g);
				_ = face.GetAdvanceWidth(g);
				_ = face.GetLeftSideBearing(g);
				_ = face.GetAdvanceHeight(g);
				_ = face.GetGlyphName(g);
			}

			for (int i = 0; i + 1 < glyphs.Count; i++)
			{
				_ = face.GetKerning(glyphs[i], glyphs[i + 1]);
			}

			if (face.Gsub is { } gsub)
			{
				foreach (int lookup in gsub.GetFeatureLookups(Tags.LigaFeature).Concat(gsub.GetFeatureLookups(Tags.Make("smcp"))))
				{
					gsub.TryLigature(lookup, glyphs.ToArray(), out _, out _);
					gsub.TrySubstituteSingle(lookup, glyphs[0], out _);
				}
			}
		}

		FontInfoReader.ReadMemory(data);
	}

	[SkippableTheory]
	[MemberData(nameof(Inputs))]
	public void MutatedFontsOnlyThrowExpectedExceptions(string name, int mutations)
	{
		byte[]? original = Load(name);
		if (original is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Exercise(original);
		var random = new Random(name.Length * 7919);
		byte[]? source = name.StartsWith("woff2-stream:", StringComparison.Ordinal) ? File.ReadAllBytes(TestFonts.Find(name.Split(':')[1])!) : null;
		int rejected = 0;
		var total = Stopwatch.StartNew();
		long slowest = 0;
		for (int i = 0; i < mutations; i++)
		{
			// woff2-stream: mutate the decompressed WOFF2 stream (transformed glyf, hmtx) and recompress it, so the
			// mutations reach the table reconstruction instead of stopping at the Brotli decoder.
			byte[] data = source is not null ? TestWoffEncoder.EncodeWoff2(source, mutateStream: raw => Mutate(raw, random)) : Mutate(original, random);
			var sw = Stopwatch.StartNew();
			try
			{
				Exercise(data);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
			{
				rejected++;
			}
			catch (Exception ex)
			{
				Assert.Fail($"Mutation {i} of {name} threw {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
			}

			slowest = Math.Max(slowest, sw.ElapsedMilliseconds);
			Assert.True(sw.ElapsedMilliseconds < 30_000, $"Mutation {i} of {name} took {sw.ElapsedMilliseconds} ms");
		}

		this.output.WriteLine($"{name}: {mutations} mutations, {rejected} rejected, slowest {slowest} ms, total {total.ElapsedMilliseconds} ms");
	}

	private static byte[] Mutate(byte[] original, Random random)
	{
		byte[] data = (byte[])original.Clone();
		int kind = random.Next(6);

		// Bias towards the start of the file (headers, directories, small tables) where structure lives.
		int Offset() => random.Next(4) == 0 ? random.Next(data.Length) : random.Next(Math.Min(data.Length, 4096));
		switch (kind)
		{
			case 0:
				for (int k = random.Next(1, 9); k > 0; k--)
				{
					data[Offset()] ^= (byte)(1 << random.Next(8));
				}

				break;

			case 1:
				for (int k = random.Next(1, 5); k > 0; k--)
				{
					data[Offset()] = (byte)random.Next(256);
				}

				break;

			case 2:
			{
				int o = Offset() & ~1;
				ushort[] interesting = [0, 1, 0x7FFF, 0x8000, 0xFFFF, 0xFFFE, 0x0100, 0x00FF];
				ushort v = interesting[random.Next(interesting.Length)];
				if (o + 1 < data.Length)
				{
					data[o] = (byte)(v >> 8);
					data[o + 1] = (byte)v;
				}

				break;
			}

			case 3:
			{
				int o = Offset() & ~3;
				uint[] interesting = [0, 0xFFFFFFFF, 0x7FFFFFFF, 0x80000000, (uint)data.Length, (uint)data.Length - 1, 0x00010000];
				uint v = interesting[random.Next(interesting.Length)];
				if (o + 3 < data.Length)
				{
					data[o] = (byte)(v >> 24);
					data[o + 1] = (byte)(v >> 16);
					data[o + 2] = (byte)(v >> 8);
					data[o + 3] = (byte)v;
				}

				break;
			}

			case 4:
				return data.AsSpan(0, random.Next(data.Length)).ToArray();

			default:
			{
				// Copy a run of bytes from elsewhere in the file (keeps plausible values).
				int len = random.Next(2, 32);
				int from = random.Next(Math.Max(1, data.Length - len));
				int to = Offset();
				for (int k = 0; k < len && to + k < data.Length && from + k < data.Length; k++)
				{
					data[to + k] = original[from + k];
				}

				break;
			}
		}

		return data;
	}
}
