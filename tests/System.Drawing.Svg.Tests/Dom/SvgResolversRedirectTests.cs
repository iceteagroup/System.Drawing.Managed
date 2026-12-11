// Copyright (c) Ice Tea Group LLC.

using System.Net;
using System.Net.Http;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public sealed class SvgResolversRedirectTests
{
	[Fact]
	public async Task HttpsToHttpRedirectIsRefused()
	{
		var handler = new RedirectHandler();
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1024, handler);

		Assert.Null(await resolver.ResolveAsync(new SvgResourceRequest(new Uri("https://example.com/downgrade"), SvgResourceKind.SvgDocument, null), CancellationToken.None));
		Assert.DoesNotContain(handler.Requests, u => u.Scheme == Uri.UriSchemeHttp);
	}

	[Fact]
	public async Task HttpToHttpsRedirectIsFollowed()
	{
		var handler = new RedirectHandler();
		ISvgAsyncResourceResolver resolver = SvgResolvers.Http(["example.com"], TimeSpan.FromSeconds(5), 1024, handler);

		Stream? stream = await resolver.ResolveAsync(new SvgResourceRequest(new Uri("http://example.com/upgrade"), SvgResourceKind.SvgDocument, null), CancellationToken.None);
		Assert.NotNull(stream);
		using (stream)
		{
			Assert.Equal("secure", new StreamReader(stream!).ReadToEnd());
		}
	}

	private sealed class RedirectHandler : HttpMessageHandler
	{
		public List<Uri> Requests { get; } = new();

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Uri uri = request.RequestUri!;
			lock (this.Requests)
			{
				this.Requests.Add(uri);
			}

			HttpResponseMessage response;
			switch (uri.AbsolutePath)
			{
				case "/downgrade":
					response = new HttpResponseMessage(HttpStatusCode.Found);
					response.Headers.Location = new Uri("http://example.com/plain");
					break;
				case "/upgrade":
					response = new HttpResponseMessage(HttpStatusCode.Found);
					response.Headers.Location = new Uri("https://example.com/secure");
					break;
				case "/secure":
					response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("secure") };
					break;
				default:
					response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("plain") };
					break;
			}

			return Task.FromResult(response);
		}
	}
}
