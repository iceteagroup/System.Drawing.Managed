// Copyright (c) Ice Tea Group LLC.

using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public sealed class SvgResolversTests : IDisposable
{
	private readonly string baseDir;
	private readonly string root;
	private readonly string outside;

	public SvgResolversTests()
	{
		this.baseDir = Path.Combine(Path.GetTempPath(), "svg-resolver-" + Guid.NewGuid().ToString("N"));
		this.root = Path.Combine(this.baseDir, "root");
		this.outside = Path.Combine(this.baseDir, "outside");
		Directory.CreateDirectory(Path.Combine(this.root, "sub dir"));
		Directory.CreateDirectory(this.outside);
		File.WriteAllText(Path.Combine(this.root, "a.svg"), "inside");
		File.WriteAllText(Path.Combine(this.root, "sub dir", "b.svg"), "nested");
		File.WriteAllText(Path.Combine(this.outside, "secret.txt"), "secret");
		File.WriteAllText(Path.Combine(this.baseDir, "rootsibling.txt"), "secret");
	}

	public void Dispose()
	{
		try
		{
			Directory.Delete(this.baseDir, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	[Theory]
	[InlineData("a.svg", "inside")]
	[InlineData("./a.svg", "inside")]
	[InlineData("sub%20dir/b.svg", "nested")]
	[InlineData("sub dir/../a.svg", "inside")]
	[InlineData("sub%20dir/b.svg#frag", "nested")]
	public void FileSystemReadsInsideRoot(string relative, string expected)
	{
		ISvgResourceResolver resolver = SvgResolvers.FileSystem(this.root);
		Assert.Equal(expected, Read(resolver, new Uri(relative, UriKind.Relative)));
	}

	[Theory]
	[InlineData("../outside/secret.txt")]
	[InlineData("..%2Foutside%2Fsecret.txt")]
	[InlineData("%2e%2e/outside/secret.txt")]
	[InlineData("sub dir/../../outside/secret.txt")]
	[InlineData("../rootsibling.txt")]
	[InlineData("..\\outside\\secret.txt")]
	[InlineData("/etc/passwd")]
	[InlineData("missing.svg")]
	[InlineData("")]
	[InlineData("sub dir")]
	public void FileSystemDeniesTraversal(string relative)
	{
		ISvgResourceResolver resolver = SvgResolvers.FileSystem(this.root);
		Assert.Null(resolver.Resolve(new SvgResourceRequest(new Uri(relative, UriKind.Relative), SvgResourceKind.Image, null)));
	}

	[Fact]
	public void FileSystemAbsoluteFileUris()
	{
		ISvgResourceResolver resolver = SvgResolvers.FileSystem(this.root);
		Assert.Equal("inside", Read(resolver, new Uri(Path.Combine(this.root, "a.svg"))));
		Assert.Null(resolver.Resolve(Request(new Uri(Path.Combine(this.outside, "secret.txt")))));
		Assert.Null(resolver.Resolve(Request(new Uri(new Uri(Path.Combine(this.root, "x.svg")), "../outside/secret.txt"))));

		// A sibling directory whose name starts with the root's name is outside.
		Directory.CreateDirectory(this.root + "2");
		File.WriteAllText(Path.Combine(this.root + "2", "x.svg"), "no");
		Assert.Null(resolver.Resolve(Request(new Uri(Path.Combine(this.root + "2", "x.svg")))));
	}

	[Fact]
	public void FileSystemDeniesOtherSchemes()
	{
		ISvgResourceResolver resolver = SvgResolvers.FileSystem(this.root);
		Assert.Null(resolver.Resolve(Request(new Uri("http://example.com/a.svg"))));
		Assert.Null(resolver.Resolve(Request(new Uri("https://example.com/a.svg"))));
		Assert.Null(resolver.Resolve(Request(new Uri("file://server/share/a.svg"))));
	}

	[Fact]
	public void FileSystemDeniesSymlinksLeavingTheRoot()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return;
		}

		File.CreateSymbolicLink(Path.Combine(this.root, "link.txt"), Path.Combine(this.outside, "secret.txt"));
		Directory.CreateSymbolicLink(Path.Combine(this.root, "linkdir"), this.outside);
		File.CreateSymbolicLink(Path.Combine(this.root, "inner.svg"), Path.Combine(this.root, "a.svg"));
		Directory.CreateSymbolicLink(Path.Combine(this.root, "relative"), "sub dir");

		ISvgResourceResolver resolver = SvgResolvers.FileSystem(this.root);
		Assert.Null(resolver.Resolve(Request(new Uri("link.txt", UriKind.Relative))));
		Assert.Null(resolver.Resolve(Request(new Uri("linkdir/secret.txt", UriKind.Relative))));
		Assert.Equal("inside", Read(resolver, new Uri("inner.svg", UriKind.Relative)));
		Assert.Equal("nested", Read(resolver, new Uri("relative/b.svg", UriKind.Relative)));
	}

	[Fact]
	public void FileSystemRootThroughSymlink()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return;
		}

		string linkedRoot = Path.Combine(this.baseDir, "linked-root");
		Directory.CreateSymbolicLink(linkedRoot, this.root);
		ISvgResourceResolver resolver = SvgResolvers.FileSystem(linkedRoot);
		Assert.Equal("inside", Read(resolver, new Uri("a.svg", UriKind.Relative)));
		Assert.Equal("inside", Read(resolver, new Uri(Path.Combine(linkedRoot, "a.svg"))));
		Assert.Null(resolver.Resolve(Request(new Uri("../outside/secret.txt", UriKind.Relative))));
	}

	[Fact]
	public async Task HttpAllowedHost()
	{
		var handler = new FakeHandler(request => Text("<svg/>"));
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["Example.com"], TimeSpan.FromSeconds(5), 1024, handler);
		Stream? stream = await resolver.ResolveAsync(Request(new Uri("https://example.com/a.svg")), CancellationToken.None);
		Assert.Equal("<svg/>", new StreamReader(stream!).ReadToEnd());
		Assert.Equal("<svg/>", new StreamReader(resolver.Resolve(Request(new Uri("http://EXAMPLE.com/b.svg")))!).ReadToEnd());
		Assert.Equal(2, handler.Requests.Count);
	}

	[Theory]
	[InlineData("https://evil.com/a.svg")]
	[InlineData("https://example.com.evil.com/a.svg")]
	[InlineData("https://sub.example.com/a.svg")]
	[InlineData("ftp://example.com/a.svg")]
	[InlineData("file:///etc/passwd")]
	public async Task HttpDeniesHostsNotOnTheList(string url)
	{
		var handler = new FakeHandler(request => Text("x"));
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1024, handler);
		Assert.Null(await resolver.ResolveAsync(Request(new Uri(url)), CancellationToken.None));
		Assert.Null(resolver.Resolve(Request(new Uri(url))));
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("a.svg", UriKind.Relative)), CancellationToken.None));
		Assert.Empty(handler.Requests);
	}

	[Fact]
	public async Task HttpRedirects()
	{
		var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath switch
		{
			"/inside" => Redirect("/final"),
			"/final" => Text("done"),
			"/outside" => Redirect("https://evil.com/x"),
			"/loop" => Redirect("/loop"),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1024, handler);
		Assert.Equal("done", new StreamReader((await resolver.ResolveAsync(Request(new Uri("https://example.com/inside")), CancellationToken.None))!).ReadToEnd());
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/outside")), CancellationToken.None));
		Assert.DoesNotContain(handler.Requests, u => u.Host == "evil.com");
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/loop")), CancellationToken.None));
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/missing")), CancellationToken.None));
	}

	[Fact]
	public async Task HttpSizeCap()
	{
		var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath == "/declared"
			? Text(new string('x', 2000))
			: new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(new byte[2000])) });
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1000, handler);
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/declared")), CancellationToken.None));
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/streamed")), CancellationToken.None));
	}

	[Fact]
	public async Task HttpTimeout()
	{
		var handler = new FakeHandler(async (request, token) =>
		{
			await Task.Delay(TimeSpan.FromSeconds(30), token);
			return Text("late");
		});
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromMilliseconds(100), 1000, handler);
		var watch = Diagnostics.Stopwatch.StartNew();
		Assert.Null(await resolver.ResolveAsync(Request(new Uri("https://example.com/slow")), CancellationToken.None));
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
	}

	[Fact]
	public async Task HttpCallerCancellationPropagates()
	{
		var handler = new FakeHandler(async (request, token) =>
		{
			await Task.Delay(TimeSpan.FromSeconds(30), token);
			return Text("late");
		});
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(30), 1000, handler);
		using var cancel = new CancellationTokenSource(100);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resolver.ResolveAsync(Request(new Uri("https://example.com/slow")), cancel.Token));
	}

	[SkippableFact]
	public void HttpWithRealListener()
	{
		// A real local server: the allowed host is served, the same server under another host name is denied.
		int port;
		using (var probe = new Net.Sockets.TcpListener(IPAddress.Loopback, 0))
		{
			probe.Start();
			port = ((IPEndPoint)probe.LocalEndpoint).Port;
			probe.Stop();
		}

		using var listener = new HttpListener();
		listener.Prefixes.Add($"http://127.0.0.1:{port}/");
		try
		{
			listener.Start();
		}
		catch (HttpListenerException)
		{
			throw new SkipException("The HTTP listener cannot start.");
		}

		int served = 0;
		_ = Task.Run(async () =>
		{
			while (listener.IsListening)
			{
				HttpListenerContext context;
				try
				{
					context = await listener.GetContextAsync();
				}
				catch (Exception)
				{
					return;
				}

				Interlocked.Increment(ref served);
				byte[] body = Encoding.UTF8.GetBytes("<svg/>");
				context.Response.OutputStream.Write(body, 0, body.Length);
				context.Response.Close();
			}
		});

		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["127.0.0.1"], TimeSpan.FromSeconds(10));
		Assert.Equal("<svg/>", new StreamReader(resolver.Resolve(Request(new Uri($"http://127.0.0.1:{port}/a.svg")))!).ReadToEnd());
		Assert.Null(resolver.Resolve(Request(new Uri($"http://localhost:{port}/a.svg"))));
		Assert.Equal(1, served);
		listener.Stop();
	}

	[Fact]
	public async Task CombineTriesEachInOrder()
	{
		var calls = new List<string>();
		ISvgResourceResolver first = SvgResolvers.FromDelegate(r =>
		{
			calls.Add("first");
			return null;
		});
		ISvgResourceResolver second = SvgResolvers.FromDelegate(r =>
		{
			calls.Add("second");
			return new MemoryStream(Encoding.UTF8.GetBytes("2"));
		});
		ISvgResourceResolver third = SvgResolvers.FromDelegate(r =>
		{
			calls.Add("third");
			return new MemoryStream();
		});
		ISvgAsyncResourceResolver combined = SvgResolvers.Combine(first, second, third);
		Assert.Equal("2", new StreamReader(combined.Resolve(Request(new Uri("a.svg", UriKind.Relative)))!).ReadToEnd());
		Assert.Equal(new[] { "first", "second" }, calls);
		calls.Clear();
		Assert.Equal("2", new StreamReader((await combined.ResolveAsync(Request(new Uri("a.svg", UriKind.Relative)), CancellationToken.None))!).ReadToEnd());
		Assert.Equal(new[] { "first", "second" }, calls);
		Assert.Null(SvgResolvers.Combine().Resolve(Request(new Uri("a.svg", UriKind.Relative))));
	}

	[Fact]
	public async Task CombineUsesAsyncResolversAsynchronously()
	{
		var handler = new FakeHandler(request => Text("web"));
		ISvgAsyncResourceResolver combined = SvgResolvers.Combine(SvgResolvers.FileSystem(this.root), SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1000, handler));
		Assert.Equal("web", new StreamReader((await combined.ResolveAsync(Request(new Uri("https://example.com/x")), CancellationToken.None))!).ReadToEnd());
		Assert.Equal("inside", new StreamReader((await combined.ResolveAsync(Request(new Uri("a.svg", UriKind.Relative)), CancellationToken.None))!).ReadToEnd());
	}

	[Fact]
	public void FromDelegatePassesTheRequest()
	{
		SvgResourceRequest? seen = null;
		ISvgResourceResolver resolver = SvgResolvers.FromDelegate(r =>
		{
			seen = r;
			return null;
		});
		SvgResourceRequest request = new(new Uri("http://x/a.css"), SvgResourceKind.StyleSheet, new Uri("http://x/doc.svg"));
		Assert.Null(resolver.Resolve(request));
		Assert.Same(request, seen);
		Assert.Throws<ArgumentNullException>(() => SvgResolvers.FromDelegate(null!));
	}

	private static SvgResourceRequest Request(Uri uri) => new(uri, SvgResourceKind.SvgDocument, null);

	private static string? Read(ISvgResourceResolver resolver, Uri uri)
	{
		using Stream? stream = resolver.Resolve(Request(uri));
		return stream == null ? null : new StreamReader(stream).ReadToEnd();
	}

	private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

	private static HttpResponseMessage Redirect(string location)
	{
		var response = new HttpResponseMessage(HttpStatusCode.Found);
		response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
		return response;
	}

	private sealed class FakeHandler : HttpMessageHandler
	{
		private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond;

		public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
		{
			this.respond = (request, token) => Task.FromResult(respond(request));
		}

		public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
		{
			this.respond = respond;
		}

		public List<Uri> Requests { get; } = new();

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			lock (this.Requests)
			{
				this.Requests.Add(request.RequestUri!);
			}

			return this.respond(request, cancellationToken);
		}
	}
}
