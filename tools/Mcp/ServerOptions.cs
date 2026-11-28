// Copyright (c) Ice Tea Group LLC.

namespace SystemDrawing.Mcp;

/// <summary>
/// The command line options of the server: the folders it may read and write, and the limits that keep a runaway
/// agent from exhausting the machine.
/// </summary>
public sealed class ServerOptions
{
	/// <summary>The usage text printed by <c>--help</c>.</summary>
	public const string Usage = """
		systemdrawing-nt: MCP server (stdio) for SystemDrawing-NT: load, create, draw, edit and save images.

		usage: systemdrawing-nt [--root DIR]... [--max-pixels N] [--max-documents N] [--read-only]

		  --root DIR         A folder the tools may read and write (repeatable). Relative paths given
		                     by the agent resolve against the first root. Default: the current folder.
		  --max-pixels N     The largest image (width x height, per frame). Default: 67108864 (64 MP).
		  --max-documents N  The most documents open at the same time. Default: 64.
		  --read-only        Never write files (save returns base64 only).
		""";

	/// <summary>Gets the folders the tools may read and write, as full paths.</summary>
	public List<string> Roots { get; } = new();

	/// <summary>Gets or sets the largest image, in pixels per frame.</summary>
	public long MaxPixels { get; set; } = 64L * 1024 * 1024;

	/// <summary>Gets or sets the most documents open at the same time.</summary>
	public int MaxDocuments { get; set; } = 64;

	/// <summary>Gets or sets a value indicating whether the tools never write files.</summary>
	public bool ReadOnly { get; set; }

	/// <summary>Gets or sets the largest number of drawing operations in one call.</summary>
	public int MaxOperations { get; set; } = 10000;

	/// <summary>Gets or sets the largest number of drawing operations a vector document keeps.</summary>
	public int MaxRecordedOperations { get; set; } = 100000;

	/// <summary>Gets or sets the largest file the tools read, in bytes.</summary>
	public long MaxFileBytes { get; set; } = 256L * 1024 * 1024;

	/// <summary>
	/// Parses the command line.
	/// </summary>
	/// <param name="args">The arguments.</param>
	/// <returns>The options, or null when <c>--help</c> was given.</returns>
	/// <exception cref="ArgumentException">An argument is not valid.</exception>
	public static ServerOptions? Parse(string[] args)
	{
		ServerOptions options = new();
		for (int i = 0; i < args.Length; i++)
		{
			string arg = args[i];
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{arg} needs a value.");
			switch (arg)
			{
				case "--help" or "-h" or "-?":
					return null;
				case "--root":
					string root = Path.GetFullPath(Next());
					if (!Directory.Exists(root))
					{
						throw new ArgumentException($"The root folder '{root}' does not exist.");
					}

					options.Roots.Add(Path.TrimEndingDirectorySeparator(root));
					break;
				case "--max-pixels":
					options.MaxPixels = long.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture);
					break;
				case "--max-documents":
					options.MaxDocuments = int.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture);
					break;
				case "--read-only":
					options.ReadOnly = true;
					break;
				default:
					throw new ArgumentException($"Unknown argument '{arg}'.");
			}
		}

		if (options.Roots.Count == 0)
		{
			options.Roots.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory.GetCurrentDirectory())));
		}

		return options;
	}

	/// <summary>
	/// Resolves a path given by the agent: relative paths resolve against the first root, and the result must be inside
	/// a root.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <param name="write">Whether the file will be written.</param>
	/// <returns>The full path.</returns>
	/// <exception cref="ToolException">The path is outside the roots, or writing is not allowed.</exception>
	public string ResolvePath(string path, bool write)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			throw new ToolException("The path is empty.");
		}

		if (write && this.ReadOnly)
		{
			throw new ToolException("The server runs with --read-only: files cannot be written. Omit the path to get the bytes as base64.");
		}

		string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(this.Roots[0], path));
		StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		foreach (string root in this.Roots)
		{
			if (full.Equals(root, comparison) || full.StartsWith(root + Path.DirectorySeparatorChar, comparison))
			{
				if (write)
				{
					string? folder = Path.GetDirectoryName(full);
					if (folder is not null && !Directory.Exists(folder))
					{
						throw new ToolException($"The folder '{folder}' does not exist.");
					}
				}

				return full;
			}
		}

		throw new ToolException($"'{path}' is outside the folders this server may use: {string.Join(", ", this.Roots)}.");
	}

	/// <summary>
	/// Throws when an image of the given size is larger than the limit.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	public void CheckSize(int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			throw new ToolException($"The size {width}x{height} is not valid: width and height must be positive.");
		}

		if ((long)width * height > this.MaxPixels)
		{
			throw new ToolException($"The size {width}x{height} is larger than the limit of {this.MaxPixels} pixels (--max-pixels).");
		}
	}
}

/// <summary>
/// An error the agent can fix: its message is returned as the tool result.
/// </summary>
public sealed class ToolException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ToolException"/> class.
	/// </summary>
	/// <param name="message">The message for the agent.</param>
	public ToolException(string message)
		: base(message)
	{
	}
}
