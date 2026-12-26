// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Fluent;
using System.Drawing.Text;
using System.Reflection;
using Xunit;

namespace System.Drawing.Fluent.Tests;

/// <summary>The fluent methods draw what the methods they call draw, and none is missing.</summary>
public class FluentTests : IDisposable
{
	private static readonly Rectangle Bounds = new(20, 15, 90, 60);

	private static readonly PointF[] Points = [new(15, 20), new(120, 30), new(90, 110), new(30, 95)];

	private readonly Pen pen = new(Color.Navy, 3);

	private readonly Brush brush = new SolidBrush(Color.OrangeRed);

	private readonly Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);

	public void Dispose()
	{
		this.pen.Dispose();
		this.brush.Dispose();
		this.font.Dispose();
	}

	[Fact]
	public void PenShapes_DrawTheOutlines() => AssertSame(
		g => g.Rectangle(this.pen, Bounds).RoundedRectangle(this.pen, Bounds, new Size(12, 12)).Ellipse(this.pen, Bounds)
			.Pie(this.pen, Bounds, 20, 100).Polygon(this.pen, Points).ClosedCurve(this.pen, Points).Rectangles(this.pen, Bounds)
			.Line(this.pen, 0, 0, 50, 90).Lines(this.pen, Points).Arc(this.pen, Bounds, 10, 200)
			.Bezier(this.pen, Points[0], Points[1], Points[2], Points[3]).Beziers(this.pen, Points).Curve(this.pen, Points, 0.7f),
		g =>
		{
			g.DrawRectangle(this.pen, Bounds);
			g.DrawRoundedRectangle(this.pen, Bounds, new Size(12, 12));
			g.DrawEllipse(this.pen, Bounds);
			g.DrawPie(this.pen, Bounds, 20, 100);
			g.DrawPolygon(this.pen, Points);
			g.DrawClosedCurve(this.pen, Points);
			g.DrawRectangles(this.pen, Bounds);
			g.DrawLine(this.pen, 0, 0, 50, 90);
			g.DrawLines(this.pen, Points);
			g.DrawArc(this.pen, Bounds, 10, 200);
			g.DrawBezier(this.pen, Points[0], Points[1], Points[2], Points[3]);
			g.DrawBeziers(this.pen, Points);
			g.DrawCurve(this.pen, Points, 0.7f);
		});

	[Theory]
	[InlineData("Rectangle")]
	[InlineData("Rectangles")]
	[InlineData("RoundedRectangle")]
	[InlineData("Ellipse")]
	[InlineData("Pie")]
	[InlineData("Polygon")]
	[InlineData("ClosedCurve")]
	[InlineData("Region")]
	public void BrushShapes_Fill(string shape)
	{
		using var region = new Region(Bounds);
		AssertSame(
			g => _ = shape switch
			{
				"Rectangle" => g.Rectangle(this.brush, Bounds),
				"Rectangles" => g.Rectangles(this.brush, Bounds),
				"RoundedRectangle" => g.RoundedRectangle(this.brush, Bounds, new Size(20, 20)),
				"Ellipse" => g.Ellipse(this.brush, Bounds),
				"Pie" => g.Pie(this.brush, Bounds, 20, 100),
				"Polygon" => g.Polygon(this.brush, Points),
				"ClosedCurve" => g.ClosedCurve(this.brush, Points),
				_ => g.Region(this.brush, region),
			},
			g =>
			{
				switch (shape)
				{
					case "Rectangle": g.FillRectangle(this.brush, Bounds); break;
					case "Rectangles": g.FillRectangles(this.brush, Bounds); break;
					case "RoundedRectangle": g.FillRoundedRectangle(this.brush, Bounds, new Size(20, 20)); break;
					case "Ellipse": g.FillEllipse(this.brush, Bounds); break;
					case "Pie": g.FillPie(this.brush, Bounds, 20, 100); break;
					case "Polygon": g.FillPolygon(this.brush, Points); break;
					case "ClosedCurve": g.FillClosedCurve(this.brush, Points); break;
					default: g.FillRegion(this.brush, region); break;
				}
			});
	}

	[Fact]
	public void Content_IsDrawn()
	{
		using var image = new Bitmap(10, 10);
		using (Graphics g = Graphics.FromImage(image))
		{
			g.Background(Color.Teal);
		}

		AssertSame(
			g => g.Background(Color.Beige).Text("Hello", this.font, this.brush, 5, 5).Image(image, Bounds)
				.Icon(SystemIcons.Information, 60, 60)
				.Markdown("**a**", this.font, new RectangleF(5, 90, 60, 30)).Html("<i>b</i>", this.font, new RectangleF(70, 90, 60, 30)),
			g =>
			{
				g.Clear(Color.Beige);
				g.DrawString("Hello", this.font, this.brush, 5, 5);
				g.DrawImage(image, Bounds);
				g.DrawIcon(SystemIcons.Information, 60, 60);
				g.DrawMarkdown("**a**", this.font, new RectangleF(5, 90, 60, 30));
				g.DrawHtml("<i>b</i>", this.font, new RectangleF(70, 90, 60, 30));
			});
	}

	[Fact]
	public void TransformAndClip_AreApplied()
	{
		using var hole = new GraphicsPath().Ellipse(40, 30, 30, 30);
		AssertSame(
			g => g.Translate(30, 10).Rotate(15).Scale(1.2f, 0.8f).ClipTo(Bounds).ClipOut(hole).Rectangle(this.brush, 0, 0, 140, 140),
			g =>
			{
				g.TranslateTransform(30, 10);
				g.RotateTransform(15);
				g.ScaleTransform(1.2f, 0.8f);
				g.IntersectClip(Bounds);
				g.SetClip(hole, CombineMode.Exclude);
				g.FillRectangle(this.brush, 0, 0, 140, 140);
			});
	}

	[Fact]
	public void ClipTo_Path_Intersects()
	{
		using var circle = new GraphicsPath().Ellipse(40, 30, 60, 60);
		AssertSame(
			g => g.ClipTo(Bounds).ClipTo(circle).Background(Color.Red),
			g =>
			{
				g.SetClip(Bounds);
				g.SetClip(circle, CombineMode.Intersect);
				g.Clear(Color.Red);
			});
	}

	[Fact]
	public void GraphicsPath_HasTheSamePoints()
	{
		using FontFamily family = new("Liberation Sans");
		using var tail = new GraphicsPath().Rectangle(Bounds);
		using GraphicsPath fluent = new GraphicsPath().FillMode(FillMode.Winding).Line(10, 10, 60, 10).Arc(Bounds, 0, 90).Close()
			.Start().Curve(Points).Polygon(Points).RoundedRectangle(Bounds, new Size(8, 8))
			.Text("Ab", family, (int)FontStyle.Regular, 20, new Point(5, 5), null).Append(tail, false);
		using var path = new GraphicsPath(FillMode.Winding);
		path.AddLine(10, 10, 60, 10);
		path.AddArc(Bounds, 0, 90);
		path.CloseFigure();
		path.StartFigure();
		path.AddCurve(Points);
		path.AddPolygon(Points);
		path.AddRoundedRectangle(Bounds, new Size(8, 8));
		path.AddString("Ab", family, (int)FontStyle.Regular, 20, new Point(5, 5), null);
		path.AddPath(tail, false);

		Assert.Equal(path.FillMode, fluent.FillMode);
		Assert.Equal(path.PathPoints, fluent.PathPoints);
		Assert.Equal(path.PathTypes, fluent.PathTypes);
		AssertSame(g => g.Path(this.brush, fluent).Path(this.pen, fluent), g =>
		{
			g.FillPath(this.brush, path);
			g.DrawPath(this.pen, path);
		});
	}

	[Fact]
	public void Settings_SetTheProperties()
	{
		using var bitmap = new Bitmap(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Graphics returned = g.SmoothingMode(SmoothingMode.AntiAlias).TextRenderingHint(TextRenderingHint.AntiAlias)
			.InterpolationMode(InterpolationMode.NearestNeighbor).CrispRoundedRectangles();
		Assert.Same(g, returned);
		Assert.Equal(SmoothingMode.AntiAlias, g.SmoothingMode);
		Assert.Equal(TextRenderingHint.AntiAlias, g.TextRenderingHint);
		Assert.Equal(InterpolationMode.NearestNeighbor, g.InterpolationMode);
		Assert.True(g.CrispRoundedRectangles);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Isolate_RestoresTheState(bool fails)
	{
		using var bitmap = new Bitmap(50, 50);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Translate(5, 6).SmoothingMode(SmoothingMode.None);
		RectangleF clip = g.ClipBounds;
		void Draw() => g.Isolate(c =>
		{
			Assert.Same(g, c);
			c.Rotate(30).ClipTo(new Rectangle(0, 0, 5, 5)).SmoothingMode(SmoothingMode.AntiAlias);
			if (fails)
			{
				throw new InvalidOperationException();
			}
		});

		if (fails)
		{
			Assert.Throws<InvalidOperationException>(Draw);
		}
		else
		{
			Draw();
		}

		Assert.Equal([1, 0, 0, 1, 5, 6], g.Transform.Elements);
		Assert.Equal(clip, g.ClipBounds);
		Assert.Equal(SmoothingMode.None, g.SmoothingMode);
	}

	[Fact]
	public void NullArguments_Throw()
	{
		using var bitmap = new Bitmap(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentNullException>("graphics", () => ((Graphics)null!).Rectangle(this.pen, Bounds));
		Assert.Throws<ArgumentNullException>("path", () => ((GraphicsPath)null!).Close());
		Assert.Throws<ArgumentNullException>("draw", () => g.Isolate(null!));
	}

	/// <summary>A new overload, shape or setting of Graphics or GraphicsPath needs its fluent method.</summary>
	[Fact]
	public void EveryOverloadAndSetting_HasAFluentMethod()
	{
		string[] others = ["DrawImageUnscaled", "DrawImageUnscaledAndClipped", "DrawIconUnstretched", "DrawCachedBitmap"];
		HashSet<string> graphics = Signatures(typeof(GraphicsFluentExtensions)), path = Signatures(typeof(GraphicsPathFluentExtensions));
		var missing = new List<string>();
		foreach (MethodInfo method in typeof(Graphics).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
		{
			bool shape = method.Name.StartsWith("Draw", StringComparison.Ordinal) || method.Name.StartsWith("Fill", StringComparison.Ordinal);
			bool setter = method.Name.StartsWith("set_", StringComparison.Ordinal);
			bool callback = method.GetParameters().Any(p => p.ParameterType == typeof(Graphics.DrawImageAbort));
			string name = method.Name == "DrawString" ? "Text" : method.Name[4..];
			if ((shape || setter) && !callback && !others.Contains(method.Name) && !graphics.Contains(Signature(name, method.GetParameters())))
			{
				missing.Add(method.ToString()!);
			}
		}

		foreach (MethodInfo method in typeof(GraphicsPath).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
		{
			string name = method.Name switch { "AddString" => "Text", "AddPath" => "Append", _ => method.Name[3..] };
			if (method.Name.StartsWith("Add", StringComparison.Ordinal) && !path.Contains(Signature(name, method.GetParameters())))
			{
				missing.Add(method.ToString()!);
			}
		}

		Assert.Empty(missing);
	}

	private static HashSet<string> Signatures(Type type) => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
		.Select(m => Signature(m.Name, m.GetParameters().Skip(1))).ToHashSet();

	private static string Signature(string name, IEnumerable<ParameterInfo> parameters)
		=> $"{name}({string.Join(", ", parameters.Select(p => p.ParameterType))})";

	private static void AssertSame(Action<Graphics> fluent, Action<Graphics> normal)
	{
		using Bitmap a = Draw(fluent), b = Draw(normal), blank = Draw(_ => { });
		Assert.Equal(Pixels(b), Pixels(a));
		Assert.NotEqual(Pixels(blank), Pixels(a));
	}

	private static Bitmap Draw(Action<Graphics> draw)
	{
		var bitmap = new Bitmap(140, 130);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		draw(g);
		return bitmap;
	}

	private static int[] Pixels(Bitmap bitmap)
	{
		var pixels = new int[bitmap.Width * bitmap.Height];
		for (int i = 0; i < pixels.Length; i++)
		{
			pixels[i] = bitmap.GetPixel(i % bitmap.Width, i / bitmap.Width).ToArgb();
		}

		return pixels;
	}
}
