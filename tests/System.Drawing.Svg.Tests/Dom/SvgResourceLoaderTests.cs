// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public class SvgResourceLoaderTests
{
	private const string Ns = "xmlns='http://www.w3.org/2000/svg'";
	private static readonly Uri Base = new("http://test.invalid/dir/main.svg");

	[Fact]
	public void WithoutResolverExternalReferencesAreWarned()
	{
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns}><use href='other.svg#a'/><use href='#local'/><image href='data:image/png;base64,AAAA'/><rect fill='url(#g)'/></svg>",
			new SvgLoadOptions { BaseUri = Base });
		SvgWarning warning = Assert.Single(doc.Warnings);
		Assert.Equal(SvgWarningKind.BrokenReference, warning.Kind);
		Assert.Contains("http://test.invalid/dir/other.svg", warning.Message);
	}

	[Fact]
	public void FetchesAndCachesExternalDocuments()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/lib.svg"] = $"<svg {Ns}><rect id='a' fill='lime'/><rect id='b'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns}><use href='lib.svg#a'/><use href='./lib.svg#b'/><use href='http://test.invalid/dir/lib.svg'/><rect style='fill: url(lib.svg#g)'/></svg>",
			server.Options());
		Assert.Equal(new[] { "http://test.invalid/dir/lib.svg" }, server.Requests);
		SvgDocumentModel? lib = doc.Model.GetExternalDocument("http://test.invalid/dir/lib.svg");
		Assert.NotNull(lib);
		Assert.Equal(Color.Lime.ToArgb(), lib!.GetElementById("a")!.Style.Fill.Color.ToArgb());
		Assert.Empty(doc.Warnings);
		Assert.Equal(SvgResourceKind.SvgDocument, server.Kinds[0]);
		Assert.Equal(Base, server.DocumentUris[0]);
	}

	[Fact]
	public void ReferenceCycleIsBroken()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/a.svg"] = $"<svg {Ns}><use href='b.svg#x'/></svg>",
			["http://test.invalid/dir/b.svg"] = $"<svg {Ns}><use id='x' href='a.svg#y'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><use id='y' href='b.svg#x'/></svg>", server.Options(new Uri("http://test.invalid/dir/a.svg")));
		Assert.Equal(new[] { "http://test.invalid/dir/b.svg" }, server.Requests);
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		Assert.NotNull(doc.Model.GetExternalDocument("http://test.invalid/dir/b.svg"));
	}

	[Fact]
	public void LongerCycleIsBroken()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/b.svg"] = $"<svg {Ns}><use href='c.svg#x'/></svg>",
			["http://test.invalid/dir/c.svg"] = $"<svg {Ns}><use href='d.svg#x'/></svg>",
			["http://test.invalid/dir/d.svg"] = $"<svg {Ns}><use href='b.svg#x'/><pattern href='c.svg#p'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><use href='b.svg#x'/></svg>", server.Options());
		Assert.Equal(3, server.Requests.Count);
		Assert.Equal(2, doc.Warnings.Count(w => w.Kind == SvgWarningKind.Cycle));
	}

	[Fact]
	public void DiamondIsNotACycle()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/b.svg"] = $"<svg {Ns}><use href='d.svg#x'/></svg>",
			["http://test.invalid/dir/c.svg"] = $"<svg {Ns}><use href='d.svg#x'/></svg>",
			["http://test.invalid/dir/d.svg"] = $"<svg {Ns}><rect id='x'/></svg>",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><use href='b.svg#x'/><use href='c.svg#x'/></svg>", server.Options());
		Assert.Equal(3, server.Requests.Count);
		Assert.Empty(doc.Warnings);
		SvgDocumentModel b = doc.Model.GetExternalDocument("http://test.invalid/dir/b.svg")!;
		SvgDocumentModel c = doc.Model.GetExternalDocument("http://test.invalid/dir/c.svg")!;
		Assert.Same(b.GetExternalDocument("http://test.invalid/dir/d.svg"), c.GetExternalDocument("http://test.invalid/dir/d.svg"));
	}

	[Fact]
	public void SelfReferenceMapsToTheDocument()
	{
		var server = new FakeServer();
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><rect id='r'/><use href='main.svg#r'/></svg>", server.Options());
		Assert.Empty(server.Requests);
		Assert.Same(doc.Model, doc.Model.GetExternalDocument("http://test.invalid/dir/main.svg"));
	}

	[Fact]
	public void DataAndFragmentReferencesAreNotRequested()
	{
		var server = new FakeServer();
		SvgDocument.Parse(
			$"<svg {Ns}><image href='data:image/svg+xml,%3Csvg/%3E'/><use href='#a'/><rect id='a' fill='url(#g)' style='stroke: url(\"#h\")'/><use href=''/></svg>",
			server.Options());
		Assert.Empty(server.Requests);
	}

	[Fact]
	public void ImagesAreStoredAsBytes()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/pic.png"] = "\u0089PNG-bytes",
			["http://test.invalid/dir/pic.svg"] = $"<svg {Ns}/>",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><image href='pic.png'/><image href='pic.svg'/><filter><feImage href='pic.png'/></filter></svg>", server.Options());
		Assert.Equal(2, server.Requests.Count);
		Assert.Equal(new[] { SvgResourceKind.Image, SvgResourceKind.SvgDocument }, server.Kinds);
		Assert.NotNull(doc.Model.GetExternalResource("http://test.invalid/dir/pic.png"));
		Assert.Null(doc.Model.GetExternalDocument("http://test.invalid/dir/pic.png"));
		Assert.NotNull(doc.Model.GetExternalResource("http://test.invalid/dir/pic.svg"));
		Assert.NotNull(doc.Model.GetExternalDocument("http://test.invalid/dir/pic.svg"));
	}

	[Fact]
	public void UrlReferencesInAttributesStylesAndSheets()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/p1.svg"] = $"<svg {Ns}/>",
			["http://test.invalid/dir/p2.svg"] = $"<svg {Ns}/>",
			["http://test.invalid/dir/p3.svg"] = $"<svg {Ns}/>",
			["http://test.invalid/dir/f.woff"] = "font",
		};
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns}><style>rect {{ marker: url(p3.svg#m) }} @font-face {{ font-family: F; src: url(f.woff) format('woff') }}</style><rect fill='url(p1.svg#g) red'/><rect style='clip-path: url(\"p2.svg#c\")'/><rect cursor='url(c.cur)'/></svg>",
			server.Options());
		Assert.Equal(
			new[] { "http://test.invalid/dir/f.woff", "http://test.invalid/dir/p1.svg", "http://test.invalid/dir/p2.svg", "http://test.invalid/dir/p3.svg" },
			server.Requests.OrderBy(r => r, StringComparer.Ordinal));
		Assert.Equal("font", Encoding.UTF8.GetString(doc.Model.GetExternalResource("http://test.invalid/dir/f.woff")!));
	}

	[Fact]
	public void ImportsAreInsertedBeforeTheImporter()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/a.css"] = "@import url(b.css); rect { fill: blue; stroke: blue }",
			["http://test.invalid/dir/b.css"] = "rect { fill: green; opacity: 0.5 }",
			["http://test.invalid/dir/print.css"] = "rect { fill: black }",
		};
		SvgDocument doc = SvgDocument.Parse(
			$"<svg {Ns}><style>@import 'a.css'; @import url(print.css) print; @import url('data:text/css,rect%7Bcolor:red%7D'); rect {{ stroke: red }}</style><rect id='r'/></svg>",
			server.Options());
		Assert.Equal(new[] { "http://test.invalid/dir/a.css", "http://test.invalid/dir/b.css" }, server.Requests);
		Assert.Equal(4, doc.Model.StyleSheets.Count);
		Assert.StartsWith("rect { fill: green", doc.Model.StyleSheets[0]);
		Assert.StartsWith("@import url(b.css)", doc.Model.StyleSheets[1]);
		Assert.Equal("rect{color:red}", doc.Model.StyleSheets[2]);
		SvgElement rect = doc.Model.GetElementById("r")!;
		Assert.Equal("blue", rect.Specified["fill"]);
		Assert.Equal("red", rect.Specified["stroke"]);
		Assert.Equal("0.5", rect.Specified["opacity"]);
		Assert.Equal("red", rect.Specified["color"]);
		Assert.Equal(new[] { SvgResourceKind.StyleSheet, SvgResourceKind.StyleSheet }, server.Kinds);
	}

	[Fact]
	public void ImportCycleIsBroken()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/a.css"] = "@import url(b.css); rect { fill: blue }",
			["http://test.invalid/dir/b.css"] = "@import url(a.css); rect { stroke: blue }",
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><style>@import url(a.css);</style><rect id='r'/></svg>", server.Options());
		Assert.Equal(2, server.Requests.Count);
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		Assert.Equal("blue", doc.Model.GetElementById("r")!.Specified["fill"]);
	}

	[Fact]
	public void XmlStyleSheetProcessingInstruction()
	{
		var server = new FakeServer
		{
			["http://test.invalid/dir/style.css"] = "rect { fill: blue }",
		};
		SvgDocument doc = SvgDocument.Parse($"<?xml-stylesheet href='style.css' type='text/css'?><svg {Ns}><rect id='r' fill='red'/></svg>", server.Options());
		Assert.Equal("blue", doc.Model.GetElementById("r")!.Specified["fill"]);
	}

	[Fact]
	public void MaxExternalResources()
	{
		var server = new FakeServer();
		for (int i = 0; i < 5; i++)
		{
			server[$"http://test.invalid/dir/{i}.png"] = "x";
		}

		SvgLoadOptions options = server.Options();
		options.Limits = new SvgLimits { MaxExternalResources = 3 };
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}>" + string.Concat(Enumerable.Range(0, 5).Select(i => $"<image href='{i}.png'/>")) + "</svg>", options);
		Assert.Equal(3, server.Requests.Count);
		Assert.Single(doc.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void OversizedResourceIsSkipped()
	{
		var server = new FakeServer { ["http://test.invalid/dir/big.png"] = new string('x', 5000) };
		SvgLoadOptions options = server.Options();
		options.Limits = new SvgLimits { MaxInputBytes = 4000 };
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><image href='big.png'/></svg>", options);
		Assert.Null(doc.Model.GetExternalResource("http://test.invalid/dir/big.png"));
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void FailuresBecomeWarnings()
	{
		var options = new SvgLoadOptions
		{
			BaseUri = Base,
			Resolver = SvgResolvers.FromDelegate(r => r.Uri.AbsolutePath.EndsWith("throw.svg", StringComparison.Ordinal)
				? throw new IOException("boom")
				: r.Uri.AbsolutePath.EndsWith("bad.svg", StringComparison.Ordinal) ? new MemoryStream(Encoding.UTF8.GetBytes("<svg><oops")) : null),
		};
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><use href='throw.svg#a'/><use href='bad.svg#a'/><use href='missing.svg#a'/></svg>", options);
		Assert.Equal(3, doc.Warnings.Count(w => w.Kind == SvgWarningKind.BrokenReference));
		Assert.Contains(doc.Warnings, w => w.Message.Contains("boom"));
		Assert.Null(doc.Model.GetExternalDocument("http://test.invalid/dir/bad.svg"));
	}

	[Fact]
	public void NestedWarningsAreReported()
	{
		var server = new FakeServer { ["http://test.invalid/dir/lib.svg"] = $"<svg {Ns}><script>x()</script><use href='nowhere.svg#q'/></svg>" };
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns}><use href='lib.svg#a'/></svg>", server.Options());
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.ContainsScript && w.Message.Contains("lib.svg"));
		Assert.Contains(doc.Warnings, w => w.Kind == SvgWarningKind.BrokenReference && w.Message.Contains("nowhere.svg"));
	}

	[Fact]
	public async Task LoadAsyncUsesTheAsyncResolver()
	{
		var resolver = new RecordingAsyncResolver { Content = $"<svg {Ns}/>" };
		var options = new SvgLoadOptions { BaseUri = Base, Resolver = resolver };
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg {Ns}><use href='lib.svg#a'/></svg>"));
		SvgDocument doc = await SvgDocument.LoadAsync(stream, options);
		Assert.Equal(1, resolver.AsyncCalls);
		Assert.Equal(0, resolver.SyncCalls);
		Assert.NotNull(doc.Model.GetExternalDocument("http://test.invalid/dir/lib.svg"));

		SvgDocument.Parse($"<svg {Ns}><use href='lib.svg#a'/></svg>", options);
		Assert.Equal(1, resolver.SyncCalls);
	}

	[Fact]
	public async Task LoadAsyncWithSyncResolver()
	{
		var server = new FakeServer { ["http://test.invalid/dir/lib.svg"] = $"<svg {Ns}/>" };
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg {Ns}><use href='lib.svg#a'/></svg>"));
		SvgDocument doc = await SvgDocument.LoadAsync(stream, server.Options());
		Assert.Single(server.Requests);
		Assert.NotNull(doc.Model.GetExternalDocument("http://test.invalid/dir/lib.svg"));
	}

	[Fact]
	public async Task LoadAsyncCancellation()
	{
		var resolver = new RecordingAsyncResolver { Content = $"<svg {Ns}/>", Delay = TimeSpan.FromSeconds(30) };
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg {Ns}><use href='lib.svg#a'/></svg>"));
		using var cancel = new CancellationTokenSource(100);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SvgDocument.LoadAsync(stream, new SvgLoadOptions { BaseUri = Base, Resolver = resolver }, cancel.Token));
	}

	[Fact]
	public void FileSystemEndToEnd()
	{
		string dir = Path.Combine(Path.GetTempPath(), "svg-res-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(dir, "lib"));
		try
		{
			File.WriteAllText(Path.Combine(dir, "main.svg"), $"<svg {Ns}><use href='lib/shapes.svg#a'/><use href='../escape.svg#a'/></svg>");
			File.WriteAllText(Path.Combine(dir, "lib", "shapes.svg"), $"<svg {Ns}><rect id='a'/></svg>");
			SvgDocument doc = SvgDocument.Load(Path.Combine(dir, "main.svg"), new SvgLoadOptions { Resolver = SvgResolvers.FileSystem(dir) });
			string key = new Uri(Path.Combine(dir, "lib", "shapes.svg")).AbsoluteUri;
			Assert.NotNull(doc.Model.GetExternalDocument(key)?.GetElementById("a"));
			Assert.Single(doc.Warnings, w => w.Kind == SvgWarningKind.BrokenReference && w.Message.Contains("escape.svg"));
		}
		finally
		{
			Directory.Delete(dir, recursive: true);
		}
	}

	[Theory]
	[InlineData("http://h/d/main.svg", "lib.svg#x", true, "http://h/d/lib.svg", "x")]
	[InlineData("http://h/d/main.svg", " ../lib.svg ", true, "http://h/lib.svg", null)]
	[InlineData("http://h/d/main.svg", "https://o/a.svg#", true, "https://o/a.svg", "")]
	[InlineData("http://h/d/main.svg", "#x", false, "", "x")]
	[InlineData("http://h/d/main.svg", "", false, "", null)]
	[InlineData("http://h/d/main.svg", "data:image/png,x", false, "", null)]
	[InlineData("http://h/d/main.svg", "javascript:alert(1)", false, "", null)]
	[InlineData(null, "lib.svg#x", true, "lib.svg", "x")]
	[InlineData(null, "a/../b/lib.svg", true, "b/lib.svg", null)]
	[InlineData("sub/main.svg", "lib.svg", true, "sub/lib.svg", null)]
	[InlineData(null, "C:\\x.svg", true, "file:///C:/x.svg", null)]
	public void ResolveReference(string? baseUri, string reference, bool expected, string key, string? fragment)
	{
		var model = new SvgDocumentModel(new SvgLoadOptions { BaseUri = baseUri == null ? null : new Uri(baseUri, UriKind.RelativeOrAbsolute) });
		Assert.Equal(expected, SvgResourceLoader.TryResolveReference(model, reference, out string actualKey, out string? actualFragment));
		Assert.Equal(key, actualKey);
		Assert.Equal(fragment, actualFragment);
	}

	private sealed class FakeServer : Dictionary<string, string>
	{
		public List<string> Requests { get; } = new();

		public List<SvgResourceKind> Kinds { get; } = new();

		public List<Uri?> DocumentUris { get; } = new();

		public SvgLoadOptions Options(Uri? baseUri = null) => new()
		{
			BaseUri = baseUri ?? Base,
			Resolver = SvgResolvers.FromDelegate(this.Resolve),
		};

		private Stream? Resolve(SvgResourceRequest request)
		{
			string url = request.Uri.AbsoluteUri;
			this.Requests.Add(url);
			this.Kinds.Add(request.Kind);
			this.DocumentUris.Add(request.DocumentUri);
			return this.TryGetValue(url, out string? content) ? new MemoryStream(Encoding.Latin1.GetBytes(content)) : null;
		}
	}

	private sealed class RecordingAsyncResolver : ISvgAsyncResourceResolver
	{
		public string Content { get; set; } = string.Empty;

		public TimeSpan Delay { get; set; }

		public int SyncCalls { get; private set; }

		public int AsyncCalls { get; private set; }

		public Stream? Resolve(SvgResourceRequest request)
		{
			this.SyncCalls++;
			return new MemoryStream(Encoding.UTF8.GetBytes(this.Content));
		}

		public async Task<Stream?> ResolveAsync(SvgResourceRequest request, CancellationToken cancellationToken)
		{
			this.AsyncCalls++;
			await Task.Delay(this.Delay > TimeSpan.Zero ? this.Delay : TimeSpan.FromMilliseconds(1), cancellationToken);
			return new MemoryStream(Encoding.UTF8.GetBytes(this.Content));
		}
	}
}
