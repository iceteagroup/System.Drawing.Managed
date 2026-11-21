// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Threading.Tasks;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>
/// The dictionary-based word segmentation of Thai, Lao, Khmer and Myanmar (<see cref="DictionaryWordBreaker"/>,
/// <see cref="WordDictionary"/>) and its break opportunities in <see cref="LineBreaker"/>. The expected words are those
/// of the embedded word lists, and agree with the line breaks of Chromium.
/// </summary>
public class DictionaryWordBreakerTests
{
	public static TheoryData<string, string> Sentences => new()
	{
		{ "Thai", "ภาษา|ไทย|เป็น|ภาษา|ที่|ไม่มี|การ|เว้น|วรรค|ระหว่าง|คำ" },
		{ "Thai", "กรุงเทพมหานคร|เป็น|เมือง|หลวง|ของ|ประเทศไทย" },
		{ "Thai", "คอมพิวเตอร์|เครื่อง|นี้|ทำงาน|ได้|เร็ว|กว่า|เครื่อง|เก่า|มาก" },
		{ "Lao", "ພາສາ|ລາວ|ເປັນ|ພາສາ|ທາງການ|ຂອງ|ສາທາລະນະລັດ|ປະຊາທິປະໄຕ|ປະຊາຊົນ|ລາວ" },
		{ "Lao", "ມື້|ນີ້|ອາກາດ|ດີ|ຫຼາຍ|ພວກ|ເຮົາ|ຈຶ່ງ|ໄປ|ທ່ຽວ|ນຳ|ກັນ" },
		{ "Khmer", "ថ្ងៃ|នេះ|អាកាស|ធាតុ|ល្អ|ណាស់" },
		{ "Khmer", "សិស្ស|ទាំង|អស់|ត្រូវ|ធ្វើ|កិច្ច|ការ|ផ្ទះឱ្យ|បាន|រួចរាល់" },
		{ "Myanmar", "ကျောင်းသား|အားလုံး|အိမ်စာ|ကို|ပြီး|အောင်|လုပ်|ရ|မည်" },
		{ "Myanmar", "ယနေ့|ရာသီဥတု|သာယာ|သောကြောင့်|ကျွန်ုပ်|တို့|ကမ်းခြေ|သို့|သွား|ကြ|သည်" },
	};

	[Theory]
	[MemberData(nameof(Sentences))]
	public void SegmentsIntoDictionaryWords(string scriptName, string expected)
	{
		var script = (UnicodeScript)Enum.Parse(typeof(UnicodeScript), scriptName);
		string text = expected.Replace("|", string.Empty);
		Assert.Equal(expected, Segment(text, script));
		foreach (char c in text)
		{
			Assert.Equal(script, DictionaryWordBreaker.GetDictionaryScript(c));
		}
	}

	[Theory]
	[InlineData("Thai", "ภาษา", "ไทย", "ประเทศไทย")]
	[InlineData("Lao", "ພາສາ", "ລາວ", "ປະເທດ")]
	[InlineData("Khmer", "ភាសា", "ខ្មែរ", "កម្ពុជា")]
	[InlineData("Myanmar", "မြန်မာ", "စကား", "ကျောင်းသား")]
	public void WordListsContainTheirWords(string scriptName, string a, string b, string c)
	{
		var script = (UnicodeScript)Enum.Parse(typeof(UnicodeScript), scriptName);
		WordDictionary dictionary = WordDictionary.Get(script)!;
		Assert.True(dictionary.Count > 10000);
		Assert.True(dictionary.Contains(a));
		Assert.True(dictionary.Contains(b));
		Assert.True(dictionary.Contains(c));
		Assert.False(dictionary.Contains(a + a + a + b));
		Assert.False(dictionary.Contains("abc"));
		Assert.Same(dictionary, WordDictionary.Get(script));
		Assert.Null(WordDictionary.Get(UnicodeScript.Latin));
	}

	[Fact]
	public void MatchesEveryWordAtTheStartOfTheText()
	{
		WordDictionary thai = WordDictionary.Get(UnicodeScript.Thai)!;
		Span<int> lengths = stackalloc int[16];
		int n = thai.Match("ประเทศไทยมี", lengths);

		// Among others ประเทศ and ประเทศไทย, shortest first.
		Assert.Contains(6, lengths.Slice(0, n).ToArray());
		Assert.Contains(9, lengths.Slice(0, n).ToArray());
		for (int i = 1; i < n; i++)
		{
			Assert.True(lengths[i] > lengths[i - 1]);
		}
	}

	[Fact]
	public void NeverBreaksBeforeMarksDependentVowelsOrRepetitionMarks()
	{
		string[] texts =
		[
			"นายสมชายพบกับมิสเตอร์จอห์นสันที่โรงแรม",
			"คุณวิลเลียมส์ทำงานที่ฮาร์วาร์ดมานาน",
			"ลาวໄປທ່ຽວບູດາເປັສເມື່ອປີກາຍ",
			"ក្រុមហ៊ុនម៉ៃក្រូសូហ្វបានប្រកាសផលិតផលថ្មី",
			"ကျွန်ုပ်သည်ရှိတ်စပီးယား၏စာအုပ်များကိုဖတ်သည်",
			"สวัสดีครับกขคงจฉชซ",
		];
		foreach (string text in texts)
		{
			var breaks = new LineBreakKind[text.Length + 1];
			LineBreaker.GetBreakOpportunities(text, breaks);
			for (int i = 1; i < text.Length; i++)
			{
				if (breaks[i] == LineBreakKind.None)
				{
					continue;
				}

				UnicodeCategory gc = UnicodeProperties.GetGeneralCategory(text[i]);
				Assert.False(gc is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark, $"{text} at {i}");
				Assert.False(text[i] is '\u0E30' or '\u0E32' or '\u0E33' or '\u0E46' or '\u0E2F' or '\u0EB0' or '\u0EB2' or '\u0EB3', $"{text} at {i}");
				Assert.False(text[i - 1] is >= '\u0E40' and <= '\u0E44' || text[i - 1] is >= '\u0EC0' and <= '\u0EC4', $"{text} at {i}");
				Assert.False(text[i - 1] is '\u17D2' or '\u1039', $"{text} at {i}");
			}
		}
	}

	[Fact]
	public void RepetitionMarksStayWithTheirWord()
	{
		Assert.Equal("เด็กๆ", Segment("เด็กๆ", UnicodeScript.Thai));
		Assert.Equal("เปิด|งานฯ", Segment("เปิดงานฯ", UnicodeScript.Thai));
	}

	[Fact]
	public void LineBreakerAddsWordBoundariesInsideComplexContextRuns()
	{
		const string text = "Thai: ภาษาไทยเป็นภาษา 2024 ok";
		var breaks = new LineBreakKind[text.Length + 1];
		LineBreaker.GetBreakOpportunities(text, breaks, CssLineBreakTailoring.Instance);
		int start = text.IndexOf('\u0E20');
		Assert.Equal(LineBreakKind.Allowed, breaks[start]);
		Assert.Equal(LineBreakKind.Allowed, breaks[start + 4]);
		Assert.Equal(LineBreakKind.Allowed, breaks[start + 7]);
		Assert.Equal(LineBreakKind.Allowed, breaks[start + 11]);
		Assert.Equal(LineBreakKind.None, breaks[start + 1]);
		Assert.Equal(LineBreakKind.None, breaks[start + 2]);
		Assert.Equal(LineBreakKind.None, breaks[text.IndexOf('h')]);
		Assert.Equal(LineBreakKind.Mandatory, breaks[text.Length]);
	}

	[Fact]
	public void LoadsConcurrently()
	{
		var results = new string[16];
		Parallel.For(0, results.Length, i =>
		{
			results[i] = Segment("ภาษาไทยเป็นภาษาที่ไม่มีการเว้นวรรค", UnicodeScript.Thai);
		});
		Assert.All(results, r => Assert.Equal("ภาษา|ไทย|เป็น|ภาษา|ที่|ไม่มี|การ|เว้น|วรรค", r));
	}

	private static string Segment(string text, UnicodeScript script)
	{
		var boundaries = new List<int>();
		DictionaryWordBreaker.Segment(text, script, boundaries);
		var parts = new List<string>();
		int previous = 0;
		foreach (int b in boundaries)
		{
			parts.Add(text.Substring(previous, b - previous));
			previous = b;
		}

		parts.Add(text.Substring(previous));
		return string.Join("|", parts);
	}
}
