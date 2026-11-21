// Copyright (c) Ice Tea Group LLC.

using System.Security.Cryptography;
using Xunit;

namespace System.Drawing.Icons.Tests;

/// <summary>
/// The embedded icon artwork (<c>Resources/Icons</c>, written by <c>tools/IconArt</c>): every image of every icon
/// decodes to the same pixels as when it was first drawn. The hashes were taken from the first version of the files
/// (16, 24 and 32 pixels as DIBs); re-encoding an image (for example as PNG) must not change a single pixel.
/// </summary>
public class IconArtworkTests
{
	private static readonly Dictionary<string, string> Expected = new()
	{
		["Application 16"] = "C2DC433F5C30DCDE",
		["Application 24"] = "BA0E8B2C6AB07A2A",
		["Application 32"] = "23DDDFF1E9D20E49",
		["Application 48"] = "D11720141E7B78BC",
		["Application 256"] = "0B3F2ADDD0CAF4AF",
		["Computer 16"] = "6A56AB08565983DD",
		["Computer 24"] = "9C4AF95DDCEDAC3A",
		["Computer 32"] = "0ADA443E90764B28",
		["Computer 48"] = "1129BEF6989AEF5E",
		["Computer 256"] = "2F14285E27C0E47F",
		["Disc 16"] = "55F456EA98A36C54",
		["Disc 24"] = "571D4E31F8C3175C",
		["Disc 32"] = "08CE280BDFB838E7",
		["Disc 48"] = "F1474F35AA34566E",
		["Disc 256"] = "8C69B85E5CFD1458",
		["Document 16"] = "801679C9586AC1EC",
		["Document 24"] = "D449557975675DF9",
		["Document 32"] = "9B5A352569525ADC",
		["Document 48"] = "3DE2710344178B5B",
		["Document 256"] = "E45B684B12AB3173",
		["Drive 16"] = "82D8517AE5DF50B5",
		["Drive 24"] = "70CC328A7BE21D23",
		["Drive 32"] = "2255181BDEDE44B7",
		["Drive 48"] = "13195F2999CCCCE6",
		["Drive 256"] = "02A8E13C53CEAB96",
		["Error 16"] = "DD4BBD3110210065",
		["Error 24"] = "1C5CD93FAC5AC39F",
		["Error 32"] = "D0DFA49090C9492A",
		["Error 48"] = "E97443FE8B4CE552",
		["Error 256"] = "EFA8FE9AF837F6B7",
		["Folder 16"] = "DBC3833E93C5DAE0",
		["Folder 24"] = "0018D3D5C7D7E8ED",
		["Folder 32"] = "003E048595DA8D77",
		["Folder 48"] = "830A82519C57B455",
		["Folder 256"] = "9ACA7E5D44433CE6",
		["Globe 16"] = "B10454FEB52C3D1A",
		["Globe 24"] = "CC008EA1C9C64886",
		["Globe 32"] = "547FF3201912A349",
		["Globe 48"] = "18191A0CD92025AC",
		["Globe 256"] = "0A8067CCE790B80C",
		["Information 16"] = "3CF3C17ABE9B5384",
		["Information 24"] = "8770B38DB9B44A37",
		["Information 32"] = "950753287F794704",
		["Information 48"] = "59C9F525CD5DF0D4",
		["Information 256"] = "06D93993D7834E78",
		["Link 16"] = "C224186492100854",
		["Link 24"] = "8B0ABD405CE99BAD",
		["Link 32"] = "25B48CD5C3E8A1DF",
		["Link 48"] = "36B5C2E18DA42ECA",
		["Link 256"] = "E46D6A79EE954293",
		["Lock 16"] = "DCFBF1D051970C22",
		["Lock 24"] = "A236FF423799DAD7",
		["Lock 32"] = "EE8770793ABA54E6",
		["Lock 48"] = "BB76EF29732E8568",
		["Lock 256"] = "AE664A8BAE173B34",
		["Printer 16"] = "3E12D7A3DD53DE53",
		["Printer 24"] = "68C2490723A4A932",
		["Printer 32"] = "7F7AA5BEB5308031",
		["Printer 48"] = "C9DD9E4D2E96DBB1",
		["Printer 256"] = "D01F2FE5AFD97EDA",
		["Question 16"] = "8FD790A8F971D927",
		["Question 24"] = "E6EB6D356B76CCF4",
		["Question 32"] = "3EAC1FF952AAB80D",
		["Question 48"] = "CDBC1052EB67B406",
		["Question 256"] = "9C52B01D9D35398E",
		["Search 16"] = "AA77E5F05329D411",
		["Search 24"] = "DAD5C3C344C6C130",
		["Search 32"] = "8A0775EB5645455E",
		["Search 48"] = "DB883E0AF87A0DBA",
		["Search 256"] = "B26536D5CE50A5BC",
		["Settings 16"] = "D4D05A4242595306",
		["Settings 24"] = "0C77D42AB9331B77",
		["Settings 32"] = "B2744FEA1F8F9CEF",
		["Settings 48"] = "E0BC30F3529CD8E6",
		["Settings 256"] = "C9B72A2325822648",
		["Shield 16"] = "A4E202249B2E7D89",
		["Shield 24"] = "5B2763ACF539C372",
		["Shield 32"] = "8964A6D19E9DF6B4",
		["Shield 48"] = "4FA9FF357E0EDECD",
		["Shield 256"] = "E9049342895AE371",
		["Trash 16"] = "600F1C96D30A52D3",
		["Trash 24"] = "6467B41CF8A39572",
		["Trash 32"] = "8536CF046BA689F1",
		["Trash 48"] = "38BA30015EACF6BF",
		["Trash 256"] = "68AC1A61E3E1D6D4",
		["Users 16"] = "3B10A67545F3D6EA",
		["Users 24"] = "DC6B240CDF42AAA2",
		["Users 32"] = "A0118C7915D44D28",
		["Users 48"] = "897E74784CCF4BFF",
		["Users 256"] = "41021653D7AE2C49",
		["Warning 16"] = "9500434D88906377",
		["Warning 24"] = "2B58D364DE794ACB",
		["Warning 32"] = "38596C02D182A6FA",
		["Warning 48"] = "35EA182EB2BD579D",
		["Warning 256"] = "490114C46B3FA960",
		["WinLogo 16"] = "087FB7B8F1150623",
		["WinLogo 24"] = "9145F0D4B8286855",
		["WinLogo 32"] = "1165C5CF365B672B",
		["WinLogo 48"] = "65AA7B50C205C874",
		["WinLogo 256"] = "6348E33670053DDA",
	};

	public static TheoryData<string> Images()
	{
		TheoryData<string> data = new();
		foreach (string key in Expected.Keys)
		{
			data.Add(key);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Images))]
	public void ToBitmapPixelsAreUnchanged(string image)
	{
		string[] parts = image.Split(' ');
		int size = int.Parse(parts[1], Globalization.CultureInfo.InvariantCulture);
		using Stream stream = typeof(Icon).Assembly.GetManifestResourceStream($"System.Drawing.Resources.Icons.{parts[0]}.ico")!;
		Assert.NotNull(stream);
		using Icon icon = new(stream, size, size);
		using Bitmap bitmap = icon.ToBitmap();
		Assert.Equal(size, bitmap.Width);
		Assert.Equal(size, bitmap.Height);
		byte[] pixels = new byte[size * size * 4];
		int i = 0;
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				BitConverter.TryWriteBytes(pixels.AsSpan(i), bitmap.GetPixel(x, y).ToArgb());
				i += 4;
			}
		}

		Assert.Equal(Expected[image], Convert.ToHexString(SHA256.HashData(pixels))[..16]);
	}
}
