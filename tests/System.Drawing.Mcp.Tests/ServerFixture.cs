// Copyright (c) Ice Tea Group LLC.

using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace System.Drawing.Mcp.Tests;

/// <summary>
/// Starts the systemdrawing-nt server as a child process over stdio, with a temporary root folder, and calls its tools.
/// </summary>
public sealed class ServerFixture : IAsyncLifetime
{
	private McpClient? client;

	/// <summary>Gets the root folder the server may read and write.</summary>
	public string Root { get; } = Path.Combine(Path.GetTempPath(), "systemdrawing-nt-tests-" + Guid.NewGuid().ToString("N"));

	/// <summary>Gets the client.</summary>
	public McpClient Client => this.client ?? throw new InvalidOperationException("Not started.");

	/// <inheritdoc/>
	public async Task InitializeAsync()
	{
		Directory.CreateDirectory(this.Root);
		// SYSTEMDRAWING_NT_MCP_SERVER runs another build of the server, e.g. tools/mcp/systemdrawing-nt.dll of the package.
		string server = Environment.GetEnvironmentVariable("SYSTEMDRAWING_NT_MCP_SERVER") is { Length: > 0 } custom
			? custom
			: Path.Combine(AppContext.BaseDirectory, "systemdrawing-nt.dll");
		StdioClientTransport transport = new(new StdioClientTransportOptions
		{
			Name = "systemdrawing-nt",
			Command = "dotnet",
			Arguments = new[] { server, "--root", this.Root },
		});
		this.client = await McpClient.CreateAsync(transport);
	}

	/// <inheritdoc/>
	public async Task DisposeAsync()
	{
		if (this.client is not null)
		{
			await this.client.DisposeAsync();
		}

		try
		{
			Directory.Delete(this.Root, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	/// <summary>
	/// Calls a tool.
	/// </summary>
	/// <param name="name">The tool.</param>
	/// <param name="args">The arguments, as an anonymous object.</param>
	/// <returns>The result.</returns>
	public async Task<ToolResult> CallAsync(string name, object? args = null)
	{
		Dictionary<string, object?> arguments = new();
		if (args is not null)
		{
			JsonElement element = JsonSerializer.SerializeToElement(args, new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
			foreach (JsonProperty p in element.EnumerateObject())
			{
				arguments[p.Name] = p.Value.Clone();
			}
		}

		CallToolResult result = await this.Client.CallToolAsync(name, arguments);
		return new ToolResult(result);
	}

	/// <summary>
	/// Calls a tool that must succeed.
	/// </summary>
	/// <param name="name">The tool.</param>
	/// <param name="args">The arguments.</param>
	/// <returns>The JSON of the result.</returns>
	public async Task<ToolResult> OkAsync(string name, object? args = null)
	{
		ToolResult result = await this.CallAsync(name, args);
		Assert.False(result.IsError, $"{name} failed: {result.Text}");
		return result;
	}
}

/// <summary>
/// A tool result: its text (JSON for most tools) and images.
/// </summary>
public sealed class ToolResult
{
	/// <summary>Initializes a new instance of the <see cref="ToolResult"/> class.</summary>
	/// <param name="result">The result.</param>
	public ToolResult(CallToolResult result)
	{
		this.IsError = result.IsError == true;
		this.Text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
		this.Images = result.Content.OfType<ImageContentBlock>().Select(i => i.DecodedData.ToArray()).ToList();
	}

	/// <summary>Gets a value indicating whether the tool failed.</summary>
	public bool IsError { get; }

	/// <summary>Gets the text.</summary>
	public string Text { get; }

	/// <summary>Gets the PNG images.</summary>
	public List<byte[]> Images { get; }

	/// <summary>Gets the text as JSON.</summary>
	public JsonElement Json => JsonDocument.Parse(this.Text).RootElement;

	/// <summary>Gets a string property.</summary>
	/// <param name="name">The property.</param>
	/// <returns>The value.</returns>
	public string Str(string name) => this.Json.GetProperty(name).GetString()!;

	/// <summary>Gets an integer property.</summary>
	/// <param name="name">The property.</param>
	/// <returns>The value.</returns>
	public int Int(string name) => this.Json.GetProperty(name).GetInt32();
}

/// <summary>
/// The collection that shares one server between the test classes.
/// </summary>
[CollectionDefinition("server")]
public sealed class ServerCollection : ICollectionFixture<ServerFixture>
{
}
