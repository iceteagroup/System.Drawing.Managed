// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DrawingCorpus;

/// <summary>
/// One corpus case: a stable id (<c>area/name</c>), a canvas size and the drawing script.
/// </summary>
/// <param name="Id">The stable id; also the PNG path under the engine folder.</param>
/// <param name="Width">The canvas width in pixels.</param>
/// <param name="Height">The canvas height in pixels.</param>
/// <param name="Run">The script.</param>
internal sealed record CaseDef(string Id, int Width, int Height, Action<Corpus> Run)
{
	/// <summary>
	/// Gets the area (the part of the id before the first slash).
	/// </summary>
	public string Area => this.Id.Split('/')[0];

	/// <summary>
	/// Gets or sets the image score (percentage of differing pixels) under which the image matches the golden;
	/// <c>null</c> uses the area default (<see cref="Tolerances.ImageThreshold"/>).
	/// </summary>
	public double? ImageThreshold { get; init; }

	/// <summary>
	/// Gets or sets the background the canvas is cleared to before the script runs (default white; transparent
	/// checks the untouched alpha).
	/// </summary>
	public Color Background { get; init; } = Color.White;
}

/// <summary>
/// The list cases register into. Each <c>Cases/*.cs</c> class has a <c>static void Register(CaseList list)</c>.
/// </summary>
internal sealed class CaseList : List<CaseDef>
{
	/// <summary>
	/// Adds a canvas case: the script draws on a white canvas of the given size.
	/// </summary>
	/// <param name="id">The stable id.</param>
	/// <param name="width">The canvas width.</param>
	/// <param name="height">The canvas height.</param>
	/// <param name="draw">The script.</param>
	/// <returns>The case (use <c>with</c> to change thresholds).</returns>
	public CaseDef Add(string id, int width, int height, Action<Graphics> draw)
	{
		var def = new CaseDef(id, width, height, c => draw(c.G));
		this.Add(def);
		return def;
	}

	/// <summary>
	/// Adds a case that uses the context (records numbers, makes its own image, or both).
	/// </summary>
	/// <param name="id">The stable id.</param>
	/// <param name="width">The canvas width (used when the script touches <see cref="Corpus.G"/>).</param>
	/// <param name="height">The canvas height.</param>
	/// <param name="run">The script.</param>
	/// <returns>The case.</returns>
	public CaseDef Add(string id, int width, int height, Action<Corpus> run)
	{
		var def = new CaseDef(id, width, height, run);
		this.Add(def);
		return def;
	}

	/// <summary>
	/// Adds a numbers-only case (no canvas unless the script uses <see cref="Corpus.G"/>, 64x64 then).
	/// </summary>
	/// <param name="id">The stable id.</param>
	/// <param name="run">The script.</param>
	/// <returns>The case.</returns>
	public CaseDef Add(string id, Action<Corpus> run) => this.Add(id, 64, 64, run);

	/// <summary>
	/// Adds a case with a transparent background.
	/// </summary>
	/// <param name="id">The stable id.</param>
	/// <param name="width">The canvas width.</param>
	/// <param name="height">The canvas height.</param>
	/// <param name="draw">The script.</param>
	public void AddTransparent(string id, int width, int height, Action<Graphics> draw)
		=> this.Add(new CaseDef(id, width, height, c => draw(c.G)) { Background = Color.Transparent });
}

/// <summary>
/// The context a case runs with: a lazily created canvas and the numeric results it records.
/// </summary>
/// <remarks>
/// Values are numbers (compared with a tolerance), strings and booleans (compared exactly) and colors
/// (<c>#AARRGGBB</c>, compared per channel with a tolerance). <see cref="Info"/> values are reported but never compared.
/// </remarks>
internal sealed class Corpus : IDisposable
{
	/// <summary>
	/// The default absolute tolerance of floating point values.
	/// </summary>
	public const double DefaultTolerance = 0.01;

	private readonly CaseDef def;
	private Bitmap? canvas;
	private Graphics? graphics;
	private Bitmap? image;

	/// <summary>
	/// Initializes a new instance of the <see cref="Corpus"/> class.
	/// </summary>
	/// <param name="def">The case.</param>
	public Corpus(CaseDef def)
	{
		this.def = def;
	}

	/// <summary>
	/// Gets the case id.
	/// </summary>
	public string Id => this.def.Id;

	/// <summary>
	/// Gets the recorded values in recording order.
	/// </summary>
	public Dictionary<string, object> Values { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the tolerances of the recorded values that have one.
	/// </summary>
	public Dictionary<string, double> Tolerances { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the informational values (never compared).
	/// </summary>
	public Dictionary<string, string> Infos { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the canvas bitmap (32bppArgb, cleared to the case background), creating it on first use.
	/// </summary>
	public Bitmap Canvas
	{
		get
		{
			if (this.canvas == null)
			{
				this.canvas = new Bitmap(this.def.Width, this.def.Height, PixelFormat.Format32bppArgb);
				using Graphics g = Graphics.FromImage(this.canvas);
				g.Clear(this.def.Background);
			}

			return this.canvas;
		}
	}

	/// <summary>
	/// Gets a Graphics on the canvas, creating both on first use.
	/// </summary>
	public Graphics G => this.graphics ??= Graphics.FromImage(this.Canvas);

	/// <summary>
	/// Sets the bitmap that is saved as the case image instead of the canvas. The context takes ownership.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	public void SetImage(Bitmap bitmap)
	{
		if (!ReferenceEquals(this.image, bitmap))
		{
			this.image?.Dispose();
		}

		this.image = bitmap;
	}

	/// <summary>
	/// Records a number.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	/// <param name="tolerance">The absolute tolerance used when comparing.</param>
	public void Record(string key, double value, double tolerance = DefaultTolerance)
	{
		this.Values[key] = double.IsFinite(value) ? Math.Round(value, 5) : value.ToString(CultureInfo.InvariantCulture);
		if (tolerance > 0 && double.IsFinite(value))
		{
			this.Tolerances[key] = tolerance;
		}
	}

	/// <summary>
	/// Records an integer (exact).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Record(string key, long value) => this.Values[key] = (double)value;

	/// <summary>
	/// Records an integer with a tolerance.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	/// <param name="tolerance">The absolute tolerance.</param>
	public void Record(string key, int value, double tolerance) => this.Record(key, (double)value, tolerance);

	/// <summary>
	/// Records a boolean.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Record(string key, bool value) => this.Values[key] = value;

	/// <summary>
	/// Records a string (exact).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Record(string key, string? value) => this.Values[key] = value ?? "(null)";

	/// <summary>
	/// Records a value of an enum by name.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Record(string key, Enum value) => this.Values[key] = value.ToString();

	/// <summary>
	/// Records a color as <c>#AARRGGBB</c>, compared per channel.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="color">The color.</param>
	/// <param name="tolerance">The per-channel tolerance.</param>
	public void Record(string key, Color color, int tolerance = 0)
	{
		this.Values[key] = "#" + ((uint)color.ToArgb()).ToString("X8", CultureInfo.InvariantCulture);
		if (tolerance > 0)
		{
			this.Tolerances[key] = tolerance;
		}
	}

	/// <summary>
	/// Records a rectangle as four numbers.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="r">The rectangle.</param>
	/// <param name="tolerance">The tolerance.</param>
	public void Record(string key, RectangleF r, double tolerance = DefaultTolerance)
	{
		this.Record(key + ".x", r.X, tolerance);
		this.Record(key + ".y", r.Y, tolerance);
		this.Record(key + ".w", r.Width, tolerance);
		this.Record(key + ".h", r.Height, tolerance);
	}

	/// <summary>
	/// Records a size as two numbers.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="s">The size.</param>
	/// <param name="tolerance">The tolerance.</param>
	public void Record(string key, SizeF s, double tolerance = DefaultTolerance)
	{
		this.Record(key + ".w", s.Width, tolerance);
		this.Record(key + ".h", s.Height, tolerance);
	}

	/// <summary>
	/// Records a point as two numbers.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="p">The point.</param>
	/// <param name="tolerance">The tolerance.</param>
	public void Record(string key, PointF p, double tolerance = DefaultTolerance)
	{
		this.Record(key + ".x", p.X, tolerance);
		this.Record(key + ".y", p.Y, tolerance);
	}

	/// <summary>
	/// Records a point list: the count and up to <paramref name="max"/> points.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="points">The points.</param>
	/// <param name="tolerance">The tolerance.</param>
	/// <param name="max">The maximum number of points recorded one by one.</param>
	public void Record(string key, PointF[] points, double tolerance = DefaultTolerance, int max = 64)
	{
		this.Record(key + ".count", points.Length);
		for (int i = 0; i < points.Length && i < max; i++)
		{
			this.Record(key + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", points[i], tolerance);
		}
	}

	/// <summary>
	/// Records a float array (count and values).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="values">The values.</param>
	/// <param name="tolerance">The tolerance.</param>
	public void Record(string key, float[] values, double tolerance = DefaultTolerance)
	{
		this.Record(key + ".count", values.Length);
		for (int i = 0; i < values.Length && i < 64; i++)
		{
			this.Record(key + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", values[i], tolerance);
		}
	}

	/// <summary>
	/// Records a byte array as a short SHA-256 hash (exact).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="data">The bytes.</param>
	public void Hash(string key, byte[] data)
		=> this.Values[key] = Convert.ToHexString(SHA256.HashData(data))[..16].ToLowerInvariant();

	/// <summary>
	/// Records an informational value (shown in the report, never compared).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Info(string key, string? value) => this.Infos[key] = value ?? "(null)";

	/// <summary>
	/// Runs an action and records the type of the exception it throws, or <c>none</c>.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="action">The action.</param>
	public void Throws(string key, Action action)
	{
		try
		{
			action();
			this.Record(key, "none");
		}
		catch (Exception ex)
		{
			this.Record(key, ex.GetType().FullName);
		}
	}

	/// <summary>
	/// Runs a function and records its result, or the exception type it throws.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="func">The function.</param>
	/// <param name="tolerance">The tolerance for numeric results.</param>
	public void Try(string key, Func<object?> func, double tolerance = DefaultTolerance)
	{
		object? value;
		try
		{
			value = func();
		}
		catch (Exception ex)
		{
			this.Record(key, "!" + ex.GetType().FullName);
			return;
		}

		switch (value)
		{
			case null:
				this.Record(key, "(null)");
				break;
			case bool b:
				this.Record(key, b);
				break;
			case float f:
				this.Record(key, f, tolerance);
				break;
			case double d:
				this.Record(key, d, tolerance);
				break;
			case int i:
				this.Record(key, i);
				break;
			case long l:
				this.Record(key, l);
				break;
			case Color col:
				this.Record(key, col, (int)tolerance);
				break;
			case RectangleF rf:
				this.Record(key, rf, tolerance);
				break;
			case Rectangle r:
				this.Record(key, (RectangleF)r, 0);
				break;
			case SizeF sf:
				this.Record(key, sf, tolerance);
				break;
			case Size s:
				this.Record(key, (SizeF)s, 0);
				break;
			case PointF pf:
				this.Record(key, pf, tolerance);
				break;
			case Point p:
				this.Record(key, (PointF)p, 0);
				break;
			case PointF[] pts:
				this.Record(key, pts, tolerance);
				break;
			case Enum e:
				this.Record(key, e);
				break;
			default:
				this.Record(key, Convert.ToString(value, CultureInfo.InvariantCulture));
				break;
		}
	}

	/// <summary>
	/// Records the canvas pixel at a position (straight ARGB).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="x">The column.</param>
	/// <param name="y">The row.</param>
	/// <param name="tolerance">The per-channel tolerance.</param>
	public void Pixel(string key, int x, int y, int tolerance = 2)
	{
		Flush(this.graphics);
		this.Record(key, this.Canvas.GetPixel(x, y), tolerance);
	}

	/// <summary>
	/// Records a hash of the 32bppArgb bytes of a bitmap (exact).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="bitmap">The bitmap.</param>
	public void HashPixels(string key, Bitmap bitmap) => this.Hash(key, ReadArgb(bitmap));

	/// <summary>
	/// Reads the pixels of a bitmap as 32bppArgb bytes (BGRA order, tightly packed).
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The bytes.</returns>
	public static byte[] ReadArgb(Bitmap bitmap)
	{
		int w = bitmap.Width;
		int h = bitmap.Height;
		var bytes = new byte[w * h * 4];
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int y = 0; y < h; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), bytes, y * w * 4, w * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return bytes;
	}

	/// <summary>
	/// Returns the image to save for the case (the explicit image, else the canvas, else <c>null</c>).
	/// </summary>
	/// <returns>The image as straight ARGB, or <c>null</c> for a numbers-only case.</returns>
	public RgbaImage? TakeImage()
	{
		Flush(this.graphics);
		this.graphics?.Dispose();
		this.graphics = null;
		Bitmap? source = this.image ?? this.canvas;
		return source == null ? null : RgbaImage.FromBitmap(source);
	}

	/// <summary>
	/// Flushes a Graphics (Graphics.Flush is missing from SDM 4.2, so it is called only in the gdiplus flavour).
	/// </summary>
	/// <param name="g">The graphics, or <c>null</c>.</param>
	public static void Flush(Graphics? g)
	{
#if CORPUS_GDIPLUS
		g?.Flush();
#else
		_ = g;
#endif
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		try
		{
			this.graphics?.Dispose();
		}
		catch (Exception)
		{
			// A broken Graphics must not hide the case result.
		}

		this.canvas?.Dispose();
		this.image?.Dispose();
	}
}
