// Copyright (c) Ice Tea Group LLC.

using System.Net;
using System.Net.Http;

namespace System.Drawing.Svg;

/// <summary>
/// Built-in <see cref="ISvgResourceResolver"/> implementations. Implemented in workstream A.
/// </summary>
public static class SvgResolvers
{
	/// <summary>
	/// Resolves relative and <c>file:</c> URIs to files under <paramref name="root"/> only
	/// (after normalising ".." and following symlinks). Everything else is denied.
	/// </summary>
	/// <param name="root">The directory files may be read from.</param>
	/// <returns>The resolver.</returns>
	public static ISvgResourceResolver FileSystem(string root) => new FileSystemResolver(root);

	/// <summary>
	/// Resolves <c>http</c>/<c>https</c> URIs to the listed hosts only, with a timeout and a size cap.
	/// Redirects are followed only within the allowed hosts.
	/// </summary>
	/// <param name="allowedHosts">Host names (exact, case-insensitive) that may be contacted.</param>
	/// <param name="timeout">The per-request timeout.</param>
	/// <param name="maxBytes">The maximum response size.</param>
	/// <returns>The resolver.</returns>
	public static ISvgAsyncResourceResolver Http(IEnumerable<string> allowedHosts, TimeSpan timeout, long maxBytes = 16L * 1024 * 1024)
		=> new HttpResolver(allowedHosts, timeout, maxBytes, handler: null);

	/// <summary>
	/// Tries each resolver in order and returns the first non-null stream.
	/// </summary>
	/// <param name="resolvers">The resolvers.</param>
	/// <returns>The combined resolver.</returns>
	public static ISvgAsyncResourceResolver Combine(params ISvgResourceResolver[] resolvers) => new CombinedResolver(resolvers);

	/// <summary>
	/// Wraps a delegate as a resolver.
	/// </summary>
	/// <param name="resolve">Returns the stream or null.</param>
	/// <returns>The resolver.</returns>
	public static ISvgResourceResolver FromDelegate(Func<SvgResourceRequest, Stream?> resolve) => new DelegateResolver(resolve);

	/// <summary>Creates an HTTP resolver over a custom message handler (tests).</summary>
	internal static ISvgAsyncResourceResolver Http(IEnumerable<string> allowedHosts, TimeSpan timeout, long maxBytes, HttpMessageHandler handler)
		=> new HttpResolver(allowedHosts, timeout, maxBytes, handler);

	/// <summary>Reads at most <paramref name="maxBytes"/>; returns null when the stream is longer.</summary>
	private static async Task<MemoryStream?> ReadCappedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
	{
		var output = new MemoryStream();
		byte[] buffer = new byte[81920];
		long total = 0;
		int read;
		while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
		{
			total += read;
			if (total > maxBytes)
			{
				return null;
			}

			output.Write(buffer, 0, read);
		}

		output.Position = 0;
		return output;
	}

	/// <summary>Reads files under a root directory only.</summary>
	private sealed class FileSystemResolver : ISvgResourceResolver
	{
		private readonly string root;
		private readonly StringComparison comparison;

		public FileSystemResolver(string root)
		{
			if (string.IsNullOrEmpty(root))
			{
				throw new ArgumentNullException(nameof(root));
			}

			this.comparison = IsCaseInsensitiveFileSystem() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
			string full = Path.GetFullPath(root);
			this.root = EnsureTrailingSeparator(GetRealPath(full) ?? full);
		}

		public Stream? Resolve(SvgResourceRequest request)
		{
			string? path = this.MapPath(request?.Uri);
			if (path == null)
			{
				return null;
			}

			try
			{
				return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			}
			catch (IOException)
			{
				return null;
			}
			catch (UnauthorizedAccessException)
			{
				return null;
			}
		}

		/// <summary>Maps a URI to a real file path under the root, or null when denied.</summary>
		internal string? MapPath(Uri? uri)
		{
			if (uri == null)
			{
				return null;
			}

			string candidate;
			try
			{
				if (uri.IsAbsoluteUri)
				{
					if (!uri.IsFile || uri.IsUnc || !string.IsNullOrEmpty(uri.Host))
					{
						return null;
					}

					candidate = uri.LocalPath;
				}
				else
				{
					string relative = uri.OriginalString;
					int cut = relative.IndexOfAny(['?', '#']);
					if (cut >= 0)
					{
						relative = relative.Substring(0, cut);
					}

					relative = Uri.UnescapeDataString(relative).Replace('\\', '/');
					if (relative.Length == 0 || relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOf(':') >= 0 || relative.IndexOf('\0') >= 0)
					{
						return null;
					}

					candidate = Path.Combine(this.root, relative.Replace('/', Path.DirectorySeparatorChar));
				}

				if (candidate.IndexOf('\0') >= 0)
				{
					return null;
				}

				// ".." is normalised by GetFullPath; symlinks (and junctions) may point outside the root, so the
				// decision is made on the real path, against the root's real path.
				string full = Path.GetFullPath(candidate);
				string? real = GetRealPath(full);
				return real != null && this.IsUnderRoot(real) && File.Exists(real) ? real : null;
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException || ex is UriFormatException
				|| ex is UnauthorizedAccessException || ex is Security.SecurityException || ex is InvalidOperationException)
			{
				return null;
			}
		}

		private static bool IsCaseInsensitiveFileSystem()
			=> Environment.OSVersion.Platform == PlatformID.Win32NT || Environment.OSVersion.Platform == PlatformID.MacOSX
#if NET
				|| OperatingSystem.IsMacOS()
#endif
				;

		private static string EnsureTrailingSeparator(string path)
			=> path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? path : path + Path.DirectorySeparatorChar;

		/// <summary>
		/// Returns the path with every symbolic link component resolved, or null when it cannot be determined
		/// (a dangling link, a link loop, or — on .NET Framework — any reparse point, which is denied).
		/// </summary>
		private static string? GetRealPath(string fullPath)
		{
			string? pathRoot = Path.GetPathRoot(fullPath);
			if (string.IsNullOrEmpty(pathRoot))
			{
				return null;
			}

			string current = pathRoot!;
			// Components still to walk, first one on top.
			var parts = new Stack<string>();
			string[] initial = fullPath.Substring(pathRoot!.Length).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
			for (int i = initial.Length - 1; i >= 0; i--)
			{
				parts.Push(initial[i]);
			}

#if NET
			int links = 0;
#endif
			while (parts.Count > 0)
			{
				string part = parts.Pop();
				if (part == ".")
				{
					continue;
				}

				if (part == "..")
				{
					current = Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar)) ?? current;
					continue;
				}

				string next = Path.Combine(current, part);
				var info = new FileInfo(next);
				if (!info.Exists && !Directory.Exists(next))
				{
					// Not there (yet): the rest cannot be a link.
					current = next;
					continue;
				}

#if NET
				FileSystemInfo entry = Directory.Exists(next) ? new DirectoryInfo(next) : info;
				string? target = entry.LinkTarget;
				if (target != null)
				{
					if (++links > 40)
					{
						return null;
					}

					// Re-walk the link target (absolute or relative to the link's directory), then the remaining parts.
					string resolved = Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(current, target));
					string? resolvedRoot = Path.GetPathRoot(resolved);
					var remaining = new List<string>(parts);
					parts.Clear();
					for (int i = remaining.Count - 1; i >= 0; i--)
					{
						parts.Push(remaining[i]);
					}

					string[] targetParts = resolved.Substring(resolvedRoot!.Length).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
					for (int i = targetParts.Length - 1; i >= 0; i--)
					{
						parts.Push(targetParts[i]);
					}

					current = resolvedRoot;
					continue;
				}
#else
				FileAttributes attributes = File.GetAttributes(next);
				if ((attributes & FileAttributes.ReparsePoint) != 0)
				{
					return null;
				}
#endif

				current = next;
			}

			return current;
		}

		private bool IsUnderRoot(string path) => path.StartsWith(this.root, this.comparison);
	}

	/// <summary>HTTP(S) to allowed hosts only; manual redirects, timeout and size cap.</summary>
	private sealed class HttpResolver : ISvgAsyncResourceResolver, IDisposable
	{
		private const int MaxRedirects = 5;

		private readonly HashSet<string> allowedHosts;
		private readonly TimeSpan timeout;
		private readonly long maxBytes;
		private readonly HttpClient client;

		public HttpResolver(IEnumerable<string> allowedHosts, TimeSpan timeout, long maxBytes, HttpMessageHandler? handler)
		{
			if (allowedHosts == null)
			{
				throw new ArgumentNullException(nameof(allowedHosts));
			}

			this.allowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string host in allowedHosts)
			{
				if (!string.IsNullOrWhiteSpace(host))
				{
					this.allowedHosts.Add(host.Trim().TrimEnd('.'));
				}
			}

			this.timeout = timeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(30) : timeout;
			this.maxBytes = maxBytes;
			handler ??= new HttpClientHandler
			{
				AllowAutoRedirect = false,
				UseCookies = false,
				UseDefaultCredentials = false,
				AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
			};
			this.client = new HttpClient(handler, disposeHandler: true) { Timeout = Threading.Timeout.InfiniteTimeSpan };
		}

		public Stream? Resolve(SvgResourceRequest request)
		{
			// Run on the thread pool so that a caller's synchronization context cannot deadlock.
			return Task.Run(() => this.ResolveAsync(request, CancellationToken.None)).GetAwaiter().GetResult();
		}

		public async Task<Stream?> ResolveAsync(SvgResourceRequest request, CancellationToken cancellationToken)
		{
			Uri? uri = request?.Uri;
			if (!this.IsAllowed(uri))
			{
				return null;
			}

			using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutSource.CancelAfter(this.timeout);
			try
			{
				for (int redirects = 0; redirects <= MaxRedirects; redirects++)
				{
					using var message = new HttpRequestMessage(HttpMethod.Get, uri);
					using HttpResponseMessage response = await this.client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token).ConfigureAwait(false);
					int status = (int)response.StatusCode;
					if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
					{
						Uri? location = response.Headers.Location;
						if (location == null)
						{
							return null;
						}

						Uri previous = uri!;
						uri = location.IsAbsoluteUri ? location : new Uri(previous, location);
						if (!this.IsAllowed(uri))
						{
							return null;
						}

						// Never downgrade: an https resource must not be re-fetched over clear text.
						if (previous.Scheme == Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttps)
						{
							return null;
						}

						continue;
					}

					if (!response.IsSuccessStatusCode)
					{
						return null;
					}

					if (response.Content.Headers.ContentLength is long length && length > this.maxBytes)
					{
						return null;
					}

					using Stream body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
					return await ReadCappedAsync(body, this.maxBytes, timeoutSource.Token).ConfigureAwait(false);
				}

				return null;
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException || ex is InvalidOperationException)
			{
				// Network failures and timeouts are broken references.
				return null;
			}
		}

		public void Dispose() => this.client.Dispose();

		private bool IsAllowed(Uri? uri)
			=> uri != null && uri.IsAbsoluteUri
				&& (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
				&& this.allowedHosts.Contains(uri.IdnHost.TrimEnd('.'));
	}

	/// <summary>Tries each resolver in turn.</summary>
	private sealed class CombinedResolver : ISvgAsyncResourceResolver
	{
		private readonly ISvgResourceResolver[] resolvers;

		public CombinedResolver(ISvgResourceResolver[] resolvers)
		{
			this.resolvers = resolvers == null ? [] : (ISvgResourceResolver[])resolvers.Clone();
		}

		public Stream? Resolve(SvgResourceRequest request)
		{
			foreach (ISvgResourceResolver resolver in this.resolvers)
			{
				if (resolver?.Resolve(request) is { } stream)
				{
					return stream;
				}
			}

			return null;
		}

		public async Task<Stream?> ResolveAsync(SvgResourceRequest request, CancellationToken cancellationToken)
		{
			foreach (ISvgResourceResolver resolver in this.resolvers)
			{
				cancellationToken.ThrowIfCancellationRequested();
				Stream? stream = resolver switch
				{
					null => null,
					ISvgAsyncResourceResolver asyncResolver => await asyncResolver.ResolveAsync(request, cancellationToken).ConfigureAwait(false),
					_ => resolver.Resolve(request),
				};
				if (stream != null)
				{
					return stream;
				}
			}

			return null;
		}
	}

	/// <summary>Wraps a delegate.</summary>
	private sealed class DelegateResolver : ISvgResourceResolver
	{
		private readonly Func<SvgResourceRequest, Stream?> resolve;

		public DelegateResolver(Func<SvgResourceRequest, Stream?> resolve)
		{
			this.resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
		}

		public Stream? Resolve(SvgResourceRequest request) => this.resolve(request);
	}
}
