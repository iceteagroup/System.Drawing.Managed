// Copyright (c) Ice Tea Group LLC.

using System.IO.Compression;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// Loads and renders an SVG file through the public API, keeping the warnings even when rendering throws.
/// Shared by the conformance runner and the <c>SvgRender</c> tool.
/// </summary>
internal sealed class SvgFileRenderer
{
	/// <summary>
	/// Gets the output width in pixels (0 = from the document).
	/// </summary>
	public int Width { get; init; }

	/// <summary>
	/// Gets the output height in pixels (0 = from the document).
	/// </summary>
	public int Height { get; init; }

	/// <summary>
	/// Gets the background color.
	/// </summary>
	public Color Background { get; init; } = Color.Transparent;

	/// <summary>
	/// Gets the DPI used for physical units.
	/// </summary>
	public float Dpi { get; init; } = 96f;

	/// <summary>
	/// Gets the folder that external resources may be read from, or <c>null</c> to allow none.
	/// </summary>
	public string? AllowedRoot { get; init; }

	/// <summary>
	/// Renders a file. <c>.svgz</c> files are decompressed first.
	/// </summary>
	/// <param name="path">The SVG file.</param>
	/// <param name="output">Receives the warnings and notes, also when the method throws.</param>
	/// <returns>The rendered image.</returns>
	public RgbaImage Render(string path, SvgRenderOutput output)
	{
		string fullPath = Path.GetFullPath(path);
		ISvgResourceResolver? resolver = null;
		if (this.AllowedRoot != null)
		{
			try
			{
				resolver = SvgResolvers.FileSystem(Path.GetFullPath(this.AllowedRoot));
			}
			catch (NotImplementedException)
			{
				output.Notes.Add("SvgResolvers.FileSystem is not implemented yet: rendered without external resources.");
			}
		}

		var loadOptions = new SvgLoadOptions
		{
			BaseUri = new Uri(fullPath),
			Resolver = resolver,
		};

		SvgDocument document;
		using (FileStream file = File.OpenRead(fullPath))
		{
			if (Path.GetExtension(fullPath).Equals(".svgz", StringComparison.OrdinalIgnoreCase))
			{
				using var gzip = new GZipStream(file, CompressionMode.Decompress);
				document = SvgDocument.Load(gzip, loadOptions);
			}
			else
			{
				document = SvgDocument.Load(file, loadOptions);
			}
		}

		output.Document = document;
		var renderOptions = new SvgRenderOptions
		{
			Background = this.Background,
			Dpi = this.Dpi,
		};

		using Bitmap bitmap = document.ToBitmap(this.Width, this.Height, renderOptions);
		return RgbaImage.FromBitmap(bitmap);
	}
}

/// <summary>
/// What <see cref="SvgFileRenderer.Render"/> learned besides the image.
/// </summary>
internal sealed class SvgRenderOutput
{
	/// <summary>
	/// Gets or sets the loaded document, once loading succeeded.
	/// </summary>
	public SvgDocument? Document { get; set; }

	/// <summary>
	/// Gets notes from the harness itself (not renderer warnings).
	/// </summary>
	public List<string> Notes { get; } = new();

	/// <summary>
	/// Returns the document warnings and the notes as display strings.
	/// </summary>
	/// <returns>The messages.</returns>
	public List<string> GetMessages()
	{
		var messages = new List<string>();
		if (this.Document != null)
		{
			foreach (SvgWarning warning in this.Document.Warnings)
			{
				messages.Add(Format(warning));
			}
		}

		foreach (string note in this.Notes)
		{
			messages.Add("harness: " + note);
		}

		return messages;
	}

	/// <summary>
	/// Formats a warning for display.
	/// </summary>
	/// <param name="warning">The warning.</param>
	/// <returns>The text.</returns>
	public static string Format(SvgWarning warning)
		=> warning.ElementId == null
			? $"{warning.Kind}: {warning.Message}"
			: $"{warning.Kind}: {warning.Message} (#{warning.ElementId})";
}
