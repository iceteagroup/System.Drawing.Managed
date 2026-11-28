// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace SystemDrawing.Mcp;

/// <summary>
/// The variables an expression reads: numbers and number arrays, in nested scopes.
/// </summary>
internal sealed class Scope
{
	private readonly Scope? parent;
	private readonly Dictionary<string, double> numbers = new(StringComparer.Ordinal);
	private readonly Dictionary<string, double[]> arrays;

	/// <summary>Initializes a new instance of the <see cref="Scope"/> class.</summary>
	/// <param name="parent">The enclosing scope, or null.</param>
	public Scope(Scope? parent = null)
	{
		this.parent = parent;
		this.arrays = new(StringComparer.Ordinal);
	}

	/// <summary>Sets a number.</summary>
	/// <param name="name">The name.</param>
	/// <param name="value">The value.</param>
	public void Set(string name, double value) => this.numbers[name] = value;

	/// <summary>Sets an array.</summary>
	/// <param name="name">The name.</param>
	/// <param name="values">The values.</param>
	public void SetArray(string name, double[] values) => this.arrays[name] = values;

	/// <summary>Gets a number.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The value.</returns>
	public double Get(string name)
	{
		for (Scope? s = this; s is not null; s = s.parent)
		{
			if (s.numbers.TryGetValue(name, out double v))
			{
				return v;
			}
		}

		throw new ToolException(this.FindArray(name) is null
			? $"Unknown variable '{name}'."
			: $"'{name}' is an array: index it, e.g. {name}[i], or use len({name}).");
	}

	/// <summary>Gets an array, or null.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The values.</returns>
	public double[]? FindArray(string name)
	{
		for (Scope? s = this; s is not null; s = s.parent)
		{
			if (s.arrays.TryGetValue(name, out double[]? a))
			{
				return a;
			}
		}

		return null;
	}
}

/// <summary>
/// A small, safe arithmetic expression language for templates: numbers, variables, arrays (<c>a[i]</c>),
/// <c>+ - * / % ^</c>, comparisons (<c>&lt; &lt;= &gt; &gt;= == !=</c>, giving 1 or 0), <c>&amp;&amp; || !</c>,
/// <c>c ? a : b</c> and functions (see <see cref="Functions"/>). Nothing else: no reflection, no strings.
/// </summary>
internal static class Expr
{
	/// <summary>The function names, for error messages and the tool description.</summary>
	public const string Functions = "sin cos tan asin acos atan atan2(y,x) sqrt abs sign min(a,b,...) max(a,b,...) floor ceil round(x[,digits]) trunc frac pow(x,y) exp log(x[,base]) hypot(x,y) lerp(a,b,u) clamp(x,lo,hi) smoothstep(e0,e1,x) mod(x,y) (always positive) deg(rad) rad(deg) rand(seed[,seed2]) (deterministic 0..1) len(array) sum(array) maxof(array) minof(array)";

	private static readonly Dictionary<string, Func<Scope, double>> Cache = new(StringComparer.Ordinal);

	/// <summary>
	/// Evaluates an expression.
	/// </summary>
	/// <param name="text">The expression.</param>
	/// <param name="scope">The variables.</param>
	/// <returns>The value.</returns>
	public static double Eval(string text, Scope scope)
	{
		Func<Scope, double> f;
		lock (Cache)
		{
			if (!Cache.TryGetValue(text, out f!))
			{
				f = new Parser(text).ParseAll();
				if (Cache.Count > 10000)
				{
					Cache.Clear();
				}

				Cache[text] = f;
			}
		}

		double value = f(scope);
		if (double.IsNaN(value) || double.IsInfinity(value))
		{
			throw new ToolException($"'{text}' is not a finite number (division by zero, or a function outside its domain).");
		}

		return value;
	}

	/// <summary>A deterministic pseudo-random number in [0, 1) from seeds.</summary>
	private static double Rand(double a, double b)
	{
		ulong x = (ulong)BitConverter.DoubleToInt64Bits(a) * 0x9E3779B97F4A7C15UL;
		x ^= (ulong)BitConverter.DoubleToInt64Bits(b + 0.5) * 0xC2B2AE3D27D4EB4FUL;
		x ^= x >> 33;
		x *= 0xFF51AFD7ED558CCDUL;
		x ^= x >> 33;
		x *= 0xC4CEB9FE1A85EC53UL;
		x ^= x >> 33;
		return (x >> 11) * (1.0 / (1UL << 53));
	}

	private sealed class Parser
	{
		private readonly string s;
		private int pos;

		public Parser(string s) => this.s = s;

		public Func<Scope, double> ParseAll()
		{
			Func<Scope, double> e = this.Ternary();
			this.Skip();
			if (this.pos < this.s.Length)
			{
				throw this.Error("Unexpected text");
			}

			return e;
		}

		private ToolException Error(string what) => new($"{what} at position {this.pos + 1} of '{this.s}'.");

		private void Skip()
		{
			while (this.pos < this.s.Length && char.IsWhiteSpace(this.s[this.pos]))
			{
				this.pos++;
			}
		}

		private bool Eat(string token)
		{
			this.Skip();
			if (string.CompareOrdinal(this.s, this.pos, token, 0, token.Length) == 0)
			{
				// '=' of '==' and '<' of '<=' are not '=' and '<'.
				if (token.Length == 1 && token is "<" or ">" or "!" or "=" && this.pos + 1 < this.s.Length && this.s[this.pos + 1] == '=')
				{
					return false;
				}

				if (token is "&" or "|" && this.pos + 1 < this.s.Length && this.s[this.pos + 1] == token[0])
				{
					return false;
				}

				this.pos += token.Length;
				return true;
			}

			return false;
		}

		private Func<Scope, double> Ternary()
		{
			Func<Scope, double> c = this.Or();
			if (this.Eat("?"))
			{
				Func<Scope, double> a = this.Ternary();
				if (!this.Eat(":"))
				{
					throw this.Error("':' expected");
				}

				Func<Scope, double> b = this.Ternary();
				return sc => c(sc) != 0 ? a(sc) : b(sc);
			}

			return c;
		}

		private Func<Scope, double> Or()
		{
			Func<Scope, double> l = this.And();
			while (this.Eat("||"))
			{
				Func<Scope, double> a = l, r = this.And();
				l = sc => a(sc) != 0 || r(sc) != 0 ? 1 : 0;
			}

			return l;
		}

		private Func<Scope, double> And()
		{
			Func<Scope, double> l = this.Compare();
			while (this.Eat("&&"))
			{
				Func<Scope, double> a = l, r = this.Compare();
				l = sc => a(sc) != 0 && r(sc) != 0 ? 1 : 0;
			}

			return l;
		}

		private Func<Scope, double> Compare()
		{
			Func<Scope, double> l = this.Additive();
			while (true)
			{
				Func<Scope, double> a = l;
				if (this.Eat("<="))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => a(sc) <= r(sc) ? 1 : 0;
				}
				else if (this.Eat(">="))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => a(sc) >= r(sc) ? 1 : 0;
				}
				else if (this.Eat("=="))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => Math.Abs(a(sc) - r(sc)) < 1e-9 ? 1 : 0;
				}
				else if (this.Eat("!="))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => Math.Abs(a(sc) - r(sc)) >= 1e-9 ? 1 : 0;
				}
				else if (this.Eat("<"))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => a(sc) < r(sc) ? 1 : 0;
				}
				else if (this.Eat(">"))
				{
					Func<Scope, double> r = this.Additive();
					l = sc => a(sc) > r(sc) ? 1 : 0;
				}
				else
				{
					return l;
				}
			}
		}

		private Func<Scope, double> Additive()
		{
			Func<Scope, double> l = this.Multiplicative();
			while (true)
			{
				Func<Scope, double> a = l;
				if (this.Eat("+"))
				{
					Func<Scope, double> r = this.Multiplicative();
					l = sc => a(sc) + r(sc);
				}
				else if (this.Eat("-"))
				{
					Func<Scope, double> r = this.Multiplicative();
					l = sc => a(sc) - r(sc);
				}
				else
				{
					return l;
				}
			}
		}

		private Func<Scope, double> Multiplicative()
		{
			Func<Scope, double> l = this.Unary();
			while (true)
			{
				Func<Scope, double> a = l;
				if (this.Eat("*"))
				{
					Func<Scope, double> r = this.Unary();
					l = sc => a(sc) * r(sc);
				}
				else if (this.Eat("/"))
				{
					Func<Scope, double> r = this.Unary();
					l = sc => a(sc) / r(sc);
				}
				else if (this.Eat("%"))
				{
					Func<Scope, double> r = this.Unary();
					l = sc => a(sc) % r(sc);
				}
				else
				{
					return l;
				}
			}
		}

		private Func<Scope, double> Unary()
		{
			if (this.Eat("-"))
			{
				Func<Scope, double> e = this.Unary();
				return sc => -e(sc);
			}

			if (this.Eat("+"))
			{
				return this.Unary();
			}

			if (this.Eat("!"))
			{
				Func<Scope, double> e = this.Unary();
				return sc => e(sc) == 0 ? 1 : 0;
			}

			return this.Power();
		}

		private Func<Scope, double> Power()
		{
			Func<Scope, double> b = this.Primary();
			if (this.Eat("^"))
			{
				Func<Scope, double> e = this.Unary();
				return sc => Math.Pow(b(sc), e(sc));
			}

			return b;
		}

		private Func<Scope, double> Primary()
		{
			this.Skip();
			if (this.pos >= this.s.Length)
			{
				throw this.Error("Unexpected end");
			}

			char c = this.s[this.pos];
			if (this.Eat("("))
			{
				Func<Scope, double> e = this.Ternary();
				if (!this.Eat(")"))
				{
					throw this.Error("')' expected");
				}

				return e;
			}

			if (char.IsDigit(c) || c == '.')
			{
				int start = this.pos;
				while (this.pos < this.s.Length && (char.IsDigit(this.s[this.pos]) || this.s[this.pos] == '.'))
				{
					this.pos++;
				}

				if (this.pos < this.s.Length && this.s[this.pos] is 'e' or 'E' && this.pos + 1 < this.s.Length && (char.IsDigit(this.s[this.pos + 1]) || this.s[this.pos + 1] is '-' or '+'))
				{
					this.pos += 2;
					while (this.pos < this.s.Length && char.IsDigit(this.s[this.pos]))
					{
						this.pos++;
					}
				}

				if (!double.TryParse(this.s.AsSpan(start, this.pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
				{
					throw this.Error("Bad number");
				}

				return _ => v;
			}

			if (char.IsLetter(c) || c == '_')
			{
				int start = this.pos;
				while (this.pos < this.s.Length && (char.IsLetterOrDigit(this.s[this.pos]) || this.s[this.pos] == '_'))
				{
					this.pos++;
				}

				string name = this.s.Substring(start, this.pos - start);
				if (this.Eat("("))
				{
					List<Func<Scope, double>> args = new();
					string? arrayArg = null;
					if (name is "len" or "sum" or "maxof" or "minof")
					{
						this.Skip();
						int a0 = this.pos;
						while (this.pos < this.s.Length && (char.IsLetterOrDigit(this.s[this.pos]) || this.s[this.pos] == '_'))
						{
							this.pos++;
						}

						arrayArg = this.s.Substring(a0, this.pos - a0);
					}
					else if (!this.Eat(")"))
					{
						do
						{
							args.Add(this.Ternary());
						}
						while (this.Eat(","));
					}
					else
					{
						return Function(name, args, null, this);
					}

					if (!this.Eat(")"))
					{
						throw this.Error("')' expected");
					}

					return Function(name, args, arrayArg, this);
				}

				if (this.Eat("["))
				{
					Func<Scope, double> index = this.Ternary();
					if (!this.Eat("]"))
					{
						throw this.Error("']' expected");
					}

					return sc =>
					{
						double[] a = sc.FindArray(name) ?? throw new ToolException($"Unknown array '{name}'.");
						int i = (int)Math.Floor(index(sc));
						return i >= 0 && i < a.Length ? a[i] : throw new ToolException($"{name}[{i}] is outside the array (length {a.Length}).");
					};
				}

				return name switch
				{
					"pi" => _ => Math.PI,
					"tau" => _ => 2 * Math.PI,
					"e" => _ => Math.E,
					_ => sc => sc.Get(name),
				};
			}

			throw this.Error($"Unexpected '{c}'");
		}

		private static Func<Scope, double> Function(string name, List<Func<Scope, double>> a, string? array, Parser p)
		{
			void Arity(int min, int max)
			{
				if (a.Count < min || a.Count > max)
				{
					throw p.Error($"{name}() takes {(min == max ? min.ToString(CultureInfo.InvariantCulture) : $"{min} to {max}")} argument(s)");
				}
			}

			Func<Scope, double[]> Arr() => sc => sc.FindArray(array!) ?? throw new ToolException($"Unknown array '{array}'.");
			switch (name)
			{
				case "len":
					{
						Func<Scope, double[]> arr = Arr();
						return sc => arr(sc).Length;
					}

				case "sum":
					{
						Func<Scope, double[]> arr = Arr();
						return sc => arr(sc).Sum();
					}

				case "maxof":
					{
						Func<Scope, double[]> arr = Arr();
						return sc => arr(sc).DefaultIfEmpty(0).Max();
					}

				case "minof":
					{
						Func<Scope, double[]> arr = Arr();
						return sc => arr(sc).DefaultIfEmpty(0).Min();
					}
			}

			Func<Scope, double> x = a.Count > 0 ? a[0] : _ => 0;
			Func<Scope, double> y = a.Count > 1 ? a[1] : _ => 0;
			Func<Scope, double> z = a.Count > 2 ? a[2] : _ => 0;
			switch (name)
			{
				case "sin": Arity(1, 1); return sc => Math.Sin(x(sc));
				case "cos": Arity(1, 1); return sc => Math.Cos(x(sc));
				case "tan": Arity(1, 1); return sc => Math.Tan(x(sc));
				case "asin": Arity(1, 1); return sc => Math.Asin(x(sc));
				case "acos": Arity(1, 1); return sc => Math.Acos(x(sc));
				case "atan": Arity(1, 1); return sc => Math.Atan(x(sc));
				case "atan2": Arity(2, 2); return sc => Math.Atan2(x(sc), y(sc));
				case "sqrt": Arity(1, 1); return sc => Math.Sqrt(x(sc));
				case "abs": Arity(1, 1); return sc => Math.Abs(x(sc));
				case "sign": Arity(1, 1); return sc => Math.Sign(x(sc));
				case "floor": Arity(1, 1); return sc => Math.Floor(x(sc));
				case "ceil": Arity(1, 1); return sc => Math.Ceiling(x(sc));
				case "trunc": Arity(1, 1); return sc => Math.Truncate(x(sc));
				case "frac": Arity(1, 1); return sc => x(sc) - Math.Floor(x(sc));
				case "round": Arity(1, 2); return a.Count == 1 ? sc => Math.Round(x(sc), MidpointRounding.AwayFromZero) : sc => Math.Round(x(sc), Math.Clamp((int)y(sc), 0, 15), MidpointRounding.AwayFromZero);
				case "pow": Arity(2, 2); return sc => Math.Pow(x(sc), y(sc));
				case "exp": Arity(1, 1); return sc => Math.Exp(x(sc));
				case "log": Arity(1, 2); return a.Count == 1 ? sc => Math.Log(x(sc)) : sc => Math.Log(x(sc), y(sc));
				case "hypot": Arity(2, 2); return sc => Math.Sqrt((x(sc) * x(sc)) + (y(sc) * y(sc)));
				case "mod": Arity(2, 2); return sc => { double m = y(sc); double r = x(sc) % m; return r < 0 ? r + Math.Abs(m) : r; };
				case "lerp": Arity(3, 3); return sc => x(sc) + ((y(sc) - x(sc)) * z(sc));
				case "clamp": Arity(3, 3); return sc => Math.Min(Math.Max(x(sc), y(sc)), z(sc));
				case "smoothstep":
					Arity(3, 3);
					return sc =>
					{
						double e0 = x(sc), e1 = y(sc);
						double u = Math.Clamp((z(sc) - e0) / (e1 - e0), 0, 1);
						return u * u * (3 - (2 * u));
					};
				case "deg": Arity(1, 1); return sc => x(sc) * 180 / Math.PI;
				case "rad": Arity(1, 1); return sc => x(sc) * Math.PI / 180;
				case "rand": Arity(1, 2); return sc => Rand(x(sc), y(sc));
				case "min":
					if (a.Count == 0)
					{
						throw p.Error("min() needs arguments");
					}

					return sc => a.Min(f => f(sc));
				case "max":
					if (a.Count == 0)
					{
						throw p.Error("max() needs arguments");
					}

					return sc => a.Max(f => f(sc));
				default:
					throw p.Error($"Unknown function '{name}' (available: {Functions})");
			}
		}
	}
}
