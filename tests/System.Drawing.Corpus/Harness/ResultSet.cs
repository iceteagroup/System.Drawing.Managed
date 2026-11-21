// Copyright (c) Ice Tea Group LLC.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace DrawingCorpus;

/// <summary>
/// The results of one corpus run: <c>&lt;out&gt;/&lt;engine&gt;/results.json</c> next to the case PNGs.
/// </summary>
internal sealed class ResultSet
{
	/// <summary>
	/// The file name of the results inside an engine folder.
	/// </summary>
	public const string FileName = "results.json";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	};

	/// <summary>
	/// Gets or sets the engine label given with <c>--engine</c>.
	/// </summary>
	public string Engine { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the build flavour (<c>sdm</c> or <c>gdiplus</c>).
	/// </summary>
	public string Flavour { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the System.Drawing assembly the corpus ran against (name, version, location).
	/// </summary>
	public string DrawingAssembly { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the operating system description.
	/// </summary>
	public string OS { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the .NET runtime description.
	/// </summary>
	public string Runtime { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets when the run finished (UTC).
	/// </summary>
	public DateTime GeneratedUtc { get; set; }

	/// <summary>
	/// Gets or sets the wall-clock duration in seconds.
	/// </summary>
	public double DurationSeconds { get; set; }

	/// <summary>
	/// Gets or sets the corpus version (<see cref="CaseRegistry.Version"/>) the results were produced with.
	/// </summary>
	public int CorpusVersion { get; set; }

	/// <summary>
	/// Gets or sets the font families the documented font set resolved to on this machine.
	/// </summary>
	public SortedDictionary<string, string> Fonts { get; set; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the case results, sorted by id.
	/// </summary>
	public List<CaseResult> Cases { get; set; } = new();

	/// <summary>
	/// Loads <c>results.json</c> from an engine folder (or a direct file path).
	/// </summary>
	/// <param name="path">The folder or the file.</param>
	/// <returns>The results, with values converted to <see cref="double"/>, <see cref="bool"/> or <see cref="string"/>.</returns>
	public static ResultSet Load(string path)
	{
		string file = Directory.Exists(path) ? Path.Combine(path, FileName) : path;
		ResultSet set = JsonSerializer.Deserialize<ResultSet>(File.ReadAllText(file), JsonOptions)
			?? throw new InvalidDataException("Empty result file " + file);
		foreach (CaseResult result in set.Cases)
		{
			foreach (string key in result.Values.Keys.ToList())
			{
				result.Values[key] = Normalize(result.Values[key]);
			}
		}

		return set;
	}

	/// <summary>
	/// Writes <c>results.json</c> into an engine folder.
	/// </summary>
	/// <param name="folder">The folder.</param>
	public void Save(string folder)
	{
		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, JsonOptions));
	}

	private static object Normalize(object value)
	{
		if (value is JsonElement e)
		{
			return e.ValueKind switch
			{
				JsonValueKind.Number => e.GetDouble(),
				JsonValueKind.True => true,
				JsonValueKind.False => false,
				JsonValueKind.String => e.GetString() ?? string.Empty,
				_ => e.ToString(),
			};
		}

		return value;
	}
}

/// <summary>
/// The result of one case.
/// </summary>
internal sealed class CaseResult
{
	/// <summary>
	/// Gets or sets the case id.
	/// </summary>
	public string Id { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the area.
	/// </summary>
	public string Area { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the status: <c>ok</c>, <c>crash</c> (an exception escaped the script) or <c>timeout</c>.
	/// </summary>
	public string Status { get; set; } = "ok";

	/// <summary>
	/// Gets or sets the type of the exception that escaped the script.
	/// </summary>
	public string? Exception { get; set; }

	/// <summary>
	/// Gets or sets the exception message and the innermost stack frames (informational).
	/// </summary>
	public string? Message { get; set; }

	/// <summary>
	/// Gets or sets the run time in milliseconds.
	/// </summary>
	public double Ms { get; set; }

	/// <summary>
	/// Gets or sets the image file relative to the engine folder, or <c>null</c> for a numbers-only case.
	/// </summary>
	public string? Image { get; set; }

	/// <summary>
	/// Gets or sets the image-match threshold of the case (percentage of differing pixels).
	/// </summary>
	public double Threshold { get; set; }

	/// <summary>
	/// Gets or sets the recorded values.
	/// </summary>
	public Dictionary<string, object> Values { get; set; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the tolerances of the values that have one.
	/// </summary>
	public Dictionary<string, double>? Tolerances { get; set; }

	/// <summary>
	/// Gets or sets informational values (not compared).
	/// </summary>
	public Dictionary<string, string>? Info { get; set; }
}
