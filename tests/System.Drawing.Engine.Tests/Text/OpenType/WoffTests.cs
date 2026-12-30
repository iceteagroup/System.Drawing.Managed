// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class WoffTests
{
	public static IEnumerable<object[]> Fonts()
	{
		foreach (string name in new[] { "DejaVuSans.ttf", "LiberationSerif-Italic.ttf", "Inter-Regular.otf", "Caladea-Regular.ttf", "JetBrainsMono-Regular.ttf" })
		{
			yield return [name];
		}
	}

	internal static void AssertSameFont(OpenTypeFace expected, OpenTypeFace actual)
	{
		Assert.Equal(expected.GlyphCount, actual.GlyphCount);
		Assert.Equal(expected.FamilyName, actual.FamilyName);
		Assert.Equal(expected.Metrics.LineSpacing, actual.Metrics.LineSpacing);
		for (int g = 0; g < expected.GlyphCount; g++)
		{
			Assert.Equal(expected.GetAdvanceWidth(g), actual.GetAdvanceWidth(g));
			Assert.Equal(expected.GetLeftSideBearing(g), actual.GetLeftSideBearing(g));
			GlyphOutline a = expected.LoadGlyphOutline(g), b = actual.LoadGlyphOutline(g);
			Assert.True(a.Verbs.SequenceEqual(b.Verbs), $"glyph {g} verbs");
			Assert.True(a.Points.SequenceEqual(b.Points), $"glyph {g} points");
			Assert.Equal(expected.GetGlyphBounds(g), actual.GetGlyphBounds(g));
		}

		for (int c = 32; c < 0x3000; c += 7)
		{
			Assert.Equal(expected.GetGlyphIndex(c), actual.GetGlyphIndex(c));
		}
	}

	[SkippableTheory]
	[MemberData(nameof(Fonts))]
	public void WoffRoundTrip(string name)
	{
		string? path = TestFonts.Find(name);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		FontFile woff = FontFile.Load(TestWoffEncoder.EncodeWoff(original));
		Assert.Equal(FontContainer.Woff, woff.Container);
		AssertSameFont(FontFile.Load(original).GetFace(0), woff.GetFace(0));
	}

	[SkippableTheory]
	[MemberData(nameof(Fonts))]
	public void Woff2RoundTripWithTransforms(string name)
	{
		string? path = TestFonts.Find(name);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		byte[] woff2 = TestWoffEncoder.EncodeWoff2(original);
		Assert.True(woff2.Length < original.Length);
		FontFile file = FontFile.Load(woff2);
		Assert.Equal(FontContainer.Woff2, file.Container);
		AssertSameFont(FontFile.Load(original).GetFace(0), file.GetFace(0));
	}

	[SkippableFact]
	public void Woff2WithoutGlyfTransform()
	{
		string? path = TestFonts.Find("Caladea-Bold.ttf");
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		AssertSameFont(FontFile.Load(original).GetFace(0), FontFile.Load(TestWoffEncoder.EncodeWoff2(original, transformGlyf: false)).GetFace(0));
	}

	[SkippableFact]
	public void Woff2Collection()
	{
		string? path = TestFonts.Find("wqy-zenhei.ttc");
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		FontFile source = FontFile.Load(original);
		FontFile decoded = FontFile.Load(TestWoffEncoder.EncodeWoff2(original));
		Assert.Equal(source.FaceCount, decoded.FaceCount);
		for (int f = 0; f < source.FaceCount; f++)
		{
			OpenTypeFace a = source.GetFace(f), b = decoded.GetFace(f);
			Assert.Equal(a.FamilyName, b.FamilyName);
			Assert.Equal(a.GlyphCount, b.GlyphCount);
			for (int g = 0; g < a.GlyphCount; g += 97)
			{
				Assert.True(a.LoadGlyphOutline(g).Points.SequenceEqual(b.LoadGlyphOutline(g).Points));
				Assert.Equal(a.GetAdvanceWidth(g), b.GetAdvanceWidth(g));
			}
		}
	}

	[Fact]
	public void TripletEncodingRoundTripsEveryClass()
	{
		var deltas = new List<(int, int)>();
		foreach (int v in new[] { 0, 1, -1, 15, 16, 17, -64, 65, 255, 256, 300, -767, 768, 769, 1279, 1280, -4095, 4096, 30000, -32767 })
		{
			foreach (int w in new[] { 0, 1, -5, 64, 65, 700, -1279, 2000, 4095, -4096, 20000 })
			{
				deltas.Add((v, w));
			}
		}

		var flags = new BeWriter();
		var glyphs = new BeWriter();
		foreach ((int dx, int dy) in deltas)
		{
			TestWoffEncoder.WriteTriplet(flags, glyphs, dx, dy, on: true);
		}

		byte[] f = flags.ToArray();
		var reader = new BigEndianReader(glyphs.ToArray());
		for (int i = 0; i < deltas.Count; i++)
		{
			Assert.Equal(deltas[i], Woff2Decoder.ReadTriplet(f[i] & 0x7F, ref reader));
		}

		Assert.Equal(0, reader.Remaining);
	}

	[Fact]
	public void UIntBase128AndUInt255()
	{
		var r = new BigEndianReader([0x3F, 0x81, 0x00, 0x8F, 0xFF, 0xFF, 0xFF, 0x7F]);
		Assert.Equal(63u, Woff2Decoder.ReadBase128(ref r));
		Assert.Equal(128u, Woff2Decoder.ReadBase128(ref r));
		Assert.Equal(uint.MaxValue, Woff2Decoder.ReadBase128(ref r));
		var bad = new BigEndianReader([0x80, 0x01]);
		try
		{
			Woff2Decoder.ReadBase128(ref bad);
			Assert.Fail("leading zero accepted");
		}
		catch (InvalidDataException)
		{
		}

		foreach (int v in new[] { 0, 252, 253, 505, 506, 761, 762, 65535 })
		{
			var w = new BeWriter();
			TestWoffEncoder.UInt255(w, v);
			var rr = new BigEndianReader(w.ToArray());
			Assert.Equal(v, Woff2Decoder.Read255UInt16(ref rr));
		}
	}

	[Fact]
	public void KnownTagTableHas63Entries()
	{
		Assert.Equal(63, Woff2Decoder.KnownTags.Length);
		Assert.Equal("glyf", Tags.ToString(Woff2Decoder.KnownTags[10]));
		Assert.Equal("Sill", Tags.ToString(Woff2Decoder.KnownTags[62]));
	}

	[SkippableFact]
	public void TruncatedOrCorruptWoffIsInvalid()
	{
		string? path = TestFonts.Find("Caladea-Regular.ttf");
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] woff2 = TestWoffEncoder.EncodeWoff2(File.ReadAllBytes(path));
		Assert.Throws<InvalidDataException>(() => FontFile.Load(woff2.AsSpan(0, woff2.Length / 2).ToArray()));
		// Declared original length of the first table one byte larger than its data decompresses to.
		byte[] woff = TestWoffEncoder.EncodeWoff(File.ReadAllBytes(path));
		woff[44 + 15]++;
		Assert.Throws<InvalidDataException>(() => FontFile.Load(woff));
	}

	[SkippableFact]
	public void RealWoff2FileDecodes()
	{
		// A WOFF2 file produced by a third-party encoder (Google's woff2), when present on the machine.
		string path = "/mnt/skills/examples/morning/assets/fonts/fraunces-latin-600-normal.woff2";
		if (!File.Exists(path))
		{
			throw new SkipException("The font of the test is not installed.");
		}

		FontFile file = FontFile.Load(File.ReadAllBytes(path));
		OpenTypeFace face = file.GetFace(0);
		Assert.Contains("Fraunces", face.FamilyName + face.TypographicFamilyName + face.FullName, StringComparison.OrdinalIgnoreCase);
		int checkedGlyphs = 0;
		for (int g = 0; g < face.GlyphCount; g++)
		{
			GlyphOutline o = face.LoadGlyphOutline(g);
			if (o.IsEmpty || face.Glyf!.IsComposite(g))
			{
				continue;
			}

			// Reconstructed boxes (explicit, or computed from the decoded points) must match the decoded points' box or
			// the exact curve box: a wrong triplet decoding would move points away from the encoder's stored boxes.
			RectangleF box = face.GetGlyphBounds(g);
			static bool Near(RectangleF a, RectangleF b)
				=> Math.Abs(a.Left - b.Left) <= 1 && Math.Abs(a.Right - b.Right) <= 1 && Math.Abs(a.Top - b.Top) <= 1 && Math.Abs(a.Bottom - b.Bottom) <= 1;
			Assert.True(Near(box, o.ControlBounds) || Near(box, o.Bounds), $"glyph {g}: {box} vs {o.ControlBounds} / {o.Bounds}");
			checkedGlyphs++;
		}

		Assert.True(checkedGlyphs > 50);
		GlyphOutline a = face.GetGlyphOutline(face.GetGlyphIndex('a'));
		Assert.InRange(a.Bounds.Width, 0.3F * face.UnitsPerEm, face.GetAdvanceWidth(face.GetGlyphIndex('a')));
	}
}
