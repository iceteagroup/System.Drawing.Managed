// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

/// <summary>xml:base, external image cycles and paint URLs inherited across documents.</summary>
public class XmlBaseTests
{
	private const string Ns = "xmlns='http://www.w3.org/2000/svg'";
	private static readonly Uri Base = new("http://test.invalid/dir/main.svg");

	[Theory]
	[InlineData("<svg {0}><image id='t' xml:base='../images/' href='a.png'/></svg>", "a.png", "http://test.invalid/images/a.png")]
	[InlineData("<svg {0}><g xml:base='../images/'><image id='t' href='a.png'/></g></svg>", "a.png", "http://test.invalid/images/a.png")]
	[InlineData("<svg {0} xml:base='sub/'><g xml:base='deeper/'><image id='t' href='a.png'/></g></svg>", "a.png", "http://test.invalid/dir/sub/deeper/a.png")]
	[InlineData("<svg {0}><g xml:base='http://other.invalid/x/'><use id='t' href='lib.svg#a'/></g></svg>", "lib.svg#a", "http://other.invalid/x/lib.svg#a")]
	[InlineData("<svg {0}><g xml:base='../images/'><use id='t' href='#a'/></g></svg>", "#a", "#a")]
	[InlineData("<svg {0}><g xml:base='../images/'><use id='t' href='http://abs.invalid/b.svg'/></g></svg>", "http://abs.invalid/b.svg", "http://abs.invalid/b.svg")]
	[InlineData("<svg {0}><image id='t' href='a.png'/></svg>", "a.png", "a.png")]
	public void AppliesXmlBase(string markup, string reference, string expected)
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(string.Format(markup, Ns), new SvgLoadOptions { BaseUri = Base });
		Assert.Equal(expected, XmlBase.Apply(model.Get("t"), reference));
	}

	[Fact]
	public void RelativeDocumentKeepsRelativeReferences()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse($"<svg {Ns}><g xml:base='../images/'><image id='t' href='a.png'/></g></svg>");
		Assert.Equal("../images/a.png", XmlBase.Apply(model.Get("t"), "a.png"));
	}

	[Fact]
	public void ImagesAreFetchedAndDrawnThroughXmlBase()
	{
		var server = new FakeServer { ["http://test.invalid/images/a.svg"] = $"<svg {Ns} width='10' height='10'><rect width='10' height='10' fill='lime'/></svg>" };
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns} width='10' height='10'><g xml:base='../images/'><image width='10' height='10' href='a.svg'/></g></svg>", server.Options());
		Assert.Contains("http://test.invalid/images/a.svg", server.Requests);
		using Bitmap b = doc.ToBitmap(10, 10);
		Assert.Equal(Color.Lime.ToArgb(), b.GetPixel(5, 5).ToArgb());
	}

	[Fact]
	public void ImageCycleBackToTheReferencingDocumentRendersNothing()
	{
		// main → inner (image) → main (image): the innermost reference is a cycle and must not be parsed again.
		var server = new FakeServer
		{
			["http://test.invalid/dir/inner.svg"] = $"<svg {Ns} width='20' height='20'><image width='20' height='20' href='main.svg'/><rect width='5' height='5' fill='blue'/></svg>",
			["http://test.invalid/dir/main.svg"] = $"<svg {Ns} width='20' height='20'><rect width='20' height='20' fill='red'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns} width='40' height='40'><image width='20' height='20' href='inner.svg'/></svg>", server.Options());
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		using Bitmap b = doc.ToBitmap(40, 40);
		Assert.Equal(Color.Blue.ToArgb(), b.GetPixel(2, 2).ToArgb());
		Assert.Equal(0, b.GetPixel(15, 15).A);
	}

	[Fact]
	public void InheritedPaintUrlResolvesInTheDocumentThatSpecifiedIt()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/lib.svg"] = $"<svg {Ns}><linearGradient id='g'><stop stop-color='red'/></linearGradient><rect id='r' width='10' height='10'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns} width='10' height='10'><linearGradient id='g'><stop stop-color='lime'/></linearGradient><use href='lib.svg#r' fill='url(#g)'/></svg>",
			server.Options());
		using Bitmap b = doc.ToBitmap(10, 10);
		Assert.Equal(Color.Lime.ToArgb(), b.GetPixel(5, 5).ToArgb());
	}

	[Fact]
	public void PaintUrlSpecifiedInTheExternalDocumentResolvesThere()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/lib.svg"] = $"<svg {Ns}><linearGradient id='g'><stop stop-color='lime'/></linearGradient><rect id='r' width='10' height='10' fill='url(#g)'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns} width='10' height='10'><linearGradient id='g'><stop stop-color='red'/></linearGradient><use href='lib.svg#r'/></svg>",
			server.Options());
		using Bitmap b = doc.ToBitmap(10, 10);
		Assert.Equal(Color.Lime.ToArgb(), b.GetPixel(5, 5).ToArgb());
	}

	private sealed class FakeServer : Dictionary<string, string>
	{
		public List<string> Requests { get; } = new();

		public SvgLoadOptions Options() => new()
		{
			BaseUri = Base,
			Resolver = SvgResolvers.FromDelegate(this.Resolve),
		};

		private Stream? Resolve(SvgResourceRequest request)
		{
			string url = request.Uri.AbsoluteUri;
			this.Requests.Add(url);
			return this.TryGetValue(url, out string? content) ? new MemoryStream(Encoding.UTF8.GetBytes(content)) : null;
		}
	}
}
