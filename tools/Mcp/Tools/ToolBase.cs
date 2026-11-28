// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// The base of the tool classes: the document store, the options, and the results.
/// </summary>
public abstract class ToolBase
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		WriteIndented = false,
	};

	private protected ToolBase(DocumentStoreHandle store, ServerOptions options)
	{
		this.Store = store.Store;
		this.Options = options;
	}

	/// <summary>Gets the open documents.</summary>
	private protected DocumentStore Store { get; }

	/// <summary>Gets the server options.</summary>
	private protected ServerOptions Options { get; }

	/// <summary>
	/// Runs a tool body under the store lock and turns errors into error results the agent can read.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <returns>The result.</returns>
	private protected CallToolResult Run(Func<CallToolResult> body)
	{
		lock (this.Store.Sync)
		{
			try
			{
				return body();
			}
			catch (ToolException e)
			{
				return Error(e.Message);
			}
			catch (Exception e) when (e is ArgumentException or InvalidOperationException or OutOfMemoryException or ExternalException or NotSupportedException or InvalidDataException or IOException or UnauthorizedAccessException or FormatException or OverflowException)
			{
				return Error($"{e.GetType().Name}: {e.Message}");
			}
		}
	}

	/// <summary>
	/// Creates an error result.
	/// </summary>
	/// <param name="message">The message.</param>
	/// <returns>The result.</returns>
	private protected static CallToolResult Error(string message) => new()
	{
		IsError = true,
		Content = new List<ContentBlock> { new TextContentBlock { Text = message } },
	};

	/// <summary>
	/// Creates a result: a JSON object, optionally followed by images.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="images">PNG images to attach.</param>
	/// <returns>The result.</returns>
	private protected static CallToolResult Ok(object value, params byte[]?[] images)
	{
		List<ContentBlock> content = new() { new TextContentBlock { Text = JsonSerializer.Serialize(value, Json) } };
		foreach (byte[]? png in images)
		{
			if (png is not null)
			{
				content.Add(ImageContentBlock.FromBytes(png, "image/png"));
			}
		}

		return new CallToolResult { Content = content };
	}

	/// <summary>
	/// Renders the preview of a document as PNG bytes.
	/// </summary>
	/// <param name="doc">The document.</param>
	/// <param name="maxSize">The largest width and height.</param>
	/// <param name="background">'checker', 'none' or a color.</param>
	/// <param name="frame">The frame of a raster document, or null for the active frame.</param>
	/// <returns>The PNG bytes.</returns>
	private protected static byte[] Preview(Document doc, int maxSize = 512, string background = "checker", int? frame = null)
	{
		maxSize = Math.Clamp(maxSize, 16, 2048);
		Size size = Raster.Fit(doc.Width, doc.Height, maxSize);
		Bitmap bitmap = doc is RasterDocument raster && frame is int index
			? raster.RenderFrame(CheckFrame(raster, index), size.Width, size.Height)
			: doc.Render(size.Width, size.Height);
		using Bitmap composed = Raster.Compose(bitmap, background);
		return Raster.Png(composed);
	}

	/// <summary>
	/// Checks a frame index.
	/// </summary>
	/// <param name="doc">The document.</param>
	/// <param name="index">The frame.</param>
	/// <returns>The frame.</returns>
	private protected static int CheckFrame(RasterDocument doc, int index)
		=> index >= 0 && index < doc.Frames.Count
			? index
			: throw new ToolException($"Document '{doc.Id}' has {doc.Frames.Count} frame(s) (0..{doc.Frames.Count - 1}): frame {index} does not exist.");

	/// <summary>
	/// The description of a document, with its preview when asked.
	/// </summary>
	/// <param name="doc">The document.</param>
	/// <param name="preview">Whether to attach a preview.</param>
	/// <param name="extra">Extra fields.</param>
	/// <returns>The result.</returns>
	private protected static CallToolResult Described(Document doc, bool preview, Dictionary<string, object?>? extra = null)
	{
		Dictionary<string, object?> info = doc.Describe();
		if (extra is not null)
		{
			foreach (KeyValuePair<string, object?> kv in extra)
			{
				info[kv.Key] = kv.Value;
			}
		}

		return Ok(info, preview ? Preview(doc) : null);
	}
}

/// <summary>
/// Gives the tool classes (public, for the MCP SDK) the internal document store.
/// </summary>
public sealed class DocumentStoreHandle : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="DocumentStoreHandle"/> class.</summary>
	/// <param name="options">The server options.</param>
	public DocumentStoreHandle(ServerOptions options) => this.Store = new DocumentStore(options);

	internal DocumentStore Store { get; }

	/// <inheritdoc/>
	public void Dispose() => this.Store.Dispose();
}
