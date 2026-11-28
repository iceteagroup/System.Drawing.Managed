// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SystemDrawing.Mcp;

/// <summary>
/// Expands a template of drawing operations into plain <see cref="DrawOp"/>s: values written <c>"=expr"</c> become
/// numbers, <c>{{expr}}</c> inside other strings is replaced by its value, and the control ops <c>repeat</c>,
/// <c>let</c> and <c>if</c> unroll.
/// </summary>
internal static partial class Template
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	/// <summary>
	/// Expands a list of template ops.
	/// </summary>
	/// <param name="ops">The ops.</param>
	/// <param name="scope">The variables.</param>
	/// <param name="output">Receives the plain ops.</param>
	/// <param name="limit">The most ops the expansion may produce.</param>
	public static void Expand(JsonElement ops, Scope scope, List<DrawOp> output, int limit)
	{
		if (ops.ValueKind != JsonValueKind.Array)
		{
			throw new ToolException("'ops' must be an array of operations.");
		}

		Scope local = new(scope);
		int index = 0;
		foreach (JsonElement op in ops.EnumerateArray())
		{
			try
			{
				ExpandOne(op, local, output, limit, 0);
			}
			catch (ToolException e) when (!e.Message.StartsWith("ops[", StringComparison.Ordinal))
			{
				throw new ToolException($"ops[{index}]: {e.Message}");
			}

			index++;
		}
	}

	/// <summary>
	/// Replaces each <c>{{expr}}</c> in a string by the value of the expression.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="scope">The variables.</param>
	/// <returns>The text with the values.</returns>
	public static string Interpolate(string text, Scope scope)
	{
		if (!text.Contains("{{", StringComparison.Ordinal))
		{
			return text;
		}

		return Placeholder().Replace(text, m => Format(Expr.Eval(m.Groups[1].Value, scope)));
	}

	/// <summary>
	/// Formats a number for interpolation: up to 4 decimals, invariant.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	public static string Format(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

	/// <summary>
	/// Evaluates a JSON value as a number: a number, or a string <c>"=expr"</c> (or a plain numeric string).
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="scope">The variables.</param>
	/// <param name="what">The field, for errors.</param>
	/// <returns>The number.</returns>
	public static double Number(JsonElement value, Scope scope, string what)
	{
		switch (value.ValueKind)
		{
			case JsonValueKind.Number:
				return value.GetDouble();
			case JsonValueKind.String:
				string s = value.GetString()!.Trim();
				return Expr.Eval(s.StartsWith('=') ? s.Substring(1) : s, scope);
			case JsonValueKind.True:
				return 1;
			case JsonValueKind.False:
				return 0;
			default:
				throw new ToolException($"'{what}' must be a number or an \"=expression\".");
		}
	}

	private static void ExpandOne(JsonElement op, Scope scope, List<DrawOp> output, int limit, int depth)
	{
		if (depth > 16)
		{
			throw new ToolException("Control ops are nested more than 16 levels deep.");
		}

		if (op.ValueKind != JsonValueKind.Object || !op.TryGetProperty("op", out JsonElement name) || name.ValueKind != JsonValueKind.String)
		{
			throw new ToolException("Each operation must be an object with an 'op'.");
		}

		switch (name.GetString())
		{
			case "let":
				if (!op.TryGetProperty("vars", out JsonElement vars) || vars.ValueKind != JsonValueKind.Object)
				{
					throw new ToolException("'let' needs 'vars': {\"name\": value or \"=expression\", ...}.");
				}

				foreach (JsonProperty v in vars.EnumerateObject())
				{
					if (v.Value.ValueKind == JsonValueKind.Array)
					{
						scope.SetArray(v.Name, v.Value.EnumerateArray().Select(x => Number(x, scope, v.Name)).ToArray());
					}
					else
					{
						scope.Set(v.Name, Number(v.Value, scope, v.Name));
					}
				}

				return;
			case "repeat":
				{
					double count = op.TryGetProperty("count", out JsonElement c) ? Number(c, scope, "count") : throw new ToolException("'repeat' needs 'count'.");
					string var = op.TryGetProperty("var", out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "i";
					if (!op.TryGetProperty("ops", out JsonElement body) || body.ValueKind != JsonValueKind.Array)
					{
						throw new ToolException("'repeat' needs 'ops': the operations to repeat.");
					}

					int n = (int)Math.Floor(count);
					if (n > 100000)
					{
						throw new ToolException($"'repeat' count {n} is more than 100000.");
					}

					for (int i = 0; i < n; i++)
					{
						Scope inner = new(scope);
						inner.Set(var, i);
						inner.Set(var + "n", n);
						foreach (JsonElement child in body.EnumerateArray())
						{
							ExpandOne(child, inner, output, limit, depth + 1);
						}
					}

					return;
				}

			case "if":
				{
					double cond = op.TryGetProperty("cond", out JsonElement c) ? Number(c, scope, "cond") : throw new ToolException("'if' needs 'cond' (an \"=expression\"; nonzero is true).");
					string branch = cond != 0 ? "ops" : "else";
					if (op.TryGetProperty(branch, out JsonElement body))
					{
						Scope inner = new(scope);
						foreach (JsonElement child in body.EnumerateArray())
						{
							ExpandOne(child, inner, output, limit, depth + 1);
						}
					}

					return;
				}
		}

		if (output.Count >= limit)
		{
			throw new ToolException($"The template expands to more than {limit} operations.");
		}

		using MemoryStream buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			WriteResolved(op, scope, writer, numeric: false);
		}

		output.Add(JsonSerializer.Deserialize<DrawOp>(buffer.ToArray(), Json)!);
	}

	/// <summary>The fields of DrawOp, BrushSpec and PenSpec that hold numbers (or arrays of numbers).</summary>
	private static readonly HashSet<string> NumericFields = new(StringComparer.OrdinalIgnoreCase)
	{
		"rect", "points", "radius", "radiusY", "startAngle", "sweepAngle", "tension", "strokeWidth", "fontSize", "srcRect",
		"opacity", "frame", "translate", "rotate", "scale", "shear", "matrix", "origin", "positions", "start", "end",
		"angle", "center", "width", "dashPattern", "dashOffset", "miterLimit", "compound",
	};

	/// <summary>The fields that hold booleans: an expression gives true when it is nonzero.</summary>
	private static readonly HashSet<string> BoolFields = new(StringComparer.OrdinalIgnoreCase)
	{
		"closed", "bold", "italic", "underline", "strikeout", "wrap", "rtl", "vertical", "clipText", "typographic", "append", "antialias",
	};

	private static void WriteResolved(JsonElement value, Scope scope, Utf8JsonWriter writer, bool numeric, string field = "")
	{
		if (value.ValueKind == JsonValueKind.String && BoolFields.Contains(field))
		{
			writer.WriteBooleanValue(Number(value, scope, field) != 0);
			return;
		}

		switch (value.ValueKind)
		{
			case JsonValueKind.Object:
				writer.WriteStartObject();
				foreach (JsonProperty p in value.EnumerateObject())
				{
					writer.WritePropertyName(p.Name);
					WriteResolved(p.Value, scope, writer, NumericFields.Contains(p.Name), p.Name);
				}

				writer.WriteEndObject();
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();
				foreach (JsonElement item in value.EnumerateArray())
				{
					WriteResolved(item, scope, writer, numeric, field);
				}

				writer.WriteEndArray();
				break;
			case JsonValueKind.String:
				{
					string s = value.GetString()!;
					string trimmed = s.TrimStart();
					if (trimmed.StartsWith('='))
					{
						double v = Expr.Eval(trimmed.Substring(1), scope);
						if (numeric)
						{
							writer.WriteNumberValue(v);
						}
						else
						{
							writer.WriteStringValue(Format(v));
						}
					}
					else if (numeric)
					{
						writer.WriteNumberValue(Number(value, scope, field));
					}
					else
					{
						writer.WriteStringValue(Interpolate(s, scope));
					}

					break;
				}

			default:
				value.WriteTo(writer);
				break;
		}
	}

	[GeneratedRegex(@"\{\{(.+?)\}\}", RegexOptions.Singleline)]
	private static partial Regex Placeholder();
}
