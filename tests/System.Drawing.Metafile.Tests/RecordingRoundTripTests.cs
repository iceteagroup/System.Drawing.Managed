// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using DrawingCorpus.Cases;
using Xunit;
using Xunit.Abstractions;

namespace SdmMetafileTests;

/// <summary>
/// The main test of metafile recording: every script recorded into a metafile and played back by SDM gives the pixels
/// of the same script drawn directly.
/// </summary>
public class RecordingRoundTripTests
{
	private readonly ITestOutputHelper output;

	/// <summary>
	/// Initializes a new instance of the <see cref="RecordingRoundTripTests"/> class.
	/// </summary>
	/// <param name="output">The test output.</param>
	public RecordingRoundTripTests(ITestOutputHelper output) => this.output = output;

	/// <summary>Gets the names of the scripts.</summary>
	public static IEnumerable<object[]> Scripts => MetafileRecordingScripts.All.Select(s => new object[] { s.Name });

	[Theory]
	[MemberData(nameof(Scripts))]
	public void RecordedScript_PlaysLikeTheDirectDrawing(string name)
	{
		Action<Graphics> draw = MetafileRecordingScripts.All.First(s => s.Name == name).Draw;
		int[] direct = RecordingTestUtil.DrawDirect(draw);
		int[] played = RecordingTestUtil.RecordAndPlay(draw);
		(int count, int max) = RecordingTestUtil.Compare(direct, played);
		this.output.WriteLine($"{name}: {count} pixels differ by more than 2, max {max}");
		Assert.True(count <= AllowedDifferences(name), $"{name}: {count} pixels differ (max {max})");
	}

	/// <summary>
	/// The record types GDI+ 10.0.26100 writes for some scripts (the metafiles/record-* corpus goldens): state records when
	/// a setter changes the state, at that point; world transformations as the operations that were called; no records
	/// for a restore; DrawImagePoints for every DrawImage; no string format object without a format.
	/// </summary>
	public static IEnumerable<object[]> GdiPlusTypes => new[]
	{
		new object[] { "clear", "1 4001 4009 4032 4009 4031 400A 4002 E" },
#if NET9_0_OR_GREATER
		// System.Drawing.Common 9.0 also records HighQuality after AntiAlias (goldens gdiplus/v1-net9).
		new object[] { "antialias", "1 4001 401E 400E 401E 400E 401E 400E 401E 400E 4022 400E 4022 401E 400E 4002 E" },
#else
		new object[] { "antialias", "1 4001 401E 400E 401E 400E 400E 401E 400E 4022 400E 4022 401E 400E 4002 E" },
#endif
		new object[] { "polygons", "1 4001 400C 400C 401E 400C 4002 E" },
		new object[] { "ellipses", "1 4001 400E 4008 400F 401E 400E 4008 400F 400E 400F 4002 E" },
		new object[] { "pies-arcs", "1 4001 401E 4010 4008 4011 4008 4012 4012 4010 4011 4002 E" },
		new object[] { "transforms", "1 4001 402D 400A 402F 400A 402E 400E 402A 4008 400B 402C 4010 402B 402D 400A 4002 E" },
		new object[] { "page-units", "1 4001 4030 400A 4030 4030 400E 4030 4030 4008 400B 4030 4030 400A 4030 4030 4008 401C 4002 E" },
		new object[] { "clip-path-region", "1 4001 401E 4008 4033 400A 4008 4034 400A 4008 4034 402F 4032 400A 4002 E" },
		new object[] { "save-restore", "1 4001 402D 4025 401E 4032 402F 400E 4025 402E 400A 4026 400A 4026 400E 4025 402D 4025 4026 400A 4002 E" },
		new object[] { "containers", "1 4001 402D 4032 401E 4028 400E 402F 4032 4028 402E 400A 4029 400E 4029 400E 4002 E" },
		new object[] { "container-mapping", "1 4001 4027 400E 4008 400B 4029 4030 4027 400A 400E 4029 4030 400A 4002 E" },
		new object[] { "text", "1 4001 4008 401C 4008 401C 401F 4008 401C 401F 4008 401C 401F 4020 4008 4008 401C 401C 4002 E" },
		new object[] { "images", "1 4001 4008 401B 401B 4021 401B 4021 401B 401B 4008 401B 4002 E" },
	};

	[Theory]
	[MemberData(nameof(GdiPlusTypes))]
	public void RecordedScript_HasTheRecordTypesOfGdiPlus(string name, string expected)
	{
		Action<Graphics> draw = MetafileRecordingScripts.All.First(s => s.Name == name).Draw;
		using System.Drawing.Imaging.Metafile metafile = new(new MemoryStream(RecordingTestUtil.Record(draw)));
		System.Text.StringBuilder types = new();
		using Bitmap scratch = new(8, 8);
		using Graphics g = Graphics.FromImage(scratch);
		g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
		{
			types.Append(((int)type).ToString("X", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
			return true;
		});
		Assert.Equal(expected, types.ToString().TrimEnd());
	}

	/// <summary>Returns the number of pixels a script may differ by (documented semantic differences only).</summary>
	private static int AllowedDifferences(string name) => name switch
	{
		// [MS-EMFPLUS] image attributes and texture brushes keep no colour adjustments: the colour matrix of the
		// texture brush is baked into its image, which PNG stores unpremultiplied (rounding of translucent texels).
		"texture" => 40,
		_ => 0,
	};
}
