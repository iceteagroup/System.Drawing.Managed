// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public class SvgXmlLoaderTests
{
	private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

	[Fact]
	public void BuildsTheTree()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns} id='root' width='10'><g id='g'><rect id='r' fill='red'/></g></svg>");
		SvgElement root = model.Root!;
		Assert.Equal("svg", root.LocalName);
		Assert.True(root.IsSvg);
		Assert.Null(root.Parent);
		Assert.Equal("10", root.GetAttribute("width"));
		SvgElement rect = model.Get("r");
		Assert.Same(model.Get("g"), rect.Parent);
		Assert.Equal("red", rect.GetAttribute("fill"));
		Assert.Empty(model.Warnings);
	}

	[Fact]
	public void SvgWithoutNamespaceIsSvg()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse("<svg><rect id='r'/></svg>");
		Assert.NotNull(model.Root);
		Assert.True(model.Get("r").IsSvg);
	}

	[Fact]
	public void OtherNamespacesAreKept()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns} xmlns:x='urn:x'><x:foo id='f' x:bar='1' xml:space='preserve'/></svg>");
		SvgElement foo = model.Get("f");
		Assert.False(foo.IsSvg);
		Assert.Equal("urn:x", foo.NamespaceUri);
		Assert.Equal("1", foo.GetAttribute("{urn:x}bar"));
		Assert.Equal("preserve", foo.GetAttribute("xml:space"));
		Assert.False(foo.HasAttribute("xmlns:x"));
	}

	[Fact]
	public void XlinkAndBareHref()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			$"<svg {Ns} xmlns:l='http://www.w3.org/1999/xlink'><use id='a' l:href='#x'/><use id='b' href='#y'/><use id='c' href='#new' l:href='#old'/></svg>");
		Assert.Equal("#x", model.Get("a").GetAttribute("xlink:href"));
		Assert.Equal("#x", model.Get("a").Href);
		Assert.Equal("#y", model.Get("b").GetAttribute("href"));
		Assert.Equal("#new", model.Get("c").Href);
	}

	[Fact]
	public void UndeclaredXlinkPrefixIsAccepted()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}><use id='u' xlink:href='#r'/></svg>");
		Assert.Equal("#r", model.Get("u").Href);
	}

	[Fact]
	public void TextAndCdataAreMerged()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}><text id='t'>a &amp; <![CDATA[<b>]]> c<tspan id='s'> d </tspan> </text></svg>");
		SvgElement text = model.Get("t");
		Assert.Equal(3, text.Children.Count);
		Assert.Equal("a & <b> c", Assert.IsType<SvgTextNode>(text.Children[0]).Text);
		Assert.Equal(" ", Assert.IsType<SvgTextNode>(text.Children[2]).Text);
		Assert.Equal("a & <b> c d  ", text.GetTextContent());
	}

	[Fact]
	public void WhitespaceOutsideTextIsDropped()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}>\n  <g id='g'>\n    <rect/>\n  </g>\n  <title id='ti'> x </title>\n</svg>");
		Assert.All(model.Root!.Children, n => Assert.IsType<SvgElement>(n));
		Assert.Single(model.Get("g").Children);
		Assert.Equal(" x ", model.Get("ti").GetTextContent());
		Assert.Equal(0, model.Get("g").Children[0].IndexInParent);
	}

	[Fact]
	public void InternalEntitiesAreExpanded()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<!DOCTYPE svg [<!ENTITY color \"red\"><!ENTITY ns_svg \"http://www.w3.org/2000/svg\">]><svg xmlns='&ns_svg;'><rect id='r' fill='&color;'/><text id='t'>&color;&#x41;</text></svg>");
		Assert.Equal("red", model.Get("r").GetAttribute("fill"));
		Assert.Equal("redA", model.Get("t").GetTextContent());
	}

	[Fact]
	public void PublicDoctypeIsNotFetched()
	{
		// The SVG 1.1 DOCTYPE points to an external DTD that must never be fetched.
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<?xml version='1.0' standalone='no'?><!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://127.0.0.1:1/svg11.dtd\"><svg " + Ns + "><rect id='r'/></svg>");
		Assert.NotNull(model.Get("r"));
	}

	[Fact]
	public void ExternalEntityIsNotResolved()
	{
		string secretPath = Path.Combine(Path.GetTempPath(), "svg-xxe-" + Guid.NewGuid().ToString("N") + ".txt");
		File.WriteAllText(secretPath, "TOP-SECRET-MARKER");
		try
		{
			string uri = new Uri(secretPath).AbsoluteUri;
			string svg = $"<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"{uri}\">]><svg {Ns}><text id='t'>&xxe;</text><rect id='r' fill='&xxe;'/></svg>";
			SvgDocumentModel? model = null;
			try
			{
				model = SvgTestDocuments.Parse(svg);
			}
			catch (SvgFormatException)
			{
				// Rejecting the document is acceptable: what matters is that the file is never read.
			}

			if (model?.Root != null)
			{
				Assert.DoesNotContain("TOP-SECRET-MARKER", model.Get("t").GetTextContent());
				Assert.DoesNotContain("TOP-SECRET-MARKER", model.Get("r").GetAttribute("fill") ?? string.Empty);
			}
		}
		finally
		{
			File.Delete(secretPath);
		}
	}

	[Fact]
	public void ExternalParameterEntityAndDtdAreNotLoaded()
	{
		string dtdPath = Path.Combine(Path.GetTempPath(), "svg-xxe-" + Guid.NewGuid().ToString("N") + ".dtd");
		File.WriteAllText(dtdPath, "<!ENTITY leak \"TOP-SECRET-MARKER\">");
		try
		{
			string uri = new Uri(dtdPath).AbsoluteUri;
			foreach (string svg in new[]
			{
				$"<!DOCTYPE svg [<!ENTITY % p SYSTEM \"{uri}\"> %p;]><svg {Ns}><text id='t'>&leak;</text></svg>",
				$"<!DOCTYPE svg SYSTEM \"{uri}\"><svg {Ns}><text id='t'>&leak;</text></svg>",
			})
			{
				try
				{
					SvgDocumentModel model = SvgTestDocuments.Parse(svg);
					Assert.DoesNotContain("TOP-SECRET-MARKER", model.Root?.GetTextContent() ?? string.Empty);
				}
				catch (SvgFormatException ex)
				{
					Assert.DoesNotContain("TOP-SECRET-MARKER", ex.ToString());
				}
			}
		}
		finally
		{
			File.Delete(dtdPath);
		}
	}

	[Fact]
	public void BillionLaughsIsBlocked()
	{
		var dtd = new StringBuilder("<!DOCTYPE svg [<!ENTITY l0 \"lol\">");
		for (int i = 1; i <= 9; i++)
		{
			dtd.Append($"<!ENTITY l{i} \"&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};&l{i - 1};\">");
		}

		dtd.Append("]>");
		var watch = Diagnostics.Stopwatch.StartNew();
		SvgDocumentModel model = SvgTestDocuments.Parse(dtd + $"<svg {Ns}><text>&l9;</text></svg>");
		Assert.True(watch.ElapsedMilliseconds < 5000);
		Assert.Null(model.Root);
		Assert.Contains(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void EntityExpansionLimitIsConfigurable()
	{
		string svg = "<!DOCTYPE svg [<!ENTITY e \"0123456789\">]><svg " + Ns + "><text id='t'>&e;&e;&e;</text></svg>";
		Assert.NotNull(SvgTestDocuments.Parse(svg).Root);
		SvgDocumentModel limited = SvgTestDocuments.Parse(svg, new SvgLoadOptions { Limits = new SvgLimits { MaxEntityExpansion = 15 } });
		Assert.Null(limited.Root);
		Assert.Contains(limited.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Theory]
	[InlineData("<svg><rect></svg>")]
	[InlineData("<svg><rect/>")]
	[InlineData("not xml")]
	[InlineData("")]
	[InlineData("<svg>&undefined;</svg>")]
	[InlineData("<svg a='1' a='2'/>")]
	[InlineData("<svg><x:rect/></svg>")]
	public void MalformedXmlThrowsSvgFormatException(string svg)
	{
		SvgFormatException ex = Assert.Throws<SvgFormatException>(() => SvgTestDocuments.Parse(svg));
		Assert.NotNull(ex.InnerException);
	}

	[Fact]
	public void ScriptIsStripped()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"""
			<svg {Ns} xmlns:xlink='http://www.w3.org/1999/xlink' onload='alert(1)'>
			  <script>alert(2)</script>
			  <script type='text/ecmascript'><![CDATA[ x() ]]></script>
			  <rect id='r' onclick='x()' ONMOUSEOVER='y()' opacity='1' offset='0'/>
			  <a id='a1' xlink:href='javascript:alert(3)'><rect/></a>
			  <a id='a2' href='  JaVa&#x09;Script:alert(4)'/>
			  <a id='a3' href='https://example.com/'/>
			  <h:script xmlns:h='http://www.w3.org/1999/xhtml'>alert(5)</h:script>
			</svg>
			""");
		Assert.True(model.ContainsScript);
		Assert.DoesNotContain(SvgTestDocuments.Descendants(model.Root!), e => e.LocalName == "script");
		Assert.False(model.Root!.HasAttribute("onload"));
		SvgElement rect = model.Get("r");
		Assert.False(rect.HasAttribute("onclick"));
		Assert.False(rect.HasAttribute("ONMOUSEOVER"));
		Assert.Equal("1", rect.GetAttribute("opacity"));
		Assert.Equal("0", rect.GetAttribute("offset"));
		Assert.Null(model.Get("a1").Href);
		Assert.Null(model.Get("a2").Href);
		Assert.Equal("https://example.com/", model.Get("a3").Href);
	}

	[Fact]
	public void DocumentWithoutScriptIsClean()
	{
		Assert.False(SvgTestDocuments.Parse($"<svg {Ns}><rect/></svg>").ContainsScript);
	}

	[Fact]
	public void ForeignObjectContentIsSkipped()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			$"<svg {Ns}><switch><foreignObject id='fo' requiredExtensions='x'><div xmlns='http://www.w3.org/1999/xhtml' id='inner'><svg id='nested'/></div></foreignObject><text id='t'>fallback</text></switch></svg>");
		SvgElement fo = model.Get("fo");
		Assert.Empty(fo.Children);
		Assert.Equal("x", fo.GetAttribute("requiredExtensions"));
		Assert.Null(model.GetElementById("inner"));
		Assert.Null(model.GetElementById("nested"));
		Assert.Equal("fallback", model.Get("t").GetTextContent());
	}

	[Fact]
	public void StyleSheetsAreCollected()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($$"""
			<?xml-stylesheet href="a.css" type="text/css"?>
			<?xml-stylesheet href="alt.css" alternate="yes"?>
			<?xml-stylesheet href="x.xsl" type="text/xsl"?>
			<?xml-stylesheet href='b"c.css' media="print"?>
			<svg {{Ns}}>
			  <style>rect { fill: red }</style>
			  <style type="text/xsl">ignored</style>
			  <style media="print">print { }</style>
			  <style><![CDATA[circle { fill: <blue> }]]></style>
			  <style/>
			</svg>
			""");
		Assert.Equal(
			new[] { "@import url(\"a.css\");", "@import url(\"b\\\"c.css\") print;", "rect { fill: red }", "circle { fill: <blue> }" },
			model.StyleSheets);
	}

	[Fact]
	public void IdsFirstOneWins()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}><rect id='a' width='1'/><g><rect id='a' width='2'/></g><rect xml:id='b'/></svg>");
		Assert.Equal("1", model.Get("a").GetAttribute("width"));
		Assert.Equal("rect", model.Get("b").LocalName);
	}

	[Fact]
	public void RootInsideOtherXml()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			$"<html xmlns='http://www.w3.org/1999/xhtml'><body><p id='p'/><svg {Ns} id='s'><rect id='r'/></svg></body></html>");
		Assert.Equal("s", model.Root!.Id);
		Assert.Null(model.Root.Parent);
		Assert.Null(model.GetElementById("p"));
		Assert.NotNull(model.GetElementById("r"));
	}

	[Fact]
	public void NoSvgRoot()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse("<foo xmlns='urn:x'><bar/></foo>");
		Assert.Null(model.Root);
		Assert.Single(model.Warnings);
	}

	[Fact]
	public void MaxElements()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			$"<svg {Ns}><g id='g'><rect/><rect/><rect/><rect/></g><rect id='late'/></svg>",
			new SvgLoadOptions { Limits = new SvgLimits { MaxElements = 4 } });
		Assert.Equal(2, model.Get("g").Children.Count);
		Assert.Null(model.GetElementById("late"));
		Assert.Single(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void MaxDepth()
	{
		var svg = new StringBuilder($"<svg {Ns}>");
		for (int i = 0; i < 100; i++)
		{
			svg.Append("<g id='g").Append(i).Append("'>");
		}

		for (int i = 0; i < 100; i++)
		{
			svg.Append("</g>");
		}

		svg.Append("<rect id='after'/></svg>");
		SvgDocumentModel model = SvgTestDocuments.Parse(svg.ToString(), new SvgLoadOptions { Limits = new SvgLimits { MaxDepth = 10 } });
		Assert.NotNull(model.GetElementById("g8"));
		Assert.Null(model.GetElementById("g9"));
		Assert.NotNull(model.GetElementById("after"));
		Assert.Single(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void VeryDeepNestingDoesNotOverflowTheStack()
	{
		var svg = new StringBuilder($"<svg {Ns}>");
		svg.Insert(svg.Length, "<g>", 50_000);
		svg.Insert(svg.Length, "</g>", 50_000);
		svg.Append("</svg>");
		SvgDocumentModel model = SvgTestDocuments.Parse(svg.ToString());
		Assert.NotNull(model.Root);
		Assert.Contains(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void MaxInputBytes()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}><rect/></svg>", new SvgLoadOptions { Limits = new SvgLimits { MaxInputBytes = 10 } });
		Assert.Null(model.Root);
		Assert.Contains(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void GzipInput()
	{
		var compressed = new MemoryStream();
		using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
		{
			byte[] bytes = Encoding.UTF8.GetBytes($"<svg {Ns}><rect id='r'/></svg>");
			gzip.Write(bytes, 0, bytes.Length);
		}

		compressed.Position = 0;
		SvgDocumentModel model = SvgXmlLoader.Parse(compressed, new SvgLoadOptions());
		Assert.NotNull(model.GetElementById("r"));
	}

	[Fact]
	public void GzipBombIsCapped()
	{
		var compressed = new MemoryStream();
		using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
		{
			byte[] head = Encoding.UTF8.GetBytes($"<svg {Ns}><!--");
			gzip.Write(head, 0, head.Length);
			byte[] zeros = new byte[1 << 20];
			Array.Fill(zeros, (byte)'x');
			for (int i = 0; i < 20; i++)
			{
				gzip.Write(zeros, 0, zeros.Length);
			}
		}

		compressed.Position = 0;
		SvgDocumentModel model = SvgXmlLoader.Parse(compressed, new SvgLoadOptions { Limits = new SvgLimits { MaxInputBytes = 1 << 20 } });
		Assert.Null(model.Root);
		Assert.Contains(model.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void EncodingDeclarationIsHonoured()
	{
		byte[] bytes = Encoding.Latin1.GetBytes($"<?xml version='1.0' encoding='ISO-8859-1'?><svg {Ns}><text id='t'>café</text></svg>");
		SvgDocumentModel model = SvgXmlLoader.Parse(new MemoryStream(bytes), new SvgLoadOptions());
		Assert.Equal("café", model.Get("t").GetTextContent());
	}

	[Theory]
	[InlineData("javascript:x", true)]
	[InlineData(" \u0001JAVASCRIPT:x", true)]
	[InlineData("java\nscript:x", true)]
	[InlineData("vbscript:x", true)]
	[InlineData("#javascript:x", false)]
	[InlineData("a.svg#javascript:", false)]
	[InlineData("http://x/javascript:", false)]
	public void ScriptUrls(string url, bool expected)
	{
		Assert.Equal(expected, SvgXmlLoader.IsScriptUrl(url));
	}
}
